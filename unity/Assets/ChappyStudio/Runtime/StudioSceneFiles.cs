using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace ChappyStudio
{
    public sealed partial class StudioRuntime
    {
        private const string SceneSchema = "chappy.scene.v1";
        private const long SceneFileMaxBytes = 4 * 1024 * 1024;
        private static string SceneFolder => Path.Combine(Application.persistentDataPath, "scenes");
        private string sceneName = "New scene", selectedScenePath;
        private bool scenesInitialized;
        private Vector2 savedSceneScroll;
        private readonly List<SceneListEntry> savedScenes = new List<SceneListEntry>();

        [Serializable]
        private sealed class SceneFileData
        {
            public string schema, name, createdUtc;
            public SceneSlotData room, character;
            public PosePresetData pose;
            public SceneCameraData camera;
            public int selectedSlot;
        }

        [Serializable]
        private sealed class SceneSlotData
        {
            public string kind, sourcePath;
            public Vector3 position;
            public float rotationY, scale;
            public bool visible;
        }

        [Serializable]
        private sealed class SceneCameraData
        {
            public Vector3 target;
            public float yaw, pitch, distance, fov, lightIntensity, lightYaw;
            public bool orthographic, transparent;
            public int outputPreset;
        }

        private sealed class SceneListEntry { public string path, label; }

        private static SceneSlotData SnapshotSlot(GameObject slot, string committedPath)
        {
            return new SceneSlotData
            {
                kind = string.IsNullOrEmpty(committedPath) ? "demo" : "file", sourcePath = committedPath ?? "",
                position = slot.transform.localPosition, rotationY = Mathf.DeltaAngle(0, slot.transform.localEulerAngles.y),
                scale = slot.transform.localScale.x, visible = slot.activeSelf
            };
        }

        private SceneFileData SnapshotScene(string name)
        {
            var state = new SceneFileData
            {
                schema = SceneSchema, name = (name ?? "").Trim(), createdUtc = DateTime.UtcNow.ToString("O"),
                room = SnapshotSlot(roomSlot, roomSourcePath), character = SnapshotSlot(characterSlot, characterSourcePath),
                pose = SnapshotPose("Scene pose"), selectedSlot = selectedSlot,
                camera = new SceneCameraData
                {
                    target = new Vector3(targetX, targetHeight, targetZ), yaw = yaw, pitch = pitch,
                    distance = distance, fov = fov, lightIntensity = lightIntensity, lightYaw = lightYaw,
                    orthographic = orthographic, transparent = transparent, outputPreset = outputPreset
                }
            };
            ValidateScene(state, false);
            return state;
        }

        private static bool Between(float value, float lo, float hi) => Finite(value) && value >= lo && value <= hi;
        private static bool VectorInRange(Vector3 value, float lo, float hi) =>
            Between(value.x, lo, hi) && Between(value.y, lo, hi) && Between(value.z, lo, hi);

        private static void ValidateSlot(SceneSlotData slot, bool character, bool checkAsset)
        {
            if (slot == null || !VectorInRange(slot.position, -SlotTranslationLimit - 0.001f, SlotTranslationLimit + 0.001f) ||
                !Between(slot.rotationY, -180.001f, 180.001f) || !Between(slot.scale, MinSlotScale, MaxSlotScale + 0.001f))
                throw new InvalidOperationException("Invalid slot placement in scene file.");
            if (slot.kind == "demo")
            {
                if (!string.IsNullOrEmpty(slot.sourcePath)) throw new InvalidOperationException("A demo slot cannot refer to an external asset.");
                return;
            }
            if (slot.kind != "file" || string.IsNullOrWhiteSpace(slot.sourcePath) || !Path.IsPathRooted(slot.sourcePath))
                throw new InvalidOperationException("Scene asset reference must be an absolute file path.");
            if (checkAsset) NormalizeModelPath(slot.sourcePath, character);
        }

        private void ValidateScene(SceneFileData data, bool checkAssets)
        {
            if (data == null || data.schema != SceneSchema || string.IsNullOrWhiteSpace(data.name) || data.name.Length > 80 ||
                data.selectedSlot < 0 || data.selectedSlot > 1 || data.pose == null || data.camera == null)
                throw new InvalidOperationException("Unsupported or malformed scene file.");
            ValidateSlot(data.room, false, checkAssets);
            ValidateSlot(data.character, true, checkAssets);
            var c = data.camera;
            if (!VectorInRange(c.target, -10000f, 10000f) || !Between(c.yaw, -180.001f, 180.001f) ||
                !Between(c.pitch, -20.001f, 75.001f) || !Between(c.distance, MinCameraDistance, MaxCameraDistance) ||
                !Between(c.fov, 15f, 90f) || !Between(c.lightIntensity, 0f, 3f) || !Between(c.lightYaw, -180.001f, 180.001f) ||
                c.outputPreset < 0 || c.outputPreset >= outputWidths.Length)
                throw new InvalidOperationException("Invalid camera or light settings in scene file.");
            if (data.pose.schema != PoseSchema || data.pose.bones == null || data.pose.bones.Length == 0)
                throw new InvalidOperationException("Invalid embedded pose in scene file.");
        }

        private string SaveSceneFile(string name, string folder)
        {
            var data = SnapshotScene(name);
            string json = JsonUtility.ToJson(data, true);
            if (System.Text.Encoding.UTF8.GetByteCount(json) > SceneFileMaxBytes)
                throw new InvalidOperationException("Scene metadata exceeds the supported file size.");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "scene_" + Guid.NewGuid().ToString("N") + ".json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path);
            return path;
        }

        private SceneFileData ReadSceneFile(string path, bool checkAssets)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > SceneFileMaxBytes)
                throw new InvalidOperationException("Scene file is missing or too large.");
            var data = JsonUtility.FromJson<SceneFileData>(File.ReadAllText(path));
            ValidateScene(data, checkAssets);
            return data;
        }

        private async Task<ModelCandidate> StageSceneModel(SceneSlotData slot, bool character)
        {
            if (slot.kind == "file") return await StageModel(slot.sourcePath, character);
            if (character)
            {
                var root = CreateDemoCharacter(out var rig);
                return new ModelCandidate { root = root, rig = rig, sourcePath = "" };
            }
            return new ModelCandidate { root = CreateDemoRoom(), sourcePath = "" };
        }

        private static GameObject StageSlot(string name, ModelCandidate candidate, SceneSlotData data)
        {
            var slot = new GameObject(name);
            slot.SetActive(false);
            try
            {
                slot.transform.localPosition = data.position;
                slot.transform.localRotation = Quaternion.Euler(0, data.rotationY, 0);
                slot.transform.localScale = Vector3.one * data.scale;
                candidate.root.transform.SetParent(slot.transform, false);
                candidate.root.SetActive(true); // Still inactive in the hierarchy until the slot is committed.
                return slot;
            }
            catch { DiscardModel(slot); throw; }
        }

        private static void DiscardStaged(ModelCandidate candidate, GameObject slot)
        {
            if (candidate?.root != null && (slot == null || !candidate.root.transform.IsChildOf(slot.transform)))
                DiscardModel(candidate.root);
            DiscardModel(slot);
        }

        private async Task LoadSceneFile(string path)
        {
            if (importing) throw new InvalidOperationException("A model import is already running.");
            importing = true;
            ModelCandidate newRoom = null, newCharacter = null;
            GameObject newRoomSlot = null, newCharacterSlot = null;
            bool committed = false;
            try
            {
                // Check both file references and all scalar settings before staging either model.
                var data = ReadSceneFile(path, true);
                status = "Preparing scene room...";
                newRoom = await StageSceneModel(data.room, false);
                status = "Preparing scene character...";
                newCharacter = await StageSceneModel(data.character, true);
                var rig = newCharacter.rig;
                var rests = rig.Select(bone => bone.localRotation).ToArray();
                var angles = ValidatePoseForRig(data.pose, newCharacter.root.transform, rig, rests);
                newRoomSlot = StageSlot("Room slot", newRoom, data.room);
                newCharacterSlot = StageSlot("Character slot", newCharacter, data.character);
                for (int i = 0; i < angles.Length; i++) rig[i].localRotation = rests[i] * Quaternion.Euler(angles[i]);

                // Both complete slots, including a validated pose, now exist separately. The
                // remaining swap is synchronous; acquire ownership before disposing old slots.
                var previousRoomSlot = roomSlot;
                var previousCharacterSlot = characterSlot;
                bool previousRoomVisible = previousRoomSlot.activeSelf;
                bool previousCharacterVisible = previousCharacterSlot.activeSelf;
                try
                {
                    previousRoomSlot.SetActive(false);
                    previousCharacterSlot.SetActive(false);
                    newRoomSlot.SetActive(data.room.visible);
                    newCharacterSlot.SetActive(data.character.visible);
                }
                catch
                {
                    previousRoomSlot.SetActive(previousRoomVisible);
                    previousCharacterSlot.SetActive(previousCharacterVisible);
                    throw;
                }
                roomSlot = newRoomSlot; characterSlot = newCharacterSlot;
                loadedRoom = newRoom.root; loadedCharacter = newCharacter.root;
                roomPath = roomSourcePath = newRoom.sourcePath;
                characterPath = characterSourcePath = newCharacter.sourcePath;
                bones.Clear(); bones.AddRange(rig);
                restRotations.Clear(); restRotations.AddRange(rests);
                poseAngles.Clear(); poseAngles.AddRange(angles);
                boneIndex = 0; boneFilter = ""; boneScroll = Vector2.zero;
                selectedSlot = data.selectedSlot;
                var c = data.camera;
                targetX = c.target.x; targetHeight = c.target.y; targetZ = c.target.z;
                yaw = c.yaw; pitch = c.pitch; distance = c.distance; fov = c.fov;
                lightIntensity = c.lightIntensity; lightYaw = c.lightYaw;
                orthographic = c.orthographic; transparent = c.transparent; outputPreset = c.outputPreset;
                sceneName = data.name;
                committed = true;
                DiscardModel(previousRoomSlot); DiscardModel(previousCharacterSlot);
                ApplyPose(); UpdateCamera();
                status = "Scene restored: " + data.name;
            }
            finally
            {
                if (!committed)
                {
                    DiscardStaged(newRoom, newRoomSlot);
                    DiscardStaged(newCharacter, newCharacterSlot);
                }
                importing = false;
            }
        }

        private void RefreshSavedScenes(string select = null)
        {
            var next = new List<SceneListEntry>();
            if (Directory.Exists(SceneFolder))
            {
                foreach (string path in Directory.GetFiles(SceneFolder, "scene_*.json").OrderByDescending(File.GetLastWriteTimeUtc))
                {
                    try
                    {
                        var data = ReadSceneFile(path, false); // Missing assets do not hide the scene entry.
                        string date = DateTime.TryParse(data.createdUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime stamp)
                            ? stamp.ToLocalTime().ToString("MM/dd HH:mm") : "?";
                        next.Add(new SceneListEntry { path = path, label = data.name + "  (" + date + ")" });
                    }
                    catch (Exception) { /* Skip malformed scene metadata. */ }
                }
            }
            savedScenes.Clear(); savedScenes.AddRange(next);
            selectedScenePath = select ?? selectedScenePath;
            if (!savedScenes.Any(x => x.path == selectedScenePath)) selectedScenePath = savedScenes.FirstOrDefault()?.path;
            scenesInitialized = true;
        }

        private async Task RestoreSceneFromUi(string path)
        {
            try { await LoadSceneFile(path); }
            catch (Exception ex) { status = "Scene load failed: " + ex.Message; }
        }

        private void DrawSavedSceneControls()
        {
            GUILayout.Space(8);
            GUILayout.Label("SAVED SCENES");
            if (!scenesInitialized)
            {
                try { RefreshSavedScenes(); }
                catch (Exception ex) { scenesInitialized = true; status = "Could not list scenes: " + ex.Message; }
            }
            sceneName = BoundedField(sceneName, 80);
            if (GUILayout.Button("Save current scene"))
            {
                try { string path = SaveSceneFile(sceneName, SceneFolder); RefreshSavedScenes(path); status = "Scene saved: " + sceneName; }
                catch (Exception ex) { status = "Scene save failed: " + ex.Message; }
            }
            if (GUILayout.Button("Refresh saved scenes"))
            {
                try { RefreshSavedScenes(); }
                catch (Exception ex) { status = "Could not list scenes: " + ex.Message; }
            }
            if (savedScenes.Count == 0) { GUILayout.Label("No saved scenes yet."); return; }
            savedSceneScroll = GUILayout.BeginScrollView(savedSceneScroll, false, true, GUILayout.Height(112), GUILayout.Width(ContentWidth));
            foreach (var scene in savedScenes)
                if (BoundedListToggle(scene.path == selectedScenePath, scene.label)) selectedScenePath = scene.path;
            GUILayout.EndScrollView();
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !string.IsNullOrEmpty(selectedScenePath);
            if (GUILayout.Button("Restore selected scene")) _ = RestoreSceneFromUi(selectedScenePath);
            GUI.enabled = enabled;
        }
    }
}

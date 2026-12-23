using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ChappyStudio
{
    public sealed partial class StudioRuntime
    {
        private const string PoseSchema = "chappy.pose.v1";
        private const long PoseFileMaxBytes = 2 * 1024 * 1024;
        private string posePresetName = "New pose";
        private Vector2 presetScroll;
        private bool presetsInitialized;
        private string selectedPresetPath;
        private readonly List<PosePresetEntry> posePresets = new List<PosePresetEntry>();

        [Serializable]
        private sealed class PosePresetData
        {
            public string schema;
            public string name;
            public string createdUtc;
            public PoseBoneData[] bones;
        }

        [Serializable]
        private sealed class PoseBoneData
        {
            public string id;
            public Quaternion rest;
            public Vector3 angles;
        }

        private sealed class PosePresetEntry
        {
            public string path, label;
        }

        private static string PoseFolder => Path.Combine(Application.persistentDataPath, "poses");

        // Use hierarchy plus sibling indices instead of only a name or mutable bone-list order.
        // The character root's filename is deliberately excluded; equivalent rigs can share poses.
        private string PoseBoneId(Transform bone)
        {
            if (bone == null || loadedCharacter == null) throw new InvalidOperationException("The rig is unavailable.");
            return PoseBoneId(loadedCharacter.transform, bone);
        }

        private static string PoseBoneId(Transform root, Transform bone)
        {
            if (root == null || bone == null) throw new InvalidOperationException("The rig is unavailable.");
            var elements = new List<string>();
            for (Transform current = bone; current != root; current = current.parent)
            {
                if (current == null) throw new InvalidOperationException("A bone is outside the character root.");
                elements.Add(current.GetSiblingIndex().ToString(CultureInfo.InvariantCulture) + ":" + Uri.EscapeDataString(current.name));
            }
            elements.Reverse();
            return "$" + (elements.Count == 0 ? "" : "/" + string.Join("/", elements));
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool ValidAngles(Vector3 a) => Finite(a.x) && Finite(a.y) && Finite(a.z) &&
            Mathf.Abs(a.x) <= 120f && Mathf.Abs(a.y) <= 120f && Mathf.Abs(a.z) <= 120f;
        private static bool ValidRest(Quaternion q) => Finite(q.x) && Finite(q.y) && Finite(q.z) && Finite(q.w) &&
            Mathf.Abs(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w - 1f) < 0.01f;

        private PosePresetData SnapshotPose(string name)
        {
            if (bones.Count == 0 || bones.Count != restRotations.Count || bones.Count != poseAngles.Count)
                throw new InvalidOperationException("No valid poseable rig is loaded.");
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 80) throw new InvalidOperationException("Enter a pose name (1-80 characters).");
            var data = new PosePresetData
            {
                schema = PoseSchema, name = name, createdUtc = DateTime.UtcNow.ToString("O"),
                bones = new PoseBoneData[bones.Count]
            };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < bones.Count; i++)
            {
                string id = PoseBoneId(bones[i]);
                if (!seen.Add(id) || !ValidAngles(poseAngles[i]) || !ValidRest(restRotations[i]))
                    throw new InvalidOperationException("The rig contains ambiguous or invalid pose data.");
                data.bones[i] = new PoseBoneData { id = id, rest = restRotations[i], angles = poseAngles[i] };
            }
            return data;
        }

        private string SavePosePreset(string name, string folder)
        {
            var data = SnapshotPose(name);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "pose_" + Guid.NewGuid().ToString("N") + ".json");
            string temp = path + ".tmp";
            string json = JsonUtility.ToJson(data, true);
            if (System.Text.Encoding.UTF8.GetByteCount(json) > PoseFileMaxBytes)
                throw new InvalidOperationException("Pose preset exceeds the supported file size.");
            File.WriteAllText(temp, json);
            File.Move(temp, path); // A fresh path, never replace another saved preset or the source asset.
            return path;
        }

        private static PosePresetData ReadPosePreset(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || file.Length > PoseFileMaxBytes)
                throw new InvalidOperationException("Pose preset is missing or too large.");
            var data = JsonUtility.FromJson<PosePresetData>(File.ReadAllText(path));
            if (data == null || data.schema != PoseSchema || string.IsNullOrWhiteSpace(data.name) || data.name.Length > 80 || data.bones == null || data.bones.Length == 0)
                throw new InvalidOperationException("Unsupported or malformed pose preset.");
            return data;
        }

        private void LoadPosePreset(string path)
        {
            var data = ReadPosePreset(path);
            if (poseAngles.Count != bones.Count) throw new InvalidOperationException("The live pose is invalid.");
            var proposed = ValidatePoseForRig(data, loadedCharacter.transform, bones, restRotations);
            // Only change the live pose after every bone has matched; a failed load is non-destructive.
            for (int i = 0; i < proposed.Length; i++) poseAngles[i] = proposed[i];
            ApplyPose();
        }

        private static Vector3[] ValidatePoseForRig(PosePresetData data, Transform root,
            IReadOnlyList<Transform> rig, IReadOnlyList<Quaternion> rests)
        {
            if (data == null || data.schema != PoseSchema || data.bones == null || data.bones.Length != rig.Count ||
                rig.Count == 0 || rests.Count != rig.Count)
                throw new InvalidOperationException("Skeleton does not match this preset.");
            var entries = new Dictionary<string, PoseBoneData>(StringComparer.Ordinal);
            foreach (var b in data.bones)
            {
                if (b == null || string.IsNullOrEmpty(b.id) || !ValidRest(b.rest) || !ValidAngles(b.angles) || entries.ContainsKey(b.id))
                    throw new InvalidOperationException("Invalid or duplicate bone in pose preset.");
                entries.Add(b.id, b);
            }
            var proposed = new Vector3[rig.Count];
            var liveIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rig.Count; i++)
            {
                string id = PoseBoneId(root, rig[i]);
                if (!liveIds.Add(id) || !entries.TryGetValue(id, out var entry) || !ValidRest(rests[i]) || Quaternion.Angle(entry.rest, rests[i]) > 0.2f)
                    throw new InvalidOperationException("Skeleton does not match this preset (hierarchy or rest orientation).");
                proposed[i] = entry.angles;
            }
            return proposed;
        }

        private void RefreshPosePresets(string select = null)
        {
            var next = new List<PosePresetEntry>();
            if (Directory.Exists(PoseFolder))
            {
                foreach (string path in Directory.GetFiles(PoseFolder, "pose_*.json").OrderByDescending(File.GetLastWriteTimeUtc))
                {
                    try
                    {
                        var data = ReadPosePreset(path);
                        string date = DateTime.TryParse(data.createdUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime stamp)
                            ? stamp.ToLocalTime().ToString("MM/dd HH:mm") : "?";
                        next.Add(new PosePresetEntry { path = path, label = data.name + "  (" + date + ")" });
                    }
                    catch (Exception) { /* A malformed preset is not a selectable option. */ }
                }
            }
            posePresets.Clear();
            posePresets.AddRange(next);
            selectedPresetPath = select ?? selectedPresetPath;
            if (!posePresets.Any(p => p.path == selectedPresetPath)) selectedPresetPath = posePresets.FirstOrDefault()?.path;
            presetsInitialized = true;
        }

        private void DrawPosePresetControls()
        {
            GUILayout.Space(8);
            GUILayout.Label("SAVED POSES");
            if (!presetsInitialized)
            {
                try { RefreshPosePresets(); }
                catch (Exception ex) { presetsInitialized = true; status = "Could not list poses: " + ex.Message; }
            }
            posePresetName = BoundedField(posePresetName, 80);
            if (GUILayout.Button("Save current pose"))
            {
                try
                {
                    string path = SavePosePreset(posePresetName, PoseFolder);
                    RefreshPosePresets(path);
                    status = "Pose saved: " + posePresetName;
                }
                catch (Exception ex) { status = "Pose save failed: " + ex.Message; }
            }
            if (GUILayout.Button("Refresh saved poses"))
            {
                try { RefreshPosePresets(); }
                catch (Exception ex) { status = "Could not list poses: " + ex.Message; }
            }
            if (posePresets.Count == 0) { GUILayout.Label("No saved poses yet."); return; }
            presetScroll = GUILayout.BeginScrollView(presetScroll, false, true, GUILayout.Height(112), GUILayout.Width(ContentWidth));
            foreach (var preset in posePresets)
                if (BoundedListToggle(preset.path == selectedPresetPath, preset.label)) selectedPresetPath = preset.path;
            GUILayout.EndScrollView();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !string.IsNullOrEmpty(selectedPresetPath);
            if (GUILayout.Button("Apply selected pose"))
            {
                try { LoadPosePreset(selectedPresetPath); status = "Saved pose applied."; }
                catch (Exception ex) { status = "Pose load failed: " + ex.Message; }
            }
            GUI.enabled = wasEnabled;
        }
    }
}

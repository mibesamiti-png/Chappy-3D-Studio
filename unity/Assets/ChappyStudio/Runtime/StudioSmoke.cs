using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace ChappyStudio
{
    public sealed partial class StudioRuntime
    {
        [Serializable]
        private sealed class SmokeReport
        {
            public string result = "FAIL";
            public string unityVersion = Application.unityVersion;
            public string graphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            public string error = "";
            public List<string> checks = new List<string>();
            public List<string> captures = new List<string>();
        }

        private async void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int cli = Array.IndexOf(args, "-studio-smoke");
            string fixtures = Environment.GetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_FIXTURES");
            string output = Environment.GetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT");
            string localRoom = Environment.GetEnvironmentVariable("CHAPPY_STUDIO_LOCAL_ROOM");
            // Editor menu requests are consumed once, even with domain reload disabled.
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_FIXTURES", null);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT", null);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_LOCAL_ROOM", null);
            if (cli >= 0)
            {
                if (cli + 2 >= args.Length)
                {
                    Debug.LogError("Usage: -studio-smoke <fixture directory> <new output directory>");
                    Application.Quit(2);
                    return;
                }
                fixtures = args[cli + 1];
                output = args[cli + 2];
            }
            else if (string.IsNullOrEmpty(output) || (string.IsNullOrEmpty(fixtures) && string.IsNullOrEmpty(localRoom))) return;

            smokeRunning = true;
            int code;
            try { code = cli < 0 && !string.IsNullOrEmpty(localRoom) ? await RunLocalRoomSmoke(localRoom, output) : await RunSmoke(fixtures, output); }
            finally { smokeRunning = false; }
            if (cli >= 0 && !Application.isEditor) Application.Quit(code);
        }

        private static void Check(SmokeReport report, bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Check failed: " + name);
            report.checks.Add(name);
        }

        private async Task<int> RunSmoke(string fixtures, string output)
        {
            var report = new SmokeReport();
            string reportPath = null;
            try
            {
                fixtures = Path.GetFullPath(fixtures);
                output = Path.GetFullPath(output);
                Directory.CreateDirectory(output);
                if (Directory.EnumerateFileSystemEntries(output).Any())
                    throw new InvalidOperationException("Smoke output directory must be empty.");
                reportPath = Path.Combine(output, "unity-smoke-report.json");
                status = "Running phase 0 smoke checks...";
                Check(report, SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "real graphics device");
                Check(report, loadedRoom != null && loadedCharacter != null && bones.Count == 10, "built-in demo initialized");
                string sceneFolder = Path.Combine(output, "scenes");
                string demoSceneFile = SaveSceneFile("Demo scene", sceneFolder);

                // Phase 1: test numeric parsing, responsive panel geometry, wider
                // scene placements and viewport joint picking on actual demo transforms.
                Check(report, ResolveSidebarWidth(1280f, 400f, false) == 400f &&
                    ResolveSidebarWidth(320f, 400f, false) <= 208.001f &&
                    ResolveSidebarWidth(1920f, 800f, false) == 800f, "responsive sidebar width bounds");
                Check(report, ResolveSidebarWidth(1280f, 400f, true) == 64f, "collapsed sidebar width");
                Check(report, TryParseNumber("0.075", MinSlotScale, MaxSlotScale, out float small) &&
                    Mathf.Abs(small - 0.075f) < 0.00001f &&
                    TryParseNumber("1,65", MinSlotScale, MaxSlotScale, out float comma) &&
                    Mathf.Abs(comma - 1.65f) < 0.00001f, "precise numeric input and decimal comma");
                Check(report, TryParseNumber("1000", MinSlotScale, MaxSlotScale, out float clamped) &&
                    clamped == MaxSlotScale && !TryParseNumber("NaN", 0, 1, out _) &&
                    !TryParseNumber("1e999", 0, 1, out _) && !TryParseNumber("-", 0, 1, out _),
                    "numeric bounds and invalid input rejection");
                UpdateCamera();
                int head = bones.FindIndex(b => b.name == "Head");
                Rect preview = PreviewGuiRect();
                Check(report, head >= 0 && TryProjectBone(bones[head], preview, out Vector2 headPoint, out _) &&
                    PickBoneAt(headPoint, preview) == head && PickBoneAt(new Vector2(-500, -500), preview) == -1,
                    "viewport joint picker selects real projected joint");
                sidebarCollapsed = true;
                UpdateCamera();
                float expectedCenter = (CurrentSidebarWidth + Screen.width) * 0.5f;
                Check(report, Mathf.Abs(photoCamera.pixelRect.center.x - expectedCenter) < 1.1f,
                    "collapsed sidebar updates preview framing");
                sidebarCollapsed = false;
                UpdateCamera();
                roomSlot.transform.localScale = Vector3.one * 8f;
                characterSlot.transform.localScale = Vector3.one * 0.075f;
                characterSlot.transform.localPosition = new Vector3(12.345f, -2.5f, 0.05f);
                string expandedPlacement = SaveSceneFile("Expanded placement test", sceneFolder);
                await LoadSceneFile(expandedPlacement);
                Check(report, Mathf.Abs(roomSlot.transform.localScale.x - 8f) < 0.0001f &&
                    Mathf.Abs(characterSlot.transform.localScale.x - 0.075f) < 0.0001f &&
                    (characterSlot.transform.localPosition - new Vector3(12.345f, -2.5f, 0.05f)).sqrMagnitude < 0.000001f,
                    "extended independent scales and numeric placement survive scene restore");
                await LoadSceneFile(demoSceneFile);
                Check(report, roomSlot.transform.localScale == Vector3.one && characterSlot.transform.localScale == Vector3.one &&
                    characterSlot.transform.localPosition == Vector3.zero && bones.Count == 10,
                    "original demo scene restores after extended placement");


                var demoCharacter = loadedCharacter;
                roomPath = Path.Combine(fixtures, "studio-room.glb");
                await LoadModel(roomPath, false);
                Check(report, loadedRoom.name == "studio-room.glb" && loadedCharacter == demoCharacter,
                    "room GLB imported without replacing character");
                Check(report, loadedRoom.GetComponentsInChildren<Renderer>().Length >= 7, "room renderer count");
                var room = loadedRoom;
                characterPath = Path.Combine(fixtures, "studio-robot.glb");
                await LoadModel(characterPath, true);
                Check(report, loadedCharacter.name == "studio-robot.glb" && loadedRoom == room,
                    "character GLB imported without replacing room");
                Check(report, bones.Count >= 10, "real skin bones");
                var character = loadedCharacter;
                var renderers = character.GetComponentsInChildren<SkinnedMeshRenderer>();
                Check(report, renderers.Length > 0, "skinned mesh renderers");

                roomSlot.transform.localPosition = new Vector3(0.2f, 0, 0);
                Check(report, characterSlot.transform.localPosition == Vector3.zero, "room placement independent");
                roomSlot.transform.localPosition = Vector3.zero;
                roomSlot.SetActive(false);
                Check(report, characterSlot.activeInHierarchy && !roomSlot.activeInHierarchy, "independent visibility");
                roomSlot.SetActive(true);

                int joint = bones.FindIndex(b => b.name == "LeftUpperArm");
                Check(report, joint >= 0, "named joint available");
                Vector3[] before = SampleSkin(renderers);
                boneIndex = joint;
                poseAngles[joint] = new Vector3(0, 0, 35);
                ApplyPose();
                Check(report, Quaternion.Angle(bones[joint].localRotation, restRotations[joint]) > 30, "joint rotation applied");
                Vector3[] after = SampleSkin(renderers);
                Check(report, before.Length > 0 && before.Length == after.Length &&
                    before.Where((p, i) => (p - after[i]).sqrMagnitude > 0.000001f).Any(), "skinned geometry moved");
                string presetPath = SavePosePreset("Synthetic robot test pose", Path.Combine(output, "pose-presets"));
                Check(report, File.Exists(presetPath) && ReadPosePreset(presetPath).bones.Length == bones.Count, "pose preset written and parsed");
                poseAngles[joint] = Vector3.zero;
                ApplyPose();
                Check(report, Quaternion.Angle(bones[joint].localRotation, restRotations[joint]) < 0.1f,
                    "rest-relative pose reset");

                LoadPosePreset(presetPath);
                Check(report, poseAngles[joint] == new Vector3(0, 0, 35) &&
                    Quaternion.Angle(bones[joint].localRotation, restRotations[joint]) > 30f, "saved pose restored");
                var badPreset = ReadPosePreset(presetPath);
                badPreset.bones[0].id += "/not-the-same-rig";
                string badPath = Path.Combine(output, "pose-presets", "incompatible.json");
                File.WriteAllText(badPath, JsonUtility.ToJson(badPreset, true));
                var priorAngles = poseAngles.ToArray();
                bool rejected = false;
                try { LoadPosePreset(badPath); }
                catch (InvalidOperationException ex) { rejected = ex.Message.StartsWith("Skeleton does not match"); }
                Check(report, rejected && poseAngles.SequenceEqual(priorAngles), "incompatible preset rejected without altering current pose");

                await LoadModel(characterPath, true);
                Check(report, loadedCharacter != character && loadedRoom == room, "reimported character keeps room");
                character = loadedCharacter;
                joint = bones.FindIndex(b => b.name == "LeftUpperArm");
                LoadPosePreset(presetPath);
                Check(report, joint >= 0 && poseAngles[joint] == new Vector3(0, 0, 35), "saved pose restored after model reimport");

                // Save the real committed paths, not an unsubmitted edit in a path field.
                roomSlot.transform.localPosition = new Vector3(0.3f, 0.1f, -0.4f);
                roomSlot.transform.localRotation = Quaternion.Euler(0, 23, 0);
                roomSlot.transform.localScale = Vector3.one * 0.9f;
                roomSlot.SetActive(false);
                characterSlot.transform.localPosition = new Vector3(0.4f, 0.03f, 0.25f);
                characterSlot.transform.localRotation = Quaternion.Euler(0, -20, 0);
                characterSlot.transform.localScale = Vector3.one * 1.1f;
                targetX = 0.25f; targetHeight = 1.5f; targetZ = -0.1f;
                yaw = 35; pitch = 22; distance = 4.75f; fov = 51;
                lightYaw = -55; lightIntensity = 2.1f; orthographic = true; transparent = true; outputPreset = 3;
                roomPath = "unsubmitted-room-path.glb";
                string sceneFile = SaveSceneFile("Synthetic full scene", sceneFolder);
                var saved = ReadSceneFile(sceneFile, true);
                Check(report, saved.room.sourcePath == roomSourcePath && saved.character.sourcePath == characterSourcePath &&
                    saved.room.sourcePath != roomPath, "scene uses committed model references");
                roomSlot.SetActive(true);
                roomSlot.transform.localPosition = characterSlot.transform.localPosition = Vector3.zero;
                roomSlot.transform.localRotation = characterSlot.transform.localRotation = Quaternion.identity;
                roomSlot.transform.localScale = characterSlot.transform.localScale = Vector3.one;
                poseAngles[joint] = Vector3.zero;
                targetX = targetZ = 0; targetHeight = 1; yaw = 0; pitch = 0; distance = 7; fov = 42;
                lightYaw = 0; lightIntensity = 1; orthographic = false; transparent = false; outputPreset = 0;
                await LoadSceneFile(sceneFile);
                Check(report, loadedRoom != room && loadedCharacter != character && loadedRoom.name == "studio-room.glb" &&
                    loadedCharacter.name == "studio-robot.glb", "scene reimports both referenced models");
                room = loadedRoom; character = loadedCharacter;
                joint = bones.FindIndex(b => b.name == "LeftUpperArm");
                Check(report, roomSlot.transform.localPosition == saved.room.position && !roomSlot.activeSelf &&
                    Mathf.Abs(roomSlot.transform.localScale.x - saved.room.scale) < 0.0001f &&
                    Quaternion.Angle(roomSlot.transform.localRotation, Quaternion.Euler(0, saved.room.rotationY, 0)) < 0.1f &&
                    characterSlot.transform.localPosition == saved.character.position && characterSlot.activeSelf &&
                    Mathf.Abs(characterSlot.transform.localScale.x - saved.character.scale) < 0.0001f &&
                    Quaternion.Angle(characterSlot.transform.localRotation, Quaternion.Euler(0, saved.character.rotationY, 0)) < 0.1f,
                    "scene restores independent slot placements and visibility");
                Check(report, joint >= 0 && poseAngles[joint] == new Vector3(0, 0, 35), "scene restores embedded pose");
                Check(report, new Vector3(targetX, targetHeight, targetZ) == saved.camera.target && yaw == saved.camera.yaw &&
                    pitch == saved.camera.pitch && distance == saved.camera.distance && fov == saved.camera.fov &&
                    lightYaw == saved.camera.lightYaw && lightIntensity == saved.camera.lightIntensity &&
                    orthographic && transparent && outputPreset == 3, "scene restores camera light and photo settings");

                var missingAsset = ReadSceneFile(sceneFile, false);
                missingAsset.character.sourcePath = Path.Combine(output, "missing-character.glb");
                string missingScene = Path.Combine(sceneFolder, "missing-asset.json");
                File.WriteAllText(missingScene, JsonUtility.ToJson(missingAsset, true));
                bool missingRejected = false;
                try { await LoadSceneFile(missingScene); }
                catch (FileNotFoundException) { missingRejected = true; }
                Check(report, missingRejected && loadedRoom == room && loadedCharacter == character &&
                    !roomSlot.activeSelf && poseAngles[joint] == new Vector3(0, 0, 35), "missing scene asset leaves live scene untouched");

                var incompatible = ReadSceneFile(sceneFile, true);
                incompatible.pose.bones[0].id += "/incompatible";
                string incompatibleScene = Path.Combine(sceneFolder, "incompatible-rig.json");
                File.WriteAllText(incompatibleScene, JsonUtility.ToJson(incompatible, true));
                bool incompatibleRejected = false;
                try { await LoadSceneFile(incompatibleScene); }
                catch (InvalidOperationException ex) { incompatibleRejected = ex.Message.StartsWith("Skeleton does not match"); }
                Check(report, incompatibleRejected && loadedRoom == room && loadedCharacter == character &&
                    !roomSlot.activeSelf && cameraSettingsMatch(saved.camera), "staged scene rejected for incompatible pose without replacing either live slot");

                roomSlot.SetActive(true);
                roomSlot.transform.localPosition = characterSlot.transform.localPosition = Vector3.zero;
                roomSlot.transform.localRotation = characterSlot.transform.localRotation = Quaternion.identity;
                roomSlot.transform.localScale = characterSlot.transform.localScale = Vector3.one;
                lightYaw = -35; lightIntensity = 1.15f; fov = 42;

                await LoadModel(roomPath, true);
                Check(report, loadedCharacter == character && loadedRoom == room && status.StartsWith("Import failed:"),
                    "unskinned character rejected without replacing scene");
                await LoadModel(Path.Combine(output, "missing.glb"), false);
                Check(report, loadedRoom == room && status.StartsWith("Import failed:"), "missing model preserves room");

                // Let asynchronous import cleanup and pending Destroy calls finish before rendering.
                await Task.Yield();
                poseAngles[joint] = new Vector3(0, 0, 35);
                ApplyPose();
                outputPreset = 0; orthographic = false;
                Check(report, FrameObject(roomSlot) && IsFramed(roomSlot), "perspective room framing (landscape)");
                outputPreset = 3;
                Check(report, FrameObject(characterSlot) && IsFramed(characterSlot), "perspective character framing (portrait)");
                orthographic = true;
                Check(report, FrameObject(characterSlot) && IsFramed(characterSlot), "orthographic character framing (portrait)");
                Vector3 pivot = new Vector3(targetX, targetHeight, targetZ);
                PanCamera(new Vector2(12, -18), 600);
                Check(report, (new Vector3(targetX, targetHeight, targetZ) - pivot).sqrMagnitude > 0.000001f, "camera pan moves target");
                targetX = targetZ = 0;
                yaw = 12; pitch = 9; distance = 5; targetHeight = 1.0f;
                outputPreset = 0; orthographic = false; transparent = false;
                UpdateCamera();
                var oldTarget = photoCamera.targetTexture;
                var oldRect = photoCamera.rect;
                CaptureAndCheck(report, output, false);
                Check(report, photoCamera.targetTexture == oldTarget && photoCamera.rect == oldRect,
                    "preview restored after capture");

                roomSlot.SetActive(false);
                orthographic = true; transparent = true; outputPreset = 2;
                UpdateCamera();
                Check(report, photoCamera.orthographic && Mathf.Abs(photoCamera.aspect - 1f) < 0.001f,
                    "camera projection and square aspect changed");
                CaptureAndCheck(report, output, true);
                await LoadSceneFile(demoSceneFile);
                Check(report, string.IsNullOrEmpty(roomSourcePath) && string.IsNullOrEmpty(characterSourcePath) &&
                    roomSlot.activeSelf && characterSlot.activeSelf && bones.Count == 10 &&
                    loadedRoom.name == "Studio room (demo)" && loadedCharacter.name == "Geometric mannequin (demo)",
                    "scene restores built-in demo without external files");
                report.result = "PASS";
                status = "Smoke checks passed: " + report.checks.Count + ". Report: " + reportPath;
            }
            catch (Exception ex)
            {
                report.error = ex.ToString();
                status = "Smoke failed: " + ex.Message;
                Debug.LogError(status);
            }
            try
            {
                if (reportPath != null) File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            }
            catch (Exception ex) { Debug.LogError("Could not write smoke report: " + ex.Message); return 1; }
            Debug.Log("STUDIO_SMOKE_" + report.result + " " + reportPath);
            return report.result == "PASS" ? 0 : 1;
        }

        private bool IsFramed(GameObject root)
        {
            if (!TryVisibleBounds(root, out Bounds bounds)) return false;
            return BoundsCorners(bounds).All(corner =>
            {
                Vector3 p = photoCamera.WorldToViewportPoint(corner);
                return p.z >= photoCamera.nearClipPlane && p.z <= photoCamera.farClipPlane &&
                    p.x >= 0.08f && p.x <= 0.92f && p.y >= 0.08f && p.y <= 0.92f;
            });
        }

        private bool cameraSettingsMatch(SceneCameraData saved) =>
            new Vector3(targetX, targetHeight, targetZ) == saved.target && yaw == saved.yaw && pitch == saved.pitch &&
            distance == saved.distance && fov == saved.fov && lightYaw == saved.lightYaw && lightIntensity == saved.lightIntensity &&
            orthographic == saved.orthographic && transparent == saved.transparent && outputPreset == saved.outputPreset;

        private async Task<int> RunLocalRoomSmoke(string path, string output)
        {
            var report = new SmokeReport();
            string reportPath = null;
            try
            {
                output = Path.GetFullPath(output);
                Directory.CreateDirectory(output);
                if (Directory.EnumerateFileSystemEntries(output).Any()) throw new InvalidOperationException("Local room smoke output must be empty.");
                reportPath = Path.Combine(output, "local-room-report.json");
                Check(report, SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "real graphics device");
                var originalRoom = loadedRoom;
                var character = loadedCharacter;
                roomPath = path;
                await LoadModel(roomPath, false);
                Check(report, loadedRoom != originalRoom && loadedRoom != null && loadedCharacter == character, "private room replaced independently");
                Check(report, TryVisibleBounds(roomSlot, out Bounds roomBounds) && roomBounds.size.sqrMagnitude > 0.0001f, "private room has visible geometry and nonzero bounds");
                await Task.Yield();
                orthographic = false; outputPreset = 0; transparent = false;
                Check(report, FrameObject(roomSlot) && IsFramed(roomSlot), "private room fits landscape camera");
                CaptureAndCheck(report, output, false);
                Check(report, FrameObject(characterSlot) && IsFramed(characterSlot), "character can be framed independently of room");
                CaptureAndCheck(report, output, false);
                workflowTab = 2;
                report.result = "PASS";
                status = "Local room smoke passed. Review both private PNGs. Report: " + reportPath;
            }
            catch (Exception ex) { report.error = ex.ToString(); status = "Local room smoke failed: " + ex.Message; Debug.LogError(status); }
            try { if (reportPath != null) File.WriteAllText(reportPath, JsonUtility.ToJson(report, true)); }
            catch (Exception ex) { Debug.LogError("Could not write local room report: " + ex.Message); return 1; }
            Debug.Log("STUDIO_LOCAL_ROOM_" + report.result + " " + reportPath);
            return report.result == "PASS" ? 0 : 1;
        }

        private static Vector3[] SampleSkin(SkinnedMeshRenderer[] renderers)
        {
            var vertices = new List<Vector3>();
            foreach (var renderer in renderers)
            {
                var mesh = new Mesh();
                try
                {
                    renderer.BakeMesh(mesh);
                    vertices.AddRange(mesh.vertices.Select(p => renderer.transform.TransformPoint(p)));
                }
                finally { Destroy(mesh); }
            }
            return vertices.ToArray();
        }

        private void CaptureAndCheck(SmokeReport report, string output, bool cutout)
        {
            string previous = lastCapture;
            Capture(output);
            Check(report, lastCapture != previous && File.Exists(lastCapture), "PNG written: " + (cutout ? "cutout" : "scene"));
            report.captures.Add(Path.GetFileName(lastCapture));
            var png = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Check(report, png.LoadImage(File.ReadAllBytes(lastCapture)), "PNG decoded");
                Check(report, png.width == outputWidths[outputPreset] && png.height == outputHeights[outputPreset], "PNG dimensions " + png.width + "x" + png.height);
                Color32[] pixels = png.GetPixels32();
                var first = pixels[0];
                Check(report, pixels.Any(p => Math.Abs(p.r - first.r) + Math.Abs(p.g - first.g) + Math.Abs(p.b - first.b) > 24), "non-uniform rendered pixels");
                if (cutout)
                    Check(report, pixels.Any(p => p.a < 8) && pixels.Any(p => p.a > 247), "cutout has transparent and opaque pixels");
            }
            finally { Destroy(png); }
        }
    }
}

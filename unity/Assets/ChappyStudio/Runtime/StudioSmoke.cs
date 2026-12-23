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
            // Editor menu requests are consumed once, even with domain reload disabled.
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_FIXTURES", null);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT", null);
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
            else if (string.IsNullOrEmpty(fixtures) || string.IsNullOrEmpty(output)) return;

            smokeRunning = true;
            int code;
            try { code = await RunSmoke(fixtures, output); }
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
                poseAngles[joint] = Vector3.zero;
                ApplyPose();
                Check(report, Quaternion.Angle(bones[joint].localRotation, restRotations[joint]) < 0.1f,
                    "rest-relative pose reset");

                await LoadModel(roomPath, true);
                Check(report, loadedCharacter == character && loadedRoom == room && status.StartsWith("Import failed:"),
                    "unskinned character rejected without replacing scene");
                await LoadModel(Path.Combine(output, "missing.glb"), false);
                Check(report, loadedRoom == room && status.StartsWith("Import failed:"), "missing model preserves room");

                // Let asynchronous import cleanup and pending Destroy calls finish before rendering.
                await Task.Yield();
                poseAngles[joint] = new Vector3(0, 0, 35);
                ApplyPose();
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

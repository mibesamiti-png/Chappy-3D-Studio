using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChappyStudio.Editor
{
    public static class StudioBuild
    {
        private const string ScenePath = "Assets/Scenes/Phase0.unity";
        private const string MaterialPath = "Assets/Resources/StudioDemoMaterial.mat";
        private static System.Diagnostics.Process smokePlayer;

        [Serializable]
        private sealed class WindowsBuildEvidence
        {
            public string result = "NOT_STARTED";
            public string executable;
            public string unityVersion = Application.unityVersion;
            public string buildTarget = "StandaloneWindows64";
            public string startedUtc;
            public string finishedUtc;
            public string totalBytes;
            public int errors, warnings;
            public string error;
        }

        [Serializable]
        private sealed class WindowsPlayerEvidence
        {
            public string result = "NOT_STARTED";
            public string smokeReport = "smoke/unity-smoke-report.json";
            public string playerLog = "Player.log";
            public int exitCode = -1;
            public string error;
        }

        [MenuItem("Chappy Studio/Create phase 0 demo scene")]
        public static void CreateDemoScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new BuildFailedException("Canceled because the current scene has unsaved changes.");
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Resources");
            AssetDatabase.Refresh();
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) == null)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null) throw new BuildFailedException("Standard shader unavailable.");
                AssetDatabase.CreateAsset(new Material(shader), MaterialPath);
            }
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new BuildFailedException("Failed to save the phase 0 scene.");
            }
            else EditorSceneManager.OpenScene(ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Chappy Studio/Build Windows prototype")]
        public static void BuildWindows()
        {
            BuildWindowsCandidate(NewRunDirectory());
        }

        private static string NewRunDirectory()
        {
            return Path.GetFullPath(Path.Combine("..", "artifacts", "windows-player",
                DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8)));
        }

        private static string BuildWindowsCandidate(string runDirectory)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new BuildFailedException("Stop Play mode before building.");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                throw new BuildFailedException("Windows 64-bit Build Support is not installed.");
            // An isolated build prevents stale files from a previous attempt being mistaken for this run.
            string output = Path.GetFullPath(Path.Combine("Builds", "Windows", Path.GetFileName(runDirectory), "Chappy3DStudio.exe"));
            Directory.CreateDirectory(runDirectory);
            var evidence = new WindowsBuildEvidence { executable = output, startedUtc = DateTime.UtcNow.ToString("O") };
            try
            {
                CreateDemoScene();
                Directory.CreateDirectory(Path.GetDirectoryName(output));
            PlayerSettings.productName = "Chappy 3D Studio";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.StrictMode
            });
                evidence.errors = report.summary.totalErrors;
                evidence.warnings = report.summary.totalWarnings;
                evidence.totalBytes = report.summary.totalSize.ToString();
                if (report.summary.result != BuildResult.Succeeded || evidence.errors != 0)
                    throw new BuildFailedException("Windows player build did not succeed: " + report.summary.result);
                if (!File.Exists(output) || !File.Exists(Path.Combine(Path.GetDirectoryName(output), "UnityPlayer.dll")) ||
                    !Directory.Exists(Path.Combine(Path.GetDirectoryName(output), "Chappy3DStudio_Data")))
                    throw new BuildFailedException("Build reported success but expected player files are missing.");
                evidence.result = "PASS";
                Debug.Log("STUDIO_PLAYER_BUILD_PASS " + output);
                return output;
            }
            catch (Exception ex) { evidence.result = "FAIL"; evidence.error = ex.ToString(); throw; }
            finally
            {
                evidence.finishedUtc = DateTime.UtcNow.ToString("O");
                File.WriteAllText(Path.Combine(runDirectory, "build.json"), JsonUtility.ToJson(evidence, true));
            }
        }

        [MenuItem("Chappy Studio/Build and smoke-test Windows player")]
        public static void BuildAndSmokeWindows()
        {
            if (smokePlayer != null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string fixtures = Path.GetFullPath(Path.Combine("..", "artifacts", "fixtures"));
            if (!File.Exists(Path.Combine(fixtures, "studio-room.glb")) ||
                !File.Exists(Path.Combine(fixtures, "studio-robot.glb")))
            {
                EditorUtility.DisplayDialog("Fixture files missing", "Generate the Blender test fixtures as described in docs/PHASE0.md.", "OK");
                return;
            }
            string runDirectory = NewRunDirectory();
            string executable = BuildWindowsCandidate(runDirectory);
            string report = Path.Combine(runDirectory, "player.json");
            string smokeOutput = Path.Combine(runDirectory, "smoke");
            var evidence = new WindowsPlayerEvidence();
            try
            {
                string arguments = "-studio-smoke \"" + fixtures + "\" \"" + smokeOutput + "\" -logFile \"" + Path.Combine(runDirectory, "Player.log") + "\"";
                smokePlayer = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, arguments)
                {
                    WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false
                });
                if (smokePlayer == null) throw new InvalidOperationException("The player process did not start.");
                evidence.result = "RUNNING";
                File.WriteAllText(report, JsonUtility.ToJson(evidence, true));
            }
            catch (Exception ex)
            {
                evidence.result = "FAIL"; evidence.error = ex.ToString();
                File.WriteAllText(report, JsonUtility.ToJson(evidence, true));
                if (smokePlayer != null) { smokePlayer.Dispose(); smokePlayer = null; }
                throw;
            }

            double deadline = EditorApplication.timeSinceStartup + 180;
            void Poll()
            {
                try
                {
                    if (!smokePlayer.HasExited)
                    {
                        if (EditorApplication.timeSinceStartup < deadline) return;
                        // Only terminate the child process explicitly launched by this smoke check.
                        smokePlayer.Kill();
                        throw new TimeoutException("Windows player smoke did not exit within 180 seconds.");
                    }
                    evidence.exitCode = smokePlayer.ExitCode;
                    string smokePath = Path.Combine(smokeOutput, "unity-smoke-report.json");
                    var smoke = File.Exists(smokePath) ? JsonUtility.FromJson<SmokeResult>(File.ReadAllText(smokePath)) : null;
                    if (evidence.exitCode != 0 || smoke == null || smoke.result != "PASS")
                        throw new InvalidOperationException("Player exited without a passing smoke report (exit " + evidence.exitCode + ").");
                    evidence.result = "PASS";
                    Debug.Log("STUDIO_WINDOWS_SMOKE_PASS " + runDirectory);
                }
                catch (Exception ex)
                {
                    evidence.result = "FAIL"; evidence.error = ex.ToString();
                    Debug.LogError("STUDIO_WINDOWS_SMOKE_FAIL " + ex.Message);
                }
                if (evidence.result == "RUNNING") return;
                EditorApplication.update -= Poll;
                smokePlayer.Dispose(); smokePlayer = null;
                File.WriteAllText(report, JsonUtility.ToJson(evidence, true));
            }
            EditorApplication.update += Poll;
        }

        [Serializable]
        private sealed class SmokeResult { public string result; }

        [MenuItem("Chappy Studio/Build and smoke-test Windows player", true)]
        [MenuItem("Chappy Studio/Build Windows prototype", true)]
        private static bool CanBuildWindows() => smokePlayer == null && !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem("Chappy Studio/Run phase 0 smoke checks")]
        public static void RunSmokeChecks()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            // A direct compiler probe is not sufficient if Unity ignored a script asset.
            if (typeof(StudioRuntime).GetMethod("RunSmoke", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic) == null)
            {
                EditorUtility.DisplayDialog("Smoke script not compiled", "StudioSmoke.cs is missing from the Unity runtime assembly. Refresh/import scripts before retrying.", "OK");
                return;
            }
            var fixtures = Path.GetFullPath(Path.Combine("..", "artifacts", "fixtures"));
            if (!File.Exists(Path.Combine(fixtures, "studio-room.glb")) ||
                !File.Exists(Path.Combine(fixtures, "studio-robot.glb")))
            {
                EditorUtility.DisplayDialog("Fixture files missing", "Generate the Blender test fixtures as described in docs/PHASE0.md.", "OK");
                return;
            }
            CreateDemoScene();
            var output = Path.GetFullPath(Path.Combine("..", "artifacts", "unity-smoke", Guid.NewGuid().ToString("N")));
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_FIXTURES", fixtures);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_LOCAL_ROOM", null);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT", output);
            Debug.Log("Phase 0 smoke report will be written to " + output);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Chappy Studio/Run local room smoke check...")]
        public static void RunLocalRoomSmokeChecks()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (typeof(StudioRuntime).GetMethod("RunLocalRoomSmoke", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic) == null)
            {
                EditorUtility.DisplayDialog("Local room script not compiled", "Refresh/import scripts before retrying.", "OK");
                return;
            }
            string privateRoot = Path.GetFullPath(Path.Combine("..", "private-assets"));
            Directory.CreateDirectory(privateRoot);
            string path = EditorUtility.OpenFilePanel("Choose a local room GLB", privateRoot, "glb");
            if (string.IsNullOrEmpty(path)) return;
            CreateDemoScene();
            string output = Path.Combine(privateRoot, "room-smoke", Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_FIXTURES", null);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_LOCAL_ROOM", path);
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT", output);
            Debug.Log("Private room smoke report will be written to " + output);
            EditorApplication.isPlaying = true;
        }
    }
}

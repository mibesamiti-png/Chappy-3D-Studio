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
            CreateDemoScene();
            string output = Path.Combine("Builds", "Windows", "Chappy3DStudio.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            PlayerSettings.productName = "Chappy 3D Studio";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 800;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Windows player build did not succeed: " + report.summary.result);
            Debug.Log("STUDIO_PLAYER_BUILD_PASS " + output);
        }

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
            Environment.SetEnvironmentVariable("CHAPPY_STUDIO_SMOKE_OUTPUT", output);
            Debug.Log("Phase 0 smoke report will be written to " + output);
            EditorApplication.isPlaying = true;
        }
    }
}

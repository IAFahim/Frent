using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

namespace FrentParity.Editor
{
    public static class FrentParityBuild
    {
        const string ScenePath = "Assets/FrentParity/FrentParity.unity";

        public static void RunInEditor()
        {
            string output = Bench.ArgValue("-frentBenchOut") ?? "Results/unity-editor.csv";
            int code = Bench.Run(output);
            EditorApplication.Exit(code);
        }

        public static void BuildPlayer()
        {
            string output = Bench.ArgValue("-frentBuildOut") ?? "Build/FrentParity";
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }

            BuildTarget target = Environment.OSVersion.Platform == PlatformID.Win32NT ? BuildTarget.StandaloneWindows64 : BuildTarget.StandaloneLinux64;
            if (target == BuildTarget.StandaloneWindows64 && !output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                output += ".exe";

            PlayerSettings.SetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.Standalone, "UNITY_DISABLE_AUTOMATIC_SYSTEM_BOOTSTRAP");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = target,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}

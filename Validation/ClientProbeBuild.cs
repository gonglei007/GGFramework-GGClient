using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ClientProbeBuild
{
    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        string output = args[Array.IndexOf(args, "--out") + 1];
        var packages = PackageInfo.GetAllRegisteredPackages()
            .Where(p => p.name.StartsWith("com.gonglei.ggframework.", StringComparison.Ordinal))
            .Select(p => p.name + " " + p.version + " " + p.source)
            .OrderBy(line => line).ToArray();
        File.WriteAllLines(Path.Combine(output, "packages.txt"), packages);

        var probe = ClientProbe.Check();
        if (!probe.IsCompleted) throw new Exception("Editor probe must complete synchronously.");
        File.WriteAllLines(Path.Combine(output, "editor.txt"), probe.GetAwaiter().GetResult());
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("GGClient probe").AddComponent<ClientProbe>();
        EditorSceneManager.SaveScene(scene, "Assets/ClientProbe.unity");
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var report = BuildPipeline.BuildPlayer(new[] { "Assets/ClientProbe.unity" },
            Path.Combine(output, "Player", "ClientProbe.exe"), BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded) throw new Exception("Windows build failed.");
    }
}

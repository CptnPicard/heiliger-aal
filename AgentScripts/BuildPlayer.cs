using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds a full-screen macOS player of the main scene into Builds/macOS/HeiligerAal.app.
public static class BuildPlayer
{
    public static string Mac()
    {
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.defaultIsNativeResolution = true;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.productName = "Heiliger Aal";
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = "Builds/macOS/HeiligerAal.app",
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        var s = report.summary;
        return $"{s.result} errors={s.totalErrors} size={s.totalSize / (1024 * 1024)}MB time={s.totalTime.TotalSeconds:0}s -> {s.outputPath}";
    }
}

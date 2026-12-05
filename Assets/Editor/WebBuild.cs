using System.Linq;
using UnityEditor;
using UnityEngine;

// Builds the game for the browser into server/public (index.html and its files),
// with the Vollbild page (Assets/WebGLTemplates): the game fills the whole
// browser window, no Unity footer or buttons.
// Gzip with a decompression fallback: the build runs from any web server,
// also ones that don't send the right headers (itch.io, GitHub Pages, a
// local test server).
//   menu: Build > Web
//   CLI:  unity build --target WebGL --execute-method WebBuild.Build
public static class WebBuild
{
    public const string Output = "server/public"; // served by server/server.py, also on Render

    [MenuItem("Build/Web")]
    public static void Build()
    {
        PlayerSettings.WebGL.template = "PROJECT:Vollbild";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.SplashScreen.show = false; // no "Made with Unity" screen (allowed from Unity 6 on)
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.runInBackground = true; // an online host keeps the battle going in an unfocused window
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Output,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        });
        var sum = report.summary;
        Debug.Log($"Web build: {sum.result}, {sum.totalSize / (1024 * 1024)} MB, {sum.totalErrors} errors, in {sum.totalTime}");
        if (Application.isBatchMode) EditorApplication.Exit(sum.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }
}

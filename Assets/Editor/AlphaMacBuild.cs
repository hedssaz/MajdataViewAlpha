using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class AlphaMacBuild
{
    // Unity -batchmode -quit -projectPath <alpha> -buildTarget StandaloneOSX -executeMethod AlphaMacBuild.BuildView
    public static void BuildView()
    {
        var output = Path.GetFullPath("Build/MacOS/MajdataView.app");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
#if UNITY_EDITOR_OSX
        UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
#endif
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            locationPathName = output,
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"View build failed: {report.summary.result}");
        File.Delete(Path.Combine(output, "Contents/Resources/Data/StreamingAssets/ffmpeg.exe"));
    }
}

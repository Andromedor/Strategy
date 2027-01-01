using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Strategy.Editor
{
    internal static class AndroidBuild
    {
        [MenuItem("Strategy/Build/Android APK")]
        public static void Build()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.andromedor.strategy");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.buildAppBundle = false;
            var output = Path.GetFullPath($"Logs/Android/Strategy_{PlayerSettings.bundleVersion}.apk");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception("Android APK build: " + report.summary.result);
            UnityEngine.Debug.Log("STRATEGY_ANDROID_APK_SUCCESS " + report.summary.totalSize + " bytes");
        }
    }
}

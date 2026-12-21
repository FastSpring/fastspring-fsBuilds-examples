using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Editor
{
    /// <summary>
    /// Batch-mode builds for .github/workflows/build.yml
    /// (-executeMethod Editor.BuildScript.BuildXxx). The iOS builds pick the window
    /// the checkout opens in through a scripting define (see Checkout.Open), and every
    /// build puts the project's own settings back afterwards so a run never leaves
    /// ProjectSettings.asset modified.
    /// </summary>
    public static class BuildScript
    {
        private const string GameName = "FastSpringUnity";

        // ----------------- ANDROID ----------------- //

        // Every Google program's checkout opens in the app's own WebView, so there is one
        // Android build and no scripting define to choose a browser.
        public static void BuildAndroid() =>
            Build(BuildTarget.Android, NamedBuildTarget.Android, null, $"Builds/Android/{GameName}.apk", BuildOptions.None);

        // ----------------- IOS ----------------- //

        public static void BuildiOSDevice() =>
            BuildIos("iOS-Device", "IOS_DEVICE", iOSSdkVersion.DeviceSDK, BuildOptions.None);

        public static void BuildiOSDeviceWebView() =>
            BuildIos("iOS-Device-WebView", "IOS_DEVICE;USE_WKWEBVIEW", iOSSdkVersion.DeviceSDK, BuildOptions.None);

        public static void BuildiOSSimulator() =>
            BuildIos("iOS-Simulator", "IOS_SIMULATOR;USE_WKWEBVIEW", iOSSdkVersion.SimulatorSDK, BuildOptions.Development);

        private static void BuildIos(string folder, string defines, iOSSdkVersion sdk, BuildOptions options)
        {
            const int arm64 = 1;
            var previousSdk = PlayerSettings.iOS.sdkVersion;
            var previousArchitecture = PlayerSettings.GetArchitecture(BuildTargetGroup.iOS);
            var previousBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.iOS);

            PlayerSettings.iOS.sdkVersion = sdk;
            PlayerSettings.SetArchitecture(BuildTargetGroup.iOS, arm64);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);

            try
            {
                Build(BuildTarget.iOS, NamedBuildTarget.iOS, defines, $"Builds/{folder}", options);
            }
            finally
            {
                PlayerSettings.iOS.sdkVersion = previousSdk;
                PlayerSettings.SetArchitecture(BuildTargetGroup.iOS, previousArchitecture);
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, previousBackend);
            }
        }

        // ----------------- HELPERS ----------------- //

        private static void Build(
            BuildTarget target, NamedBuildTarget group, string defines /* null: leave the project's own */, string output, BuildOptions options)
        {
            // An .apk is a file, an iOS build is a folder; either way its parent must exist.
            Directory.CreateDirectory(Path.HasExtension(output) ? Path.GetDirectoryName(output) : output);

            var previousDefines = PlayerSettings.GetScriptingDefineSymbols(group);
            BuildReport report;
            try
            {
                if (defines != null)
                {
                    PlayerSettings.SetScriptingDefineSymbols(group, defines);
                    Debug.Log($"Building {target} with define symbols: {defines}");
                }

                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    // Only the scenes ticked in Build Settings.
                    scenes = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes),
                    locationPathName = output,
                    target = target,
                    options = options
                });
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(group, previousDefines);
            }

            // In batch mode a failed build must end the process with a non-zero
            // code, or the workflow carries on with a partial output.
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"{target} build failed: {report.summary.result}");
                EditorApplication.Exit(1);
                return;
            }

            Debug.Log($"{target} build finished at {output}");
        }
    }
}

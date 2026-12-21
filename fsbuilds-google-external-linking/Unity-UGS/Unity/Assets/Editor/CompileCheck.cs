using System.IO;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace Editor
{
    /// <summary>
    /// Compiles the game's scripts the way an Android build does, without
    /// building anything. The editor's own compile defines UNITY_EDITOR, which
    /// skips every "#if UNITY_ANDROID &amp;&amp; !UNITY_EDITOR" block (the Google Play
    /// billing code), so a clean editor compile says nothing about that code.
    ///
    /// In the editor: Tools > Compile Android Player Scripts.
    /// In batch mode: -executeMethod Editor.CompileCheck.Android (exits 1 on errors).
    /// </summary>
    public static class CompileCheck
    {
        [MenuItem("Tools/Compile Android Player Scripts")]
        public static void AndroidFromMenu() => Compile(exitOnFailure: false);

        public static void Android() => Compile(exitOnFailure: true);

        private static void Compile(bool exitOnFailure)
        {
            var output = Path.Combine(Path.GetTempPath(), "EggBlast-android-compile-check");
            Directory.CreateDirectory(output);

            var errors = 0;
            void CountErrors(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception) errors++;
            }

            Application.logMessageReceived += CountErrors;
            try
            {
                var result = PlayerBuildInterface.CompilePlayerScripts(
                    new ScriptCompilationSettings
                    {
                        group = BuildTargetGroup.Android,
                        target = BuildTarget.Android,
                        options = ScriptCompilationOptions.None
                    },
                    output);

                var failed = errors > 0 || result.assemblies == null || result.assemblies.Count == 0;
                if (failed) Debug.LogError($"Android player scripts did not compile ({errors} errors, see above).");
                else Debug.Log($"Android player scripts compiled: {result.assemblies.Count} assemblies, no errors.");

                if (failed && exitOnFailure) EditorApplication.Exit(1);
            }
            finally
            {
                Application.logMessageReceived -= CountErrors;
            }
        }
    }
}

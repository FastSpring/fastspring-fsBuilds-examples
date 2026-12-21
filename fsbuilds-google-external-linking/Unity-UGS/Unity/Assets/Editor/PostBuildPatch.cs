using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using System.IO;
using System.Diagnostics;
using UnityEditor.iOS.Xcode;

public class PostBuildPatch : IPostprocessBuildWithReport
{
    public int callbackOrder => 999;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS)
            return;

        string pathToBuiltProject = report.summary.outputPath;
        UnityEngine.Debug.Log($"📦 PostBuildPatch: Processing build at {pathToBuiltProject}");

        ConfigureExportComplianceExemption(pathToBuiltProject);

        // Expected paths
        string librariesDir = Path.Combine(pathToBuiltProject, "Libraries");
        string simDylibPath = Path.Combine(librariesDir, "libiPhone-lib.dylib");

        string frameworkDir = Path.Combine(pathToBuiltProject, "Frameworks/UnityFramework.framework");
        string unityFrameworkBin = Path.Combine(frameworkDir, "UnityFramework");

        if (File.Exists(simDylibPath))
        {
            // Force UnityFramework to load libiPhone-lib from Libraries/
            RunCommand("install_name_tool", 
                $"-change \"@executable_path/../libiPhone-lib.dylib\" \"@executable_path/Libraries/libiPhone-lib.dylib\" \"{unityFrameworkBin}\"");

            RunCommand("install_name_tool", 
                $"-change \"@loader_path/libiPhone-lib.dylib\" \"@executable_path/Libraries/libiPhone-lib.dylib\" \"{unityFrameworkBin}\"");

            RunCommand("install_name_tool", 
                $"-change \"libiPhone-lib.dylib\" \"@executable_path/Libraries/libiPhone-lib.dylib\" \"{unityFrameworkBin}\"");

            UnityEngine.Debug.Log("🔧 Patched UnityFramework linkage to use Libraries/libiPhone-lib.dylib");
        }
        else
        {
            UnityEngine.Debug.Log("No libiPhone-lib.dylib found — assuming Device build (normal). Skipping dylib patch.");
        }
        

        var pbxproj = Path.Combine(pathToBuiltProject, "Unity-iPhone.xcodeproj/project.pbxproj");
        if (File.Exists(pbxproj))
        {
            var text = File.ReadAllText(pbxproj);

            if (!text.Contains("@executable_path/Frameworks"))
            {
                text = text.Replace("LD_RUNPATH_SEARCH_PATHS = (",
                    "LD_RUNPATH_SEARCH_PATHS = (\n\t\t\t\t\"@executable_path/Frameworks\",");
                File.WriteAllText(pbxproj, text);
                UnityEngine.Debug.Log(
                    "✅ Added @executable_path/Frameworks to LD_RUNPATH_SEARCH_PATHS in Xcode project.");
            }
        }
        
        // Add macro via PBXProject API
        var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.iOS);
        UnityEngine.Debug.Log("Trying to add preprocessor to Xcode project via PBXProject API.");

        if (File.Exists(pbxproj))
        {
            var proj = new PBXProject();
            proj.ReadFromFile(pbxproj);
            var mainTargetGuid = proj.GetUnityMainTargetGuid();
            var projDirty = false;

            if (defines.Contains("USE_WKWEBVIEW"))
            {
                var frameworkTargetGuid = proj.GetUnityFrameworkTargetGuid();

                proj.SetBuildProperty(mainTargetGuid, "GCC_PREPROCESSOR_DEFINITIONS", "USE_WKWEBVIEW=1");
                proj.SetBuildProperty(frameworkTargetGuid, "GCC_PREPROCESSOR_DEFINITIONS", "USE_WKWEBVIEW=1");

                proj.AddFrameworkToProject(frameworkTargetGuid, "WebKit.framework", false);
                proj.AddFrameworkToProject(mainTargetGuid, "WebKit.framework", false);

                projDirty = true;
                UnityEngine.Debug.Log("Added USE_WKWEBVIEW=1 to Xcode project via PBXProject API.");
            }

            if (ConfigureExternalPurchaseLink(pathToBuiltProject, proj, mainTargetGuid))
            {
                projDirty = true;
            }

            if (projDirty)
            {
                proj.WriteToFile(pbxproj);
            }
        }

        UnityEngine.Debug.Log("🚀 PostBuildPatch finished successfully.");
    }

    // EU member states Apple currently requires listed
    // in SKExternalPurchaseCustomLinkRegions — alpha-2, lowercase, per
    // Apple's own examples (their sample shows "de", "fr"). This is the
    // *legacy* EU entitlement path (com.apple.developer.storekit.external-
    // purchase-link + this plist key), which Apple's docs describe as still
    // valid alongside a newer unified entitlement
    // (com.apple.developer.storekit.custom-purchase-link.allowed-regions).
    // Which one this app actually receives depends on Apple's entitlement
    // grant, not on anything decided here — see
    // docs/apple-external-purchase-compliance.md. If Apple grants the newer
    // entitlement instead, swap the boolean key below for the new one; the
    // region list and Info.plist key stay the same either way.
    //
    // This list is also written into the entitlement's allowed-regions array
    // below, and it has to match what Apple granted this account exactly —
    // the provisioning profile is generated from the grant, and Xcode rejects
    // a build whose entitlements file lists regions the profile doesn't.
    // The grant is currently the EU addendum only, so Japan ("jp") and
    // Brazil ("br") are deliberately left out; add them here only after
    // Apple grants those storefronts to this account.
    private static readonly string[] ExternalPurchaseCustomLinkRegions =
    {
        "at", "be", "bg", "hr", "cy", "cz", "dk", "ee", "fi", "fr", "de", "gr",
        "hu", "ie", "it", "lv", "lt", "lu", "mt", "nl", "pl", "pt", "ro", "sk",
        "si", "es", "se"
    };

    // Writes the entitlement + Info.plist configuration Apple's External
    // Purchase Custom Link program requires. Safe to run on every build:
    // both the entitlements plist and the Info.plist array are rewritten
    // from scratch rather than appended to, so re-running this never
    // accumulates duplicate entries. Inert until Apple actually grants the
    // entitlement — CheckEligibilityAsync at runtime is what gates whether
    // any of this is actually usable, not anything here.
    private static bool ConfigureExternalPurchaseLink(string pathToBuiltProject, PBXProject proj, string mainTargetGuid)
    {
        try
        {
            // No Unity ProjectCapabilityManager capability covers this
            // entitlement, so it's added the manual way: write a
            // .entitlements plist and point CODE_SIGN_ENTITLEMENTS at it.
            const string entitlementsRelativePath = "Unity-iPhone/Unity-iPhone.entitlements";
            var entitlementsFullPath = Path.Combine(pathToBuiltProject, entitlementsRelativePath);

            var entitlements = new PlistDocument();
            if (File.Exists(entitlementsFullPath))
            {
                entitlements.ReadFromFile(entitlementsFullPath);
            }
            entitlements.root.SetBoolean("com.apple.developer.storekit.external-purchase-link", true);

            // Rewritten from scratch every build, like the Info.plist array
            // below — Xcode's "+ Capability" UI also writes this key (with
            // its own default region list, which included regions Apple
            // never granted), and a stale copy of that would otherwise
            // survive here and fail the profile match.
            const string allowedRegionsKey = "com.apple.developer.storekit.custom-purchase-link.allowed-regions";
            if (entitlements.root.values.ContainsKey(allowedRegionsKey))
            {
                entitlements.root.values.Remove(allowedRegionsKey);
            }
            var allowedRegions = entitlements.root.CreateArray(allowedRegionsKey);
            foreach (var region in ExternalPurchaseCustomLinkRegions)
            {
                allowedRegions.AddString(region);
            }

            var entitlementsDir = Path.GetDirectoryName(entitlementsFullPath);
            if (!string.IsNullOrEmpty(entitlementsDir))
            {
                Directory.CreateDirectory(entitlementsDir);
            }
            entitlements.WriteToFile(entitlementsFullPath);

            try
            {
                proj.AddFile(entitlementsRelativePath, entitlementsRelativePath, PBXSourceTree.Source);
            }
            catch (System.Exception e)
            {
                // Already added by a prior build in this same output
                // directory — not fatal, the build property below still
                // needs to be (re)set regardless.
                UnityEngine.Debug.Log($"[PostBuildPatch] Entitlements file already referenced in project (expected on a rebuild): {e.Message}");
            }
            proj.SetBuildProperty(mainTargetGuid, "CODE_SIGN_ENTITLEMENTS", entitlementsRelativePath);

            // Which regions this app supports custom external-purchase
            // links in.
            var infoPlistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            var infoPlist = new PlistDocument();
            infoPlist.ReadFromFile(infoPlistPath);

            if (infoPlist.root.values.ContainsKey("SKExternalPurchaseCustomLinkRegions"))
            {
                infoPlist.root.values.Remove("SKExternalPurchaseCustomLinkRegions");
            }
            var regionsArray = infoPlist.root.CreateArray("SKExternalPurchaseCustomLinkRegions");
            foreach (var region in ExternalPurchaseCustomLinkRegions)
            {
                regionsArray.AddString(region);
            }
            infoPlist.WriteToFile(infoPlistPath);

            UnityEngine.Debug.Log($"✅ Configured External Purchase Custom Link entitlement + {ExternalPurchaseCustomLinkRegions.Length} regions in Info.plist.");
            return true;
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogError($"❌ Failed to configure External Purchase Custom Link entitlement/Info.plist: {e.Message}");
            return false;
        }
    }

    // The app itself implements no encryption of its own — it only makes
    // standard HTTPS calls (via UnityWebRequest, backed by the OS's own TLS
    // stack), which is exempt from export compliance documentation. The
    // FastSpring secure-payload encryption (AES-128-ECB + RSA-PKCS1) lives
    // entirely in the Node backend (Unity-UGS/Backend/app/utils/crypto.ts),
    // not in this app binary, so it doesn't count here. Setting this false
    // lets App Store Connect skip its per-upload compliance questionnaire
    // instead of asking every time. If this app's client code ever grows
    // its own crypto (not just calling a backend that does), revisit this.
    private static void ConfigureExportComplianceExemption(string pathToBuiltProject)
    {
        try
        {
            var infoPlistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            var infoPlist = new PlistDocument();
            infoPlist.ReadFromFile(infoPlistPath);
            infoPlist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            infoPlist.WriteToFile(infoPlistPath);
            UnityEngine.Debug.Log("✅ Set ITSAppUsesNonExemptEncryption=false in Info.plist (app uses only exempt HTTPS, no custom encryption).");
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogError($"❌ Failed to set ITSAppUsesNonExemptEncryption: {e.Message}");
        }
    }

    private static void RunCommand(string cmd, string args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = cmd,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (var p = Process.Start(psi))
            {
                // Read before waiting: a tool that prints more than a pipe holds blocks
                // until someone reads, and WaitForExit first would then never return.
                var errorTask = p.StandardError.ReadToEndAsync();
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();

                if (p.ExitCode != 0)
                {
                    UnityEngine.Debug.LogWarning($"⚠️ Command {cmd} {args} failed:\n{errorTask.Result}");
                }
                else if (!string.IsNullOrEmpty(output))
                {
                    UnityEngine.Debug.Log(output);
                }
            }
        }
        catch (System.Exception ex)
        {
            UnityEngine.Debug.LogError($"❌ Failed to run {cmd} {args}: {ex.Message}");
        }
    }
}
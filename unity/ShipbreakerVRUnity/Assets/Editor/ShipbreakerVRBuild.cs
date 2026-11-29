using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

// Builds everything the mod needs from Unity and lays it out under Output/ in the game's folder structure:
//   Output/BepInEx/plugins/ShipbreakerVR/            AssetBundle with the XR settings + Unity.XR.*.dll, Unity.InputSystem.dll
//   Output/Shipbreaker_Data/Plugins/x86_64/          UnityOpenXR.dll, openxr_loader.dll
//   Output/Shipbreaker_Data/UnitySubsystems/         UnitySubsystemsManifest.json
//   Output/BepInEx/plugins/ShipbreakerVR/licenses/   LICENSE, DISCLAIMER.md, third-party licenses (repo + Unity packages)
//
// The project keeps no generated assets in the repository: the XR settings (Assets/XR), the scene for the player
// build and the project settings the build depends on are created here, through Unity's own APIs, on every build.
public static class ShipbreakerVRBuild
{
    private const string XrFolder = "Assets/XR";
    private const string ScenePath = "Assets/Scene.unity";
    private const string BundleName = "xrmanager";

    [MenuItem("ShipbreakerVR/Build for the game")]
    public static void BuildAll()
    {
        if (!PrepareProject()) return;

        var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        var outDir = Path.Combine(root, "Output");
        var playerDir = Path.Combine(root, "Build");
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);

        var pluginDir = Path.Combine(outDir, "BepInEx", "plugins", "ShipbreakerVR");
        // Also flat under Output/AssetBundles so the files stay within tooling folder-depth limits.
        var flatBundleDir = Path.Combine(outDir, "AssetBundles");
        Directory.CreateDirectory(flatBundleDir);
        BuildPipeline.BuildAssetBundles(flatBundleDir, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        CopyDirectory(flatBundleDir, Path.Combine(pluginDir, "AssetBundles"));

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scene.unity" },
            locationPathName = Path.Combine(playerDir, "ShipbreakerVrUnity.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[ShipbreakerVR] Player build failed: " + report.summary.result);
            return;
        }

        var dataDir = Directory.GetDirectories(playerDir, "*_Data").Single();

        var managedDir = Path.Combine(dataDir, "Managed");
        foreach (var dll in Directory.GetFiles(managedDir, "Unity.XR.*.dll").Append(Path.Combine(managedDir, "Unity.InputSystem.dll")))
            CopyFile(dll, pluginDir);

        var nativeOut = Path.Combine(outDir, "Shipbreaker_Data", "Plugins", "x86_64");
        foreach (var name in new[] { "UnityOpenXR.dll", "openxr_loader.dll" })
        {
            var found = Directory.GetFiles(Path.Combine(dataDir, "Plugins"), name, SearchOption.AllDirectories).FirstOrDefault();
            if (found == null) Debug.LogError("[ShipbreakerVR] Not found: " + name);
            else CopyFile(found, nativeOut);
        }

        var subsystems = Path.Combine(dataDir, "UnitySubsystems");
        if (Directory.Exists(subsystems)) CopyDirectory(subsystems, Path.Combine(outDir, "Shipbreaker_Data", "UnitySubsystems"));
        else Debug.LogError("[ShipbreakerVR] UnitySubsystems folder missing from the player build");

        CopyLicenses(Path.Combine(pluginDir, "licenses"));

        File.WriteAllText(Path.Combine(outDir, "files.txt"),
            string.Join("\n", Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Select(f => f.Substring(outDir.Length + 1))));
        Debug.Log("[ShipbreakerVR] Done: " + outDir);
        EditorUtility.RevealInFinder(outDir);
    }

    // Creates what the build needs and the repository does not hold. False if Unity has to be restarted first.
    private static bool PrepareProject()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[ShipbreakerVR] Leave play mode before building.");
            return false;
        }
        if (!UseNewInputSystem()) return false;
        EnsureScene();
        if (!EnsureXrSettings()) return false;
        AssignXrSettingsToBundle();
        AssetDatabase.SaveAssets();
        return true;
    }

    // The game and the shipped Unity.InputSystem.dll run on the new Input System only ("Active Input Handling" in the
    // player settings). Unity applies a change only after a restart.
    private static bool UseNewInputSystem()
    {
        var playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
        if (playerSettings == null) return true;
        var serialized = new SerializedObject(playerSettings);
        var handler = serialized.FindProperty("activeInputHandler");
        if (handler == null || handler.intValue == 1) return true;
        handler.intValue = 1;
        serialized.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        Debug.LogWarning("[ShipbreakerVR] Switched Active Input Handling to the new Input System. Restart Unity, then build again.");
        return false;
    }

    // The player build only serves to collect the DLLs, so an empty scene is enough.
    private static void EnsureScene()
    {
        if (File.Exists(ScenePath)) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    // The XR settings the mod loads at runtime (VrXr.LoadSettings): XR Plug-in Management for Standalone with the
    // OpenXR loader and the OpenXR package settings. Created the same way as by ticking OpenXR under
    // Project Settings > XR Plug-in Management, then set to what the mod expects.
    private static bool EnsureXrSettings()
    {
        EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
        if (perTarget == null)
            perTarget = AssetDatabase.FindAssets("t:" + nameof(XRGeneralSettingsPerBuildTarget))
                .Select(guid => AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guid)))
                .FirstOrDefault(found => found != null);
        if (perTarget == null)
        {
            if (!AssetDatabase.IsValidFolder(XrFolder)) AssetDatabase.CreateFolder("Assets", "XR");
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perTarget, XrFolder + "/XRGeneralSettings.asset");
        }
        EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);

        if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
            perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
        var manager = perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
        // The mod starts and stops the loader itself (VrXr); nothing may start it on its own.
        manager.automaticLoading = false;
        manager.automaticRunning = false;
        if (!manager.activeLoaders.Any(loader => loader is OpenXRLoader)
            && !XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, BuildTargetGroup.Standalone))
        {
            Debug.LogError("[ShipbreakerVR] Could not assign the OpenXR loader for Standalone.");
            return false;
        }
        EditorUtility.SetDirty(manager);

        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);
        var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
        if (openXr == null)
        {
            Debug.LogError("[ShipbreakerVR] OpenXR settings for Standalone could not be created.");
            return false;
        }
        // The game's shaders lack the single-pass stereo variants (docs/NOTES.md); VrXr also forces this at runtime.
        openXr.renderMode = OpenXRSettings.RenderMode.MultiPass;
        var touch = openXr.GetFeature<OculusTouchControllerProfile>();
        if (touch != null) touch.enabled = true;
        EditorUtility.SetDirty(openXr);
        return true;
    }

    // Everything under Assets/XR goes into the AssetBundle the mod loads.
    private static void AssignXrSettingsToBundle()
    {
        foreach (var guid in AssetDatabase.FindAssets("", new[] { XrFolder }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetDatabase.IsValidFolder(path)) continue;
            var importer = AssetImporter.GetAtPath(path);
            if (importer != null && importer.assetBundleName != BundleName)
                importer.SetAssetBundleNameAndVariant(BundleName, "");
        }
    }

    // The shipped Unity DLLs come from these packages; their license files live in the package cache.
    private static readonly string[] ShippedPackages = { "com.unity.xr.openxr", "com.unity.xr.management", "com.unity.inputsystem" };

    private static void CopyLicenses(string licenseDir)
    {
        var repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        foreach (var name in new[] { "LICENSE", "DISCLAIMER.md" })
            CopyFile(Path.Combine(repoRoot, name), licenseDir);
        foreach (var file in Directory.GetFiles(Path.Combine(repoRoot, "licenses")))
            CopyFile(file, licenseDir);

        foreach (var package in ShippedPackages)
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/" + package);
            if (info == null)
            {
                Debug.LogError("[ShipbreakerVR] Package not found: " + package);
                continue;
            }
            foreach (var name in new[] { "LICENSE.md", "Third Party Notices.md" })
            {
                var file = Path.Combine(info.resolvedPath, name);
                if (File.Exists(file)) File.Copy(file, Path.Combine(licenseDir, package + " - " + name), true);
                else if (name == "LICENSE.md") Debug.LogError("[ShipbreakerVR] License missing: " + file);
            }
        }
    }

    private static void CopyFile(string file, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            CopyFile(file, Path.Combine(target, Path.GetDirectoryName(file.Substring(source.Length + 1)) ?? ""));
    }
}

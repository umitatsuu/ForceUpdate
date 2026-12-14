using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ForceUpdateKit.Editor
{
    /// <summary>Menu items under Tools &gt; Force Update, plus the one-time setup after import.</summary>
    [InitializeOnLoad]
    internal static class ForceUpdateEditorTools
    {
        // Always in the project, never inside the package: a Package Manager install is read-only.
        internal const string SettingsPath = "Assets/ForceUpdate/Resources/ForceUpdateSettings.asset";
        internal const string PackagePath = "Builds/ForceUpdate.unitypackage";

        internal const string FirebaseDefine = "FORCE_UPDATE_FIREBASE";
        internal const string PlayAppUpdateDefine = "FORCE_UPDATE_PLAY_APPUPDATE";

        private const string Menu = "Tools/Force Update/";

        static ForceUpdateEditorTools()
        {
            EditorApplication.delayCall += FirstTimeSetup;
        }

        // The settings asset is not shipped with the package, so "no settings asset" means the
        // package was just added to this project.
        private static void FirstTimeSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(SettingsPath))
            {
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += FirstTimeSetup;
                return;
            }

            GetOrCreateSettings();
            bool sceneAdded = AddSceneToBuildSettings();
            SyncDefines();
            Debug.Log("[ForceUpdate] First-time setup done: settings created at " + SettingsPath +
                      (sceneAdded ? ", ForceUpdateScene added to Build Settings" : "") +
                      ". See Tools > Force Update.");
            WarnIfTextShaderMissing();
        }

        /// <summary>
        /// The popup font uses the TextMeshPro shaders, which only exist in a project after
        /// "Import TMP Essential Resources". Without them the popup text does not render.
        /// </summary>
        internal static bool WarnIfTextShaderMissing()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(ForceUpdateSceneBuilder.FontPath);
            Shader shader = font != null && font.material != null ? font.material.shader : null;
            if (font == null || (shader != null && shader.name != "Hidden/InternalErrorShader"))
            {
                return false;
            }

            Debug.LogWarning("[ForceUpdate] The TextMeshPro shaders are not in this project, so the popup text will " +
                             "not render. Use Window > TextMeshPro > Import TMP Essential Resources.");
            return true;
        }

        // ------------------------------------------------------------------ settings

        internal static ForceUpdateSettings GetOrCreateSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<ForceUpdateSettings>(SettingsPath);
            if (settings != null)
            {
                return settings;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            settings = ScriptableObject.CreateInstance<ForceUpdateSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        [MenuItem(Menu + "Settings", priority = 0)]
        private static void SelectSettings()
        {
            var settings = GetOrCreateSettings();
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        // ------------------------------------------------------------------ build settings

        [MenuItem(Menu + "Add Scene To Build Settings", priority = 1)]
        private static void AddSceneMenu()
        {
            Debug.Log(AddSceneToBuildSettings()
                ? "[ForceUpdate] ForceUpdateScene added to Build Settings."
                : "[ForceUpdate] ForceUpdateScene is already in Build Settings (or the scene file is missing).");
        }

        internal static string FindScenePath()
        {
            // Not File.Exists: a package path (Packages/...) is not a path on disk.
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(ForceUpdateSceneBuilder.ScenePath)))
            {
                return ForceUpdateSceneBuilder.ScenePath;
            }

            string sceneName = GetOrCreateSettings().sceneName;
            return AssetDatabase.FindAssets(sceneName + " t:Scene")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == sceneName);
        }

        internal static bool IsSceneInBuildSettings()
        {
            string path = FindScenePath();
            return path != null && EditorBuildSettings.scenes.Any(s => s.enabled && s.path == path);
        }

        /// <summary>Appends the scene at the end of the list, so the startup scene stays first.</summary>
        internal static bool AddSceneToBuildSettings()
        {
            string path = FindScenePath();
            if (path == null)
            {
                return false;
            }

            var scenes = EditorBuildSettings.scenes.ToList();
            var existing = scenes.FirstOrDefault(s => s.path == path);
            if (existing != null)
            {
                if (existing.enabled)
                {
                    return false;
                }

                existing.enabled = true;
            }
            else
            {
                scenes.Add(new EditorBuildSettingsScene(path, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            return true;
        }

        // ------------------------------------------------------------------ scripting defines

        [MenuItem(Menu + "Sync Integration Defines", priority = 2)]
        private static void SyncDefinesMenu()
        {
            bool changed = SyncDefines();
            Debug.Log("[ForceUpdate] Firebase Remote Config: " + (HasFirebase ? "found" : "not found") +
                      ", Google Play In-App Update: " + (HasPlayAppUpdate ? "found" : "not found") +
                      (changed ? ". Scripting defines updated." : ". Scripting defines already match."));
        }

        internal static bool HasFirebase
        {
            get { return TypeExists("Firebase.RemoteConfig.FirebaseRemoteConfig"); }
        }

        internal static bool HasPlayAppUpdate
        {
            get { return TypeExists("Google.Play.AppUpdate.AppUpdateManager"); }
        }

        /// <summary>Turns each optional integration on only when its SDK is in the project.</summary>
        internal static bool SyncDefines()
        {
            var firebaseGroups = new HashSet<BuildTargetGroup>
            {
                BuildTargetGroup.Android,
                BuildTargetGroup.iOS,
                EditorUserBuildSettings.selectedBuildTargetGroup
            };
            firebaseGroups.Remove(BuildTargetGroup.Unknown);

            bool changed = false;
            foreach (BuildTargetGroup group in firebaseGroups)
            {
                changed |= SetDefine(group, FirebaseDefine, HasFirebase);
            }

            changed |= SetDefine(BuildTargetGroup.Android, PlayAppUpdateDefine, HasPlayAppUpdate);
            return changed;
        }

        private static bool TypeExists(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetType(fullName, false) != null)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool HasDefine(BuildTargetGroup group, string define)
        {
            return GetDefines(group).Split(';').Any(d => d.Trim() == define);
        }

        private static bool SetDefine(BuildTargetGroup group, string define, bool on)
        {
            var defines = GetDefines(group).Split(';').Select(d => d.Trim()).Where(d => d.Length > 0).ToList();
            bool has = defines.Contains(define);
            if (has == on)
            {
                return false;
            }

            if (on)
            {
                defines.Add(define);
            }
            else
            {
                defines.RemoveAll(d => d == define);
            }

            SetDefines(group, string.Join(";", defines));
            return true;
        }

        private static string GetDefines(BuildTargetGroup group)
        {
#if UNITY_2021_2_OR_NEWER
            return PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group));
#else
            return PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
#endif
        }

        private static void SetDefines(BuildTargetGroup group, string defines)
        {
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group), defines);
#else
            PlayerSettings.SetScriptingDefineSymbolsForGroup(group, defines);
#endif
        }

        // ------------------------------------------------------------------ editor test mode

        [MenuItem(Menu + "Test In Editor/Real Config", priority = 20)]
        private static void TestReal()
        {
            SetTestMode(EditorTestMode.RealConfig);
        }

        [MenuItem(Menu + "Test In Editor/Real Config", true)]
        private static bool TestRealValidate()
        {
            return CheckTestMode(Menu + "Test In Editor/Real Config", EditorTestMode.RealConfig);
        }

        [MenuItem(Menu + "Test In Editor/Force Outdated", priority = 21)]
        private static void TestOutdated()
        {
            SetTestMode(EditorTestMode.ForceOutdated);
        }

        [MenuItem(Menu + "Test In Editor/Force Outdated", true)]
        private static bool TestOutdatedValidate()
        {
            return CheckTestMode(Menu + "Test In Editor/Force Outdated", EditorTestMode.ForceOutdated);
        }

        [MenuItem(Menu + "Test In Editor/Override JSON (from Settings)", priority = 22)]
        private static void TestOverride()
        {
            SetTestMode(EditorTestMode.OverrideJson);
        }

        [MenuItem(Menu + "Test In Editor/Override JSON (from Settings)", true)]
        private static bool TestOverrideValidate()
        {
            return CheckTestMode(Menu + "Test In Editor/Override JSON (from Settings)", EditorTestMode.OverrideJson);
        }

        private static void SetTestMode(EditorTestMode mode)
        {
            var settings = GetOrCreateSettings();
            settings.editorTestMode = mode;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            Debug.Log("[ForceUpdate] Editor test mode = " + mode);
        }

        private static bool CheckTestMode(string menuPath, EditorTestMode mode)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ForceUpdateSettings>(SettingsPath);
            UnityEditor.Menu.SetChecked(menuPath, settings != null && settings.editorTestMode == mode);
            return true;
        }

        // ------------------------------------------------------------------ export

        [MenuItem(Menu + "Advanced/Export Package", true)]
        private static bool ExportPackageMenuValidate()
        {
            return ForceUpdateSceneBuilder.Root.StartsWith("Assets/", StringComparison.Ordinal);
        }

        [MenuItem(Menu + "Advanced/Export Package", priority = 201)]
        private static void ExportPackageMenu()
        {
            ExportPackage();
            EditorUtility.RevealInFinder(PackagePath);
        }

        // package.json and the changelog only matter for a Package Manager install.
        private static bool IsPackageManagerFile(string path)
        {
            string name = Path.GetFileName(path);
            return name == "package.json" || name == "CHANGELOG.md";
        }

        /// <summary>Exports the folder without the per-project settings asset.</summary>
        internal static string ExportPackage()
        {
            string[] paths = AssetDatabase.FindAssets(string.Empty, new[] { ForceUpdateSceneBuilder.Root })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !AssetDatabase.IsValidFolder(p) && p != SettingsPath && !IsPackageManagerFile(p))
                .Distinct()
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            Directory.CreateDirectory(Path.GetDirectoryName(PackagePath));
            AssetDatabase.ExportPackage(paths, PackagePath, ExportPackageOptions.Default);
            Debug.Log("[ForceUpdate] Exported " + paths.Length + " files to " + PackagePath);
            return PackagePath;
        }
    }

    /// <summary>Warns at build time when the package is on but cannot work in that build.</summary>
    internal sealed class ForceUpdateBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder
        {
            get { return 0; }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            var settings = AssetDatabase.LoadAssetAtPath<ForceUpdateSettings>(ForceUpdateEditorTools.SettingsPath);
            if (settings == null || !settings.enabled)
            {
                return;
            }

            if (!ForceUpdateEditorTools.IsSceneInBuildSettings())
            {
                Debug.LogWarning("[ForceUpdate] '" + settings.sceneName + "' is not in Build Settings, so outdated " +
                                 "versions will NOT be blocked in this build. Use Tools > Force Update > Add Scene To Build Settings.");
            }

            ForceUpdateEditorTools.WarnIfTextShaderMissing();

            BuildTargetGroup group = report.summary.platformGroup;
            if (ForceUpdateEditorTools.HasFirebase &&
                !ForceUpdateEditorTools.HasDefine(group, ForceUpdateEditorTools.FirebaseDefine))
            {
                Debug.LogWarning("[ForceUpdate] Firebase Remote Config is in the project but " +
                                 ForceUpdateEditorTools.FirebaseDefine + " is not defined for " + group +
                                 ". Use Tools > Force Update > Sync Integration Defines.");
            }
        }
    }
}

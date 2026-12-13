using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Bugatti.VR.Editor
{
    internal static class BugattiVRBuildSettings
    {
        const string Museum = BugattiVRSetupEditor.ScenePath;

        static IEnumerable<BuildProfile> AndroidProfiles()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:BuildProfile"))
            {
                var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (profile == null)
                    continue;
                var target = new SerializedObject(profile).FindProperty("m_BuildTarget");
                if (target != null && target.intValue == (int)BuildTarget.Android)
                    yield return profile;
            }
        }

        static bool MuseumFirst(EditorBuildSettingsScene[] scenes) =>
            scenes.FirstOrDefault(scene => scene.enabled)?.path == Museum &&
            scenes.Count(scene => scene.path == Museum) == 1;

        static EditorBuildSettingsScene[] WithMuseumFirst(EditorBuildSettingsScene[] scenes) =>
            new[] { new EditorBuildSettingsScene(Museum, true) }
                .Concat(scenes.Where(scene => scene.path != Museum)).ToArray();

        internal static void Inspect(List<string> report)
        {
            report.Add($"Liste globale • première scène active {First(EditorBuildSettings.globalScenes)}.");
            foreach (var profile in AndroidProfiles())
            {
                var scenes = profile.overrideGlobalScenes ? profile.scenes : EditorBuildSettings.globalScenes;
                report.Add($"Profil {profile.name} • {(profile.overrideGlobalScenes ? "override" : "liste globale")}, " +
                    $"première scène active {First(scenes)}.");
            }
        }

        static string First(EditorBuildSettingsScene[] scenes) =>
            scenes.FirstOrDefault(scene => scene.enabled)?.path ?? "(aucune)";

        internal static void Apply(List<string> report)
        {
            if (!MuseumFirst(EditorBuildSettings.globalScenes))
                EditorBuildSettings.globalScenes = WithMuseumFirst(EditorBuildSettings.globalScenes);

            foreach (var profile in AndroidProfiles().Where(profile => profile.overrideGlobalScenes))
            {
                if (MuseumFirst(profile.scenes))
                    continue;
                Undo.RecordObject(profile, "Museum first in Android Build Profile");
                profile.scenes = WithMuseumFirst(profile.scenes);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
            }

            report.Add("Liste globale et overrides Android traités • autres entrées de scène conservées.");
        }

        internal static void Validate(List<string> report)
        {
            Check(report, MuseumFirst(EditorBuildSettings.globalScenes), "Le musée démarre dans la liste globale");
            var profiles = AndroidProfiles().ToArray();
            Check(report, profiles.Length > 0, "Profil Android présent");
            foreach (var profile in profiles)
                Check(report, MuseumFirst(profile.overrideGlobalScenes ? profile.scenes : EditorBuildSettings.globalScenes),
                    $"Le musée démarre dans le profil {profile.name}");

            Check(report, EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android, "Cible active Android");
            Check(report, (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0,
                "ARM64 disponible");
            Check(report, PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP,
                "IL2CPP");
            Check(report, (int)PlayerSettings.Android.minSdkVersion >= 29, "API minimale Android 29 ou supérieure");

            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            Check(report, xr != null && xr.InitManagerOnStart, "Initialize XR on Startup");
            Check(report, xr != null && xr.Manager != null &&
                xr.Manager.activeLoaders.Any(loader => loader is OpenXRLoader), "Loader Android OpenXR");

            // Read the stored Android settings. The OpenXR lookup API can create missing settings.
            var openXR = AssetDatabase.LoadAllAssetsAtPath("Assets/XR/Settings/OpenXR Package Settings.asset")
                .OfType<OpenXRSettings>().FirstOrDefault(settings => settings.name == "Android");
            var quest = openXR != null ? openXR.GetFeature<MetaQuestFeature>() : null;
            var touch = openXR != null ? openXR.GetFeature<OculusTouchControllerProfile>() : null;
            Check(report, quest != null && quest.enabled, "Meta Quest Support Android");
            Check(report, quest != null && quest.enabled && Quest2Enabled(quest), "Appareil Quest 2 activé");
            Check(report, touch != null && touch.enabled, "Oculus Touch Controller Profile Android");
            report.Add("À EXÉCUTER DANS UNITY • Project Settings > XR Plug-in Management > Project Validation, onglet Android.");
        }

        static bool Quest2Enabled(MetaQuestFeature quest)
        {
            var devices = new SerializedObject(quest).FindProperty("targetDevices");
            if (devices == null || !devices.isArray)
                return false;
            for (var i = 0; i < devices.arraySize; i++)
            {
                var device = devices.GetArrayElementAtIndex(i);
                if (device.FindPropertyRelative("manifestName")?.stringValue == "quest2")
                    return device.FindPropertyRelative("enabled")?.boolValue == true;
            }
            return false;
        }

        static void Check(List<string> report, bool ok, string message) =>
            report.Add($"{(ok ? "OK" : "À CORRIGER")} • {message}");
    }
}


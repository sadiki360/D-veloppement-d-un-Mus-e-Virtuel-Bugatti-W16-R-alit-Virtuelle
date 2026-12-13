using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.OpenXR;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumAndroidRelease
    {
        internal const string Apk = "Builds/Android/Bugatti_W16_VR_v1.0.apk";
        internal static string ToolsRoot => Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer");
        static string Sdk => Path.Combine(ToolsRoot, "SDK");
        const string ProfileFolder = "Assets/Settings/Build Profiles";

        static BuildProfile Profile()
        {
            var profiles = AssetDatabase.FindAssets("t:BuildProfile", new[] { ProfileFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<BuildProfile>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(profile => profile && new SerializedObject(profile).FindProperty("m_BuildTarget")?.intValue ==
                    (int)BuildTarget.Android).ToArray();
            return profiles.Length == 1 ? profiles[0] : throw new InvalidOperationException("Profil Android unique introuvable.");
        }

        internal static void Configure()
        {
            var profile = Profile();
            var sdk = InstalledApi();
            MuseumFinalization.Backup("ProjectSettings/ProjectSettings.asset");
            MuseumFinalization.Backup(AssetDatabase.GetAssetPath(profile));

            profile.overrideGlobalScenes = true;
            profile.scenes = new[] { new EditorBuildSettingsScene(MuseumFinalization.ScenePath, true) };
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            PlayerSettings.productName = "Bugatti W16 VR Museum";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)sdk;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            var id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (!ValidId(id))
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.ensam.bugattiw16vr");
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.development = false;

        }

        static bool ValidId(string id) => id != null && Regex.IsMatch(id, @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$");

        static int InstalledApi()
        {
            var platforms = Path.Combine(Sdk, "platforms");
            if (!Directory.Exists(platforms))
                throw new InvalidOperationException("Android SDK Unity introuvable.");
            var api = Directory.GetDirectories(platforms)
                .Select(path => Regex.Match(Path.GetFileName(path), @"^android-(\d+)$"))
                .Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value)).DefaultIfEmpty(0).Max();
            if (api < (int)PlayerSettings.Android.minSdkVersion)
                throw new InvalidOperationException("Aucune API Android stable installée au niveau minimum du projet.");
            return api;
        }

        internal static void Audit(MuseumFinalization.Context context, bool release)
        {
            var profile = Profile();
            var effective = profile.overrideGlobalScenes ? profile.scenes : EditorBuildSettings.globalScenes;
            var scenes = effective.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            var id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            var graphics = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            var min = (int)PlayerSettings.Android.minSdkVersion;
            var target = (int)PlayerSettings.Android.targetSdkVersion;
            context.Facts.Add($"Android • {PlayerSettings.productName} ({id}) • {PlayerSettings.bundleVersion} / {PlayerSettings.Android.bundleVersionCode}");
            context.Facts.Add($"Android • {PlayerSettings.Android.targetArchitectures}, {PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)}, " +
                $"API {min}/{target}, {string.Join(", ", graphics)}");
            context.Facts.Add("Profil Android • " + string.Join(", ", scenes));
            foreach (var path in new[] { Path.Combine(Sdk,"platform-tools","adb.exe"), Path.Combine(ToolsRoot,"NDK","source.properties"),
                Path.Combine(ToolsRoot,"OpenJDK","bin","java.exe"), Path.Combine(ToolsRoot,"Tools","gradle","lib"),
                Path.Combine(EditorApplication.applicationContentsPath,"il2cpp") })
                Check(context, File.Exists(path) || Directory.Exists(path), "Outil requis • " + path);
            Check(context, EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android, "Cible active Android");
            Check(context, PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP &&
                PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "IL2CPP ARM64");
            Check(context, graphics.Length > 0 && (graphics[0] is UnityEngine.Rendering.GraphicsDeviceType.Vulkan
                or UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3), "API graphique OpenXR Android");
            Check(context, ValidId(id), "Identifiant Android légal");
            Check(context, scenes.FirstOrDefault() == MuseumFinalization.ScenePath, "Musée premier dans le profil Android");
            if (release)
            {
                Check(context, scenes.Length == 1 && profile.overrideGlobalScenes, "Le profil final contient uniquement le musée");
                Check(context, !BuildProfile.GetActiveBuildProfile() || BuildProfile.GetActiveBuildProfile() == profile,
                    "Activer le profil Android du musée dans File > Build Profiles");
                Check(context, PlayerSettings.bundleVersion == "1.0.0" && PlayerSettings.Android.bundleVersionCode == 1 &&
                    PlayerSettings.productName == "Bugatti W16 VR Museum" && target == InstalledApi(), "Métadonnées Android finales");
            }
            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            Check(context, xr != null && xr.InitManagerOnStart && xr.Manager != null &&
                xr.Manager.activeLoaders.Any(loader => loader is OpenXRLoader), "Loader OpenXR Android et initialisation XR");
            var openXR = AssetDatabase.LoadAllAssetsAtPath("Assets/XR/Settings/OpenXR Package Settings.asset")
                .OfType<OpenXRSettings>().SingleOrDefault(settings => settings.name == "Android");
            var quest = openXR ? openXR.GetFeature<MetaQuestFeature>() : null;
            var touch = openXR ? openXR.GetFeature<OculusTouchControllerProfile>() : null;
            Check(context, quest && quest.enabled && Quest2(quest) && touch && touch.enabled,
                "Meta Quest Support, Quest 2 et Oculus Touch Android");
            if (openXR)
            {
                var mode = new SerializedObject(openXR).FindProperty("m_renderMode");
                context.Facts.Add("OpenXR renderMode • " + (mode == null ? "indéterminé" : mode.intValue.ToString()));
                Check(context, mode != null && mode.intValue == 1, "OpenXR Single Pass Instanced / Multiview");
                var issues = new List<OpenXRFeature.ValidationRule>();
                OpenXRProjectValidation.GetCurrentValidationIssues(issues, BuildTargetGroup.Android);
                foreach (var rule in issues)
                    (rule.error ? context.Errors : context.Warnings).Add("OpenXR Project Validation • " + rule.message);
            }
        }

        static bool Quest2(MetaQuestFeature quest)
        {
            var devices = new SerializedObject(quest).FindProperty("targetDevices");
            if (devices == null) return false;
            for (var i = 0; i < devices.arraySize; i++)
            {
                var item = devices.GetArrayElementAtIndex(i);
                if (item.FindPropertyRelative("manifestName")?.stringValue == "quest2")
                    return item.FindPropertyRelative("enabled")?.boolValue == true;
            }
            return false;
        }

        static void Check(MuseumFinalization.Context context, bool valid, string detail)
        {
            if (!valid) context.Errors.Add(detail);
        }

        internal static void Build(MuseumFinalization.Context context)
        {
            context.ThrowIfInvalid();
            if (!EditorUtility.DisplayDialog("Générer l’APK final",
                "Construire l’APK ARM64 IL2CPP du musée ? Le build existant reste disponible jusqu’à la vérification du nouveau.",
                "Construire l’APK", "Annuler"))
                return;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.development = false;
            Directory.CreateDirectory(Path.GetDirectoryName(Apk));
            var staging = Path.Combine(Path.GetDirectoryName(Apk), "Candidate-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(staging);
            var candidate = Path.Combine(staging, Path.GetFileName(Apk));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MuseumFinalization.ScenePath },
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                locationPathName = candidate,
                options = BuildOptions.None
            });
            var summary = report.summary;
            var detailed = report.steps.SelectMany(step => step.messages.Select(message =>
                $"{step.name} • {message.type} • {message.content}")).ToArray();
            File.WriteAllText(Path.Combine(staging, "BuildReport.txt"),
                $"{summary.result} • {summary.totalErrors} erreurs • {summary.totalWarnings} avertissements\n" +
                string.Join("\n", detailed));
            context.BuildDetails.Add($"BuildReport • {summary.result}, {summary.totalErrors} erreurs, {summary.totalWarnings} avertissements");
            context.BuildDetails.Add("Journal • " + Path.Combine(staging, "BuildReport.txt"));
            var largest = report.packedAssets.SelectMany(asset => asset.contents)
                .Where(item => !string.IsNullOrEmpty(item.sourceAssetPath))
                .GroupBy(item => item.sourceAssetPath)
                .Select(group => (path: group.Key, bytes: group.Sum(item => (double)item.packedSize)))
                .OrderByDescending(item => item.bytes).Take(15);
            foreach (var asset in largest)
                context.BuildDetails.Add($"Asset inclus • {asset.path} • {asset.bytes / 1048576:F2} Mio");
            if (summary.result != BuildResult.Succeeded || !File.Exists(candidate))
                throw new InvalidOperationException($"Échec de build • {summary.result}. " +
                    string.Join("\n", detailed.Where(line => line.Contains("Error") || line.Contains("Exception")).Take(12)));

            ValidateApk(candidate, context);
            if (File.Exists(Apk))
                File.Replace(candidate, Apk, Path.Combine(staging, "Previous.apk"));
            else
                File.Move(candidate, Apk);
            context.BuildDetails.Add($"{Apk} • {new FileInfo(Apk).Length} octets");
            using var hash = SHA256.Create();
            using var file = File.OpenRead(Apk);
            context.BuildDetails.Add("SHA-256 • " + BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant());
        }

        static void ValidateApk(string candidate, MuseumFinalization.Context context)
        {
            using (var file = File.OpenRead(candidate))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                if (zip.GetEntry("AndroidManifest.xml") == null || zip.GetEntry("lib/arm64-v8a/libil2cpp.so") == null ||
                    zip.Entries.Any(entry => entry.FullName.StartsWith("lib/armeabi-v7a/") ||
                        entry.FullName.StartsWith("lib/x86") || entry.FullName.StartsWith("lib/riscv")))
                    throw new InvalidOperationException("APK sans manifeste ou ABI ARM64 IL2CPP exclusive absente.");
                foreach (var entry in zip.Entries.Where(entry => entry.Length > 0))
                {
                    using var stream = entry.Open();
                    stream.CopyTo(Stream.Null);
                }
            }

            var aapt = Directory.GetFiles(Path.Combine(Sdk, "build-tools"), "aapt.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (aapt == null) throw new InvalidOperationException("aapt.exe absent des build-tools Unity.");
            using var process = Process.Start(new ProcessStartInfo(aapt, $"dump badging \"{Path.GetFullPath(candidate)}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            if (process == null) throw new InvalidOperationException("Impossible de lancer aapt.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(15000))
            {
                process.Kill();
                throw new InvalidOperationException("Inspection aapt expirée.");
            }
            var output = stdout.GetAwaiter().GetResult();
            var expected = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (process.ExitCode != 0 || !output.Contains("package: name='" + expected + "'") ||
                !output.Contains("versionCode='1'") || !output.Contains("versionName='1.0.0'") ||
                !output.Contains("launchable-activity:"))
                throw new InvalidOperationException("Identité ou activité APK incorrecte • " + stderr.GetAwaiter().GetResult());
            context.BuildDetails.AddRange(output.Split('\n').Where(line => line.StartsWith("package:") ||
                line.StartsWith("native-code:") || line.StartsWith("uses-permission:") || line.StartsWith("launchable-activity:"))
                .Select(line => line.TrimEnd()));

            var signer = Path.Combine(Path.GetDirectoryName(aapt), "lib", "apksigner.jar");
            var java = Path.Combine(ToolsRoot, "OpenJDK", "bin", "java.exe");
            if (!File.Exists(signer))
                throw new InvalidOperationException("apksigner.jar absent des build-tools Unity.");
            using var signature = Process.Start(new ProcessStartInfo(java,
                $"-jar \"{signer}\" verify --print-certs \"{Path.GetFullPath(candidate)}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            if (signature == null) throw new InvalidOperationException("Impossible de lancer apksigner.");
            var signedOutput = signature.StandardOutput.ReadToEndAsync();
            var signedErrors = signature.StandardError.ReadToEndAsync();
            if (!signature.WaitForExit(30000))
            {
                signature.Kill();
                throw new InvalidOperationException("V?rification de signature APK expir?e.");
            }
            if (signature.ExitCode != 0)
                throw new InvalidOperationException("Signature APK invalide ? " + signedErrors.GetAwaiter().GetResult());
            context.BuildDetails.Add("Signature APK v?rifi?e ? " + signedOutput.GetAwaiter().GetResult().Trim());
        }
    }
}


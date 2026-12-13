using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bugatti.VR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumFinalization
    {
        internal const string ScenePath = "Assets/Scenes/BugattiMuseum.unity";
        const string SceneGuid = "5d83e04aa93fc0444a2663852f4a14c8";
        const string Menu = "Bugatti Tools/Finalization/";
        const string Reports = "Assets/Museum/Reports/";
        const string BackupRoot = "Backups/Phase7-8-Before";
        const string CatalogPath = "Assets/Museum/ExhibitInfoCatalog.asset";
        enum Work { Analyze, Decorate, Optimize, Validate, Android, Build, Export, Complete }

        [MenuItem(Menu + "Analyze Final Project")] static void Analyze() => Run(Work.Analyze);
        [MenuItem(Menu + "Decorate Museum")] static void Decorate() => Run(Work.Decorate);
        [MenuItem(Menu + "Optimize Quest 2")] static void Optimize() => Run(Work.Optimize);
        [MenuItem(Menu + "Validate Complete Museum")] static void Validate() => Run(Work.Validate);
        [MenuItem(Menu + "Configure Android Build")] static void Android() => Run(Work.Android);
        [MenuItem(Menu + "Build Final APK")] static void Build() => Run(Work.Build);
        [MenuItem(Menu + "Export Final Report")] static void Export() => Run(Work.Export);
        [MenuItem(Menu + "Complete Phases 7 and 8")] static void Complete() => Run(Work.Complete);

        static void Run(Work work)
        {
            Context context = null;
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                    EditorUtility.scriptCompilationFailed || AssetDatabase.GUIDToAssetPath(SceneGuid) != ScenePath)
                    throw new InvalidOperationException("Quittez le Play Mode, corrigez la compilation et vérifiez le GUID de la scène.");
                var scene = SceneManager.GetSceneByPath(ScenePath);
                if (!scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                context = new Context(scene);
                context.Audit();
                MuseumAndroidRelease.Audit(context, work == Work.Build);
                if (work == Work.Export)
                {
                    context.Export();
                }
                else if (work == Work.Build)
                {
                    if (scene.isDirty) throw new InvalidOperationException("Enregistrez la scène avant le build.");
                    MuseumAndroidRelease.Build(context);
                    context.Export();
                }
                else if (work is Work.Decorate or Work.Optimize or Work.Android or Work.Complete)
                {
                    if (scene.isDirty) throw new InvalidOperationException("Enregistrez d’abord vos modifications de BugattiMuseum.");
                    if (work == Work.Complete && !EditorUtility.DisplayDialog("Finaliser Bugatti W16 VR",
                        "Sauvegarder, appliquer la signalétique, optimiser les ombres et préparer le profil Android ?",
                        "Appliquer", "Annuler"))
                        return;
                    context.ThrowIfInvalid();
                    Backup(ScenePath);
                    Backup(ScenePath + ".meta");
                    Undo.IncrementCurrentGroup();
                    var undo = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Finaliser le musée Bugatti");
                    var actions = new List<string>();
                    try
                    {
                        if (work is Work.Decorate or Work.Complete)
                            MuseumQuestPresentation.Decorate(context);
                        if (work is Work.Optimize or Work.Complete)
                            MuseumQuestPresentation.Optimize(context);
                        if (work is Work.Android or Work.Complete)
                            MuseumAndroidRelease.Configure();

                        actions.AddRange(context.Warnings.Where(line => line.StartsWith("Ombres ponctuelles") ||
                            line.StartsWith("Signalétique")));
                        actions.AddRange(context.Lights.Select(light => "Avant • " + light));
                        var updated = new Context(scene);
                        context = updated;
                        context.Audit();
                        MuseumAndroidRelease.Audit(context, work is Work.Complete or Work.Android);
                        context.Changes.AddRange(actions);
                        context.ThrowIfInvalid();
                        if (scene.isDirty && !EditorSceneManager.SaveScene(scene))
                            throw new InvalidOperationException("Échec d’enregistrement de BugattiMuseum.");
                        Undo.CollapseUndoOperations(undo);
                    }
                    catch
                    {
                        Undo.RevertAllDownToGroup(undo);
                        throw;
                    }
                    context.Export();
                    if (work == Work.Complete)
                    {
                        MuseumAndroidRelease.Build(context);
                        context.Export();
                    }
                }
                context.Print();
            }
            catch (Exception error)
            {
                if (context != null)
                {
                    context.Errors.Add(error.Message);
                    context.Print();
                    if (work is Work.Build or Work.Complete) context.Export();
                }
                else UnityEngine.Debug.LogError("[Bugatti Finalization] " + error.Message);
            }
        }

        internal static string Hierarchy(Transform transform)
        {
            var path = transform.name;
            while (transform.parent)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }

        internal static void Backup(string asset)
        {
            if (string.IsNullOrEmpty(asset) || !File.Exists(asset)) return;
            var destination = Path.Combine(BackupRoot, asset);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (!File.Exists(destination)) File.Copy(asset, destination);
        }

        [Serializable] sealed class Totals
        {
            public int exhibits, grabbable, labels, images, narrations, sharedPanels, shadows, meshColliders;
            public int lod0, lod1, lod2;
            public string scene, unity;
            public string[] facts, lights, textures, dependencies, changes, warnings, errors, build;
        }

        internal sealed class Context
        {
            internal readonly Scene Scene;
            internal readonly MuseumExhibit[] Exhibits;
            internal readonly ExhibitInfoCatalog Catalog;
            internal readonly List<string> Warnings = new(), Errors = new(), Facts = new(), Lights = new(), Textures = new(),
                Changes = new(), BuildDetails = new();
            internal Camera Camera { get; private set; }
            string[] dependencies = Array.Empty<string>();
            readonly Totals totals = new();
            internal Context(Scene scene)
            {
                Scene = scene;
                Exhibits = Components<MuseumExhibit>().OrderBy(item => item.id).ToArray();
                Catalog = AssetDatabase.LoadAssetAtPath<ExhibitInfoCatalog>(CatalogPath);
            }

            internal T[] Components<T>() where T : Component =>
                Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

            internal void Audit()
            {
                var profile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(MuseumQuestPresentation.MobilePipeline);
                var renderer = AssetDatabase.LoadMainAssetAtPath(MuseumQuestPresentation.MobileRenderer);
                Check(profile && renderer, "Assets URP Android introuvables.");
                if (profile && renderer)
                {
                    var settings = new SerializedObject(profile);
                    var fields = new[] { "m_RenderScale", "m_MSAA", "m_SupportsHDR", "m_MainLightShadowsSupported",
                        "m_MainLightShadowmapResolution", "m_AdditionalLightsRenderingMode", "m_AdditionalLightsPerObjectLimit",
                        "m_AdditionalLightShadowsSupported", "m_ShadowDistance", "m_RequireDepthTexture",
                        "m_RequireOpaqueTexture", "m_UseSRPBatcher" };
                    foreach (var field in fields)
                        Facts.Add("URP mobile • " + field + " = " + Value(settings.FindProperty(field)));
                    var rendererSettings = new SerializedObject(renderer);
                    Facts.Add("URP mobile • mode " + Value(rendererSettings.FindProperty("m_RenderingMode")) +
                        $" • {rendererSettings.FindProperty("m_RendererFeatures")?.arraySize} renderer features");
                }
                foreach (var light in Components<Light>())
                {
                    var zone = Exhibits.OrderBy(item => (item.transform.position - light.transform.position).sqrMagnitude)
                        .FirstOrDefault();
                    Lights.Add($"{Hierarchy(light.transform)} • {light.type} {light.lightmapBakeType} • intensité {light.intensity:F2} " +
                        $"• portée {light.range:F1} m • {light.shadows} • active {light.isActiveAndEnabled} • proche de {zone?.transform.parent.name}" +
                        (light.type == LightType.Directional ? " • éclairage général" : " • éclairage local estimé"));
                    if (light.isActiveAndEnabled && light.type != LightType.Directional &&
                        light.shadows != LightShadows.None && light.lightmapBakeType != LightmapBakeType.Baked)
                        totals.shadows++;
                }
                if (totals.shadows > 0)
                    Warnings.Add($"{totals.shadows} lumières additionnelles actives avec ombres non précalculées.");
                var rigs = Components<XROrigin>().Where(rig => rig.isActiveAndEnabled).ToArray();
                Camera = rigs.Length == 1 ? rigs[0].Camera : null;
                Check(Camera && Camera.isActiveAndEnabled && Camera.CompareTag("MainCamera") &&
                    Components<Camera>().Count(camera => camera.isActiveAndEnabled) == 1 &&
                    Components<AudioListener>().Count(listener => listener.isActiveAndEnabled) == 1,
                    "XR Origin, caméra principale ou écouteur unique invalide.");
                if (Camera)
                {
                    var cameraData = Camera.GetComponent<UniversalAdditionalCameraData>();
                    Facts.Add("Caméra XR • post-traitement " + (cameraData && cameraData.renderPostProcessing));
                }

                var managers = Components<XRInteractionManager>().Where(manager => manager.isActiveAndEnabled).ToArray();
                Check(managers.Length == 1, "XR Interaction Manager unique requis.");
                if (managers.Length == 1)
                    MuseumGripSetup.CheckInput(managers[0]);
                var events = Components<EventSystem>().Where(item => item.isActiveAndEnabled).ToArray();
                Check(events.Length == 1 && events[0].TryGetComponent<XRUIInputModule>(out var ui) &&
                    ui.isActiveAndEnabled && ui.enableXRInput &&
                    events[0].GetComponents<BaseInputModule>().Count(module => module.isActiveAndEnabled) == 1,
                    "EventSystem XR unique requis.");
                var move = Components<DynamicMoveProvider>().SingleOrDefault(item => item.isActiveAndEnabled);
                var snap = Components<SnapTurnProvider>().SingleOrDefault(item => item.isActiveAndEnabled);
                var teleport = Components<TeleportationProvider>().SingleOrDefault(item => item.isActiveAndEnabled);
                var areas = Components<MuseumTeleportationArea>().Where(area => area.isActiveAndEnabled).ToArray();
                Check(move && snap && Mathf.Approximately(snap.turnAmount, 30f) && teleport && areas.Length > 0 &&
                    areas.All(area => area.teleportationProvider == teleport), "Déplacement, crans 30° ou téléportation invalide.");
                Facts.Add($"Télédéplacement • {areas.Length} zones");
                if (rigs.Length == 1)
                {
                    Check(rigs[0].RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.Floor, "Suivi XR au sol attendu.");
                    Physics.SyncTransforms();
                    if (!MuseumTeleportationArea.HasClearLanding(Scene, rigs[0].transform.position,
                        new Collider[64], ignored: rigs[0].transform))
                        Warnings.Add("Dégagement du point de départ à confirmer dans Unity.");
                }

                var expected = Enumerable.Range(1, 17).Select(i => $"M-{i:00}").Concat(
                    new[] { "V-01", "V-06", "V-07", "V-08", "VehicleOverview" }).ToHashSet();
                totals.exhibits = Exhibits.Length;
                Check(Exhibits.Length == 22 && expected.SetEquals(Exhibits.Select(item => item.id)),
                    "Les 22 expositions uniques sont requises.");
                foreach (var zone in new[] { "Zone_A_Reception", "Zone_B_Mechanical", "Zone_C_Automotive" })
                    Facts.Add($"{zone} • {Exhibits.Count(item => item.transform.parent.name == zone)} expositions");

                var panel = Components<ExhibitInfoPanel>();
                totals.sharedPanels = panel.Length;
                Check(panel.Length == 1 && MuseumPanelSetup.Valid(panel[0]) && panel[0].narration,
                    "Un panneau détaillé XR complet avec narration est requis.");
                var audio = Components<MuseumAudio>();
                Check(audio.Length == 1 && audio[0].GetComponents<AudioSource>().Length == 1 &&
                    !audio[0].GetComponent<AudioSource>().playOnAwake, "Source de narration partagée non conforme.");
                Check(Catalog && Catalog.exhibits.Length == 22, "Catalogue runtime incomplet.");

                var triangleCounts = new int[3];
                foreach (var exhibit in Exhibits)
                {
                    var item = Catalog ? Catalog.exhibits.FirstOrDefault(entry => entry.id == exhibit.id) : null;
                    var model = exhibit.partAnchor ? exhibit.partAnchor.Find("Model") : null;
                    var lod = model ? model.GetComponent<LODGroup>() : null;
                    var label = exhibit.infoPanelAnchor ? exhibit.infoPanelAnchor.GetComponentsInChildren<MuseumExhibitLabel>(true) :
                        Array.Empty<MuseumExhibitLabel>();
                    if (label.Length == 1) totals.labels++;
                    Check(label.Length == 1 && label[0].panel && label[0].panelPose &&
                        label[0].GetComponent<TrackedDeviceGraphicRaycaster>(), exhibit.id + " • étiquette XR incomplète.");
                    if (item?.image) totals.images++;
                    if (item?.audio) totals.narrations++;
                    if (item != null && item.id == "M-13" && item.audio &&
                        AssetDatabase.GetAssetPath(item.audio) == MuseumQuestPresentation.Narration)
                        Facts.Add("M-13 • voix française synthétique.");
                    Check(item != null && item.image && !string.IsNullOrWhiteSpace(item.description) &&
                        !string.IsNullOrWhiteSpace(item.function), exhibit.id + " • fiche ou image manquante.");
                    Check(model && lod && item != null && item.optimizedPrefab &&
                        AssetDatabase.GetAssetPath(item.optimizedPrefab).StartsWith("Assets/Optimized/Prefabs/", StringComparison.Ordinal) &&
                        PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject) == item.optimizedPrefab,
                        exhibit.id + " • modèle optimisé ou LODGroup invalide.");
                    if (managers.Length == 1 && exhibit.partAnchor)
                    {
                        var valid = MuseumGripSetup.Valid(exhibit, managers[0]);
                        Check(valid, exhibit.id + " • saisie, collider, retour ou véhicule fixe non conforme.");
                        if (valid && exhibit.id != "VehicleOverview") totals.grabbable++;
                    }
                    var levels = lod ? lod.GetLODs() : Array.Empty<LOD>();
                    Check(levels.Length == 3 && levels[0].screenRelativeTransitionHeight > levels[1].screenRelativeTransitionHeight &&
                        levels[1].screenRelativeTransitionHeight > levels[2].screenRelativeTransitionHeight,
                        exhibit.id + " • transitions LOD invalides.");
                    for (var i = 0; i < Math.Min(3, levels.Length); i++)
                        foreach (var visibleRenderer in levels[i].renderers)
                        {
                            if (!visibleRenderer || !visibleRenderer.enabled ||
                                !visibleRenderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                            {
                                Errors.Add(exhibit.id + " • renderer LOD incomplet.");
                                continue;
                            }
                            if (visibleRenderer.sharedMaterials.Any(mat => !mat || !mat.shader ||
                                mat.shader.name == "Hidden/InternalErrorShader"))
                                Errors.Add(exhibit.id + " • shader ou matériau absent.");
                            for (var index = 0; index < filter.sharedMesh.subMeshCount; index++)
                                if (filter.sharedMesh.GetTopology(index) == MeshTopology.Triangles)
                                    triangleCounts[i] += (int)filter.sharedMesh.GetIndexCount(index) / 3;
                        }
                    if (item != null && !item.audio)
                        Warnings.Add(exhibit.id + " • narration indisponible.");
                    Facts.Add($"{exhibit.id} • {item?.french} • {exhibit.transform.parent.name}");
                }
                totals.lod0 = triangleCounts[0];
                totals.lod1 = triangleCounts[1];
                totals.lod2 = triangleCounts[2];
                totals.meshColliders = Components<MeshCollider>().Count(collider => collider.enabled);
                Check(totals.grabbable == 21 && totals.labels == 22 && totals.images == 22, "Comptages finaux incomplets.");
                var transforms = Components<Transform>();
                var missingScripts = transforms.Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
                Check(missingScripts == 0, $"{missingScripts} Missing Scripts.");
                foreach (var component in Components<MonoBehaviour>().Where(item => item))
                {
                    var property = new SerializedObject(component).GetIterator();
                    while (property.NextVisible(true))
                        if (property.propertyType == SerializedPropertyType.ObjectReference &&
                            !property.objectReferenceValue && property.objectReferenceInstanceIDValue != 0)
                            Errors.Add($"{Hierarchy(component.transform)} • référence manquante {property.propertyPath}");
                }

                dependencies = AssetDatabase.GetDependencies(ScenePath, true);
                foreach (var path in dependencies.Where(path => path.StartsWith("Assets/Pieces/", StringComparison.Ordinal) &&
                    new[] { ".glb", ".gltf", ".fbx", ".bin" }.Contains(Path.GetExtension(path).ToLowerInvariant())))
                    Errors.Add("Source 3D haute résolution référencée • " + path);
                foreach (var path in dependencies.Where(path => path.StartsWith("Assets/Optimized/Textures/", StringComparison.Ordinal)))
                {
                    if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                    var android = importer.GetPlatformTextureSettings("Android");
                    var astc = android.overridden && android.format.ToString().StartsWith("ASTC", StringComparison.Ordinal);
                    Textures.Add($"{path} • {android.format} {android.maxTextureSize}px • mipmaps {importer.mipmapEnabled}" +
                        $" • Read/Write {importer.isReadable} • {importer.textureType}");
                    if (!astc || importer.isReadable) Warnings.Add("Texture mobile à contrôler • " + path);
                }
                Facts.Add($"Dépendances de scène • {dependencies.Length} • MeshCollider actifs {totals.meshColliders}");
                Facts.Add("Resources • " + string.Join(", ", AssetDatabase.GetAllAssetPaths()
                    .Where(path => path.StartsWith("Assets/") && path.Contains("/Resources/") && !AssetDatabase.IsValidFolder(path))));
                Facts.Add("StreamingAssets • " + Directory.Exists("Assets/StreamingAssets") +
                    " • Addressables • " + Directory.Exists("Assets/AddressableAssetsData"));
            }

            static string Value(SerializedProperty property) => property == null ? "indisponible" :
                property.propertyType switch
                {
                    SerializedPropertyType.Boolean => property.boolValue.ToString(),
                    SerializedPropertyType.Float => property.floatValue.ToString("F2"),
                    _ => property.intValue.ToString()
                };

            void Check(bool valid, string error) { if (!valid) Errors.Add(error); }
            internal void ThrowIfInvalid()
            {
                if (Errors.Count > 0) throw new InvalidOperationException(string.Join("\n", Errors.Distinct()));
            }

            internal void Print()
            {
                var headline = $"[Bugatti Finalization] {totals.exhibits}/22 expositions • {totals.grabbable}/21 saisies • " +
                    $"{totals.labels} étiquettes • {totals.images} images • {totals.narrations} narrations • " +
                    $"{Errors.Distinct().Count()} erreurs";
                if (Errors.Count > 0) UnityEngine.Debug.LogError(headline + "\n" + string.Join("\n", Errors.Distinct()));
                else UnityEngine.Debug.Log(headline + "\n" + string.Join("\n", Facts));
                if (Warnings.Count > 0) UnityEngine.Debug.LogWarning(string.Join("\n", Warnings.Distinct()));
            }

            internal void Export()
            {
                totals.scene = Scene.path;
                totals.unity = Application.unityVersion;
                totals.facts = Facts.ToArray();
                totals.errors = Errors.Distinct().ToArray();
                totals.warnings = Warnings.Distinct().ToArray();
                totals.lights = Lights.ToArray();
                totals.textures = Textures.ToArray();
                totals.dependencies = dependencies;
                totals.changes = Changes.ToArray();
                totals.build = BuildDetails.ToArray();
                Directory.CreateDirectory(Reports);
                File.WriteAllText(Reports + "FinalProjectReport.json", JsonUtility.ToJson(totals, true));
                var markdown = new List<string>
                {
                    "# Bugatti W16 — rapport final", "", "Audit calculé dans Unity Editor.",
                    "", $"**Scène** {Scene.path} • **Unity** {Application.unityVersion}",
                    "", $"{totals.exhibits} expositions • {totals.grabbable} saisissables • {totals.labels} étiquettes " +
                    $"• {totals.images} images • {totals.narrations} narrations.",
                    "", $"Triangles LOD0 / LOD1 / LOD2 • {totals.lod0:N0} / {totals.lod1:N0} / {totals.lod2:N0}.",
                    "", "Architecture • bâtiment et XR existants, trois zones, panneau détaillé et audio partagés.",
                    "", "Sources et prefabs optimisés protégés. Sauvegardes dans " + BackupRoot + ".",
                    "", "Le budget cible de 72 FPS (13,9 ms) reste à mesurer au casque.",
                    "", "## Expositions, XR et Android", ""
                };
                markdown.AddRange(Facts.Select(row => "- " + row));
                markdown.AddRange(new[] { "", "## Lumières et changements", "" });
                markdown.AddRange(Lights.Concat(Changes).Select(row => "- " + row));
                markdown.AddRange(new[] { "", "## Textures Android", "" });
                markdown.AddRange(Textures.Select(row => "- " + row));
                markdown.AddRange(new[] { "", "## Validation et build", "" });
                markdown.AddRange(Errors.Concat(Warnings).Concat(BuildDetails).Distinct().Select(row => "- " + row));
                if (BuildDetails.Count == 0) markdown.Add("- Aucun résultat de build dans cette exécution.");
                markdown.AddRange(new[] { "", "## Livrables et sauvegardes", "",
                    "- Trois outils Editor dans Assets/Scripts/Editor/Finalization.",
                    "- Le profil Android, l’asset Mobile_RPAsset, la scène cible et les imports audio peuvent être mis à jour par les commandes Editor.",
                    "- Sauvegardes sous Backups/Phase7-8-Before.",
                    "- Procédure ADB et checklist dans Quest2-Test.md." });
                File.WriteAllLines(Reports + "FinalProjectReport.md", markdown);
                AssetDatabase.ImportAsset(Reports + "FinalProjectReport.json");
                AssetDatabase.ImportAsset(Reports + "FinalProjectReport.md");
            }
        }
    }
}


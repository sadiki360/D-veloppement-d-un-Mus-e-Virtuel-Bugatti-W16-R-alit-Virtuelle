using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumPhasesEditor
    {
        const string ScenePath = "Assets/Scenes/BugattiMuseum.unity";
        const string Guid = "5d83e04aa93fc0444a2663852f4a14c8";
        const string CatalogPath = "Assets/Museum/ExhibitInfoCatalog.asset";
        const string EditorialPath = "Assets/Museum/ExhibitEditorial.json";
        const string LegacyPath = "Assets/Optimized/Reports/ExhibitCatalog.json";
        const string ServiceName = "Museum_VisitorServices";

        [Serializable] sealed class Editorial { public ExhibitInfoCatalog.Entry[] exhibits = Array.Empty<ExhibitInfoCatalog.Entry>(); }
        [Serializable] sealed class Legacy { public LegacyItem[] models = Array.Empty<LegacyItem>(); }
        [Serializable] sealed class LegacyItem { public string id = "", image = "", audio = "", optimizedPrefab = ""; }
        [Serializable] sealed class Result
        {
            public string scene;
            public int exhibits, grabReady, fixedReady, labels, images, narrations;
            public bool sharedPanel, sharedAudio;
            public string[] warnings, errors;
        }

        enum Work { All, Grip, Panels, Audio, ValidateGrip, ValidatePanels }

        [MenuItem("Bugatti Tools/Museum/Complete Phases 5 and 6")]
        static void All() => Run(Work.All);
        [MenuItem("Bugatti Tools/Interactions/Configure All Interactions")]
        static void Grip() => Run(Work.Grip);
        [MenuItem("Bugatti Tools/Interactions/Validate All Interactions")]
        static void ValidateGrip() => Run(Work.ValidateGrip);
        [MenuItem("Bugatti Tools/UI/Generate All Info Panels")]
        static void Panels() => Run(Work.Panels);
        [MenuItem("Bugatti Tools/UI/Configure All Audio")]
        static void Audio() => Run(Work.Audio);
        [MenuItem("Bugatti Tools/UI/Validate All Info Panels")]
        static void ValidatePanels() => Run(Work.ValidatePanels);

        static IEnumerable<T> InScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

        static void Run(Work work)
        {
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || AssetDatabase.GUIDToAssetPath(Guid) != ScenePath)
                    throw new InvalidOperationException("Quittez le Play Mode et vérifiez le GUID du musée.");
                var scene = SceneManager.GetSceneByPath(ScenePath);
                if (!scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var exhibits = InScene<MuseumExhibit>(scene).OrderBy(exhibit => exhibit.id).ToArray();
                var manager = InScene<XRInteractionManager>(scene).Single();
                var events = InScene<EventSystem>(scene).Single();
                var module = events.GetComponent<XRUIInputModule>();
                var rig = InScene<XROrigin>(scene).Single();
                if (!module || !module.isActiveAndEnabled || !module.enableXRInput || !rig.Camera ||
                    events.GetComponents<BaseInputModule>().Count(input => input.isActiveAndEnabled) != 1 ||
                    InScene<AudioListener>(scene).Count(listener => listener.isActiveAndEnabled) != 1)
                    throw new InvalidOperationException("Configuration UI XR ou AudioListener de phase 2 incohérente.");
                MuseumGripSetup.CheckInput(manager);
                var recovery = MuseumGripSetup.Recovery(scene);
                var editorial = JsonUtility.FromJson<Editorial>(File.ReadAllText(EditorialPath)).exhibits;
                var legacy = JsonUtility.FromJson<Legacy>(File.ReadAllText(LegacyPath)).models;
                var identifiers = Enumerable.Range(1, 17).Select(i => $"M-{i:00}")
                    .Concat(new[] { "V-01", "V-06", "V-07", "V-08", "VehicleOverview" }).ToHashSet();
                if (exhibits.Length != 22 || editorial.Length != 22 || legacy.Length != 22 ||
                    !identifiers.SetEquals(exhibits.Select(x => x.id)) ||
                    !identifiers.SetEquals(editorial.Select(x => x.id)) || !identifiers.SetEquals(legacy.Select(x => x.id)))
                    throw new InvalidOperationException("Phase 4 ou catalogue incomplet • les 22 ID uniques sont requis.");
                if (!scene.GetRootGameObjects().Any(go => go.name == "Museum_Exhibitions"))
                    throw new InvalidOperationException("Racine des 22 expositions introuvable.");
                foreach (var exhibit in exhibits)
                {
                    var model = exhibit.partAnchor ? exhibit.partAnchor.Find("Model") : null;
                    var source = legacy.Single(x => x.id == exhibit.id).optimizedPrefab;
                    if (!model || !exhibit.infoPanelAnchor || !exhibit.audioAnchor || !exhibit.interactionAnchor ||
                        !model.GetComponent<LODGroup>() ||
                        AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject)) != source)
                        throw new InvalidOperationException(exhibit.id + " • ancres ou instance optimisée de phase 4 invalides.");
                }

                if (work is Work.ValidateGrip or Work.ValidatePanels)
                {
                    Log(Inspect(scene, exhibits, manager, work == Work.ValidateGrip, work == Work.ValidatePanels));
                    return;
                }
                if (scene.isDirty)
                    throw new InvalidOperationException("Enregistrez le musée avant de lancer la configuration.");
                if (work == Work.All && !EditorUtility.DisplayDialog("Terminer les phases 5 et 6",
                    "Configurer les 21 saisies, les 22 étiquettes, le panneau partagé et les narrations dans BugattiMuseum ?",
                    "Configurer et enregistrer", "Annuler"))
                    return;

                BackupScene();
                Undo.IncrementCurrentGroup();
                var group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Bugatti Museum phases 5 et 6");
                Result result;
                try
                {
                    var catalog = work == Work.Grip ? null : Synchronize(exhibits, editorial, legacy);
                    if (work is Work.All or Work.Grip)
                        foreach (var exhibit in exhibits)
                            MuseumGripSetup.Configure(exhibit, manager, recovery);

                    if (work is Work.All or Work.Panels or Work.Audio)
                    {
                        var root = scene.GetRootGameObjects().SingleOrDefault(go => go.name == ServiceName)?.transform ??
                            Child(scene, null, ServiceName);
                        var narration = SetupAudio(scene, root);
                        if (work is Work.All or Work.Panels)
                        {
                            var panel = ScenePanel(scene, root, rig.Camera, narration);
                            foreach (var exhibit in exhibits)
                                MuseumPanelSetup.ConfigureLabel(exhibit, catalog, panel, rig.Camera);
                        }
                        else
                        {
                            var panel = root.GetComponentInChildren<ExhibitInfoPanel>(true);
                            if (panel) Edit(panel, () => panel.narration = narration);
                        }
                    }

                    result = Inspect(scene, exhibits, manager, work is Work.All or Work.Grip,
                        work is Work.All or Work.Panels);
                    if (result.errors.Length > 0)
                        throw new InvalidOperationException(string.Join("\n", result.errors));
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException("Impossible d’enregistrer la scène cible.");
                    if (catalog) AssetDatabase.SaveAssetIfDirty(catalog);
                    Undo.CollapseUndoOperations(group);
                }
                catch
                {
                    Undo.RevertAllDownToGroup(group);
                    throw;
                }
                Log(result);
                if (work == Work.All)
                {
                    var reportPath = "Assets/Museum/Phase5-6-Validation.json";
                    File.WriteAllText(reportPath, JsonUtility.ToJson(result, true));
                    AssetDatabase.ImportAsset(reportPath);
                }
            }
            catch (Exception error)
            {
                Debug.LogError("[Bugatti Museum] " + error.Message);
                Debug.LogException(error);
            }
        }

        static ExhibitInfoCatalog Synchronize(MuseumExhibit[] exhibits, ExhibitInfoCatalog.Entry[] editorial,
            LegacyItem[] legacy)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ExhibitInfoCatalog>(CatalogPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<ExhibitInfoCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
                Undo.RegisterCreatedObjectUndo(catalog, "Créer le catalogue");
            }
            var prior = catalog.exhibits.ToDictionary(entry => entry.id);
            var intercooler = legacy.Single(item => item.id == "M-12").audio;
            Edit(catalog, () => catalog.exhibits = editorial.Select(entry =>
            {
                var item = legacy.Single(x => x.id == entry.id);
                var exhibit = exhibits.Single(x => x.id == entry.id);
                prior.TryGetValue(entry.id, out var manual);
                entry.image = manual?.image ? manual.image :
                    exhibit.informationImage ? exhibit.informationImage : AssetDatabase.LoadAssetAtPath<Texture2D>(item.image);
                if (entry.id == "M-13")
                {
                    var candidate = manual?.audio ? manual.audio : exhibit.narration;
                    entry.audio = UniqueNarration(candidate, intercooler) ? candidate : null;
                }
                else
                    entry.audio = manual?.audio ? manual.audio :
                        exhibit.narration ? exhibit.narration : AssetDatabase.LoadAssetAtPath<AudioClip>(item.audio);
                entry.optimizedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.optimizedPrefab);
                if (manual != null && !string.IsNullOrWhiteSpace(manual.description))
                {
                    entry.description = manual.description;
                    entry.function = manual.function;
                    entry.french = manual.french;
                    entry.english = manual.english;
                }
                return entry;
            }).ToArray());
            EditorUtility.SetDirty(catalog);
            return catalog;
        }

        static bool UniqueNarration(AudioClip clip, string intercooler)
        {
            if (!clip) return false;
            var path = AssetDatabase.GetAssetPath(clip);
            if (!File.Exists(path) || !File.Exists(intercooler)) return false;
            if (new FileInfo(path).Length != new FileInfo(intercooler).Length) return true;
            using var hash = SHA256.Create();
            using var a = File.OpenRead(path);
            using var b = File.OpenRead(intercooler);
            return !hash.ComputeHash(a).SequenceEqual(hash.ComputeHash(b));
        }

        static MuseumAudio SetupAudio(Scene scene, Transform root)
        {
            var go = Child(scene, root, "MuseumNarration").gameObject;
            var source = Ensure<AudioSource>(go);
            Edit(source, () =>
            {
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0;
                source.dopplerLevel = 0;
                if (source.volume > .8f) source.volume = .65f;
            });
            return Ensure<MuseumAudio>(go);
        }

        static ExhibitInfoPanel ScenePanel(Scene scene, Transform root, Camera camera, MuseumAudio narration)
        {
            var asset = MuseumPanelSetup.CreateOrLoadPrefab();
            var panel = root.GetComponentsInChildren<ExhibitInfoPanel>(true).SingleOrDefault();
            if (!panel)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset.gameObject, scene);
                Undo.RegisterCreatedObjectUndo(go, "Instancier le panneau partagé");
                Undo.SetTransformParent(go.transform, root, "Ranger le panneau partagé");
                panel = go.GetComponent<ExhibitInfoPanel>();
            }
            if (PrefabUtility.GetCorrespondingObjectFromSource(panel.gameObject) != asset.gameObject)
                throw new InvalidOperationException("Le panneau partagé ne correspond pas au prefab informatif.");
            Edit(panel, () => panel.narration = narration);
            var canvas = panel.GetComponent<Canvas>();
            Edit(canvas, () => canvas.worldCamera = camera);
            Edit(panel.gameObject, () => panel.gameObject.SetActive(false));
            return panel;
        }

        static Result Inspect(Scene scene, MuseumExhibit[] exhibits, XRInteractionManager manager, bool grip, bool panels)
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            var catalog = AssetDatabase.LoadAssetAtPath<ExhibitInfoCatalog>(CatalogPath);
            var detail = InScene<ExhibitInfoPanel>(scene).ToArray();
            var audio = InScene<MuseumAudio>(scene).ToArray();
            var report = new Result
            {
                scene = scene.path, exhibits = exhibits.Length,
                sharedPanel = detail.Length == 1 && MuseumPanelSetup.Valid(detail[0]) && !detail[0].gameObject.activeSelf,
                sharedAudio = audio.Length == 1 && audio[0].GetComponents<AudioSource>().Length == 1 &&
                    !audio[0].GetComponent<AudioSource>().playOnAwake
            };
            if (panels && (!report.sharedPanel || !report.sharedAudio || !catalog || catalog.exhibits.Length != 22 ||
                detail[0].narration != audio[0]))
                errors.Add("Panneau, narration partagée ou catalogue unique invalide.");
            foreach (var exhibit in exhibits)
            {
                if (MuseumGripSetup.Valid(exhibit, manager))
                {
                    if (exhibit.id == "VehicleOverview") report.fixedReady++;
                    else report.grabReady++;
                }
                else if (grip) errors.Add(exhibit.id + " • saisie, collider, ancre de retour ou interacteur fixe invalide.");
                if (!panels) continue;
                var labels = exhibit.infoPanelAnchor.GetComponentsInChildren<MuseumExhibitLabel>(true);
                if (labels.Length != 1 || !labels[0].GetComponent<TrackedDeviceGraphicRaycaster>() ||
                    !labels[0].panel || labels[0].catalog != catalog || labels[0].exhibit != exhibit || !labels[0].panelPose)
                    errors.Add(exhibit.id + " • étiquette XR ou liens du panneau invalides.");
                else
                    report.labels++;
                var entry = catalog ? catalog.exhibits.SingleOrDefault(item => item.id == exhibit.id) : null;
                if (entry == null || !entry.optimizedPrefab || string.IsNullOrWhiteSpace(entry.description) ||
                    string.IsNullOrWhiteSpace(entry.function) || entry.interactive != (exhibit.id != "VehicleOverview"))
                {
                    errors.Add(exhibit.id + " • fiche de catalogue incomplète.");
                    continue;
                }
                if (entry.image)
                {
                    report.images++;
                    if (Mathf.Min(entry.image.width, entry.image.height) < 320)
                        warnings.Add(exhibit.id + " • petite dimension image inférieure à 320 px. Contrôler la lisibilité.");
                }
                else errors.Add(exhibit.id + " • image manquante.");
                if (exhibit.id == "M-13" && entry.audio &&
                    !UniqueNarration(entry.audio, JsonUtility.FromJson<Legacy>(File.ReadAllText(LegacyPath))
                        .models.Single(item => item.id == "M-12").audio))
                    errors.Add("M-13 ? le clip doit ?tre distinct de la narration M-12.");
                else if (entry.audio) report.narrations++;
                else if (exhibit.id == "M-13") warnings.Add("M-13 • narration indisponible, commandes désactivées.");
                else warnings.Add(exhibit.id + " • narration manquante.");
            }
            report.warnings = warnings.ToArray();
            report.errors = errors.ToArray();
            return report;
        }

        static void Log(Result result)
        {
            var message = $"[Bugatti Museum] {result.exhibits} expositions • {result.grabReady} saisissables • " +
                $"{result.fixedReady} fixe • {result.labels} étiquettes • {result.images} images • {result.narrations} narrations.";
            if (result.errors.Length != 0) Debug.LogError(message + "\n" + string.Join("\n", result.errors));
            else Debug.Log(message);
            if (result.warnings.Length != 0) Debug.LogWarning(string.Join("\n", result.warnings));
        }

        static void BackupScene()
        {
            var folder = Path.Combine("Backups", "Phase5-6-Before", DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(folder);
            File.Copy(ScenePath, Path.Combine(folder, "BugattiMuseum.unity"));
            File.Copy(ScenePath + ".meta", Path.Combine(folder, "BugattiMuseum.unity.meta"));
        }

        internal static T Ensure<T>(GameObject go) where T : Component
        {
            var found = go.GetComponents<T>();
            if (found.Length > 1)
                throw new InvalidOperationException(go.name + " • doublon de " + typeof(T).Name);
            return found.Length == 1 ? found[0] : Undo.AddComponent<T>(go);
        }

        internal static Transform Child(Scene scene, Transform parent, string name)
        {
            var existing = parent ? parent.Find(name) : null;
            if (existing) return existing;
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, "Créer " + name);
            if (parent) Undo.SetTransformParent(go.transform, parent, "Associer " + name);
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return go.transform;
        }

        internal static void Edit(Object target, Action action)
        {
            Undo.RecordObject(target, "Configurer la visite");
            action();
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }
}


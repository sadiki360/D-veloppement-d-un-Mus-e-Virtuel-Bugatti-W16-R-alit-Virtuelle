using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Bugatti.Museum.Editor
{
    internal static class BugattiMuseumBuilderEditor
    {
        const string ScenePath = "Assets/Scenes/BugattiMuseum.unity";
        const string SceneGuid = "5d83e04aa93fc0444a2663852f4a14c8";
        const string Menu = "Bugatti Tools/Museum/";
        const string RootName = "Museum_Exhibitions";
        const string CatalogPath = "Assets/Optimized/Reports/ExhibitCatalog.json";
        const string ReportPath = "Assets/Optimized/Reports/MuseumLayoutReport.json";
        const string Reception = "Zone_A_Reception";
        const string Mechanical = "Zone_B_Mechanical";
        const string Automotive = "Zone_C_Automotive";

        [Serializable] sealed class Catalog { public Item[] models = Array.Empty<Item>(); }
        [Serializable] sealed class Item
        {
            public string id = "", name = "", optimizedPrefab = "", image = "", audio = "";
        }
        [Serializable] sealed class Report
        {
            public string scene;
            public int planned, generated, walkableCells;
            public Vector3 floorBounds;
            public string[] issues;
            public Record[] exhibits;
        }
        [Serializable] sealed class Record
        {
            public string id, zone, prefab;
            public Vector3 position, approach, modelSize;
            public Vector2 pedestal;
            public float scale, height, yaw, headroom;
        }

        static MuseumLayout preview;
        static string[] Expected => new[] { "VehicleOverview", "V-01", "V-06", "V-07", "V-08" }
            .Concat(Enumerable.Range(1, 17).Select(i => $"M-{i:00}")).ToArray();

        [MenuItem(Menu + "Analyze Museum Layout")]
        static void Analyze() => Run((scene, root, prototype, layout) => Print(layout));

        [MenuItem(Menu + "Preview Exhibition Layout")]
        static void Preview() => Run((scene, root, prototype, layout) =>
        {
            preview = ReferenceEquals(preview, null) ? layout : null;
            SceneView.duringSceneGui -= DrawPreview;
            EditorSceneManager.sceneClosed -= ClosePreview;
            if (preview != null)
            {
                SceneView.duringSceneGui += DrawPreview;
                EditorSceneManager.sceneClosed += ClosePreview;
                var view = SceneView.lastActiveSceneView;
                if (view)
                    view.Frame(layout.Footprint, false);
                Print(layout);
            }
            SceneView.RepaintAll();
        });

        static void ClosePreview(Scene scene)
        {
            if (scene.path != ScenePath)
                return;
            preview = null;
            SceneView.duringSceneGui -= DrawPreview;
            EditorSceneManager.sceneClosed -= ClosePreview;
        }

        [MenuItem(Menu + "Generate All Exhibitions")]
        static void Generate() => Run((scene, root, prototype, layout) =>
        {
            if (layout.Placed.Count != 22)
                throw new InvalidOperationException("Implantation incomplète. Consultez l’aperçu avant génération.");
            if (scene.isDirty)
                throw new InvalidOperationException("Enregistrez les modifications existantes du musée avant de générer.");
            if (!EditorUtility.DisplayDialog("Générer les 22 expositions",
                    "Appliquer l’implantation calculée à BugattiMuseum et réutiliser Exhibit_01 pour M-01 ?",
                    "Générer", "Annuler"))
                return;

            BackupScene();
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate Bugatti Exhibitions");
            try
            {
                Apply(scene, root, prototype, layout);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Enregistrement de la scène impossible.");
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            ClosePreview(scene);
            SceneView.RepaintAll();
            Debug.Log("[Bugatti Museum] 22 expositions synchronisées et scène enregistrée.");
        });

        [MenuItem(Menu + "Validate Museum Layout")]
        static void Validate() => Run((scene, root, prototype, layout) =>
        {
            var report = Inspect(scene, root, prototype, layout);
            if (report.issues.Any(issue => issue.StartsWith("ERREUR")))
                Debug.LogWarning(Format(report));
            else
                Debug.Log(Format(report));
        });

        [MenuItem(Menu + "Export Museum Report")]
        static void Export() => Run((scene, root, prototype, layout) =>
        {
            var report = Inspect(scene, root, prototype, layout);
            File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
            AssetDatabase.ImportAsset(ReportPath);
            Debug.Log(Format(report) + "\nRapport • " + ReportPath);
        });

        static void Run(Action<Scene, Transform, Transform, MuseumLayout> action)
        {
            try
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode ||
                    AssetDatabase.GUIDToAssetPath(SceneGuid) != ScenePath)
                    throw new InvalidOperationException("Vérifiez le GUID cible et quittez le Play Mode.");
                var scene = SceneManager.GetSceneByPath(ScenePath);
                if (!scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var roots = scene.GetRootGameObjects();
                var level = roots.Single(go => go.name == "_Level");
                var rig = roots.SelectMany(go => go.GetComponentsInChildren<XROrigin>(true)).Single();
                var root = roots.SingleOrDefault(go => go.name == RootName)?.transform;
                var prototype = roots.SingleOrDefault(go => go.name == "Exhibit_01")?.transform;
                if (prototype && (!prototype.Find("Pedestal") || !prototype.Find("PartAnchor") ||
                        prototype.Find("PartAnchor").childCount != 0))
                    throw new InvalidOperationException("Exhibit_01 contient un modèle ou une structure inattendue.");
                var stands = ReadStands();
                var layout = new MuseumLayout(scene, level, rig.transform, root, prototype);
                layout.Place(stands);
                if (layout.Placed.Count != 22)
                {
                    // A compact alternative keeps circulation rules and the vehicle scale.
                    var compactStands = ReadStands();
                    foreach (var stand in compactStands.Where(value => value.Id != "VehicleOverview"))
                    {
                        stand.Footprint *= .86f;
                        stand.Scale *= .86f;
                    }
                    var compact = new MuseumLayout(scene, level, rig.transform, root, prototype);
                    compact.Place(compactStands);
                    if (compact.Placed.Count >= layout.Placed.Count)
                    {
                        compact.Issues.Add("Socles hors véhicule compacts • échelle et emprise réduites de 14 %.");
                        layout = compact;
                    }
                }
                action(scene, root, prototype, layout);
            }
            catch (Exception error)
            {
                Debug.LogError("[Bugatti Museum] " + error.Message);
                Debug.LogException(error);
            }
        }

        static MuseumLayout.Stand[] ReadStands()
        {
            var entries = JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath)).models;
            var ids = Expected;
            if (entries.Length != ids.Length || !entries.Select(item => item.id).ToHashSet().SetEquals(ids))
                throw new InvalidOperationException("Le catalogue doit contenir exactement les 22 identifiants attendus.");
            return ids.Select(id =>
            {
                var item = entries.Single(value => value.id == id);
                if (!item.optimizedPrefab.StartsWith("Assets/Optimized/Prefabs/", StringComparison.Ordinal))
                    throw new InvalidOperationException($"{id} • chemin de prefab optimisé invalide.");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.optimizedPrefab);
                if (!prefab || !prefab.GetComponent<LODGroup>() || !prefab.transform.Find("LOD0"))
                    throw new InvalidOperationException($"{id} • prefab optimisé ou LOD0 manquant.");

                var bounds = ModelBounds(prefab);
                var size = bounds.size;
                var vehicle = id == "VehicleOverview";
                var target = id switch
                {
                    "VehicleOverview" => 3.35f,
                    "V-06" => .72f,
                    "V-01" => 1.15f,
                    "M-01" or "M-02" or "M-17" => .95f,
                    "M-14" or "M-15" => .48f,
                    _ => .76f
                };
                var scale = target / Mathf.Max(size.x, size.y, size.z);
                var width = size.x * scale;
                var depth = size.z * scale;
                var padding = vehicle ? .40f : .22f;
                return new MuseumLayout.Stand
                {
                    Id = id, Title = item.name, Prefab = prefab, Model = bounds, Scale = scale,
                    Zone = vehicle ? Reception : id.StartsWith("M-") ? Mechanical : Automotive,
                    Height = vehicle ? .18f : Mathf.Clamp(.94f - size.y * scale * .33f, .64f, .88f),
                    Footprint = new Vector2(Mathf.Max(.60f, width + padding), Mathf.Max(.60f, depth + padding)),
                    Image = AssetDatabase.LoadAssetAtPath<Texture2D>(item.image),
                    Audio = AssetDatabase.LoadAssetAtPath<AudioClip>(item.audio)
                };
            }).ToArray();
        }

        static Bounds ModelBounds(GameObject prefab)
        {
            var root = prefab.transform;
            var filters = root.Find("LOD0").GetComponentsInChildren<MeshFilter>(true);
            var initialized = false;
            var result = new Bounds();
            foreach (var filter in filters.Where(value => value.sharedMesh))
            {
                var matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var b = filter.sharedMesh.bounds;
                for (var corner = 0; corner < 8; corner++)
                {
                    var cornerSign = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1,
                        (corner & 4) == 0 ? -1 : 1);
                    var point = matrix.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, cornerSign));
                    if (initialized)
                        result.Encapsulate(point);
                    else
                    {
                        initialized = true;
                        result = new Bounds(point, Vector3.zero);
                    }
                }
            }
            if (!initialized || result.size.sqrMagnitude < .0001f)
                throw new InvalidOperationException($"{prefab.name} • bounds LOD0 indisponibles.");
            return result;
        }

        static void Apply(Scene scene, Transform root, Transform prototype, MuseumLayout layout)
        {
            var dark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/New Material 2.mat");
            var blue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/New Material 3.mat");
            if (!dark || !blue)
                throw new InvalidOperationException("Matériaux partagés du socle introuvables.");
            root = root ? root : Create(scene, null, RootName);
            if (root.localScale != Vector3.one || root.rotation != Quaternion.identity)
                throw new InvalidOperationException("Museum_Exhibitions doit conserver rotation et échelle unitaires.");

            var known = root.GetComponentsInChildren<MuseumExhibit>(true).ToDictionary(item => item.id);
            if (known.Keys.Any(id => !Expected.Contains(id)))
                throw new InvalidOperationException("Un identifiant inconnu existe dans Museum_Exhibitions.");
            foreach (var stand in layout.Placed)
            {
                var zone = Ensure(scene, root, stand.Zone);
                if (zone.localScale != Vector3.one || zone.rotation != Quaternion.identity)
                    throw new InvalidOperationException($"{zone.name} doit conserver rotation et échelle unitaires.");
                var name = "Exhibit_" + stand.Id.Replace("-", "");
                var exists = known.TryGetValue(stand.Id, out var marker);
                if (!exists && zone.Find(name))
                    throw new InvalidOperationException($"{name} existe sans marqueur dans {zone.name}.");
                var item = exists ? marker.transform : stand.Id == "M-01" && prototype ? prototype : Create(scene, zone, name);
                if (item.parent != zone)
                    Undo.SetTransformParent(item, zone, "Organiser l’exposition");
                Undo.RecordObjects(new Object[] { item, item.gameObject }, "Placer l’exposition");
                item.name = name;
                item.SetPositionAndRotation(stand.Position, Quaternion.Euler(0f, 90f * stand.QuarterTurn, 0f));
                item.localScale = Vector3.one;

                Cube(scene, item, "Pedestal", new Vector3(0, stand.Height * .5f, 0),
                    new Vector3(stand.Footprint.x, stand.Height, stand.Footprint.y), dark, true);
                Cube(scene, item, "BlueTrim", new Vector3(0, stand.Height - .034f, 0),
                    new Vector3(stand.Footprint.x + .01f, .024f, stand.Footprint.y + .01f), blue, false);
                var anchor = Ensure(scene, item, "PartAnchor");
                SetAnchor(anchor, Vector3.up * (stand.Height + .012f), Quaternion.identity);
                var model = anchor.Find("Model");
                if (!model)
                {
                    if (anchor.childCount != 0)
                        throw new InvalidOperationException($"{stand.Id} • contenu inattendu sous PartAnchor.");
                    var instance = PrefabUtility.InstantiatePrefab(stand.Prefab, scene) as GameObject;
                    if (!instance)
                        throw new InvalidOperationException($"{stand.Id} • échec d’instanciation du prefab.");
                    Undo.RegisterCreatedObjectUndo(instance, "Instancier le modèle optimisé");
                    model = instance.transform;
                    Undo.SetTransformParent(model, anchor, "Associer le modèle");
                    Undo.RecordObject(instance, "Nommer le modèle");
                    instance.name = "Model";
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                }
                if (PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject) != stand.Prefab)
                    throw new InvalidOperationException($"{stand.Id} • Model ne référence pas le prefab optimisé attendu.");
                SetAnchor(model, -new Vector3(stand.Model.center.x, stand.Model.min.y, stand.Model.center.z) * stand.Scale,
                    Quaternion.identity, Vector3.one * stand.Scale);
                var facing = item.InverseTransformPoint(stand.Approach);
                facing.y = 0;
                var facingRotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
                var info = Ensure(scene, item, "InfoPanelAnchor");
                SetAnchor(info, new Vector3(0, Mathf.Max(1.10f, stand.Height + .18f), 0) +
                    facing.normalized * Mathf.Min(stand.Footprint.x, stand.Footprint.y) * .55f, facingRotation);
                var interaction = Ensure(scene, item, "InteractionAnchor");
                SetAnchor(interaction, anchor.localPosition, facingRotation);
                var audio = Ensure(scene, item, "AudioAnchor");
                SetAnchor(audio, new Vector3(0, stand.Height, 0), Quaternion.identity);
                if (!marker)
                    marker = Undo.AddComponent<MuseumExhibit>(item.gameObject);
                Undo.RecordObject(marker, "Renseigner l’exposition");
                marker.id = stand.Id;
                marker.displayName = stand.Title;
                marker.partAnchor = anchor;
                marker.infoPanelAnchor = info;
                marker.interactionAnchor = interaction;
                marker.audioAnchor = audio;
                marker.informationImage = stand.Image;
                marker.narration = stand.Id == "M-13" ? null : stand.Audio;
                marker.approach = stand.Approach;
            }
            if (root.GetComponentsInChildren<MuseumExhibit>(true).Length != 22)
                throw new InvalidOperationException("Le nombre d’expositions générées diffère de 22.");
            EditorSceneManager.MarkSceneDirty(scene);
        }

        static void Cube(Scene scene, Transform parent, string name, Vector3 position, Vector3 scale,
            Material material, bool collision)
        {
            var cube = parent.Find(name);
            if (!cube)
            {
                var active = SceneManager.GetActiveScene();
                SceneManager.SetActiveScene(scene);
                GameObject go;
                try { go = GameObject.CreatePrimitive(PrimitiveType.Cube); }
                finally { if (active.isLoaded) SceneManager.SetActiveScene(active); }
                go.name = name;
                Undo.RegisterCreatedObjectUndo(go, "Créer le socle");
                cube = go.transform;
                Undo.SetTransformParent(cube, parent, "Associer le socle");
            }
            SetAnchor(cube, position, Quaternion.identity, scale);
            var renderer = cube.GetComponent<MeshRenderer>();
            var collider = cube.GetComponent<BoxCollider>();
            if (!renderer || !collider)
                throw new InvalidOperationException($"{parent.name}/{name} • cube ou BoxCollider manquant.");
            Undo.RecordObjects(new Object[] { renderer, collider }, "Configurer le socle");
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            collider.enabled = collision;
            collider.isTrigger = false;
        }

        static void SetAnchor(Transform anchor, Vector3 position, Quaternion rotation, Vector3? scale = null)
        {
            Undo.RecordObject(anchor, "Configurer l’ancre");
            anchor.SetLocalPositionAndRotation(position, rotation);
            anchor.localScale = scale ?? Vector3.one;
            if (PrefabUtility.IsPartOfPrefabInstance(anchor))
                PrefabUtility.RecordPrefabInstancePropertyModifications(anchor);
        }

        static Transform Ensure(Scene scene, Transform parent, string name) =>
            parent.Find(name) ?? Create(scene, parent, name);

        static Transform Create(Scene scene, Transform parent, string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            Undo.RegisterCreatedObjectUndo(go, "Créer " + name);
            if (parent)
                Undo.SetTransformParent(go.transform, parent, "Organiser " + name);
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return go.transform;
        }

        static Report Inspect(Scene scene, Transform root, Transform prototype, MuseumLayout layout)
        {
            var items = root ? root.GetComponentsInChildren<MuseumExhibit>(true) : Array.Empty<MuseumExhibit>();
            var issues = new List<string>(layout.Issues);
            if (items.Length != 22 || !items.Select(item => item.id).ToHashSet().SetEquals(Expected))
                issues.Add($"ERREUR • {items.Length} expositions trouvées, 22 identifiants uniques attendus.");
            if (prototype)
                issues.Add("ERREUR • Exhibit_01 attend sa réutilisation.");
            foreach (var item in items)
            {
                var plan = layout.Placed.FirstOrDefault(stand => stand.Id == item.id);
                var model = item.partAnchor ? item.partAnchor.Find("Model") : null;
                var pedestal = item.transform.Find("Pedestal");
                if (!model || !item.infoPanelAnchor || !item.interactionAnchor || !item.audioAnchor ||
                    !pedestal || !pedestal.TryGetComponent<BoxCollider>(out var box) || !box.enabled || box.isTrigger)
                    issues.Add($"ERREUR • {item.id}: modèle, ancres ou collider incomplets.");
                if (plan == null || !model || PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject) != plan.Prefab ||
                    item.transform.parent.name != plan.Zone ||
                    Vector3.Distance(item.transform.position, plan.Position) > .025f ||
                    Quaternion.Angle(item.transform.rotation, Quaternion.Euler(0, 90 * plan.QuarterTurn, 0)) > 1f ||
                    Vector3.Distance(model.localScale, Vector3.one * plan.Scale) > plan.Scale * .02f)
                    issues.Add($"ERREUR • {item.id}: instance, position, orientation ou échelle différente du plan contrôlé.");
                if (!item.informationImage || !item.narration)
                    issues.Add($"MÉDIA • {item.id}: image ou narration à compléter. M-13 attend son audio dédié.");
            }

            return new Report
            {
                scene = scene.path, planned = layout.Placed.Count, generated = items.Length,
                walkableCells = layout.ReachableCount, floorBounds = layout.Footprint.size,
                issues = issues.ToArray(), exhibits = layout.Placed.Select(s => new Record
                {
                    id = s.Id, zone = s.Zone, prefab = AssetDatabase.GetAssetPath(s.Prefab),
                    position = s.Position, approach = s.Approach, modelSize = s.Model.size * s.Scale,
                    pedestal = s.Size, scale = s.Scale, height = s.Height, yaw = s.QuarterTurn * 90f,
                    headroom = float.IsInfinity(s.Headroom) ? 0f : s.Headroom
                }).ToArray()
            };
        }

        static string Format(Report report) => $"[Bugatti Museum] {report.generated}/22 expositions, " +
            $"{report.planned} emplacements calculés\n" + string.Join("\n", report.issues) + "\n" +
            string.Join("\n", report.exhibits.Select(s => $"{s.id} • {s.zone} • {s.position:F2} • {s.modelSize:F2} m"));

        static void Print(MuseumLayout layout) => Debug.Log($"[Bugatti Museum] Plan {layout.Placed.Count}/22\n" +
            string.Join("\n", layout.Issues) + "\n" + string.Join("\n", layout.Placed.Select(s =>
                $"{s.Id} • {s.Zone} • {s.Position:F2} • socle {s.Size:F2} m • approche {s.Approach:F2}")));

        static void BackupScene()
        {
            var folder = Path.Combine("Backups", "MuseumLayout-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(folder);
            File.Copy(ScenePath, Path.Combine(folder, "BugattiMuseum.unity"));
            File.Copy(ScenePath + ".meta", Path.Combine(folder, "BugattiMuseum.unity.meta"));
        }

        static void DrawPreview(SceneView view)
        {
            if (preview == null)
                return;
            Handles.color = new Color(.25f, .83f, .65f, .45f);
            foreach (var (key, point) in preview.Grid)
                if (preview.IsCirculation(key))
                    Handles.DotHandleCap(0, point + Vector3.up * .025f, Quaternion.identity, .055f, EventType.Repaint);
            foreach (var stand in preview.Placed)
            {
                Handles.color = stand.Zone == Reception ? Color.cyan : stand.Zone == Mechanical ?
                    new Color(1, .67f, .25f) : new Color(.55f, .65f, 1f);
                var center = stand.Position + Vector3.up * (stand.Height * .5f);
                Handles.DrawWireCube(center, new Vector3(stand.Size.x, stand.Height, stand.Size.y));
                Handles.DrawDottedLine(stand.Position + Vector3.up * .04f, stand.Approach + Vector3.up * .04f, 4f);
                Handles.Label(center + Vector3.up * (stand.Height * .5f + .15f), stand.Id);
            }
        }
    }
}


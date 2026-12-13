using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Bugatti.Optimization
{
    internal static class BugattiOptimizedAssets
    {
        const string DirectoryPath = "Assets/Optimized/";
        const string CatalogPath = DirectoryPath + "Reports/ExhibitCatalog.json";

        [Serializable]
        internal sealed class Catalog
        {
            public Entry[] models = Array.Empty<Entry>();
        }

        [Serializable]
        internal sealed class Entry
        {
            public string id = "";
            public string source = "";
            public string optimizedModel = "";
            public string optimizedPrefab = "";
            public string fingerprint = "";
            public string status = "";
            public TextureVariant[] textureVariants = Array.Empty<TextureVariant>();
            public Variant[] variants = Array.Empty<Variant>();
        }

        [Serializable]
        internal sealed class Variant
        {
            public string path = "";
            public int lod = 0;
            public int triangles = 0;
        }

        [Serializable]
        internal sealed class TextureVariant
        {
            public string path = "";
            public int maxSize = 0;
            public bool srgb = false;
            public bool normal = false;
            public int wrapU = 0;
            public int wrapV = 0;
            public int mag = 0;
            public int minFilter = 0;
        }

        [Serializable]
        sealed class Receipt
        {
            public string fingerprint;
        }

        [Serializable]
        sealed class Measurements
        {
            public List<Measurement> models = new();
        }

        [Serializable]
        sealed class Measurement
        {
            public string id;
            public int sourceTriangles;
            public int sourceVertices;
            public int sourceSubmeshes;
            public int sourceMaterials;
            public bool sourceLoaded;
            public int optimizedTriangles;
            public int optimizedVertices;
            public int optimizedSubmeshes;
            public int optimizedMaterials;
            public bool optimizedLoaded;
            public Vector3 sourceSize;
            public Vector3 optimizedSize;
            public bool uv0;
            public bool normals;
            public bool prefabValid;
        }

        internal static Catalog ReadCatalog()
        {
            if (!File.Exists(CatalogPath))
                return new Catalog();
            return JsonUtility.FromJson<Catalog>(File.ReadAllText(CatalogPath)) ?? new Catalog();
        }

        internal static void Generate(string id)
        {
            var entries = ReadCatalog().models.Where(entry => Ready(entry) && (id == null || entry.id == id)).ToArray();
            if (entries.Length == 0)
            {
                Debug.LogWarning("[Bugatti Optimization] Aucun résultat géométrique à convertir en prefab.");
                return;
            }

            var active = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                for (var i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    if (EditorUtility.DisplayCancelableProgressBar("Bugatti Optimization", $"Prefab {entry.id}",
                            (float)i / entries.Length))
                        break;
                    try { GeneratePrefab(entry, scene); }
                    catch (Exception error) { Debug.LogError($"[Bugatti Optimization] {entry.id} • {error.Message}"); }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.CloseScene(scene, true);
                if (active.isLoaded)
                    SceneManager.SetActiveScene(active);
                AssetDatabase.Refresh();
            }
        }

        static bool Ready(Entry entry) => !string.IsNullOrEmpty(entry.fingerprint) &&
            !string.IsNullOrEmpty(entry.optimizedModel) && entry.variants.Length > 0 &&
            entry.status != "Résultat à régénérer" && entry.status != "Erreur de traitement" &&
            entry.variants.All(variant => variant.path.StartsWith(DirectoryPath, StringComparison.Ordinal) &&
                File.Exists(variant.path));

        static void GeneratePrefab(Entry entry, Scene scene)
        {
            if (entry.id == "M-04" && File.Exists(DirectoryPath + "Prefabs/M-04.prefab"))
            {
                Debug.Log("[Bugatti Optimization] M-04 : prefab pilote validé, conservé.");
                return;
            }

            var importChanged = false;
            foreach (var texture in entry.textureVariants)
                importChanged |= ConfigureTexture(texture);

            var prefabPath = DirectoryPath + $"Prefabs/{entry.id}.prefab";
            var receiptPath = ReceiptPath(entry);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!importChanged && File.Exists(receiptPath) && prefab != null &&
                JsonUtility.FromJson<Receipt>(File.ReadAllText(receiptPath)).fingerprint == entry.fingerprint &&
                ValidatePrefab(entry, prefab, false))
            {
                Debug.Log($"[Bugatti Optimization] {entry.id} • prefab déjà à jour.");
                return;
            }

            var derivatives = new List<GameObject>();
            foreach (var variant in entry.variants.OrderBy(variant => variant.lod))
            {
                AssetDatabase.ImportAsset(variant.path, ImportAssetOptions.ForceSynchronousImport |
                    (importChanged ? ImportAssetOptions.ForceUpdate : ImportAssetOptions.Default));
                var derivative = AssetDatabase.LoadAssetAtPath<GameObject>(variant.path);
                if (derivative == null)
                    throw new InvalidOperationException($"Objet importé introuvable • {variant.path}");
                derivatives.Add(derivative);
            }

            var root = new GameObject(entry.id);
            try
            {
                var levels = new List<LOD>();
                var baseline = Array.Empty<MeshRenderer>();
                Transform baselineRoot = null;
                for (var index = 0; index < derivatives.Count; index++)
                {
                    var instance = PrefabUtility.InstantiatePrefab(derivatives[index], scene) as GameObject;
                    if (instance == null)
                        throw new InvalidOperationException("glTFast n’a pas produit un prefab instanciable.");
                    instance.transform.SetParent(root.transform, false);
                    instance.name = "LOD" + index;
                    var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                    if (renderers.Length == 0 || renderers.Any(renderer =>
                        !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null))
                        throw new InvalidOperationException("MeshRenderer ou MeshFilter incomplet.");

                    if (index == 0)
                    {
                        baseline = renderers;
                        baselineRoot = instance.transform;
                    }
                    else
                        ShareMaterials(baselineRoot, baseline, instance.transform, renderers);

                    // The final LOD stays visible for small projected sizes.
                    var height = index == derivatives.Count - 1 ? 0f : index == 0 ? .26f : .08f;
                    levels.Add(new LOD(height, renderers));
                    foreach (var renderer in renderers)
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                }

                if (levels.Count > 1)
                {
                    var group = root.AddComponent<LODGroup>();
                    group.fadeMode = LODFadeMode.None;
                    group.SetLODs(levels.ToArray());
                    group.RecalculateBounds();
                }

                var box = root.AddComponent<BoxCollider>();
                var bounds = BoundsOf(baseline.Select(renderer => renderer.GetComponent<MeshFilter>()), root.transform);
                box.center = bounds.center;
                box.size = Vector3.Max(bounds.size, new Vector3(.001f, .001f, .001f));
                if (!ValidatePrefab(entry, root, true))
                    throw new InvalidOperationException("La validation du prefab temporaire a échoué.");
                var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out var success);
                if (!success || saved == null)
                    throw new InvalidOperationException("Impossible d’enregistrer le prefab.");
                WriteIfChanged(receiptPath, JsonUtility.ToJson(new Receipt { fingerprint = entry.fingerprint }, true));
                Debug.Log($"[Bugatti Optimization] {entry.id} • prefab créé, {levels.Count} niveau(x), BoxCollider ajusté.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // A renderer can be on the LOD root itself. Sibling indices relative to
        // that root remain stable across the GLBs, including duplicate node names.
        static string RendererPath(Transform root, MeshRenderer renderer)
        {
            var indices = new Stack<int>();
            for (var node = renderer.transform; node != root; node = node.parent)
                indices.Push(node.GetSiblingIndex());
            return indices.Count == 0 ? "root" : string.Join("/", indices);
        }

        static void ShareMaterials(Transform sourceRoot, MeshRenderer[] source,
            Transform targetRoot, MeshRenderer[] target)
        {
            if (source.Length != target.Length)
                throw new InvalidOperationException("La hiérarchie des LOD ne correspond pas au LOD0.");
            var byPath = source.ToDictionary(renderer => RendererPath(sourceRoot, renderer));
            foreach (var renderer in target)
            {
                var path = RendererPath(targetRoot, renderer);
                if (!byPath.TryGetValue(path, out var original))
                    throw new InvalidOperationException($"{targetRoot.name}/{path} • renderer sans équivalent dans le LOD0.");

                var shared = original.sharedMaterials;
                var imported = renderer.sharedMaterials;
                if (shared.Length != imported.Length ||
                    shared.Length != original.GetComponent<MeshFilter>().sharedMesh.subMeshCount ||
                    imported.Length != renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount)
                    throw new InvalidOperationException($"{targetRoot.name}/{path} • emplacements ou sous-maillages incompatibles.");

                for (var slot = 0; slot < shared.Length; slot++)
                    if (!SameMaterialContent(shared[slot], imported[slot]))
                        throw new InvalidOperationException(
                            $"{targetRoot.name}/{path} • matériau différent du LOD0 à l’emplacement {slot} " +
                            $"({imported[slot]?.name} / {shared[slot]?.name}).");

                renderer.sharedMaterials = shared;
            }
        }

        static bool SameMaterialContent(Material a, Material b)
        {
            if (a == null || b == null)
                return false;
            if (a == b)
                return true;
            var shader = a.shader;
            if (shader == null || shader != b.shader || a.renderQueue != b.renderQueue ||
                a.doubleSidedGI != b.doubleSidedGI ||
                !new HashSet<string>(a.shaderKeywords).SetEquals(b.shaderKeywords))
                return false;

            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                var id = shader.GetPropertyNameId(i);
                var equal = shader.GetPropertyType(i) switch
                {
                    ShaderPropertyType.Texture => a.GetTexture(id) == b.GetTexture(id) &&
                        a.GetTextureOffset(id) == b.GetTextureOffset(id) &&
                        a.GetTextureScale(id) == b.GetTextureScale(id),
                    ShaderPropertyType.Color => a.GetColor(id).Equals(b.GetColor(id)),
                    ShaderPropertyType.Vector => a.GetVector(id).Equals(b.GetVector(id)),
                    ShaderPropertyType.Int => a.GetInteger(id) == b.GetInteger(id),
                    ShaderPropertyType.Float or ShaderPropertyType.Range => a.GetFloat(id).Equals(b.GetFloat(id)),
                    _ => false,
                };
                if (!equal)
                    return false;
            }
            return true;
        }

        static bool ConfigureTexture(TextureVariant variant)
        {
            if (!variant.path.StartsWith(DirectoryPath + "Textures/", StringComparison.Ordinal))
                throw new InvalidOperationException($"Texture dérivée hors dossier attendu • {variant.path}");
            var importer = AssetImporter.GetAtPath(variant.path) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"Texture dérivée non importée • {variant.path}");

            var normal = variant.normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            var wrapU = Wrap(variant.wrapU);
            var wrapV = Wrap(variant.wrapV);
            var filter = variant.mag == 9728 ? FilterMode.Point :
                variant.minFilter is 9986 or 9987 ? FilterMode.Trilinear : FilterMode.Bilinear;
            var platform = importer.GetPlatformTextureSettings("Android");
            var compression = variant.normal ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            var mipmaps = variant.minFilter is not (9728 or 9729);
            if (importer.textureType == normal && importer.sRGBTexture == variant.srgb &&
                importer.maxTextureSize == variant.maxSize && importer.mipmapEnabled == mipmaps &&
                !importer.isReadable && importer.npotScale == TextureImporterNPOTScale.None &&
                importer.wrapModeU == wrapU && importer.wrapModeV == wrapV && importer.filterMode == filter &&
                platform.overridden && platform.maxTextureSize == variant.maxSize && platform.format == compression)
                return false;

            importer.textureType = normal;
            importer.sRGBTexture = variant.srgb;
            importer.maxTextureSize = variant.maxSize;
            importer.mipmapEnabled = mipmaps;
            importer.isReadable = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapModeU = wrapU;
            importer.wrapModeV = wrapV;
            importer.filterMode = filter;
            platform.name = "Android";
            platform.overridden = true;
            platform.maxTextureSize = variant.maxSize;
            platform.format = compression;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
            return true;
        }

        static TextureWrapMode Wrap(int value) => value == 33071 ? TextureWrapMode.Clamp :
            value == 33648 ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;

        internal static bool ValidatePilot(Entry entry)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DirectoryPath + $"Prefabs/{entry.id}.prefab");
            var receipt = ReceiptPath(entry);
            return prefab != null && File.Exists(receipt) &&
                JsonUtility.FromJson<Receipt>(File.ReadAllText(receipt)).fingerprint == entry.fingerprint &&
                ValidatePrefab(entry, prefab, true);
        }

        static string ReceiptPath(Entry entry) => DirectoryPath + $"Reports/Results/{entry.id}-prefab.json";

        static bool ValidatePrefab(Entry entry, GameObject prefab, bool log)
        {
            var hasBounds = prefab.TryGetComponent<BoxCollider>(out var collider) &&
                !collider.isTrigger && collider.size.x > 0 && collider.size.y > 0 && collider.size.z > 0;
            var sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(entry.source);
            var sourceMeshes = sourceAsset != null ? sourceAsset.GetComponentsInChildren<MeshFilter>(true)
                : Array.Empty<MeshFilter>();
            var group = prefab.GetComponent<LODGroup>();
            var valid = hasBounds && (entry.variants.Length > 1 ? group != null &&
                group.GetLODs().Length == entry.variants.Length : group == null);
            Dictionary<string, MeshRenderer> baseline = null;
            for (var i = 0; i < entry.variants.Length; i++)
            {
                var visual = prefab.transform.Find("LOD" + i);
                if (visual == null)
                {
                    valid = false;
                    continue;
                }
                var meshes = visual.GetComponentsInChildren<MeshFilter>(true);
                var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(entry.variants[i].path);
                var originals = asset != null ? asset.GetComponentsInChildren<MeshFilter>(true) : Array.Empty<MeshFilter>();
                var linked = meshes.Length > 0 && meshes.Length == originals.Length &&
                    meshes.Select(mesh => mesh.sharedMesh).SequenceEqual(originals.Select(mesh => mesh.sharedMesh));
                var validMaterials = renderers.Length > 0 && renderers.All(renderer =>
                    renderer.sharedMaterials.Length > 0 && renderer.sharedMaterials.All(material =>
                        material != null && material.shader != null && material.shader.name != "Hidden/InternalErrorShader"));
                if (i == 0)
                    baseline = renderers.ToDictionary(renderer => RendererPath(visual, renderer));
                else
                    validMaterials &= baseline != null && baseline.Count == renderers.Length &&
                        renderers.All(renderer => baseline.TryGetValue(RendererPath(visual, renderer), out var original) &&
                            renderer.sharedMaterials.SequenceEqual(original.sharedMaterials));
                var faces = CountTriangles(meshes);
                var attributesPreserved = sourceMeshes.Length > 0 && sourceMeshes.Length == meshes.Length &&
                    sourceMeshes.Zip(meshes, (before, after) => SameAttributeLayout(before.sharedMesh, after.sharedMesh))
                        .All(same => same);
                if (!linked || !validMaterials || !attributesPreserved || faces != entry.variants[i].triangles)
                    valid = false;
            }
            if (log)
            {
                if (valid)
                    Debug.Log($"[Bugatti Optimization] {entry.id} • géométrie, matériaux, LOD et collider vérifiés dans Unity.");
                else
                    Debug.LogWarning($"[Bugatti Optimization] {entry.id} • incohérence de prefab, géométrie ou matériaux.");
            }
            return valid;
        }

        static bool SameAttributeLayout(Mesh before, Mesh after)
        {
            if (before == null || after == null)
                return false;
            return before.HasVertexAttribute(VertexAttribute.Normal) ==
                    after.HasVertexAttribute(VertexAttribute.Normal) &&
                before.HasVertexAttribute(VertexAttribute.TexCoord0) ==
                    after.HasVertexAttribute(VertexAttribute.TexCoord0);
        }

        internal static void Measure(bool includeOptimized)
        {
            var report = new Measurements();
            var catalog = ReadCatalog().models;
            var reportPath = DirectoryPath + "Reports/UnityImportAudit.json";
            var previous = File.Exists(reportPath) ? JsonUtility.FromJson<Measurements>(File.ReadAllText(reportPath))
                : new Measurements();
            try
            {
                for (var i = 0; i < catalog.Length; i++)
                {
                    var entry = catalog[i];
                    if (EditorUtility.DisplayCancelableProgressBar("Bugatti Optimization", $"Mesures Unity {entry.id}",
                            (float)i / catalog.Length))
                        break;
                    var row = previous.models.FirstOrDefault(item => item.id == entry.id) ?? new Measurement { id = entry.id };
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(entry.source);
                    row.sourceLoaded = source != null;
                    if (source != null)
                    {
                        var meshes = source.GetComponentsInChildren<MeshFilter>(true);
                        row.sourceTriangles = CountTriangles(meshes);
                        row.sourceVertices = CountVertices(meshes);
                        row.sourceSubmeshes = CountSubmeshes(meshes);
                        row.sourceMaterials = CountMaterials(source);
                        row.sourceSize = BoundsOf(meshes, source.transform).size;
                    }
                    if (includeOptimized && Ready(entry))
                    {
                        var optimized = AssetDatabase.LoadAssetAtPath<GameObject>(entry.optimizedModel);
                        row.optimizedLoaded = optimized != null;
                        if (optimized != null)
                        {
                            var meshes = optimized.GetComponentsInChildren<MeshFilter>(true);
                            row.optimizedTriangles = CountTriangles(meshes);
                            row.optimizedVertices = CountVertices(meshes);
                            row.optimizedSubmeshes = CountSubmeshes(meshes);
                            row.optimizedMaterials = CountMaterials(optimized);
                            row.optimizedSize = BoundsOf(meshes, optimized.transform).size;
                            row.uv0 = meshes.All(filter => filter.sharedMesh != null &&
                                filter.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord0));
                            row.normals = meshes.All(filter => filter.sharedMesh != null &&
                                filter.sharedMesh.HasVertexAttribute(VertexAttribute.Normal));
                        }
                        row.prefabValid = ValidatePilot(entry);
                        if (row.sourceMaterials != row.optimizedMaterials ||
                            (row.sourceSize - row.optimizedSize).magnitude > Mathf.Max(.001f, row.sourceSize.magnitude * .02f))
                            Debug.LogWarning($"[Bugatti Optimization] {entry.id} • vérifiez UV0, normales, matériaux et dimensions importées.");
                        Debug.Log($"[Bugatti Optimization] {entry.id} Unity • {row.sourceTriangles:N0} → " +
                            $"{row.optimizedTriangles:N0} triangles • {row.sourceSize:F3} → {row.optimizedSize:F3} m.");
                    }
                    report.models.Add(row);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                report.models.AddRange(previous.models.Where(row => report.models.All(item => item.id != row.id)));
                WriteIfChanged(reportPath, JsonUtility.ToJson(report, true));
            }
        }

        static void WriteIfChanged(string path, string data)
        {
            if (!File.Exists(path) || File.ReadAllText(path) != data)
                File.WriteAllText(path, data);
        }

        static int CountTriangles(IEnumerable<MeshFilter> meshes)
        {
            var count = 0;
            foreach (var filter in meshes)
            {
                var mesh = filter.sharedMesh;
                if (mesh == null)
                    continue;
                for (var i = 0; i < mesh.subMeshCount; i++)
                    if (mesh.GetTopology(i) == MeshTopology.Triangles)
                        count += (int)mesh.GetIndexCount(i) / 3;
            }
            return count;
        }

        static int CountVertices(IEnumerable<MeshFilter> meshes) => meshes.Sum(filter =>
            filter.sharedMesh != null ? filter.sharedMesh.vertexCount : 0);

        static int CountSubmeshes(IEnumerable<MeshFilter> meshes) => meshes.Sum(filter =>
            filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 0);

        static int CountMaterials(GameObject model) => model.GetComponentsInChildren<MeshRenderer>(true)
            .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct().Count();

        static Bounds BoundsOf(IEnumerable<MeshFilter> meshes, Transform root)
        {
            var bounds = new Bounds();
            var initialized = false;
            foreach (var mesh in meshes)
            {
                if (mesh.sharedMesh == null)
                    continue;
                var local = mesh.sharedMesh.bounds;
                var toRoot = root.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                for (var i = 0; i < 8; i++)
                {
                    var signs = new Vector3((i & 1) == 0 ? -1 : 1,
                        (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    var point = toRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, signs));
                    if (initialized)
                        bounds.Encapsulate(point);
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        initialized = true;
                    }
                }
            }
            return bounds;
        }
    }
}


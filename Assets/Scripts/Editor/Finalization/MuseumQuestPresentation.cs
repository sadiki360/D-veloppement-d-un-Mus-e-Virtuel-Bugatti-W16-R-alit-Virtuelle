using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumQuestPresentation
    {
        internal const string MobilePipeline = "Assets/Settings/Mobile_RPAsset.asset";
        internal const string MobileRenderer = "Assets/Settings/Mobile_Renderer.asset";
        internal const string Narration = "Assets/Museum/AudioGenerated/M-13_Radiateur_VoixSynthetique.wav";

        internal static void Decorate(MuseumFinalization.Context context)
        {
            var exhibits = context.Exhibits;
            var vehicle = exhibits.Single(item => item.id == "VehicleOverview");
            var controls = context.Components<NearFarInteractor>().Select(interactor =>
                interactor.uiPressInput.inputActionReferencePerformed?.action).ToArray();
            if (controls.Length < 2 || controls.Any(action => action == null || !action.bindings.Any(binding =>
                binding.effectivePath?.IndexOf("TriggerButton", StringComparison.OrdinalIgnoreCase) >= 0)))
                throw new InvalidOperationException("La gâchette de l’UI XR doit être confirmée sur les Near/Far.");
            var root = context.Scene.GetRootGameObjects().SingleOrDefault(go => go.name == "Museum_FinalPresentation")?.transform ??
                MuseumPhasesEditor.Child(context.Scene, null, "Museum_FinalPresentation");

            var mechanical = exhibits.Where(item => item.id.StartsWith("M-")).OrderBy(item =>
                (item.approach - vehicle.approach).sqrMagnitude).First();
            var automotive = exhibits.Where(item => item.id.StartsWith("V-")).OrderBy(item =>
                (item.approach - vehicle.approach).sqrMagnitude).First();
            Sign(context, root, "Reception", vehicle, "BUGATTI W16 — VIRTUAL MUSEUM",
                "22 expositions : moteur W16, transmission et systèmes du véhicule.\n" +
                "M-01 à M-17 : galerie mécanique   •   V-01 à V-08 : galerie automobile (4 pièces)\n" +
                "Stick gauche : se d?placer. Stick droit latéral : tourner.\n" +
                "Stick droit vers l’avant, puis relâcher : se téléporter.\n" +
                "Grip : saisir. Gâchette : consulter une étiquette ou utiliser un bouton.", 1.20f, .50f);
            Sign(context, root, "Mechanical", mechanical, "W16 ENGINE — MECHANICAL GALLERY",
                "M-01 à M-17   •   Admission, combustion, refroidissement et transmission", 1.10f, .24f);
            Sign(context, root, "Automotive", automotive, "VEHICLE SYSTEMS — AUTOMOTIVE GALLERY",
                "V-01, V-06, V-07 et V-08   •   Essieu, roue, siège et tableau de bord", 1.10f, .24f);
            foreach (var exhibit in exhibits)
            {
                var trim = exhibit.transform.Find("BlueTrim");
                if (trim && trim.TryGetComponent<MeshRenderer>(out var renderer))
                    MuseumPhasesEditor.Edit(renderer, () =>
                        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off);
            }
        }

        static void Sign(MuseumFinalization.Context context, Transform root, string key, MuseumExhibit exhibit,
            string title, string body, float width, float height)
        {
            var anchor = exhibit.infoPanelAnchor;
            var panelPose = anchor.Find("DetailPanelPose");
            var current = root.Find(key);
            var physics = context.Scene.GetPhysicsScene();
            Physics.SyncTransforms();
            var hits = new Collider[40];
            var positions = new[]
            {
                new Vector3(.88f,.52f,.06f), new Vector3(-.88f,.52f,.06f),
                new Vector3(0, .91f, .04f), new Vector3(.80f,.59f,.34f), new Vector3(-.80f,.59f,.34f)
            };
            var point = Vector3.zero;
            var found = false;
            foreach (var position in positions)
            {
                point = anchor.TransformPoint(position);
                if (panelPose && Vector3.Distance(panelPose.position, point) < (width + .80f) * .5f &&
                    Mathf.Abs(panelPose.position.y - point.y) < (height + .51f) * .5f)
                    continue;
                if (root.Cast<Transform>().Any(other => other != current &&
                    Vector3.Distance(other.position, point) < (width + 1.1f) * .47f))
                    continue;
                var count = physics.OverlapBox(point, new Vector3(width * .5f, height * .5f, .065f), hits,
                    anchor.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count == hits.Length || hits.Take(count).Any(hit => hit.gameObject.scene == context.Scene))
                    continue;
                found = true;
                break;
            }
            if (!found)
            {
                context.Warnings.Add("Signalétique " + key + " • aucun emplacement dégagé près de " + exhibit.id);
                return;
            }
            if (!current)
            {
                var go = new GameObject(key, typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(go, context.Scene);
                Undo.RegisterCreatedObjectUndo(go, "Créer la signalétique");
                Undo.SetTransformParent(go.transform, root, "Ranger la signalétique");
                current = go.transform;
                var canvas = Undo.AddComponent<Canvas>(go);
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = context.Camera;
                var pixels = new Vector2(width, height) * 1000f;
                ((RectTransform)current).sizeDelta = pixels;
                current.localScale = Vector3.one * .001f;
                var image = Undo.AddComponent<Image>(go);
                image.color = new Color(.045f, .073f, .13f);
                image.raycastTarget = false;
                Label(current, "Title", title, 50, FontStyle.Bold, .68f, .96f, new Color(.89f,.94f,1));
                Label(current, "Body", body, key == "Reception" ? 36 : 33, FontStyle.Normal, .08f, .65f,
                    new Color(.73f,.83f,.96f));
                var accent = ChildRect(current, "BlueAccent", 0, .045f);
                var bar = Undo.AddComponent<Image>(accent.gameObject);
                bar.color = new Color(.055f,.34f,.81f);
                bar.raycastTarget = false;
            }
            var rotation = anchor.rotation * Quaternion.Euler(0, 180, 0);
            MuseumPhasesEditor.Edit(current, () => current.SetPositionAndRotation(point, rotation));
        }

        static RectTransform ChildRect(Transform parent, string name, float bottom, float top)
        {
            var go = new GameObject(name, typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(go, parent.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Créer un élément de signalétique");
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(.05f,bottom);
            rect.anchorMax = new Vector2(.95f,top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        static void Label(Transform parent, string name, string value, int size, FontStyle style,
            float bottom, float top, Color color)
        {
            var text = Undo.AddComponent<Text>(ChildRect(parent, name, bottom, top).gameObject);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 28;
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
            text.text = value;
        }

        internal static void Optimize(MuseumFinalization.Context context)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(MobilePipeline);
            var renderer = AssetDatabase.LoadMainAssetAtPath(MobileRenderer);
            if (!pipeline || !renderer || new SerializedObject(renderer).FindProperty("m_RenderingMode")?.intValue != 0)
                throw new InvalidOperationException("Pipeline mobile Forward attendu avant optimisation.");
            var pipelineData = new SerializedObject(pipeline);
            var fields = new[] { "m_RenderScale", "m_MSAA", "m_SupportsHDR", "m_AdditionalLightShadowsSupported",
                "m_ShadowDistance", "m_RequireDepthTexture", "m_RequireOpaqueTexture" };
            if (fields.Any(field => pipelineData.FindProperty(field) == null))
                throw new InvalidOperationException("Schéma de l’asset URP mobile inattendu.");
            MuseumFinalization.Backup(MobilePipeline);
            pipelineData.FindProperty(fields[0]).floatValue = .90f;
            pipelineData.FindProperty(fields[1]).intValue = 2;
            pipelineData.FindProperty(fields[2]).boolValue = false;
            pipelineData.FindProperty(fields[3]).boolValue = false;
            pipelineData.FindProperty(fields[4]).floatValue = 25f;
            pipelineData.FindProperty(fields[5]).boolValue = false;
            pipelineData.FindProperty(fields[6]).boolValue = false;
            pipelineData.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(pipeline);

            foreach (var light in context.Components<Light>().Where(light => light.type != LightType.Directional &&
                light.lightmapBakeType != LightmapBakeType.Baked && light.shadows != LightShadows.None))
            {
                context.Warnings.Add("Ombres ponctuelles désactivées • " + MuseumFinalization.Hierarchy(light.transform));
                MuseumPhasesEditor.Edit(light, () => light.shadows = LightShadows.None);
            }

            var catalog = context.Catalog;
            var radiator = catalog.exhibits.Single(entry => entry.id == "M-13");
            var generated = AssetDatabase.LoadAssetAtPath<AudioClip>(Narration);
            if (!radiator.audio && generated && generated.length > 10f)
            {
                MuseumFinalization.Backup(AssetDatabase.GetAssetPath(catalog));
                MuseumPhasesEditor.Edit(catalog, () => radiator.audio = generated);
                var stand = context.Exhibits.Single(item => item.id == "M-13");
                MuseumPhasesEditor.Edit(stand, () => stand.narration = generated);
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssetIfDirty(catalog);
            }
            foreach (var clip in catalog.exhibits.Select(item => item.audio).Where(clip => clip).Distinct())
            {
                var path = AssetDatabase.GetAssetPath(clip);
                if (AssetImporter.GetAtPath(path) is not AudioImporter importer)
                    continue;
                var settings = importer.GetOverrideSampleSettings("Android");
                var load = clip.length >= 12f ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
                if (importer.ContainsSampleSettingsOverride("Android") && settings.loadType == load &&
                    settings.compressionFormat == AudioCompressionFormat.Vorbis && !settings.preloadAudioData &&
                    settings.quality == .65f)
                    continue;
                MuseumFinalization.Backup(path + ".meta");
                settings.loadType = load;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.preloadAudioData = false;
                settings.quality = .65f;
                if (!importer.SetOverrideSampleSettings("Android", settings))
                    throw new InvalidOperationException("Import audio Android refusé • " + path);
                importer.SaveAndReimport();
            }
        }
    }
}


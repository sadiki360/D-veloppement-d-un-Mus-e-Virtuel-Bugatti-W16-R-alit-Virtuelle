using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumPanelSetup
    {
        internal const string PrefabPath = "Assets/Prefabs/UI/ExhibitInfoPanel.prefab";
        static readonly Color Ink = new(.91f, .94f, .98f);
        static readonly Color Background = new(.035f, .06f, .105f);
        static readonly Color Blue = new(.10f, .29f, .58f);
        const float Unit = .001f;

        internal static ExhibitInfoPanel CreateOrLoadPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing)
            {
                var panel = existing.GetComponent<ExhibitInfoPanel>();
                if (!Valid(panel))
                    throw new InvalidOperationException("Prefab informatif existant incomplet • " + PrefabPath);
                return panel;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            var active = SceneManager.GetActiveScene();
            var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scratch);
                var root = new GameObject("ExhibitInfoPanel", typeof(RectTransform));
                Canvas(root, new Vector2(780, 510), null);
                var background = root.AddComponent<Image>();
                background.color = Background;
                background.raycastTarget = false;
                var panel = root.AddComponent<ExhibitInfoPanel>();
                var rt = (RectTransform)root.transform;
                Image(rt, "Filet", -380, 244, 760, 6, Blue);
                panel.heading = Text(rt, "Titre", -365, 218, 652, 44, 31, FontStyle.Bold);
                panel.english = Text(rt, "Nom anglais et catégorie", -365, 169, 720, 30, 20);
                panel.description = Text(rt, "Description", -104, 120, 466, 202, 24);
                panel.function = Text(rt, "Fonction", -104, -91, 466, 71, 21, FontStyle.Bold);
                var frame = Rect(rt, "Cadre image", -365, 117, 235, 242);
                var picture = Rect(frame, "Image", 0, 0, 235, 242);
                panel.picture = picture.gameObject.AddComponent<RawImage>();
                panel.picture.raycastTarget = false;
                panel.aspect = picture.gameObject.AddComponent<AspectRatioFitter>();
                panel.aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                panel.close = Button(rt, "Fermer", "×", 301, 224, 65, 49, 30);
                panel.audioStatus = Text(rt, "État audio", -365, -164, 580, 26, 20);
                panel.play = Button(rt, "Play", "Lire", -365, -197, 106, 43, 20);
                panel.pause = Button(rt, "Pause", "Pause", -250, -197, 106, 43, 20);
                panel.resume = Button(rt, "Resume", "Reprendre", -135, -197, 120, 43, 20);
                panel.stop = Button(rt, "Stop", "Arrêter", -6, -197, 106, 43, 20);
                panel.reset = Button(rt, "Reset", "Remettre sur le socle", 116, -197, 249, 43, 20);
                root.SetActive(false);
                var asset = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (!asset)
                    throw new InvalidOperationException("Échec de création du prefab informatif.");
                return asset.GetComponent<ExhibitInfoPanel>();
            }
            finally
            {
                EditorSceneManager.CloseScene(scratch, true);
                if (active.isLoaded) SceneManager.SetActiveScene(active);
            }
        }

        internal static void ConfigureLabel(MuseumExhibit exhibit, ExhibitInfoCatalog catalog,
            ExhibitInfoPanel panel, Camera camera)
        {
            var scene = exhibit.gameObject.scene;
            var anchor = exhibit.infoPanelAnchor;
            var label = anchor.Find("ExhibitLabel");
            var data = catalog.exhibits.Single(entry => entry.id == exhibit.id);
            if (!label)
            {
                var go = new GameObject("ExhibitLabel", typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, "Créer l’étiquette");
                Undo.SetTransformParent(go.transform, anchor, "Associer l’étiquette");
                label = go.transform;
                label.SetLocalPositionAndRotation(Vector3.forward * .03f, Quaternion.Euler(0, 180, 0));
                var rect = (RectTransform)label;
                Canvas(go, new Vector2(420, 105), camera);
                var background = go.AddComponent<Image>();
                background.color = Background;
                var control = go.AddComponent<Button>();
                control.targetGraphic = background;
                control.navigation = new Navigation { mode = Navigation.Mode.None };
                var link = go.AddComponent<MuseumExhibitLabel>();
                link.accent = Image(rect, "Filet", -210, 52, 8, 105, Blue);
                Text(rect, "Identifiant", -188, 43, 360, 24, 18, FontStyle.Bold);
                Text(rect, "Nom", -188, 16, 360, 57, 25, FontStyle.Bold);
            }

            var pose = MuseumPhasesEditor.Child(scene, anchor, "DetailPanelPose");
            if (!TryPosition(exhibit, out var local))
                throw new InvalidOperationException(exhibit.id + " • aucun emplacement de panneau dégagé près de son ancre.");
            MuseumPhasesEditor.Edit(pose, () => pose.SetLocalPositionAndRotation(local, Quaternion.identity));
            var canvas = label.GetComponent<Canvas>();
            var component = label.GetComponent<MuseumExhibitLabel>();
            var identifier = label.Find("Identifiant").GetComponent<Text>();
            var name = label.Find("Nom").GetComponent<Text>();
            MuseumPhasesEditor.Edit(canvas, () => canvas.worldCamera = camera);
            MuseumPhasesEditor.Edit(identifier, () => identifier.text = data.id + "   ·   Informations");
            MuseumPhasesEditor.Edit(name, () => name.text = data.french);
            MuseumPhasesEditor.Edit(component, () =>
            {
                component.panel = panel;
                component.catalog = catalog;
                component.exhibit = exhibit;
                component.panelPose = pose;
            });
            var feedback = exhibit.partAnchor.GetComponent<ExhibitInteraction>();
            if (feedback) MuseumPhasesEditor.Edit(feedback, () => feedback.label = component);
        }

        static bool TryPosition(MuseumExhibit exhibit, out Vector3 local)
        {
            // Try the sides first so the detail panel leaves the model visible.
            var candidates = new[]
            {
                new Vector3(.54f,.27f,.14f), new Vector3(-.54f,.27f,.14f),
                new Vector3(.48f,.34f,.28f), new Vector3(-.48f,.34f,.28f),
                new Vector3(0,.58f,.31f), new Vector3(0,.37f,.46f)
            };
            var anchor = exhibit.infoPanelAnchor;
            var scene = exhibit.gameObject.scene;
            var hit = new Collider[48];
            Physics.SyncTransforms();
            foreach (var candidate in candidates)
            {
                var count = scene.GetPhysicsScene().OverlapBox(anchor.TransformPoint(candidate),
                    new Vector3(.41f,.28f,.075f), hit, anchor.rotation, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
                if (count < hit.Length && !hit.Take(count).Any(collider => collider.gameObject.scene == scene))
                {
                    local = candidate;
                    return true;
                }
            }
            local = default;
            return false;
        }

        internal static bool Valid(ExhibitInfoPanel panel) => panel && panel.heading && panel.english &&
            panel.description && panel.function && panel.audioStatus && panel.picture && panel.aspect &&
            panel.play && panel.pause && panel.resume && panel.stop && panel.reset && panel.close &&
            panel.TryGetComponent<Canvas>(out var canvas) && canvas.renderMode == RenderMode.WorldSpace &&
            panel.GetComponent<TrackedDeviceGraphicRaycaster>();

        static void Canvas(GameObject go, Vector2 size, Camera camera)
        {
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * Unit;
            var ray = go.AddComponent<TrackedDeviceGraphicRaycaster>();
            ray.checkFor3DOcclusion = true;
            ray.blockingMask = Physics.DefaultRaycastLayers;
        }

        static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        static Image Image(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static Text Text(Transform parent, string name, float x, float y, float w, float h,
            int size, FontStyle style = FontStyle.Normal)
        {
            var text = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.color = Ink;
            text.fontSize = size;
            text.fontStyle = style;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(17, size - 4);
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
            return text;
        }

        static Button Button(Transform parent, string name, string caption, float x, float y, float w, float h, int size)
        {
            var image = Image(parent, name, x, y, w, h, Blue);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var text = Text(image.transform, "Libellé", -w / 2, h / 2, w, h, size, FontStyle.Bold);
            text.alignment = TextAnchor.MiddleCenter;
            text.text = caption;
            return button;
        }
    }
}


using System;
using System.Linq;
using Bugatti.VR;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Bugatti.Museum.Editor
{
    internal static class MuseumGripSetup
    {
        internal static void CheckInput(XRInteractionManager manager)
        {
            var near = manager.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<NearFarInteractor>(true)).ToArray();
            var mask = InteractionLayerMask.GetMask("Default");
            if (near.Length < 2 || mask == 0 || near.Any(interactor =>
                interactor.interactionManager != manager || !interactor.enableUIInteraction ||
                (interactor.interactionLayers.value & mask) == 0 ||
                interactor.selectInput.inputActionReferencePerformed?.action?.bindings.Any(binding =>
                    binding.effectivePath?.IndexOf("grip", StringComparison.OrdinalIgnoreCase) >= 0) != true))
                throw new InvalidOperationException("Les Near/Far doivent conserver le Grip XR, Default et l’UI XR.");
        }

        internal static void Configure(MuseumExhibit exhibit, XRInteractionManager manager, Bounds recovery)
        {
            var scene = exhibit.gameObject.scene;
            var root = exhibit.partAnchor.gameObject;
            var model = exhibit.partAnchor.Find("Model");
            var original = model.GetComponent<BoxCollider>();
            if (!original || root.transform.lossyScale != Vector3.one)
                throw new InvalidOperationException(exhibit.id + " • collider optimisé ou échelle unitaire manquant.");

            var interactive = exhibit.id != "VehicleOverview";
            XRBaseInteractable xr;
            if (interactive)
            {
                if (root.TryGetComponent<XRSimpleInteractable>(out _))
                    throw new InvalidOperationException(exhibit.id + " • interacteur fixe déjà présent.");
                var box = MuseumPhasesEditor.Ensure<BoxCollider>(root);
                var relative = root.transform.worldToLocalMatrix * model.localToWorldMatrix;
                var bounds = new Bounds(relative.MultiplyPoint3x4(original.center), Vector3.zero);
                for (var i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    bounds.Encapsulate(relative.MultiplyPoint3x4(original.center + Vector3.Scale(original.size * .5f, sign)));
                }
                MuseumPhasesEditor.Edit(box, () =>
                {
                    box.enabled = true;
                    box.isTrigger = false;
                    box.center = bounds.center;
                    box.size = bounds.size;
                });
                MuseumPhasesEditor.Edit(original, () => original.enabled = false);
                var body = MuseumPhasesEditor.Ensure<Rigidbody>(root);
                MuseumPhasesEditor.Edit(body, () =>
                {
                    body.mass = Mathf.Clamp(box.size.magnitude * .7f, .20f, 1.4f);
                    body.useGravity = false;
                    body.isKinematic = true;
                    body.interpolation = RigidbodyInterpolation.Interpolate;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                });
                var grab = MuseumPhasesEditor.Ensure<XRGrabInteractable>(root);
                var attach = MuseumPhasesEditor.Child(scene, root.transform, "GrabAttach");
                MuseumPhasesEditor.Edit(attach, () => attach.SetLocalPositionAndRotation(box.center, Quaternion.identity));
                MuseumPhasesEditor.Edit(grab, () =>
                {
                    grab.attachTransform = attach;
                    grab.useDynamicAttach = true;
                    grab.matchAttachPosition = true;
                    grab.matchAttachRotation = true;
                    grab.selectMode = InteractableSelectMode.Single;
                    grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
                    grab.throwOnDetach = false;
                    grab.trackScale = false;
                    grab.smoothPosition = true;
                    grab.smoothRotation = true;
                    grab.colliders.Clear();
                    grab.colliders.Add(box);
                });
                var returner = MuseumPhasesEditor.Ensure<ExhibitReturnToStand>(root);
                MuseumPhasesEditor.Edit(returner, () =>
                {
                    returner.homeParent = root.transform.parent;
                    returner.homePosition = root.transform.localPosition;
                    returner.homeRotation = root.transform.localRotation;
                    returner.recoveryBounds = recovery;
                });
                xr = grab;
            }
            else
            {
                if (root.GetComponentInChildren<Rigidbody>(true) || root.GetComponentInChildren<XRGrabInteractable>(true))
                    throw new InvalidOperationException("VehicleOverview comporte une physique de saisie inattendue.");
                xr = MuseumPhasesEditor.Ensure<XRSimpleInteractable>(root);
                MuseumPhasesEditor.Edit(xr, () =>
                {
                    xr.colliders.Clear();
                    xr.colliders.Add(original);
                });
            }
            MuseumPhasesEditor.Edit(xr, () =>
            {
                xr.interactionManager = manager;
                xr.interactionLayers = InteractionLayerMask.GetMask("Default");
            });
            var feedback = MuseumPhasesEditor.Ensure<ExhibitInteraction>(root);
            MuseumPhasesEditor.Edit(feedback, () =>
            {
                feedback.interactable = xr;
                feedback.openOnSelection = !interactive;
                var existing = exhibit.infoPanelAnchor.GetComponentInChildren<MuseumExhibitLabel>(true);
                if (existing) feedback.label = existing;
            });
        }

        internal static Bounds Recovery(Scene scene)
        {
            var areas = scene.GetRootGameObjects().Single(go => go.name == "_Level")
                .GetComponentsInChildren<MuseumTeleportationArea>();
            var floors = areas.SelectMany(area => area.colliders).Where(collider => collider && collider.enabled)
                .Select(collider => collider.bounds).ToArray();
            if (floors.Length == 0)
                throw new InvalidOperationException("Zones de téléportation existantes introuvables.");
            var bounds = floors.Aggregate((a, b) => { a.Encapsulate(b); return a; });
            bounds.Encapsulate(bounds.max + Vector3.up * 3.5f);
            bounds.Expand(new Vector3(1f, .8f, 1f));
            return bounds;
        }

        internal static bool Valid(MuseumExhibit exhibit, XRInteractionManager manager)
        {
            var root = exhibit.partAnchor.gameObject;
            var xr = root.GetComponentsInChildren<XRBaseInteractable>(true);
            var bodies = root.GetComponentsInChildren<Rigidbody>(true);
            if (xr.Length != 1 || xr[0].interactionManager != manager ||
                xr[0].interactionLayers.value != InteractionLayerMask.GetMask("Default") ||
                xr[0].colliders.Count != 1 || !xr[0].colliders[0] || !xr[0].colliders[0].enabled ||
                !root.TryGetComponent<ExhibitInteraction>(out var feedback) || feedback.interactable != xr[0])
                return false;
            if (exhibit.id == "VehicleOverview")
                return bodies.Length == 0 && xr[0] is XRSimpleInteractable;
            return bodies.Length == 1 && bodies[0].isKinematic && !bodies[0].useGravity &&
                xr[0] is XRGrabInteractable grab && grab.attachTransform && !grab.throwOnDetach &&
                grab.selectMode == InteractableSelectMode.Single &&
                root.TryGetComponent<ExhibitReturnToStand>(out var returner) &&
                returner.homeParent == root.transform.parent &&
                Vector3.Distance(returner.homePosition, root.transform.localPosition) < .001f &&
                Quaternion.Angle(returner.homeRotation, root.transform.localRotation) < .1f;
        }
    }
}


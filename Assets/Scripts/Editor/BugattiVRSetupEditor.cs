using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Bugatti.VR.Editor
{
    internal static class BugattiVRSetupEditor
    {
        internal const string ScenePath = "Assets/Scenes/BugattiMuseum.unity";
        const string SceneGuid = "5d83e04aa93fc0444a2663852f4a14c8";
        const string ActionsGuid = "c348712bda248c246b8c49b3db54643f";
        const string KitCameraId = "GlobalObjectId_V1-2-" + SceneGuid + "-725336800-0";
        const string Menu = "Bugatti Tools/VR/";
        const float MoveSpeed = 1.5f;
        const float TurnAmount = 30f;

        [MenuItem(Menu + "Preview Setup")]
        static void Preview() => Run(Mode.Preview);

        [MenuItem(Menu + "Configure Museum VR")]
        static void Configure() => Run(Mode.Configure);

        [MenuItem(Menu + "Validate Museum VR")]
        static void Validate() => Run(Mode.Validate);

        enum Mode { Preview, Configure, Validate }

        static void Run(Mode mode)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                AssetDatabase.GUIDToAssetPath(SceneGuid) != ScenePath)
            {
                Debug.LogError("[Bugatti VR] Quittez le Play Mode et vérifiez le chemin et le GUID du musée.");
                return;
            }

            var scene = SceneManager.GetSceneByPath(ScenePath);
            var opened = !scene.isLoaded;
            var previous = SceneManager.GetActiveScene();
            var report = new List<string>();
            try
            {
                if (opened)
                    scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                var setup = new Setup(scene, report);
                setup.Inspect(mode == Mode.Preview);
                BugattiVRBuildSettings.Inspect(report);

                if (mode == Mode.Configure)
                {
                    if (scene.isDirty)
                        throw new InvalidOperationException("Enregistrez vos modifications du musée avant la configuration.");
                    Undo.IncrementCurrentGroup();
                    var group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Configure Museum VR");
                    try
                    {
                        setup.Apply();
                        if (scene.isDirty && !EditorSceneManager.SaveScene(scene))
                            throw new InvalidOperationException("Impossible d’enregistrer la scène du musée.");
                    }
                    catch
                    {
                        Undo.RevertAllDownToGroup(group);
                        throw;
                    }
                    Undo.CollapseUndoOperations(group);
                    BugattiVRBuildSettings.Apply(report);
                }

                if (mode != Mode.Preview)
                    setup.Validate();
                var summary = $"[Bugatti VR] {mode}\n• " + string.Join("\n• ", report);
                if (mode != Mode.Preview && report.Any(line => line.StartsWith("À CORRIGER", StringComparison.Ordinal) ||
                    line.StartsWith("À VÉRIFIER", StringComparison.Ordinal)))
                    Debug.LogWarning(summary);
                else
                    Debug.Log(summary);
            }
            catch (Exception error)
            {
                Debug.LogError($"[Bugatti VR] {mode} interrompu. {error.Message}\n" + string.Join("\n", report));
                Debug.LogException(error);
            }
            finally
            {
                if (opened && mode != Mode.Configure && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                if (mode == Mode.Configure && scene.isLoaded)
                    SceneManager.SetActiveScene(scene);
                else if (previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
            }
        }

        sealed class Setup
        {
            readonly Scene scene;
            readonly List<string> report;
            readonly XROrigin rig;
            readonly GameObject level;
            readonly GameObject kitCamera;
            readonly CharacterController capsule;
            readonly InputActionManager actions;
            readonly InputActionAsset starterActions;
            readonly XRBodyTransformer body;
            readonly LocomotionMediator mediator;
            readonly DynamicMoveProvider move;
            readonly GravityProvider gravity;
            readonly SnapTurnProvider snap;
            readonly TeleportationProvider teleport;
            readonly ControllerInputActionManager left;
            readonly ControllerInputActionManager right;
            readonly XRRayInteractor[] rays;
            readonly int teleportMask;
            readonly MuseumFloorSetup floor;

            internal Setup(Scene scene, List<string> report)
            {
                this.scene = scene;
                this.report = report;
                rig = Single(Find<XROrigin>(), "XR Origin");
                level = Single(scene.GetRootGameObjects().Where(go => go.name == "_Level"), "_Level");
                if (GlobalObjectId.TryParse(KitCameraId, out var cameraId))
                    kitCamera = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(cameraId) as GameObject;
                if (kitCamera == null || kitCamera.scene != scene || !kitCamera.TryGetComponent<Camera>(out _))
                    throw new InvalidOperationException("Impossible d’identifier la caméra Barking Dog par son ID de scène.");
                if (rig.Camera == null || rig.CameraFloorOffsetObject == null ||
                    !rig.Camera.transform.IsChildOf(rig.CameraFloorOffsetObject.transform) ||
                    !rig.Camera.TryGetComponent<TrackedPoseDriver>(out _) ||
                    !rig.Camera.TryGetComponent<AudioListener>(out _))
                    throw new InvalidOperationException("Camera Offset, Main Camera, pose ou AudioListener XR manquant.");

                capsule = Single(RigComponents<CharacterController>(), "Character Controller");
                actions = Single(RigComponents<InputActionManager>(), "Input Action Manager");
                body = Single(RigComponents<XRBodyTransformer>(), "XR Body Transformer");
                mediator = Single(RigComponents<LocomotionMediator>(), "Locomotion Mediator");
                move = Single(RigComponents<DynamicMoveProvider>(), "Dynamic Move Provider");
                gravity = Single(RigComponents<GravityProvider>(), "Gravity Provider");
                snap = Single(RigComponents<SnapTurnProvider>(), "Snap Turn Provider");
                teleport = Single(RigComponents<TeleportationProvider>(), "Teleportation Provider");
                left = Controller("Left Controller");
                right = Controller("Right Controller");
                teleportMask = InteractionLayerMask.GetMask("Teleport");
                if (teleportMask == 0)
                    throw new InvalidOperationException("Interaction Layer XRI Teleport introuvable.");
                rays = new[] { TeleportRay(left), TeleportRay(right) };

                starterActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                    AssetDatabase.GUIDToAssetPath(ActionsGuid));
                if (starterActions == null)
                    throw new InvalidOperationException("XRI Default Input Actions introuvable.");
                RequireBinding(move.leftHandMoveInput.inputActionReference, "XRI Left Locomotion/Move", "LeftHand");
                RequireBinding(snap.rightHandTurnInput.inputActionReference, "XRI Right Locomotion/Snap Turn",
                    "RightHand", "Sector(directions=12");
                var input = new SerializedObject(right);
                var aim = input.FindProperty("m_TeleportMode")?.objectReferenceValue as InputActionReference;
                RequireBinding(aim, "XRI Right Locomotion/Teleport Mode", "RightHand", "Sector(directions=1)");
                if (rays[1].selectInput.inputActionReferencePerformed != aim)
                    throw new InvalidOperationException("Le rayon droit ne sélectionne pas avec l’action de téléportation XRI.");
                var cancel = input.FindProperty("m_TeleportModeCancel")?.objectReferenceValue as InputActionReference;
                if (cancel == null || cancel.action?.actionMap?.asset != starterActions)
                    throw new InvalidOperationException("Action d’annulation de téléportation XRI introuvable.");
                var managers = Find<XRInteractionManager>();
                var events = Find<EventSystem>();
                if (managers.Length > 1 || events.Length > 1)
                    throw new InvalidOperationException("Plusieurs managers XR ou EventSystem détectés dans le musée.");
                floor = new MuseumFloorSetup(scene, level, rig.transform, report);
            }

            T[] Find<T>() where T : Component =>
                scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

            T[] RigComponents<T>() where T : Component => rig.GetComponentsInChildren<T>(true);

            static T Single<T>(IEnumerable<T> items, string label) where T : UnityEngine.Object
            {
                var matches = items.ToArray();
                if (matches.Length != 1)
                    throw new InvalidOperationException($"{label} attendu une seule fois. Trouvé {matches.Length}.");
                return matches[0];
            }

            ControllerInputActionManager Controller(string name)
            {
                var controller = Single(RigComponents<ControllerInputActionManager>()
                    .Where(component => component.name == name), name);
                if (!controller.TryGetComponent<TrackedPoseDriver>(out _) ||
                    controller.GetComponentsInChildren<NearFarInteractor>(true).Length != 1)
                    throw new InvalidOperationException($"Suivi de pose ou Near/Far incomplet sur {name}.");
                return controller;
            }

            XRRayInteractor TeleportRay(ControllerInputActionManager controller)
            {
                var property = new SerializedObject(controller).FindProperty("m_TeleportInteractor");
                var ray = property?.objectReferenceValue as XRRayInteractor;
                if (ray == null || !ray.transform.IsChildOf(controller.transform))
                    throw new InvalidOperationException($"Rayon de téléportation manquant sur {controller.name}.");
                return ray;
            }

            void RequireBinding(InputActionReference reference, string name, string hand, string sector = null)
            {
                var action = starterActions.FindAction(name);
                if (action == null || reference == null || reference.action != action ||
                    !action.bindings.Any(binding => binding.path != null &&
                        binding.path.IndexOf(hand, StringComparison.OrdinalIgnoreCase) >= 0 &&
                        (sector == null || binding.interactions?.Contains(sector) == true)))
                    throw new InvalidOperationException($"Action Starter Assets ou binding {hand} manquant pour {name}.");
            }

            internal void Inspect(bool preview)
            {
                report.Add($"{scene.path} • rig existant {rig.name} à {rig.transform.position:F2}.");
                report.Add($"Caméra du kit active = {kitCamera.activeInHierarchy} • Main Camera suivie • deux contrôleurs XRI.");
                floor.Inspect();
                if (!preview)
                    return;

                report.Add("Prévu • désactiver la caméra du kit, son écouteur et ses entrées historiques.");
                report.Add("Prévu • assurer un manager XR et un EventSystem XR uniques.");
                report.Add("Prévu • déplacement gauche 1,5 m/s, rotation droite par 30°, téléportation droite.");
                report.Add("Prévu • utiliser les sols vérifiés et placer le rig au niveau du sol si le dégagement est confirmé.");
                report.Add("Prévu • mettre le musée en premier dans la liste globale et les overrides Android actifs.");
            }

            internal void Apply()
            {
                foreach (var component in kitCamera.GetComponents<Behaviour>())
                {
                    if (component is Camera || component is AudioListener ||
                        component.GetType().Name is "MouseLook" or "Turn_Move")
                        Change(component, () => component.enabled = false);
                }
                Change(kitCamera, () => kitCamera.SetActive(false));

                var manager = GetOrCreate<XRInteractionManager>("XR Interaction Manager");
                Enable(manager);
                var events = GetOrCreate<EventSystem>("EventSystem");
                Enable(events);
                var ui = events.GetComponent<XRUIInputModule>();
                if (ui == null)
                    ui = Undo.AddComponent<XRUIInputModule>(events.gameObject);
                foreach (var module in Find<BaseInputModule>().Where(module => module != ui))
                    Change(module, () => module.enabled = false);
                Change(ui, () => { ui.enabled = true; ui.enableXRInput = true; });

                Change(rig, () => { rig.enabled = true; rig.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor; });
                Change(rig.Camera.gameObject, () => rig.Camera.gameObject.tag = "MainCamera");
                Enable(rig.Camera);
                Enable(rig.Camera.GetComponent<TrackedPoseDriver>());
                Enable(rig.Camera.GetComponent<AudioListener>());
                Enable(left.GetComponent<TrackedPoseDriver>());
                Enable(right.GetComponent<TrackedPoseDriver>());

                Change(actions, () =>
                {
                    actions.enabled = true;
                    if (!actions.actionAssets.Contains(starterActions))
                        actions.actionAssets.Add(starterActions);
                });
                Change(capsule, () => { capsule.enabled = true; capsule.detectCollisions = true; });
                Change(body, () => { body.enabled = true; body.xrOrigin = rig; body.useCharacterControllerIfExists = true; });
                Enable(mediator);
                Change(move, () =>
                {
                    move.enabled = true;
                    move.mediator = mediator;
                    move.moveSpeed = MoveSpeed;
                    move.enableFly = false;
                    move.rightHandMoveInput.inputSourceMode = XRInputValueReader<Vector2>.InputSourceMode.Unused;
                });
                Change(gravity, () => { gravity.enabled = true; gravity.mediator = mediator; gravity.useGravity = true; });
                Change(snap, () =>
                {
                    snap.enabled = true;
                    snap.mediator = mediator;
                    snap.turnAmount = TurnAmount;
                    snap.enableTurnLeftRight = true;
                    snap.enableTurnAround = false;
                    snap.leftHandTurnInput.inputSourceMode = XRInputValueReader<Vector2>.InputSourceMode.Unused;
                });
                foreach (var provider in RigComponents<LocomotionProvider>())
                {
                    if (provider is ContinuousTurnProvider or JumpProvider or GrabMoveProvider or TwoHandedGrabMoveProvider)
                        Change(provider, () => provider.enabled = false);
                }

                Change(teleport, () => { teleport.enabled = true; teleport.mediator = mediator; });
                ConfigureController(left, true);
                ConfigureController(right, false);
                foreach (var group in RigComponents<XRInteractionGroup>())
                    Change(group, () => group.interactionManager = manager);
                foreach (var interactor in RigComponents<XRBaseInteractor>())
                    Change(interactor, () => interactor.interactionManager = manager);
                foreach (var nearFar in RigComponents<NearFarInteractor>())
                    Change(nearFar, () => { nearFar.enabled = true; nearFar.enableUIInteraction = true; });

                foreach (var ray in rays)
                    Change(ray, () =>
                    {
                        ray.enabled = true;
                        ray.enableUIInteraction = false;
                        ray.interactionLayers = teleportMask;
                        ray.raycastMask = Physics.DefaultRaycastLayers;
                        ray.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
                    });

                floor.Apply(manager, teleport, teleportMask);
            }

            static void ConfigureController(ControllerInputActionManager controller, bool smoothMove)
            {
                Enable(controller);
                // Writing the prefab fields avoids toggling the shared Input Actions in Edit Mode.
                var settings = new SerializedObject(controller);
                settings.FindProperty("m_SmoothMotionEnabled").boolValue = smoothMove;
                settings.FindProperty("m_SmoothTurnEnabled").boolValue = false;
                settings.ApplyModifiedProperties();
            }

            T GetOrCreate<T>(string name) where T : Component
            {
                var existing = Find<T>().SingleOrDefault();
                if (existing != null)
                {
                    if (!existing.gameObject.activeInHierarchy)
                        throw new InvalidOperationException($"{name} existe sous un objet inactif. Vérifiez sa hiérarchie.");
                    return existing;
                }
                var go = new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, scene);
                Undo.RegisterCreatedObjectUndo(go, "Create " + name);
                return Undo.AddComponent<T>(go);
            }

            static void Enable(Behaviour component)
            {
                if (!component.enabled)
                    Change(component, () => component.enabled = true);
            }

            internal void Validate()
            {
                var manager = Find<XRInteractionManager>().SingleOrDefault();
                var activeCameras = Find<Camera>().Where(camera => camera.isActiveAndEnabled).ToArray();
                Check(activeCameras.Length == 1 && activeCameras[0] == rig.Camera &&
                    rig.Camera.CompareTag("MainCamera") && rig.Camera.GetComponent<TrackedPoseDriver>().isActiveAndEnabled &&
                    Find<AudioListener>().Count(listener => listener.isActiveAndEnabled) == 1 &&
                    rig.Camera.GetComponent<AudioListener>().isActiveAndEnabled, "Caméra XR et AudioListener uniques");
                Check(manager != null && manager.isActiveAndEnabled &&
                    RigComponents<XRBaseInteractor>().All(interactor => interactor.interactionManager == manager) &&
                    RigComponents<XRInteractionGroup>().All(group => group.interactionManager == manager),
                    "Manager XR explicite et références des interacteurs");
                Check(Find<EventSystem>().Count(system => system.isActiveAndEnabled) == 1 &&
                    Find<BaseInputModule>().Count(module => module.isActiveAndEnabled) == 1 &&
                    Find<XRUIInputModule>().Any(module => module.isActiveAndEnabled && module.enableXRInput) &&
                    RigComponents<NearFarInteractor>().All(interactor => interactor.enableUIInteraction),
                    "EventSystem et routage UI XR");

                Check(actions.isActiveAndEnabled && actions.actionAssets.Contains(starterActions) && capsule.enabled &&
                    capsule.detectCollisions && body.xrOrigin == rig && body.useCharacterControllerIfExists &&
                    mediator.isActiveAndEnabled && move.isActiveAndEnabled && snap.isActiveAndEnabled &&
                    gravity.isActiveAndEnabled && gravity.useGravity &&
                    move.mediator == mediator && snap.mediator == mediator && gravity.mediator == mediator &&
                    Mathf.Approximately(move.moveSpeed, MoveSpeed) && Mathf.Approximately(snap.turnAmount, TurnAmount) &&
                    move.rightHandMoveInput.inputSourceMode == XRInputValueReader<Vector2>.InputSourceMode.Unused &&
                    snap.leftHandTurnInput.inputSourceMode == XRInputValueReader<Vector2>.InputSourceMode.Unused &&
                    !RigComponents<ContinuousTurnProvider>().Any(turn => turn.isActiveAndEnabled) &&
                    left.smoothMotionEnabled && !right.smoothMotionEnabled && !right.smoothTurnEnabled,
                    "Actions XR, collisions, gravité, déplacement gauche et rotation droite");

                Check(teleport.isActiveAndEnabled && teleport.mediator == mediator &&
                    rays.All(ray => ray.interactionLayers.value == teleportMask &&
                        ray.raycastMask.value == Physics.DefaultRaycastLayers),
                    "Provider et rayons de téléportation");
                Check(rig.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.Floor,
                    "Suivi au niveau du sol demandé");
                floor.Validate(manager, teleport, teleportMask);
                var missing = Find<Transform>().Sum(t =>
                    GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
                Check(missing == 0, $"Scripts manquants dans la scène ({missing})");
                BugattiVRBuildSettings.Validate(report);
            }

            void Check(bool passed, string message) =>
                report.Add($"{(passed ? "OK" : "À CORRIGER")} • {message}");
        }

        internal static void Change(UnityEngine.Object target, Action change)
        {
            Undo.RecordObject(target, "Configure Museum VR");
            change();
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }
}


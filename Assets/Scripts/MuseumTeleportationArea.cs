using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Bugatti.VR
{
    [AddComponentMenu("")]
    public sealed class MuseumTeleportationArea : TeleportationArea
    {
        public const float LandingRadius = 0.24f;
        const float Height = 1.9f;
        const float FloorTolerance = 0.09f;
        static readonly Vector3[] Footprint =
        {
            Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
            new Vector3(0.707f, 0, 0.707f), new Vector3(-0.707f, 0, 0.707f),
            new Vector3(0.707f, 0, -0.707f), new Vector3(-0.707f, 0, -0.707f)
        };

        readonly Collider[] blockers = new Collider[32];

        protected override bool GenerateTeleportRequest(IXRInteractor interactor, RaycastHit raycastHit,
            ref TeleportRequest teleportRequest)
        {
            return base.GenerateTeleportRequest(interactor, raycastHit, ref teleportRequest) &&
                raycastHit.normal.y >= 0.94f &&
                HasClearLanding(gameObject.scene, teleportRequest.destinationPosition, blockers);
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            return base.IsSelectableBy(interactor) &&
                interactor is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out var hit) &&
                hit.collider != null && hit.normal.y >= 0.94f && colliders.Contains(hit.collider) &&
                HasClearLanding(gameObject.scene, hit.point, blockers);
        }

        public static bool HasClearLanding(Scene scene, Vector3 point, Collider[] blockers,
            System.Predicate<Collider> approvedFloor = null, Transform ignored = null)
        {
            var physics = scene.GetPhysicsScene();
            foreach (var offset in Footprint)
            {
                var probe = point + offset * LandingRadius;
                if (!physics.Raycast(probe + Vector3.up * 0.15f, Vector3.down, out var floor,
                        0.15f + FloorTolerance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    floor.collider.gameObject.scene != scene || floor.normal.y < 0.94f ||
                    Mathf.Abs(floor.point.y - point.y) > FloorTolerance)
                    return false;

                if (approvedFloor != null)
                {
                    if (!approvedFloor(floor.collider))
                        return false;
                }
                else
                {
                    var area = floor.collider.GetComponent<MuseumTeleportationArea>();
                    if (area == null || !area.isActiveAndEnabled || !area.colliders.Contains(floor.collider))
                        return false;
                }
            }

            var count = physics.OverlapCapsule(point + Vector3.up * (0.04f + LandingRadius),
                point + Vector3.up * (Height - LandingRadius), LandingRadius, blockers,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == blockers.Length)
                return false;

            for (var i = 0; i < count; i++)
            {
                var obstacle = blockers[i];
                if (obstacle.gameObject.scene == scene &&
                    (ignored == null || !obstacle.transform.IsChildOf(ignored)))
                    return false;
            }
            return true;
        }
    }
}


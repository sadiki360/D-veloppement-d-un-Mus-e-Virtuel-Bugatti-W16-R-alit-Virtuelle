using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Bugatti.VR.Editor
{
    internal sealed class MuseumFloorSetup
    {
        readonly Scene scene;
        readonly GameObject level;
        readonly Transform rig;
        readonly List<string> report;
        readonly Dictionary<BoxCollider, Vector3> floors = new();
        readonly Collider[] blockers = new Collider[64];

        internal MuseumFloorSetup(Scene scene, GameObject level, Transform rig, List<string> report)
        {
            this.scene = scene;
            this.level = level;
            this.rig = rig;
            this.report = report;
        }

        static string SourceName(Transform part)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(part.gameObject);
            return source != null ? source.name : part.name;
        }

        static bool IsFloor(Transform part) => SourceName(part) is "Floor_01" or "Floor_Small_01";

        static bool Solid(Collider collider) => collider.enabled && collider.gameObject.activeInHierarchy &&
            !collider.isTrigger && collider.bounds.size.sqrMagnitude > 0f;

        internal void Inspect()
        {
            Physics.SyncTransforms();
            var colliders = level.GetComponentsInChildren<Collider>(true);
            var tiles = level.transform.Cast<Transform>().Where(IsFloor).ToArray();
            var nestedRooms = level.transform.Cast<Transform>().Where(t =>
                SourceName(t).StartsWith("Room_Big_Part", StringComparison.Ordinal)).ToArray();
            floors.Clear();
            foreach (var tile in tiles)
            {
                var boxes = tile.GetComponentsInChildren<BoxCollider>(true);
                var accepted = false;
                foreach (var box in boxes)
                {
                    if (!TryFloorTop(box, out var point))
                        continue;

                    floors.Add(box, point);
                    accepted = true;
                }
                if (!accepted)
                    report.Add($"Sol à examiner • {tile.name} à {tile.position:F2}, aucun BoxCollider horizontal exploitable.");
            }

            var nestedCount = 0;
            foreach (var room in nestedRooms)
            {
                var count = 0;
                foreach (var box in room.GetComponentsInChildren<BoxCollider>(true))
                {
                    // The binary kit prefabs contain floor-named meshes at several heights.
                    // Restrict this pass to the museum's ground level.
                    if (!IsFloor(box.transform) || !TryFloorTop(box, out var point) ||
                        Mathf.Abs(point.y - level.transform.position.y) > 0.2f)
                        continue;
                    floors.Add(box, point);
                    count++;
                }
                nestedCount += count;
                if (count == 0)
                    report.Add($"Module à examiner • {room.name} à {room.position:F2}, aucun sol horizontal au niveau principal.");
            }

            report.Add($"_Level • {tiles.Length} tuiles directes, {nestedCount} sols vérifiés dans les modules mixtes, " +
                $"{floors.Count} colliders retenus, " +
                $"{colliders.Count(Solid)}/{colliders.Length} colliders solides actifs.");
            var walls = level.transform.Cast<Transform>().Where(t => SourceName(t).StartsWith("Wall_", StringComparison.Ordinal));
            foreach (var wall in walls.Where(wall => !wall.GetComponentsInChildren<Collider>(true).Any(Solid)))
                report.Add($"Mur à examiner • {wall.name} à {wall.position:F2}, aucun collider solide actif.");
            report.Add("Les surfaces intérieures ambiguës et les étages des modules mixtes restent à vérifier.");
            report.Add(TrySpawn(out var spawn, out _) ? $"Point de départ calculé • {spawn:F2}."
                : "À VÉRIFIER • aucun départ dégagé confirmé. La pose existante sera conservée.");
        }

        static bool TryFloorTop(BoxCollider box, out Vector3 point)
        {
            var bounds = box.bounds;
            if (Solid(box) && bounds.size.y > 0.001f &&
                bounds.size.y <= Mathf.Min(bounds.size.x, bounds.size.z) * 0.55f &&
                box.Raycast(new Ray(bounds.center + Vector3.up * (bounds.extents.y + 0.2f), Vector3.down),
                    out var hit, bounds.size.y + 0.4f) && hit.normal.y >= 0.94f)
            {
                point = hit.point;
                return true;
            }
            point = default;
            return false;
        }

        bool Approved(Collider collider) => collider is BoxCollider box && floors.ContainsKey(box);

        bool TrySpawn(out Vector3 point, out Quaternion rotation)
        {
            var current = rig.position;
            rotation = rig.rotation;
            var physics = scene.GetPhysicsScene();
            if (physics.Raycast(current + Vector3.up, Vector3.down, out var hit, 2f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                Mathf.Abs(hit.point.y - current.y) < 0.4f && Approved(hit.collider) &&
                MuseumTeleportationArea.HasClearLanding(scene, hit.point, blockers, Approved, rig))
            {
                point = hit.point;
                return true;
            }

            foreach (var candidate in floors.Values.OrderBy(p => (p - current).sqrMagnitude))
            {
                if (Mathf.Abs(candidate.y - current.y) > 0.4f ||
                    !MuseumTeleportationArea.HasClearLanding(scene, candidate, blockers, Approved, rig))
                    continue;
                point = candidate;
                var interior = floors.Values.Where(p => (p - candidate).sqrMagnitude < 36f)
                    .Aggregate(Vector3.zero, (sum, p) => sum + Vector3.ProjectOnPlane(p - candidate, Vector3.up));
                if (interior.sqrMagnitude > 0.01f)
                    rotation = Quaternion.LookRotation(interior, Vector3.up);
                return true;
            }

            point = current;
            return false;
        }

        internal void Apply(XRInteractionManager manager, TeleportationProvider provider, int mask)
        {
            foreach (var group in floors.Keys.GroupBy(collider => collider.gameObject))
            {
                var owner = group.Key;
                var areas = owner.GetComponents<TeleportationArea>();
                if (areas.Length > 1 || (areas.Length == 1 && areas[0] is not MuseumTeleportationArea))
                {
                    report.Add($"À VÉRIFIER • zone de téléportation existante conservée sur {owner.name}.");
                    continue;
                }

                var area = areas.OfType<MuseumTeleportationArea>().SingleOrDefault();
                if (area == null)
                    area = Undo.AddComponent<MuseumTeleportationArea>(owner);
                BugattiVRSetupEditor.Change(area, () =>
                {
                    area.enabled = true;
                    area.interactionManager = manager;
                    area.teleportationProvider = provider;
                    area.interactionLayers = mask;
                    area.matchOrientation = MatchOrientation.WorldSpaceUp;
                    // Imported floor meshes can have local up sideways. The subclass checks world up.
                    area.filterSelectionByHitNormal = false;
                    area.colliders.Clear();
                    area.colliders.AddRange(group);
                });
            }

            foreach (var area in level.GetComponentsInChildren<MuseumTeleportationArea>(true))
            {
                if (area.colliders.Count == 0 || area.colliders.Any(collider => !Approved(collider)))
                    BugattiVRSetupEditor.Change(area, () => area.enabled = false);
            }

            // Restrict repairs to the two audited Floor_01 instances and the audited source collider.
            var restored = 0;
            foreach (var box in level.GetComponentsInChildren<BoxCollider>(true).Where(IsAuditedMaterialTarget))
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSource(box);
                var property = new SerializedObject(box).FindProperty("m_Material");
                if (source == null || property == null || !property.prefabOverride ||
                    property.objectReferenceValue != null)
                    continue;

                PrefabUtility.RevertPropertyOverride(property, InteractionMode.UserAction);
                restored++;
            }
            report.Add($"Overrides vides de matériau physique remis à l’héritage • {restored}.");

            if (TrySpawn(out var position, out var rotation))
                BugattiVRSetupEditor.Change(rig, () => rig.SetPositionAndRotation(position, rotation));
            else
                report.Add("À VÉRIFIER • pose de départ conservée. Confirmez le sol et le dégagement dans Unity.");
        }

        static bool IsAuditedMaterialTarget(BoxCollider box)
        {
            var id = GlobalObjectId.GetGlobalObjectIdSlow(box);
            var source = PrefabUtility.GetCorrespondingObjectFromSource(box);
            return id.targetPrefabId is 818559456UL or 1647405420UL && source != null &&
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out var guid, out long fileId) &&
                guid == "c76d2d3504ddb4847940a815cad04644" && fileId == 6586592;
        }

        internal void Validate(XRInteractionManager manager, TeleportationProvider provider, int mask)
        {
            var areas = level.GetComponentsInChildren<MuseumTeleportationArea>(true)
                .Where(area => area.isActiveAndEnabled).ToArray();
            var valid = areas.Length > 0 && areas.All(area => area.interactionManager == manager &&
                area.teleportationProvider == provider && area.interactionLayers.value == mask &&
                !area.filterSelectionByHitNormal && area.colliders.Count > 0 && area.colliders.All(Approved));
            var covered = areas.SelectMany(area => area.colliders).Distinct().Count();
            report.Add($"{(valid && covered == floors.Count ? "OK" : "À VÉRIFIER")} • {areas.Length} zones, " +
                $"{covered}/{floors.Count} colliders couverts.");
            Physics.SyncTransforms();
            report.Add(MuseumTeleportationArea.HasClearLanding(scene, rig.position, blockers, Approved, rig)
                ? $"OK • départ dégagé à {rig.position:F2}."
                : $"À VÉRIFIER • sol ou dégagement du départ à {rig.position:F2}.");
        }
    }
}


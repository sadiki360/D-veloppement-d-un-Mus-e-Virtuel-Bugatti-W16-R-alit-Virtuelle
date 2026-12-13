using System;
using System.Collections.Generic;
using System.Linq;
using Bugatti.VR;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bugatti.Museum.Editor
{
    internal sealed class MuseumLayout
    {
        internal const float Step = .35f;
        internal const float Clearance = .48f;
        internal sealed class Stand
        {
            public string Id, Zone, Title;
            public GameObject Prefab;
            public Texture2D Image;
            public AudioClip Audio;
            public Bounds Model;
            public float Scale, Height, Headroom;
            public Vector2 Footprint;
            public Vector3 Position, Approach;
            public int QuarterTurn;
            public Vector2 Size => QuarterTurn == 0 ? Footprint : new Vector2(Footprint.y, Footprint.x);
        }

        internal readonly List<Stand> Placed = new();
        internal readonly List<string> Issues = new();
        internal readonly Dictionary<Vector2Int, Vector3> Grid = new();
        readonly HashSet<Collider> floors;
        readonly Collider[] hits = new Collider[128];
        readonly Scene scene;
        readonly GameObject level;
        readonly Transform existing, prototype, rig;
        readonly PhysicsScene physics;
        readonly Bounds[] doors, roofs;
        readonly Collider[] building;
        readonly HashSet<Vector2Int> occupied = new();
        readonly Vector2Int start;
        readonly HashSet<Vector2Int> initial;
        readonly Vector3 spawn;
        readonly Vector3 forward;
        internal readonly Bounds Footprint;
        internal int ReachableCount => initial.Count;

        internal MuseumLayout(Scene scene, GameObject level, Transform rig, Transform existing, Transform prototype)
        {
            this.scene = scene;
            this.level = level;
            this.rig = rig;
            this.existing = existing;
            this.prototype = prototype;
            physics = scene.GetPhysicsScene();
            spawn = rig.position;
            forward = rig.forward;
            Physics.SyncTransforms();
            var areas = level.GetComponentsInChildren<MuseumTeleportationArea>();
            floors = areas.Where(area => area.isActiveAndEnabled).SelectMany(area => area.colliders)
                .Where(collider => collider && collider.enabled && !collider.isTrigger).ToHashSet();
            if (floors.Count == 0)
                throw new InvalidOperationException("Aucun sol de téléportation de phase 2 sous _Level.");
            Footprint = floors.Select(c => c.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            doors = Enumerable.Range(0, level.transform.childCount).Select(level.transform.GetChild)
                .Where(t => t.name.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    !t.name.StartsWith("Roof", StringComparison.OrdinalIgnoreCase))
                .SelectMany(t => t.GetComponentsInChildren<Renderer>()).Where(r => r.enabled)
                .Select(r => r.bounds).ToArray();
            building = level.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            roofs = level.GetComponentsInChildren<Renderer>().Where(r => r.enabled && Roof(r.transform))
                .Select(r => r.bounds).ToArray();
            for (var x = Mathf.CeilToInt(Footprint.min.x / Step); x <= Mathf.FloorToInt(Footprint.max.x / Step); x++)
                for (var z = Mathf.CeilToInt(Footprint.min.z / Step); z <= Mathf.FloorToInt(Footprint.max.z / Step); z++)
                {
                    if (!Ground(x * Step, z * Step, spawn.y, out var point) ||
                        Blocked(point + Vector3.up * .95f, new Vector3(Clearance, .92f, Clearance)))
                        continue;
                    Grid.Add(new Vector2Int(x, z), point);
                }
            if (Grid.Count == 0)
                throw new InvalidOperationException("Aucun espace praticable détecté.");
            start = Grid.OrderBy(p => (p.Value - spawn).sqrMagnitude).First().Key;
            if ((Grid[start] - spawn).sqrMagnitude > 1.1f * 1.1f)
                throw new InvalidOperationException("Le départ VR est trop éloigné de la circulation détectée.");
            initial = Reachable();
            var walls = level.GetComponentsInChildren<Collider>().Count(c => c.name.Contains("Wall"));
            Issues.Add($"{floors.Count} colliders de sol • {doors.Length} bounds de portes • {walls} colliders nommés Wall");
            Issues.Add($"Emprise des sols {Footprint.size.x:F1} × {Footprint.size.z:F1} m • départ {spawn:F2}");
            var confined = initial.Count(cell => Directions.Count(side => initial.Contains(cell + side)) <= 2);
            var measuredHeights = initial.Select(cell => Headroom(Grid[cell])).Where(float.IsFinite).ToArray();
            Issues.Add($"{initial.Count} cellules reliées au départ • {Grid.Count - initial.Count} isolées • {confined} en bordure ou passage étroit");
            Issues.Add(measuredHeights.Length > 0
                ? $"Sous les plafonds repérés • {measuredHeights.Min():F2} à {measuredHeights.Max():F2} m"
                : "Hauteur sous plafond indisponible depuis les renderers Roof.");
            Issues.Add("Les zones thématiques utilisent les surfaces reliées au départ, y compris les passages contrôlés.");
        }

        bool Roof(Transform node)
        {
            for (; node && node != level.transform; node = node.parent)
                if (node.name.StartsWith("Roof", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        float Headroom(Vector3 point)
        {
            var height = float.PositiveInfinity;
            foreach (var roof in roofs)
                if (point.x >= roof.min.x && point.x <= roof.max.x &&
                    point.z >= roof.min.z && point.z <= roof.max.z && roof.min.y > point.y + .15f)
                    height = Mathf.Min(height, roof.min.y - point.y);
            return height;
        }

        bool VisibleFromEntrance(Vector3 floor)
        {
            var eye = spawn + Vector3.up * 1.55f;
            var delta = floor + Vector3.up * .65f - eye;
            var ray = new Ray(eye, delta.normalized);
            return !building.Any(collider => collider.Raycast(ray, out _, delta.magnitude));

        }

        bool Ignore(Collider c) => c.gameObject.scene != scene ||
            (existing && c.transform.IsChildOf(existing)) ||
            (prototype && c.transform.IsChildOf(prototype)) || c.transform.IsChildOf(rig);

        bool Blocked(Vector3 center, Vector3 half)
        {
            var count = physics.OverlapBox(center, half, hits, Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
                return true;
            for (var i = 0; i < count; i++)
                if (!Ignore(hits[i]))
                    return true;
            return false;
        }

        bool Ground(float x, float z, float preferredHeight, out Vector3 point)
        {
            var ray = new Ray(new Vector3(x, preferredHeight + .65f, z), Vector3.down);
            var best = float.PositiveInfinity;
            point = default;
            foreach (var collider in floors)
            {
                var bounds = collider.bounds;
                if (x < bounds.min.x || x > bounds.max.x || z < bounds.min.z || z > bounds.max.z ||
                    !collider.Raycast(ray, out var hit, 1.3f) || hit.normal.y < .94f || hit.distance >= best)
                    continue;
                point = hit.point;
                best = hit.distance;
            }
            return best < float.PositiveInfinity;
        }

        HashSet<Vector2Int> Reachable()
        {
            var found = new HashSet<Vector2Int> { start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var next = queue.Dequeue();
                foreach (var delta in Directions)
                {
                    var cell = next + delta;
                    if (occupied.Contains(cell) || found.Contains(cell) || !Grid.TryGetValue(cell, out var point) ||
                        Mathf.Abs(point.y - Grid[next].y) > .22f)
                        continue;
                    found.Add(cell);
                    queue.Enqueue(cell);
                }
            }
            return found;
        }

        static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        static bool InStand(Vector3 point, Stand stand, float margin)
        {
            var delta = point - stand.Position;
            return Mathf.Abs(delta.x) < stand.Size.x * .5f + margin &&
                Mathf.Abs(delta.z) < stand.Size.y * .5f + margin;
        }

        bool Fits(Stand stand)
        {
            var p = stand.Position;
            var half = stand.Size * .5f;
            var top = Mathf.Max(1.9f, stand.Height + stand.Model.size.y * stand.Scale + .1f);
            if (Blocked(p + Vector3.up * (top * .5f + .035f), new Vector3(half.x + .07f, top * .5f, half.y + .07f)))
                return false;
            if (doors.Any(door =>
                Mathf.Abs(p.x - door.center.x) < half.x + door.extents.x + .45f &&
                Mathf.Abs(p.z - door.center.z) < half.y + door.extents.z + .45f))
                return false;

            // Sample the whole footprint as well as its corners, including broad platforms.
            for (var x = 0; x <= 4; x++)
                for (var z = 0; z <= 4; z++)
                {
                    if (!Ground(p.x + half.x * (x * .5f - 1f), p.z + half.y * (z * .5f - 1f), p.y, out var floor) ||
                        Mathf.Abs(floor.y - p.y) > .055f || Headroom(floor) < top)
                        return false;
                }
            return !Placed.Any(other =>
                Mathf.Abs(p.x - other.Position.x) < (stand.Size.x + other.Size.x) * .5f + .48f &&
                Mathf.Abs(p.z - other.Position.z) < (stand.Size.y + other.Size.y) * .5f + .48f);
        }

        internal void Place(IEnumerable<Stand> stands)
        {
            var reserved = new List<Vector2Int>();
            var previous = new Dictionary<string, Vector3>();
            foreach (var stand in stands)
            {
                var basis = previous.TryGetValue(stand.Zone, out var last) ? last : spawn;
                var candidates = initial.OrderBy(key =>
                {
                    var point = Grid[key];
                    var distance = Vector3.Distance(spawn, point);
                    if (stand.Zone == "Zone_A_Reception")
                        return Mathf.Abs(distance - 5f) - Vector3.Dot((point - spawn).normalized, forward) * 2f +
                            (distance <= 9f && VisibleFromEntrance(point) ? 0f : 3f);
                    if (!previous.ContainsKey(stand.Zone))
                        return stand.Zone == "Zone_B_Mechanical" ? Mathf.Abs(distance - 11f) : distance;
                    return (point - basis).sqrMagnitude;
                }).ToArray();
                var found = false;
                foreach (var key in candidates)
                {
                    stand.Position = Grid[key];
                    if ((stand.Position - spawn).sqrMagnitude < 2.2f * 2.2f || occupied.Contains(key))
                        continue;
                    for (var yaw = 0; yaw < 2; yaw++)
                    {
                        stand.QuarterTurn = yaw;
                        if (InStand(spawn, stand, 1.1f) || !Fits(stand))
                            continue;
                        var blocked = initial.Where(k => !occupied.Contains(k) &&
                            InStand(Grid[k], stand, Clearance)).ToArray();
                        occupied.UnionWith(blocked);
                        var reachable = Reachable();
                        var approaches = reachable.Where(k => InStand(Grid[k], stand, Clearance + .50f) &&
                            !InStand(Grid[k], stand, Clearance)).OrderBy(k => (Grid[k] - basis).sqrMagnitude).ToArray();
                        if (reachable.Count < initial.Count - occupied.Count - 4 ||
                            !reserved.All(reachable.Contains) || approaches.Length == 0)
                        {
                            occupied.ExceptWith(blocked);
                            continue;
                        }
                        stand.Approach = Grid[approaches[0]];
                        stand.Headroom = Headroom(stand.Position);
                        reserved.Add(approaches[0]);
                        Placed.Add(stand);
                        previous[stand.Zone] = stand.Position;
                        found = true;
                        break;
                    }
                    if (found)
                        break;
                }
                if (!found)
                    Issues.Add($"EMPLACEMENT MANQUANT • {stand.Id}. Vérifier sols et passages.");
            }
        }

        internal bool IsCirculation(Vector2Int cell) => initial.Contains(cell) && !occupied.Contains(cell);
    }
}


using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Runtime
{
    public static class StreetNetwork
    {
        private const float WaypointSpacing = 2f;
        private const float ScanStep = 0.4f;
        private const float RoadClearance = 0.45f;
        private const float SidewalkEdgeClearance = 0.35f;
        private const float PathSampleStep = 0.5f;
        private const float MaxSurfaceThickness = 0.5f;
        private static readonly float[] CurbAlongOffsets = { 0f, 2f, -2f, 4f, -4f, 6f, -6f };

        private static readonly List<Collider> roads = new List<Collider>();
        private static readonly List<Collider> sidewalks = new List<Collider>();
        private static readonly HashSet<Collider> streetColliders = new HashSet<Collider>();
        private static readonly List<Vector3> sidewalkWaypoints = new List<Vector3>();
        private static readonly List<Vector3> roadEdgeWaypoints = new List<Vector3>();
        private static readonly Dictionary<Vector2Int, List<Vector3>> waypointCells = new Dictionary<Vector2Int, List<Vector3>>();
        private static readonly Collider[] overlapBuffer = new Collider[32];
        private static bool built;

        public static IReadOnlyList<Collider> Roads { get { EnsureBuilt(); return roads; } }
        public static IReadOnlyList<Collider> Sidewalks { get { EnsureBuilt(); return sidewalks; } }
        public static IReadOnlyList<Vector3> SidewalkWaypoints { get { EnsureBuilt(); return sidewalkWaypoints; } }
        public static IReadOnlyList<Vector3> RoadEdgeWaypoints { get { EnsureBuilt(); return roadEdgeWaypoints; } }
        public static bool HasSidewalks { get { EnsureBuilt(); return sidewalkWaypoints.Count > 0; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad()
        {
            Invalidate();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Invalidate();
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            Invalidate();
        }

        public static void Invalidate()
        {
            built = false;
            roads.Clear();
            sidewalks.Clear();
            streetColliders.Clear();
            sidewalkWaypoints.Clear();
            roadEdgeWaypoints.Clear();
            waypointCells.Clear();
        }

        public static void EnsureBuilt()
        {
            if (built)
                return;
            built = true;
            Physics.SyncTransforms();
            CollectColliders();
            BuildSidewalkWaypoints();
            BuildRoadEdgeWaypoints();
        }

        public static bool IsStreetCollider(Collider collider)
        {
            EnsureBuilt();
            return collider != null && streetColliders.Contains(collider);
        }

        public static bool IsDynamicActor(Collider collider)
        {
            return collider is CharacterController ||
                collider.GetComponentInParent<PassengerNpc>() != null ||
                collider.GetComponentInParent<TaxiController>() != null ||
                collider.GetComponentInParent<FirstPersonPlayer>() != null;
        }

        public static bool IsOnRoad(Vector3 point, float padding = 0f)
        {
            EnsureBuilt();
            foreach (Collider road in roads)
            {
                if (ContainsXZ(road, point, -padding))
                    return true;
            }
            return false;
        }

        public static bool IsOnSidewalkSlab(Vector3 point, float inset = 0f)
        {
            EnsureBuilt();
            foreach (Collider sidewalk in sidewalks)
            {
                if (ContainsXZ(sidewalk, point, inset))
                    return true;
            }
            return false;
        }

        public static bool IsOnSidewalk(Vector3 point)
        {
            return IsOnSidewalkSlab(point) && !IsOnRoad(point);
        }

        public static bool IsWalkablePath(Vector3 start, Vector3 end, bool allowCrossing, float maxCrossingDistance)
        {
            EnsureBuilt();
            Vector3 offset = end - start;
            offset.y = 0f;
            float distance = offset.magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance / PathSampleStep));
            float stepLength = distance / steps;
            float crossed = 0f;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 sample = Vector3.Lerp(start, end, (float)i / steps);
                if (IsOnRoad(sample, 0.2f))
                {
                    if (!allowCrossing)
                        return false;
                    crossed += stepLength;
                    if (crossed > maxCrossingDistance)
                        return false;
                    continue;
                }
                if (!IsOnSidewalkSlab(sample, 0.1f))
                    return false;
            }
            return true;
        }

        public static bool IsRoadPath(Vector3 start, Vector3 end)
        {
            EnsureBuilt();
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / PathSampleStep));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 sample = Vector3.Lerp(start, end, (float)i / steps);
                bool covered = false;
                foreach (Collider road in roads)
                {
                    if (!TryRoadPoint(road, sample, 0.35f, out Vector3 point))
                        continue;
                    Vector3 difference = point - sample;
                    difference.y = 0f;
                    if (difference.sqrMagnitude < 0.04f)
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered)
                    return false;
            }
            return true;
        }

        public static bool IsObstructed(Vector3 surfacePoint)
        {
            int count = Physics.OverlapCapsuleNonAlloc(surfacePoint + Vector3.up * 0.55f, surfacePoint + Vector3.up * 1.6f, 0.3f,
                overlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = overlapBuffer[i];
                if (hit == null || streetColliders.Contains(hit) || IsDynamicActor(hit) || hit.bounds.max.y <= surfacePoint.y + 0.2f)
                    continue;
                return true;
            }
            return false;
        }

        public static bool TryFindSidewalkRoute(Vector3 start, Vector3 end, bool allowCrossing, float maxCrossingDistance,
            List<Vector3> route)
        {
            EnsureBuilt();
            route.Clear();
            if (IsObstructed(start) || IsObstructed(end))
                return false;
            if (TrySegment(start, end))
            {
                route.Add(end);
                return true;
            }

            float neighborDistance = allowCrossing ? Mathf.Max(3.1f, maxCrossingDistance + 3.1f) : 3.1f;
            float margin = Mathf.Max(8f, Vector3.Distance(start, end) * 0.5f);
            float minX = Mathf.Min(start.x, end.x) - margin;
            float maxX = Mathf.Max(start.x, end.x) + margin;
            float minZ = Mathf.Min(start.z, end.z) - margin;
            float maxZ = Mathf.Max(start.z, end.z) + margin;
            var parents = new Dictionary<Vector3, Vector3>();
            var queue = new Queue<Vector3>();
            parents.Add(start, start);
            queue.Enqueue(start);
            for (int scanned = 0; scanned < 2048 && queue.Count > 0; scanned++)
            {
                Vector3 current = queue.Dequeue();
                Vector3 toEnd = end - current;
                toEnd.y = 0f;
                if (toEnd.sqrMagnitude <= neighborDistance * neighborDistance && TrySegment(current, end))
                {
                    route.Add(end);
                    while (current != start)
                    {
                        route.Add(current);
                        current = parents[current];
                    }
                    route.Reverse();
                    return true;
                }

                int cellMinX = Mathf.FloorToInt((current.x - neighborDistance) / WaypointSpacing);
                int cellMaxX = Mathf.FloorToInt((current.x + neighborDistance) / WaypointSpacing);
                int cellMinZ = Mathf.FloorToInt((current.z - neighborDistance) / WaypointSpacing);
                int cellMaxZ = Mathf.FloorToInt((current.z + neighborDistance) / WaypointSpacing);
                for (int x = cellMinX; x <= cellMaxX; x++)
                {
                    for (int z = cellMinZ; z <= cellMaxZ; z++)
                    {
                        if (!waypointCells.TryGetValue(new Vector2Int(x, z), out List<Vector3> nearby))
                            continue;
                        foreach (Vector3 next in nearby)
                        {
                            if (parents.ContainsKey(next) || next.x < minX || next.x > maxX || next.z < minZ || next.z > maxZ)
                                continue;
                            Vector3 delta = next - current;
                            delta.y = 0f;
                            if (delta.sqrMagnitude > neighborDistance * neighborDistance)
                                continue;
                            if (delta.sqrMagnitude > 3.1f * 3.1f && IsWalkablePath(current, next, false, 0f))
                                continue;
                            if (!TrySegment(current, next))
                                continue;
                            parents.Add(next, current);
                            queue.Enqueue(next);
                        }
                    }
                }
            }
            return false;

            bool TrySegment(Vector3 from, Vector3 to)
            {
                if (!IsWalkablePath(from, to, allowCrossing, maxCrossingDistance))
                    return false;
                Vector3 delta = to - from;
                delta.y = 0f;
                int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / PathSampleStep));
                for (int i = 0; i <= steps; i++)
                {
                    if (IsObstructed(Vector3.Lerp(from, to, (float)i / steps)))
                        return false;
                }
                return true;
            }
        }

        public static bool TryFindCurb(Vector3 from, float searchRadius, float standOffset, float pickupInset,
            bool allowCrossing, float maxCrossingDistance, IReadOnlyList<Vector3> reservedPickups, float reservedSpacing,
            out Vector3 curbPoint, out Vector3 pickupPoint)
        {
            EnsureBuilt();
            curbPoint = from;
            pickupPoint = from;
            float bestScore = searchRadius * searchRadius;
            bool found = false;
            var route = new List<Vector3>();
            foreach (Collider road in roads)
            {
                BoxCollider box = road as BoxCollider;
                if (box == null)
                    continue;

                Transform frame = box.transform;
                Vector3 scale = AbsScale(frame);
                Bounds rect = new Bounds(box.center, box.size);
                bool alongX = rect.size.x * scale.x >= rect.size.z * scale.z;
                float scaleAlong = Mathf.Max(0.0001f, alongX ? scale.x : scale.z);
                float scaleSide = Mathf.Max(0.0001f, alongX ? scale.z : scale.x);
                float roadWidth = (alongX ? rect.size.z : rect.size.x) * scaleSide;
                if (roadWidth < pickupInset * 2f)
                    continue;

                Vector3 local = frame.InverseTransformPoint(from);
                float alongMin = (alongX ? rect.min.x : rect.min.z) + (pickupInset + 0.5f) / scaleAlong;
                float alongMax = (alongX ? rect.max.x : rect.max.z) - (pickupInset + 0.5f) / scaleAlong;
                if (alongMin > alongMax)
                    continue;

                float nearestAlong = Mathf.Clamp(alongX ? local.x : local.z, alongMin, alongMax);
                float sideMin = alongX ? rect.min.z : rect.min.x;
                float sideMax = alongX ? rect.max.z : rect.max.x;
                float currentSide = alongX ? local.z : local.x;
                bool nearMin = Mathf.Abs(currentSide - sideMin) <= Mathf.Abs(currentSide - sideMax);
                for (int side = 0; side < 2; side++)
                {
                    bool useMin = side == 0 ? nearMin : !nearMin;
                    float edge = useMin ? sideMin : sideMax;
                    float outward = useMin ? -1f : 1f;
                    foreach (float alongOffset in CurbAlongOffsets)
                    {
                        float along = nearestAlong + alongOffset / scaleAlong;
                        if (along < alongMin || along > alongMax)
                            continue;

                        Vector3 curb = frame.TransformPoint(LocalPoint(alongX, along, rect.max.y, edge + outward * standOffset / scaleSide));
                        Vector3 delta = curb - from;
                        delta.y = 0f;
                        float score = delta.sqrMagnitude;
                        if (score >= bestScore)
                            continue;
                        if (!IsOnSidewalk(curb))
                            continue;

                        Vector3 pickup = frame.TransformPoint(LocalPoint(alongX, along, rect.max.y, edge - outward * pickupInset / scaleSide));
                        pickup.y += 0.04f;
                        if (IsReserved(pickup, reservedPickups, reservedSpacing))
                            continue;
                        if (IsObstructed(curb))
                            continue;
                        if (!TryFindSidewalkRoute(from, curb, false, 0f, route))
                        {
                            score += 25f;
                            if (score >= bestScore || !allowCrossing ||
                                !TryFindSidewalkRoute(from, curb, true, maxCrossingDistance, route))
                                continue;
                        }

                        bestScore = score;
                        curbPoint = curb;
                        pickupPoint = pickup;
                        found = true;
                        break;
                    }
                }
            }
            return found;
        }

        private static bool IsReserved(Vector3 point, IReadOnlyList<Vector3> reserved, float spacing)
        {
            if (reserved == null)
                return false;
            float spacingSqr = spacing * spacing;
            for (int i = 0; i < reserved.Count; i++)
            {
                Vector3 delta = reserved[i] - point;
                delta.y = 0f;
                if (delta.sqrMagnitude < spacingSqr)
                    return true;
            }
            return false;
        }

        public static bool TryFindStreetPickupPoint(Vector3 position, float searchRadius, float inset, out Vector3 point)
        {
            EnsureBuilt();
            point = position;
            float nearestDistance = searchRadius * searchRadius;
            bool found = false;
            foreach (Collider road in roads)
            {
                if (!TryRoadSidePoint(road, position, inset, out Vector3 candidate))
                    continue;
                float distance = (candidate - position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    point = candidate;
                    nearestDistance = distance;
                    found = true;
                }
            }
            return found;
        }

        public static bool TryRoadSidePoint(Collider road, Vector3 position, float inset, out Vector3 point)
        {
            BoxCollider box = road as BoxCollider;
            if (box == null)
                return TryRoadPoint(road, position, inset, out point);

            Bounds rect = new Bounds(box.center, box.size);
            Vector3 scale = box.transform.lossyScale;
            Vector3 local = box.transform.InverseTransformPoint(position);
            float insetX = inset / Mathf.Max(0.0001f, Mathf.Abs(scale.x));
            float insetZ = inset / Mathf.Max(0.0001f, Mathf.Abs(scale.z));
            if (rect.size.x < insetX * 2f || rect.size.z < insetZ * 2f)
            {
                point = position;
                return false;
            }

            bool alongX = rect.size.x * Mathf.Abs(scale.x) >= rect.size.z * Mathf.Abs(scale.z);
            float along = alongX
                ? Mathf.Clamp(local.x, rect.min.x + insetX, rect.max.x - insetX)
                : Mathf.Clamp(local.z, rect.min.z + insetZ, rect.max.z - insetZ);
            float sideMin = alongX ? rect.min.z + insetZ : rect.min.x + insetX;
            float sideMax = alongX ? rect.max.z - insetZ : rect.max.x - insetX;
            float currentSide = alongX ? local.z : local.x;
            float side = Mathf.Abs(currentSide - sideMin) <= Mathf.Abs(currentSide - sideMax) ? sideMin : sideMax;

            local.x = alongX ? along : side;
            local.z = alongX ? side : along;
            local.y = rect.max.y;
            point = box.transform.TransformPoint(local);
            point.y += 0.04f;
            return true;
        }

        public static bool TryRoadPoint(Collider road, Vector3 position, float inset, out Vector3 point)
        {
            point = position;
            if (road == null)
                return false;
            BoxCollider box = road as BoxCollider;
            Bounds rect = box != null ? new Bounds(box.center, box.size) : road.bounds;
            Vector3 scale = box != null ? box.transform.lossyScale : Vector3.one;
            Vector3 local = box != null ? box.transform.InverseTransformPoint(position) : position;
            float insetX = inset / Mathf.Max(0.0001f, Mathf.Abs(scale.x));
            float insetZ = inset / Mathf.Max(0.0001f, Mathf.Abs(scale.z));
            if (rect.size.x < insetX * 2f || rect.size.z < insetZ * 2f)
                return false;
            local.x = Mathf.Clamp(local.x, rect.min.x + insetX, rect.max.x - insetX);
            local.z = Mathf.Clamp(local.z, rect.min.z + insetZ, rect.max.z - insetZ);
            local.y = rect.max.y;
            point = box != null ? box.transform.TransformPoint(local) : local;
            if (box == null)
            {
                if (!road.Raycast(new Ray(point + Vector3.up, Vector3.down), out RaycastHit hit, 3f))
                    return false;
                point = hit.point;
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4f;
                    Vector3 edge = point + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * inset;
                    if (!road.Raycast(new Ray(edge + Vector3.up, Vector3.down), out hit, 3f))
                        return false;
                }
            }
            point.y += 0.04f;
            return true;
        }

        public static bool ContainsXZ(Collider area, Vector3 point, float inset)
        {
            if (area == null)
                return false;
            BoxCollider box = area as BoxCollider;
            if (box != null)
            {
                Vector3 scale = box.transform.lossyScale;
                Vector3 local = box.transform.InverseTransformPoint(point) - box.center;
                float halfX = box.size.x * 0.5f - inset / Mathf.Max(0.0001f, Mathf.Abs(scale.x));
                float halfZ = box.size.z * 0.5f - inset / Mathf.Max(0.0001f, Mathf.Abs(scale.z));
                return halfX > 0f && halfZ > 0f && Mathf.Abs(local.x) <= halfX && Mathf.Abs(local.z) <= halfZ;
            }

            Bounds bounds = area.bounds;
            if (point.x < bounds.min.x + inset || point.x > bounds.max.x - inset ||
                point.z < bounds.min.z + inset || point.z > bounds.max.z - inset)
                return false;
            return area.Raycast(new Ray(new Vector3(point.x, bounds.max.y + 1f, point.z), Vector3.down), out _, bounds.size.y + 2f);
        }

        private static void CollectColliders()
        {
            foreach (Collider candidate in Object.FindObjectsByType<Collider>())
            {
                if (candidate == null || !candidate.enabled || candidate.isTrigger || candidate.bounds.size.y > MaxSurfaceThickness ||
                    IsDynamicActor(candidate))
                    continue;
                string objectName = candidate.gameObject.name;
                if (objectName.Contains("Sidewalk"))
                    sidewalks.Add(candidate);
                else if (objectName.Contains("Road"))
                    roads.Add(candidate);
                else
                    continue;
                streetColliders.Add(candidate);
            }
        }

        private static void BuildSidewalkWaypoints()
        {
            foreach (Collider sidewalk in sidewalks)
            {
                BoxCollider box = sidewalk as BoxCollider;
                Transform frame = box != null ? box.transform : null;
                Bounds rect = box != null ? new Bounds(box.center, box.size) : sidewalk.bounds;
                Vector3 scale = frame != null ? AbsScale(frame) : Vector3.one;
                bool alongX = rect.size.x * scale.x >= rect.size.z * scale.z;
                float scaleAlong = Mathf.Max(0.0001f, alongX ? scale.x : scale.z);
                float length = (alongX ? rect.size.x : rect.size.z) * scaleAlong;
                float width = (alongX ? rect.size.z * scale.z : rect.size.x * scale.x);
                float minAlong = alongX ? rect.min.x : rect.min.z;
                float maxAlong = alongX ? rect.max.x : rect.max.z;
                float minAcross = alongX ? rect.min.z : rect.min.x;
                float maxAcross = alongX ? rect.max.z : rect.max.x;
                float edgeAlong = SidewalkEdgeClearance / scaleAlong;
                int rows = Mathf.Max(1, Mathf.FloorToInt((length - SidewalkEdgeClearance * 2f) / WaypointSpacing));
                int columns = Mathf.Max(1, Mathf.FloorToInt(width / ScanStep));
                float columnWidth = width / columns;

                for (int row = 0; row <= rows; row++)
                {
                    float along = Mathf.Lerp(minAlong + edgeAlong, maxAlong - edgeAlong, (float)row / rows);
                    int runStart = -1;
                    for (int column = 0; column <= columns + 1; column++)
                    {
                        bool free = false;
                        if (column <= columns)
                        {
                            Vector3 sample = SidewalkPoint(frame, alongX, along, rect.max.y,
                                Mathf.Lerp(minAcross, maxAcross, (float)column / columns));
                            free = ContainsXZ(sidewalk, sample, SidewalkEdgeClearance) && !IsOnRoad(sample, RoadClearance);
                        }

                        if (free)
                        {
                            if (runStart < 0)
                                runStart = column;
                            continue;
                        }
                        if (runStart < 0)
                            continue;

                        int runEnd = column - 1;
                        float runWidth = (runEnd - runStart) * columnWidth;
                        float startAcross = Mathf.Lerp(minAcross, maxAcross, (float)runStart / columns);
                        float endAcross = Mathf.Lerp(minAcross, maxAcross, (float)runEnd / columns);
                        AddSidewalkWaypoint(SidewalkPoint(frame, alongX, along, rect.max.y, (startAcross + endAcross) * 0.5f));
                        if (runWidth >= 3.5f)
                        {
                            float acrossScale = Mathf.Max(0.0001f, alongX ? scale.z : scale.x);
                            AddSidewalkWaypoint(SidewalkPoint(frame, alongX, along, rect.max.y, startAcross + 1f / acrossScale));
                            AddSidewalkWaypoint(SidewalkPoint(frame, alongX, along, rect.max.y, endAcross - 1f / acrossScale));
                        }
                        runStart = -1;
                    }
                }
            }
        }

        private static void AddSidewalkWaypoint(Vector3 point)
        {
            Vector2Int cell = new Vector2Int(Mathf.FloorToInt(point.x / WaypointSpacing), Mathf.FloorToInt(point.z / WaypointSpacing));
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (!waypointCells.TryGetValue(new Vector2Int(cell.x + x, cell.y + z), out List<Vector3> nearby))
                        continue;
                    foreach (Vector3 existing in nearby)
                    {
                        Vector3 delta = existing - point;
                        delta.y = 0f;
                        if (delta.sqrMagnitude < 0.64f)
                            return;
                    }
                }
            }

            if (IsObstructed(point))
                return;
            if (!waypointCells.TryGetValue(cell, out List<Vector3> bucket))
            {
                bucket = new List<Vector3>();
                waypointCells.Add(cell, bucket);
            }
            bucket.Add(point);
            sidewalkWaypoints.Add(point);
        }

        private static void BuildRoadEdgeWaypoints()
        {
            foreach (Collider road in roads)
            {
                Bounds bounds = road.bounds;
                BoxCollider box = road as BoxCollider;
                Bounds rect = box != null ? new Bounds(box.center, box.size) : bounds;
                Vector3 scale = box != null ? AbsScale(box.transform) : Vector3.one;
                bool alongX = rect.size.x * scale.x >= rect.size.z * scale.z;
                float length = alongX ? rect.size.x * scale.x : rect.size.z * scale.z;
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / 4f));
                for (int i = 0; i <= steps; i++)
                {
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 sample = alongX
                            ? new Vector3(Mathf.Lerp(rect.min.x, rect.max.x, (float)i / steps), rect.max.y, side == 0 ? rect.min.z : rect.max.z)
                            : new Vector3(side == 0 ? rect.min.x : rect.max.x, rect.max.y, Mathf.Lerp(rect.min.z, rect.max.z, (float)i / steps));
                        if (box != null)
                            sample = box.transform.TransformPoint(sample);
                        if (TryRoadPoint(road, sample, 0.6f, out Vector3 point))
                            roadEdgeWaypoints.Add(point);
                    }
                }
            }
        }

        private static Vector3 SidewalkPoint(Transform frame, bool alongX, float along, float height, float across)
        {
            Vector3 local = LocalPoint(alongX, along, height, across);
            return frame != null ? frame.TransformPoint(local) : local;
        }

        private static Vector3 LocalPoint(bool alongX, float along, float height, float across)
        {
            return alongX ? new Vector3(along, height, across) : new Vector3(across, height, along);
        }

        private static Vector3 AbsScale(Transform frame)
        {
            Vector3 scale = frame.lossyScale;
            return new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }
    }
}

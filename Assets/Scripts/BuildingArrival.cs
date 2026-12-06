using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Building Arrival")]
    public sealed class BuildingArrival : MonoBehaviour
    {
        [SerializeField] private Transform building;
        [SerializeField] private Transform entrance;

        public Transform Building => building;
        public Transform Entrance => entrance;

        public static Vector3 FindEntrance(Transform destination, Vector3 from, float clearance, bool preserveOutside = false)
        {
            Bounds bounds = new Bounds(destination.position, Vector3.zero);
            bool hasBounds = false;
            foreach (Collider collider in destination.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger)
                    continue;
                if (!hasBounds)
                    bounds = collider.bounds;
                else
                    bounds.Encapsulate(collider.bounds);
                hasBounds = true;
            }
            if (!hasBounds)
                foreach (Renderer renderer in destination.GetComponentsInChildren<Renderer>())
                {
                    if (!hasBounds)
                        bounds = renderer.bounds;
                    else
                        bounds.Encapsulate(renderer.bounds);
                    hasBounds = true;
                }
            Vector3 exterior = bounds.ClosestPoint(new Vector3(from.x, bounds.center.y, from.z));
            Vector3 offset = from - exterior;
            offset.y = 0f;
            if (preserveOutside && offset.sqrMagnitude >= clearance * clearance)
                return from;
            Vector3 point = bounds.ClosestPoint(from);
            float[] distances = { Mathf.Abs(from.x - bounds.min.x), Mathf.Abs(from.x - bounds.max.x),
                Mathf.Abs(from.z - bounds.min.z), Mathf.Abs(from.z - bounds.max.z) };
            int face = 0;
            for (int i = 1; i < distances.Length; i++)
                if (distances[i] < distances[face])
                    face = i;
            if (face == 0) point.x = bounds.min.x - clearance;
            if (face == 1) point.x = bounds.max.x + clearance;
            if (face == 2) point.z = bounds.min.z - clearance;
            if (face == 3) point.z = bounds.max.z + clearance;
            point.y = from.y;
            return point;
        }
    }
}

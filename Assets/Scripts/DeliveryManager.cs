using UnityEngine;
using ClownTaxi.Blockout;
using System.Collections.Generic;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    public sealed class DeliveryManager : MonoBehaviour
    {
        [Header("==== MISSION ====")]
        [SerializeField] private float dropOffDistance = 2.2f;
        [SerializeField, Min(0)] private int safeDeliveryScoreBonus = 5;

        [Header("==== MARKER ====")]
        [SerializeField] private Color markerColor = new Color(0.1f, 1f, 0.2f, 0.8f);
        [SerializeField] private float markerHeight = 0.04f;

        private GameObject markerObject;
        private bool passengerOnBoard;
        private bool configured;
        private Transform currentDestination;
        private BlockoutMarker currentDestinationMarker;
        private Transform currentDestinationBuilding;
        private GameObject destinationObject;
        private Material markerMaterial;
        private readonly List<BlockoutMarker> dropOffs = new List<BlockoutMarker>();

        private float rideElapsed;
        private float expectedRideTime;
        private float collisionPenalty;
        private int rideCollisions;
        private string deliverySummary;
        private float deliverySummaryUntil;

        public static DeliveryManager Instance { get; private set; }
        public string CurrentDestinationName => currentDestination == null ? "the destination" : currentDestination.name;

        public void Configure()
        {
            if (configured)
                return;
            configured = true;
            Instance = this;
            dropOffs.Clear();
            BlockoutMarker[] markers = FindObjectsByType<BlockoutMarker>();
            foreach (BlockoutMarker marker in markers)
            {
                if (marker.kind == BlockoutMarkerKind.DropOff && marker.GetComponentInParent<PassengerNpc>() == null)
                    dropOffs.Add(marker);
            }
            SetMarker(null);
        }

        private void Awake()
        {
            Instance = this;
            Configure();
        }

        public bool TryPickupNpc(PassengerNpc npc)
        {
            if (passengerOnBoard || npc == null || dropOffs.Count == 0)
                return false;

            if (!SelectDestination())
                return false;
            passengerOnBoard = true;
            TaxiController taxi = TaxiController.Instance;
            Vector3 offset = currentDestination.position - (taxi == null ? npc.transform.position : taxi.transform.position);
            expectedRideTime = Mathf.Max(20f, (Mathf.Abs(offset.x) + Mathf.Abs(offset.z)) /
                Mathf.Max(1f, (taxi == null ? 20f : taxi.CruiseSpeed) * 0.55f) + 12f);
            rideElapsed = 0f;
            collisionPenalty = 0f;
            rideCollisions = 0;
            SetMarker(currentDestination);
            return true;
        }

        private void Update()
        {
            if (GameMenu.IsPlaying && passengerOnBoard && !DayNightSystem.IsResting &&
                TaxiController.Instance != null && !TaxiController.Instance.CutsceneActive)
                rideElapsed += Time.deltaTime;
        }

        public void RecordCollision(float severity, float protection)
        {
            if (!passengerOnBoard)
                return;
            rideCollisions++;
            collisionPenalty += Mathf.Lerp(0.15f, 0.4f, Mathf.Clamp01(severity)) * Mathf.Clamp01(protection);
        }

        public void TryCompleteAtTaxi(Vector3 taxiPosition)
        {
            Transform destination = currentDestination;
            Vector3 horizontalOffset = destination == null ? Vector3.zero : destination.position - taxiPosition;
            horizontalOffset.y = 0f;
            if (!passengerOnBoard || destination == null || horizontalOffset.magnitude > dropOffDistance)
                return;

            TaxiController taxi = FindAnyObjectByType<TaxiController>();
            if (taxi == null || taxi.CutsceneActive || DayNightSystem.IsResting || Mathf.Abs(taxi.Speed) > 1f ||
                !FindSafeDisembarkPosition(taxi, destination.position, out Vector3 exitPosition))
                return;
            passengerOnBoard = false;
            currentDestination = null;
            if (destinationObject != null)
                Destroy(destinationObject);
            SetMarker(null);
            BuildingArrival arrival = currentDestinationMarker == null ? null : currentDestinationMarker.GetComponent<BuildingArrival>();
            taxi.CompletePassengerRide(exitPosition, currentDestinationBuilding, arrival == null ? null : arrival.Entrance);
            currentDestinationMarker = null;
            currentDestinationBuilding = null;
            destinationObject = null;
            FavorManager favorManager = FavorManager.EnsureInstance();
            float timeRatio = rideElapsed / Mathf.Max(1f, expectedRideTime);
            float timeQuality = timeRatio <= 1f ? Mathf.Lerp(1.3f, 1f, Mathf.Clamp01(timeRatio)) :
                Mathf.Lerp(1f, 0.35f, Mathf.Clamp01((timeRatio - 1f) / 1.5f));
            CarShop shop = CarShop.Instance;
            float quality = Mathf.Clamp(timeQuality + (shop == null ? 0f : shop.RideQualityBonus) - collisionPenalty, 0f, 1.5f);
            BalanceAccount account = BalanceAccount.EnsureInstance();
            account.AwardDeliveryPayment(favorManager.CurrentFavor, quality);
            int comfort = (shop == null ? 0 : shop.ComfortBonus) + (DayNightSystem.Instance == null ? 0 : DayNightSystem.Instance.ComfortModifier);
            int favorAward = favorManager.AwardDeliveryFavor(quality, comfort);
            int scoreAward = rideCollisions == 0 ? taxi.AwardSafeDeliveryScore(safeDeliveryScoreBonus) : 0;
            string pace = timeRatio < 0.8f ? "Fast" : timeRatio <= 1.25f ? "On time" : "Slow";
            deliverySummary = $"{pace} delivery | {rideCollisions} crashes | +${account.LastDeliveryPayment:0.00} | +{favorAward} favor" +
                (scoreAward > 0 ? $" | +{scoreAward} driving" : "");
            deliverySummaryUntil = Time.time + 6f;
        }

        public void CancelRide(TaxiController taxi)
        {
            if (!passengerOnBoard)
                return;
            passengerOnBoard = false;
            currentDestination = null;
            if (destinationObject != null)
                Destroy(destinationObject);
            destinationObject = null;
            SetMarker(null);
            taxi.CancelPassengerRide();
            currentDestinationMarker = null;
            currentDestinationBuilding = null;
        }

        public bool HudVisible => isActiveAndEnabled && !DayNightSystem.IsResting && passengerOnBoard && currentDestination != null &&
            TaxiController.Instance != null && TaxiController.Instance.IsOccupied && !TaxiController.Instance.CutsceneActive;
        public string DeliveryNotice => isActiveAndEnabled && !DayNightSystem.IsResting && Time.time < deliverySummaryUntil ? deliverySummary : null;
        public Vector3 DestinationOffset
        {
            get
            {
                Vector3 offset = currentDestination != null && TaxiController.Instance != null ?
                    currentDestination.position - TaxiController.Instance.transform.position : Vector3.zero;
                offset.y = 0f;
                return offset;
            }
        }
        public float DestinationDistance => DestinationOffset.magnitude;
        public bool HasArrived => DestinationDistance <= dropOffDistance;
        public float CompassAngle => DestinationDistance > 0.01f && TaxiController.Instance != null ?
            Vector3.SignedAngle(TaxiController.Instance.transform.forward, DestinationOffset, Vector3.up) : 0f;
        public float RideElapsed => rideElapsed;
        public float ExpectedRideTime => expectedRideTime;
        public int RideCollisions => rideCollisions;
        public float RideProgress => rideElapsed / Mathf.Max(1f, expectedRideTime);

        private void SetMarker(Transform target)
        {
            if (markerObject != null)
            {
                markerObject.SetActive(false);
                Destroy(markerObject);
                markerObject = null;
            }
            if (markerMaterial != null)
            {
                Destroy(markerMaterial);
                markerMaterial = null;
            }
            if (target == null)
                return;

            markerObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            markerObject.name = "Delivery Marker";
            markerObject.transform.position = target.position + Vector3.up * markerHeight;
            markerObject.transform.localScale = new Vector3(dropOffDistance * 2f, 0.025f, dropOffDistance * 2f);
            Collider markerCollider = markerObject.GetComponent<Collider>();
            if (markerCollider != null)
            {
                markerCollider.enabled = false;
                Destroy(markerCollider);
            }

            Renderer renderer = markerObject.GetComponent<Renderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Standard");
            Material material = new Material(shader);
            material.color = markerColor;
            renderer.sharedMaterial = material;
            markerMaterial = material;
        }

        private bool SelectDestination()
        {
            int start = Random.Range(0, dropOffs.Count);
            for (int i = 0; i < dropOffs.Count; i++)
            {
                BlockoutMarker marker = dropOffs[(start + i) % dropOffs.Count];
                if (marker == null)
                    continue;
                Transform destination = CreateStreetDestination(marker);
                if (destination == null)
                    continue;
                currentDestination = destination;
                return true;
            }
            return false;
        }

        private bool FindSafeDisembarkPosition(TaxiController taxi, Vector3 destination, out Vector3 exitPosition)
        {
            Bounds vehicleBounds = new Bounds(taxi.transform.position, Vector3.zero);
            foreach (Collider collider in taxi.GetComponentsInChildren<Collider>())
                if (collider.enabled && !collider.isTrigger)
                    vehicleBounds.Encapsulate(collider.bounds);
            Vector3 right = taxi.transform.right;
            Vector3 forward = taxi.transform.forward;
            float sideDistance = Mathf.Abs(right.x) * vehicleBounds.extents.x + Mathf.Abs(right.z) * vehicleBounds.extents.z + 0.8f;
            float endDistance = Mathf.Abs(forward.x) * vehicleBounds.extents.x + Mathf.Abs(forward.z) * vehicleBounds.extents.z + 0.8f;
            Vector3 center = vehicleBounds.center;
            if (Vector3.Dot(destination - center, right) < 0f)
                right = -right;
            Vector3[] candidates =
            {
                center + right * sideDistance,
                center - right * sideDistance,
                center + forward * endDistance,
                center - forward * endDistance
            };

            foreach (Vector3 candidate in candidates)
            {
                Vector3 point = candidate;
                if (!Physics.Raycast(new Vector3(point.x, destination.y + 3f, point.z), Vector3.down,
                    out RaycastHit ground, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                if (ground.collider.GetComponentInParent<TaxiController>() != null || ground.point.y > destination.y + 0.5f)
                    continue;
                point.y = ground.point.y + 0.04f;
                Collider[] hits = Physics.OverlapCapsule(point + Vector3.up * 0.5f, point + Vector3.up * 1.6f, 0.45f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                foreach (Collider hit in hits)
                {
                    blocked = true;
                    break;
                }

                if (!blocked)
                {
                    exitPosition = point;
                    return true;
                }
            }

            exitPosition = default;
            return false;
        }

        private Transform FindNearestBuilding(Vector3 position)
        {
            GameObject[] sceneObjects = FindObjectsByType<GameObject>();
            Transform nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (GameObject sceneObject in sceneObjects)
            {
                if (!sceneObject.name.Contains("Building Block"))
                    continue;

                Renderer renderer = sceneObject.GetComponent<Renderer>();
                if (renderer == null)
                    continue;

                float distance = (renderer.bounds.ClosestPoint(position) - position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = sceneObject.transform;
                }
            }

            return nearest;
        }

        private Transform CreateStreetDestination(BlockoutMarker destinationMarker)
        {
            BuildingArrival arrival = destinationMarker.GetComponent<BuildingArrival>();
            Transform building = arrival != null && arrival.Building != null ? arrival.Building :
                FindNearestBuilding(destinationMarker.transform.position);
            Vector3 targetPosition = building == null ? destinationMarker.transform.position : building.position;
            Collider nearestRoad = null;
            float nearestDistance = float.MaxValue;
            Vector3 streetPosition = default;
            foreach (Collider roadCollider in StreetNetwork.Roads)
            {
                BoxCollider road = roadCollider as BoxCollider;
                if (road == null || !road.enabled || road.isTrigger)
                    continue;
                Vector3 scale = road.transform.lossyScale;
                float inset = dropOffDistance + 0.2f;
                Vector3 halfSize = road.size * 0.5f;
                float insetX = inset / Mathf.Abs(scale.x);
                float insetZ = inset / Mathf.Abs(scale.z);
                if (halfSize.x < insetX || halfSize.z < insetZ)
                    continue;
                Vector3 localPoint = road.transform.InverseTransformPoint(targetPosition) - road.center;
                localPoint.x = Mathf.Clamp(localPoint.x, -halfSize.x + insetX, halfSize.x - insetX);
                localPoint.z = Mathf.Clamp(localPoint.z, -halfSize.z + insetZ, halfSize.z - insetZ);
                Vector3 nearestLocalPoint = localPoint;
                for (int attempt = 0; attempt < 9; attempt++)
                {
                    localPoint = nearestLocalPoint;
                    bool alongX = halfSize.x * Mathf.Abs(scale.x) >= halfSize.z * Mathf.Abs(scale.z);
                    float alongOffset = attempt == 0 ? 0f : ((attempt + 1) / 2) * inset * 2f * (attempt % 2 == 1 ? 1f : -1f);
                    if (alongX)
                        localPoint.x = Mathf.Clamp(localPoint.x + alongOffset / Mathf.Abs(scale.x), -halfSize.x + insetX, halfSize.x - insetX);
                    else
                        localPoint.z = Mathf.Clamp(localPoint.z + alongOffset / Mathf.Abs(scale.z), -halfSize.z + insetZ, halfSize.z - insetZ);
                    localPoint.y = halfSize.y;
                    Vector3 point = road.transform.TransformPoint(localPoint + road.center);
                    Collider[] padHits = Physics.OverlapBox(point + Vector3.up * 1.2f,
                        new Vector3(dropOffDistance, 1f, dropOffDistance), Quaternion.identity,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    bool padBlocked = false;
                    foreach (Collider padHit in padHits)
                    {
                        if (StreetNetwork.IsStreetCollider(padHit) || StreetNetwork.IsDynamicActor(padHit) ||
                            padHit.bounds.max.y <= point.y + 0.2f)
                            continue;
                        padBlocked = true;
                        break;
                    }
                    if (padBlocked)
                        continue;
                    float distance = (point - targetPosition).sqrMagnitude;
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        nearestRoad = road;
                        streetPosition = point;
                    }
                }
            }

            if (nearestRoad == null)
                return null;

            if (destinationObject != null)
                Destroy(destinationObject);
            destinationObject = new GameObject(string.IsNullOrWhiteSpace(destinationMarker.locationName) ? destinationMarker.name : destinationMarker.locationName);
            destinationObject.transform.position = streetPosition;
            currentDestinationMarker = destinationMarker;
            currentDestinationBuilding = building != null ? building : destinationMarker.transform;
            return destinationObject.transform;
        }

        private void OnDestroy()
        {
            if (markerObject != null)
                Destroy(markerObject);
            if (destinationObject != null)
                Destroy(destinationObject);
            if (markerMaterial != null)
                Destroy(markerMaterial);
            if (Instance == this)
                Instance = null;
        }
    }
}

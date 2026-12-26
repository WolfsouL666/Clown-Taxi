using System.Collections.Generic;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    public sealed class PassengerNpc : MonoBehaviour
    {
        [SerializeField] private float pickupRadius = 2.2f;
        [SerializeField] private float seatedHeightOffset = 0.55f;
        [SerializeField] private float streetSearchRadius = 35f;
        [SerializeField] private Color pickupAreaColor = new Color(0.1f, 1f, 0.2f, 0.8f);
        [SerializeField] private float walkSpeed = 1.4f;
        [SerializeField] private float requestDelayMin = 8f;
        [SerializeField] private float requestDelayMax = 22f;
        [SerializeField] private float requestDuration = 35f;
        [Tooltip("How many NPCs in the whole city may be calling a cab at the same time.")]
        [SerializeField, Min(0)] private int maxNpcsCallingCab = 2;

        [Header("Cab Calling")]
        [Tooltip("Chance per request interval. 100% attempts immediately on activation or when changed during play. The caller limit and reachable curb still apply.")]
        [SerializeField, Range(0f, 1f)] private float requestChance = 0.35f;
        [SerializeField] private GameObject cabCallIndicator;
        [SerializeField] private Vector3 cabCallIndicatorOffset = Vector3.zero;

        [Header("After Delivery")]
        [SerializeField, Range(0f, 1f)] private float returnChance = 0.25f;
        [SerializeField, Min(0f)] private float returnDelayMinSeconds = 30f;
        [SerializeField, Min(0f)] private float returnDelayMaxSeconds = 90f;
        [SerializeField, Min(1f)] private float returnWaitingDurationSeconds = 35f;

        [Header("==== SIDEWALK ====")]
        [Tooltip("Walk along the Sidewalk objects instead of the road edges. Falls back to road edges when the scene has no sidewalks.")]
        [SerializeField] private bool stayOnSidewalks = true;
        [Tooltip("How far from the road edge the NPC stands on the curb while hailing a cab.")]
        [SerializeField, Min(0f)] private float curbStandOffset = 0.7f;
        [Tooltip("Seconds the NPC may spend walking to the curb before giving up on the cab request.")]
        [SerializeField, Min(1f)] private float curbWalkTimeout = 25f;
        [SerializeField] private bool allowRoadCrossing = true;
        [SerializeField, Range(0f, 1f)] private float roadCrossingChance = 0.15f;
        [SerializeField, Min(0f)] private float maxCrossingDistance = 10f;

        private const float WanderRadius = 7f;
        private static readonly RaycastHit[] groundHits = new RaycastHit[16];
        private static readonly RaycastHit[] blockHits = new RaycastHit[32];
        private static readonly List<PassengerNpc> pickupRequests = new List<PassengerNpc>();
        private static readonly List<Vector3> reservedPickups = new List<Vector3>();
        private static GameObject sharedCabIndicatorPrefab;

        private readonly List<Vector3> candidateTargets = new List<Vector3>();
        private readonly List<float> candidateWeights = new List<float>();
        private bool collected;
        private bool isInteracting;
        private Transform interactionLookTarget;
        private bool wantsPickup;
        private bool headingToCurb;
        private Collider ownCollider;
        private Animator anim; //Eilaf added
        private Vector3 pickupPoint;
        private Vector3 curbPoint;
        private readonly List<Vector3> curbRoute = new List<Vector3>();
        private GameObject pickupArea;
        private Material pickupMaterial;
        private GameObject cabIndicatorInstance;
        private bool ownsCabIndicator;
        private Vector3 walkTarget;
        private Vector3 lastHeading;
        private float nextRequestTime;
        private bool pendingRequest;
        private float pendingRequestUntil;
        private float nextCurbRetryTime;
        private float lastRequestChance = -1f;
        private float requestEndTime;
        private float curbDeadline;
        private float pauseUntil;
        private float hurryUntil;
        private float targetTimeout;
        private float blockedSince;
        private float interactionStartTime;
        private bool hasPlayerAttention;
        private Transform attentionLookTarget;
        private Vector3 originalWorldScale = Vector3.one;
        private bool configured;
        private Vector3 previousTarget;
        private enum ArrivalState { None, WalkingIn, Hidden, Waiting }
        private ArrivalState arrivalState;
        private Transform arrivalBuilding;
        private Vector3 arrivalPoint;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private Transform homeParent;
        private DayNightSystem dayClock;
        private int arrivalDay;
        private float returnDelayRemaining;
        private float routeRetryTime;
        private bool mayReturn;
        private Renderer[] hiddenRenderers;
        private bool[] rendererStates;
        private Collider[] hiddenColliders;
        private bool[] colliderStates;
        private NpcInteraction[] hiddenInteractions;
        private bool[] interactionStates;
        private readonly List<Vector3> arrivalRoute = new List<Vector3>();
        private NpcSpawnTimer spawnTimer;
        private bool boardingColliderEnabled;
        private float bodyRadius = 0.35f;
        private float hiddenGroundOffset;

        public bool IsAfterDelivery => arrivalState != ArrivalState.None;
        public bool IsInsideBuilding => arrivalState == ArrivalState.Hidden;

        public bool BindSpawnTimer(NpcSpawnTimer timer)
        {
            if (spawnTimer != null && spawnTimer != timer)
                return false;
            spawnTimer = timer;
            Configure();
            return true;
        }

        private enum MoveResult
        {
            Moving,
            Arrived,
            Blocked
        }

        public bool IsCollected => collected;
        public bool WantsPickup => wantsPickup || headingToCurb;
        public bool IsHeadingToCurb => headingToCurb;

        public bool IsTaxiInPickupArea(TaxiController taxi)
        {
            if (!isActiveAndEnabled || collected || !WantsPickup || taxi == null)
                return false;
            if (taxi.IsNearPickupPoint(pickupPoint, pickupRadius))
                return true;
            return taxi.IsNearPickupPoint(transform.position - Vector3.up * GroundOffset(), 1.5f);
        }

        private bool UseSidewalks => stayOnSidewalks && StreetNetwork.HasSidewalks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRequests()
        {
            pickupRequests.Clear();
            reservedPickups.Clear();
            sharedCabIndicatorPrefab = null;
        }

        private void Awake()
        {
            anim = GetComponent<Animator>(); //Eilaf
            originalWorldScale = transform.lossyScale;
            homePosition = transform.position;
            homeRotation = transform.rotation;
            homeParent = transform.parent;
        }

        public void Configure()
        {
            if (configured)
                return;
            ownCollider = GetComponent<Collider>();
            homePosition = transform.position;
            homeRotation = transform.rotation;
            homeParent = transform.parent;
            RefreshBodyRadius();
            originalWorldScale = transform.lossyScale;
            StreetNetwork.EnsureBuilt();
            pickupPoint = transform.position;
            CreatePickupArea();
            pickupArea.SetActive(false);
            HideUnassignedSceneIndicators();
            SetCabIndicatorActive(false);
            lastHeading = transform.forward;
            ChooseWalkTarget(Time.time);
            pauseUntil = Time.time + Random.Range(0.5f, 2.5f);
            nextRequestTime = Time.time + Random.Range(requestDelayMin, requestDelayMax);
            configured = true;
            ConnectDayClock();
        }

        public void Collect()
        {
            if (IsInsideBuilding)
                return;
            collected = true;
            ReleasePickupRequest();
            if (ownCollider != null)
                ownCollider.enabled = false;
            gameObject.SetActive(false);
        }

        public void BoardTaxi(Transform passengerSeat)
        {
            if (IsInsideBuilding)
                return;
            ClearArrival();
            SetInteracting(false);
            collected = true;
            ReleasePickupRequest();
            if (anim != null)
            {
                anim.SetBool("Collected", true); //Eilaf
                anim.SetBool("Cab", false); //Eilaf
            }
            if (ownCollider != null)
            {
                boardingColliderEnabled = ownCollider.enabled;
                ownCollider.enabled = false;
            }
            transform.SetParent(passengerSeat, false);
            transform.localPosition = Vector3.up * seatedHeightOffset;
            transform.localRotation = Quaternion.identity;
        }

        public void Disembark(Vector3 streetPosition)
        {
            ClearArrival();
            collected = false;
            ReleasePickupRequest();
            if (anim != null)
            {
                anim.SetTrigger("Idle"); //Eilaf
                anim.SetBool("Collected", false); //Eilaf
                anim.SetBool("Cab", false); //Eilaf
            }

            transform.SetParent(null, false);
            transform.localScale = originalWorldScale;
            transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            if (ownCollider != null)
                ownCollider.enabled = boardingColliderEnabled;
            transform.position = GroundPoint(streetPosition);
            lastHeading = transform.forward;
            previousTarget = transform.position;
            ChooseWalkTarget(Time.time);
            blockedSince = 0f;
            pauseUntil = Time.time + Random.Range(0.5f, 2f);
            nextRequestTime = Time.time + Random.Range(requestDelayMin, requestDelayMax);
        }

        private void Start()
        {
            Configure();
        }

        private void ConnectDayClock()
        {
            if (dayClock == DayNightSystem.Instance)
                return;
            if (dayClock != null)
                dayClock.OnDayStarted -= ResetArrivalForDay;
            dayClock = DayNightSystem.Instance;
            if (dayClock != null)
            {
                dayClock.OnDayStarted += ResetArrivalForDay;
                ResetArrivalForDay(dayClock.DayNumber);
            }
        }

        private void OnEnable()
        {
            lastRequestChance = -1f;
            if (configured && !IsInsideBuilding)
                RefreshBodyRadius();
            ConnectDayClock();
            if (dayClock != null)
                ResetArrivalForDay(dayClock.DayNumber);
        }

        private void RefreshBodyRadius()
        {
            if (ownCollider == null || IsInsideBuilding)
                return;
            Vector3 extents;
            if (ownCollider is BoxCollider box)
            {
                Vector3 x = box.transform.TransformVector(Vector3.right * box.size.x * 0.5f);
                Vector3 y = box.transform.TransformVector(Vector3.up * box.size.y * 0.5f);
                Vector3 z = box.transform.TransformVector(Vector3.forward * box.size.z * 0.5f);
                extents = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                    Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            }
            else if (ownCollider is CapsuleCollider capsule)
            {
                Vector3 scale = capsule.transform.lossyScale;
                float axisScale = Mathf.Abs(scale[capsule.direction]);
                float radiusScale = Mathf.Max(Mathf.Abs(scale[(capsule.direction + 1) % 3]),
                    Mathf.Abs(scale[(capsule.direction + 2) % 3]));
                float radius = capsule.radius * radiusScale;
                Vector3 axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                Vector3 segment = capsule.transform.TransformDirection(axis) * Mathf.Max(0f, capsule.height * axisScale * 0.5f - radius);
                extents = new Vector3(Mathf.Abs(segment.x) + radius, Mathf.Abs(segment.y) + radius, Mathf.Abs(segment.z) + radius);
            }
            else
            {
                if (!ownCollider.enabled || !ownCollider.gameObject.activeInHierarchy)
                    return;
                extents = ownCollider.bounds.extents;
            }
            if (extents.x > 0f && extents.z > 0f)
                bodyRadius = Mathf.Max(0.2f, Mathf.Min(extents.x, extents.z) * 0.9f);
        }

        private void ResetArrivalForDay(int day)
        {
            if (!IsAfterDelivery || day == arrivalDay)
                return;
            ClearArrival();
            transform.SetParent(homeParent, true);
            transform.SetPositionAndRotation(homePosition, homeRotation);
            lastHeading = transform.forward;
            ChooseWalkTarget(Time.time);
            nextRequestTime = Time.time + Random.Range(requestDelayMin, requestDelayMax);
            if (spawnTimer == null)
                gameObject.SetActive(true);
            else
                spawnTimer.RefreshAvailability();
        }

        public void BeginBuildingArrival(Transform building, Transform entrance = null)
        {
            if (building == null || collected)
                return;
            Configure();
            ClearArrival();
            SetInteracting(false);
            SetPlayerAttention(null, false);
            arrivalBuilding = building;
            arrivalPoint = GroundPoint(BuildingArrival.FindEntrance(building,
                entrance != null ? entrance.position : transform.position, bodyRadius + 0.45f, entrance != null));
            arrivalState = ArrivalState.WalkingIn;
            arrivalDay = dayClock == null ? 1 : dayClock.DayNumber;
            mayReturn = Random.value < returnChance;
            float min = Mathf.Max(0f, returnDelayMinSeconds);
            returnDelayRemaining = Random.Range(min, Mathf.Max(min, returnDelayMaxSeconds));
            routeRetryTime = 0f;
        }

        private void ClearArrival()
        {
            ReleasePickupRequest();
            RestoreHiddenParts();
            arrivalState = ArrivalState.None;
            arrivalBuilding = null;
            arrivalRoute.Clear();
        }

        private void RestoreHiddenParts()
        {
            if (hiddenRenderers == null)
                return;
            for (int i = 0; i < hiddenRenderers.Length; i++)
                if (hiddenRenderers[i] != null)
                    hiddenRenderers[i].enabled = rendererStates[i];
            for (int i = 0; i < hiddenColliders.Length; i++)
                if (hiddenColliders[i] != null)
                    hiddenColliders[i].enabled = colliderStates[i];
            for (int i = 0; i < hiddenInteractions.Length; i++)
                if (hiddenInteractions[i] != null)
                    hiddenInteractions[i].enabled = interactionStates[i];
            hiddenRenderers = null;
            hiddenColliders = null;
            hiddenInteractions = null;
        }

        private void EnterBuilding()
        {
            ReleasePickupRequest();
            SetInteracting(false);
            SetPlayerAttention(null, false);
            hiddenRenderers = GetComponentsInChildren<Renderer>(true);
            hiddenGroundOffset = GroundOffset();
            hiddenColliders = GetComponentsInChildren<Collider>(true);
            hiddenInteractions = GetComponentsInChildren<NpcInteraction>(true);
            rendererStates = new bool[hiddenRenderers.Length];
            colliderStates = new bool[hiddenColliders.Length];
            interactionStates = new bool[hiddenInteractions.Length];
            for (int i = 0; i < hiddenRenderers.Length; i++)
            {
                rendererStates[i] = hiddenRenderers[i].enabled;
                hiddenRenderers[i].enabled = false;
            }
            for (int i = 0; i < hiddenColliders.Length; i++)
            {
                colliderStates[i] = hiddenColliders[i].enabled;
                hiddenColliders[i].enabled = false;
            }
            for (int i = 0; i < hiddenInteractions.Length; i++)
            {
                interactionStates[i] = hiddenInteractions[i].enabled;
                hiddenInteractions[i].enabled = false;
            }
            arrivalState = ArrivalState.Hidden;
            arrivalRoute.Clear();
        }

        private void UpdateBuildingArrival()
        {
            float now = Time.time;
            if (arrivalState == ArrivalState.Hidden)
            {
                if (!mayReturn)
                    return;
                returnDelayRemaining -= Time.deltaTime;
                if (returnDelayRemaining > 0f || now < routeRetryTime)
                    return;
                routeRetryTime = now + 5f;
                if ((spawnTimer != null && !spawnTimer.IsAvailable) || CountActiveRequests() >= maxNpcsCallingCab)
                    return;
                Vector3 feet = transform.position - Vector3.up * GroundOffset();
                Collider[] overlaps = Physics.OverlapCapsule(feet + Vector3.up * (bodyRadius + 0.1f),
                    feet + Vector3.up * 1.6f, bodyRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                foreach (Collider hit in overlaps)
                    if (!hit.transform.IsChildOf(transform) && !StreetNetwork.IsStreetCollider(hit) && hit.bounds.max.y > feet.y + 0.1f)
                        return;
                if (!StreetNetwork.TryFindStreetPickupPoint(feet, Mathf.Min(streetSearchRadius, 8f),
                    pickupRadius + 0.05f, out Vector3 point))
                    return;
                foreach (PassengerNpc other in pickupRequests)
                    if (other != null && (other.pickupPoint - point).sqrMagnitude < pickupRadius * pickupRadius * 4f)
                        return;
                RestoreHiddenParts();
                arrivalState = ArrivalState.Waiting;
                pickupPoint = point;
                BeginWaitingForCab(now);
                requestEndTime = now + Mathf.Max(1f, returnWaitingDurationSeconds);
                mayReturn = false;
                return;
            }
            if (arrivalState == ArrivalState.Waiting)
            {
                if (!wantsPickup || now >= requestEndTime)
                {
                    ReleasePickupRequest();
                    arrivalState = ArrivalState.WalkingIn;
                    routeRetryTime = 0f;
                }
                else
                    FaceTowards(pickupPoint);
                return;
            }
            if (IsPausedByPlayer)
                return;
            if (arrivalBuilding == null)
                return;
            Vector3 remaining = arrivalPoint - transform.position;
            remaining.y = 0f;
            if (remaining.magnitude < 0.35f && Mathf.Abs(arrivalPoint.y - transform.position.y) < 0.6f)
            {
                EnterBuilding();
                return;
            }
            if (arrivalRoute.Count == 0)
            {
                if (now < routeRetryTime)
                    return;
                routeRetryTime = now + 5f;
                BuildArrivalRoute();
                if (arrivalRoute.Count == 0)
                    return;
            }
            MoveResult result = StepTowards(arrivalRoute[0], now);
            if (result == MoveResult.Arrived)
                arrivalRoute.RemoveAt(0);
            else if (result == MoveResult.Blocked)
                arrivalRoute.Clear();
        }

        private void BuildArrivalRoute()
        {
            Vector3 start = transform.position;
            var points = new List<Vector3> { start };
            var parents = new List<int> { -1 };
            var costs = new List<float> { 0f };
            var open = new List<int> { 0 };
            var visited = new HashSet<Vector2Int> { Vector2Int.zero };
            int reached = -1;
            for (int attempt = 0; attempt < 512 && open.Count > 0; attempt++)
            {
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                    if (costs[open[i]] + Vector3.Distance(points[open[i]], arrivalPoint) <
                        costs[open[best]] + Vector3.Distance(points[open[best]], arrivalPoint))
                        best = i;
                int index = open[best];
                open.RemoveAt(best);
                Vector3 point = points[index];
                Vector3 delta = arrivalPoint - point;
                delta.y = 0f;
                if (IsSafeArrivalSegment(point, arrivalPoint))
                {
                    reached = index;
                    break;
                }
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && z == 0)
                            continue;
                        Vector3 next = point + new Vector3(x * 2f, 0f, z * 2f);
                        Vector2Int key = new Vector2Int(Mathf.RoundToInt((next.x - start.x) / 2f), Mathf.RoundToInt((next.z - start.z) / 2f));
                        if (visited.Contains(key) || Vector3.Distance(next, start) > Mathf.Max(streetSearchRadius, Vector3.Distance(start, arrivalPoint) + 8f))
                            continue;
                        next = GroundPoint(next);
                        Vector3 step = next - point;
                        step.y = 0f;
                        if (!IsSafeArrivalSegment(point, next))
                            continue;
                        visited.Add(key);
                        points.Add(next);
                        parents.Add(index);
                        costs.Add(costs[index] + step.magnitude);
                        open.Add(points.Count - 1);
                    }
            }
            if (reached < 0)
                return;
            arrivalRoute.Add(arrivalPoint);
            while (reached > 0)
            {
                arrivalRoute.Add(points[reached]);
                reached = parents[reached];
            }
            arrivalRoute.Reverse();
            blockedSince = 0f;
        }

        private bool IsSafeArrivalSegment(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            delta.y = 0f;
            if (IsBlockedFrom(from, delta.normalized, delta.magnitude))
                return false;
            Vector3 previous = from;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.5f));
            for (int i = 1; i <= steps; i++)
            {
                Vector3 ground = GroundPoint(Vector3.Lerp(from, to, i / (float)steps));
                if (Mathf.Abs(ground.y - previous.y) > 0.5f)
                    return false;
                previous = ground;
            }
            return Mathf.Abs(previous.y - to.y) <= 0.5f;
        }

        private void Update()
        {
            ConnectDayClock();
            if (!GameMenu.IsPlaying) return;
            if (collected)
                return;

            if (IsAfterDelivery)
            {
                if (!DayNightSystem.IsResting)
                    UpdateBuildingArrival();
                UpdateCabIndicatorTransform();
                if (arrivalState == ArrivalState.Waiting && IsTaxiInPickupArea(TaxiController.Instance))
                    TaxiController.Instance.TryPickUpNpc(this);
                return;
            }

            UpdateLife();

            if (!WantsPickup)
                return;

            UpdateCabIndicatorTransform();

            TaxiController taxi = TaxiController.Instance;
            if (IsTaxiInPickupArea(taxi))
                taxi.TryPickUpNpc(this);
        }

        public void SetInteracting(bool interacting, Transform lookTarget = null)
        {
            if (IsInsideBuilding && interacting)
                return;
            bool wasPaused = IsPausedByPlayer;
            isInteracting = interacting;
            interactionLookTarget = interacting ? lookTarget : null;
            UpdatePauseClock(wasPaused);
        }

        public void SetPlayerAttention(Transform lookTarget, bool attention)
        {
            if (IsInsideBuilding && attention)
                return;
            bool wasPaused = IsPausedByPlayer;
            hasPlayerAttention = attention;
            attentionLookTarget = attention ? lookTarget : null;
            UpdatePauseClock(wasPaused);
        }

        private bool IsPausedByPlayer => isInteracting || hasPlayerAttention;

        private void UpdatePauseClock(bool wasPaused)
        {
            bool paused = IsPausedByPlayer;
            if (paused && !wasPaused)
                interactionStartTime = Time.time;
            else if (!paused && wasPaused)
            {
                float pausedTime = Time.time - interactionStartTime;
                curbDeadline += pausedTime;
                targetTimeout += pausedTime;
            }
        }

        private void OnDisable()
        {
            ReleasePickupRequest();
            nextRequestTime = Time.time + Random.Range(requestDelayMin, requestDelayMax);
            SetInteracting(false);
            SetPlayerAttention(null, false);
        }

        private void UpdateLife()
        {
            float now = Time.time;
            if (lastRequestChance != requestChance)
            {
                lastRequestChance = requestChance;
                if (requestChance >= 1f)
                {
                    nextRequestTime = now;
                    nextCurbRetryTime = now;
                }
                else if (requestChance <= 0f)
                    ReleasePickupRequest();
            }
            if (wantsPickup && now >= requestEndTime)
            {
                CancelPickupRequest(now);
                return;
            }
            if (pendingRequest && ((requestChance < 1f && now >= pendingRequestUntil) || requestChance <= 0f))
                pendingRequest = false;
            if (!isInteracting && !wantsPickup && !headingToCurb && !pendingRequest && now >= nextRequestTime)
            {
                float delay = Random.Range(Mathf.Max(0.1f, requestDelayMin), Mathf.Max(0.1f, requestDelayMin, requestDelayMax));
                nextRequestTime = now + delay;
                pendingRequest = requestChance > 0f && (requestChance >= 1f || Random.value < requestChance);
                pendingRequestUntil = now + Mathf.Max(delay, requestDuration);
                nextCurbRetryTime = now;
            }
            if (pendingRequest && !isInteracting && !wantsPickup && !headingToCurb && now >= nextCurbRetryTime)
            {
                nextCurbRetryTime = now + 1f;
                if (CountActiveRequests() < maxNpcsCallingCab && TryStartPickupRequest(now))
                {
                    pendingRequest = false;
                    return;
                }
            }
            if (headingToCurb && !IsPausedByPlayer)
            {
                UpdateCurbApproach(now);
                return;
            }
            if (IsPausedByPlayer)
            {
                Transform lookTarget = isInteracting ? interactionLookTarget : attentionLookTarget;
                if (lookTarget != null)
                    FaceTowards(lookTarget.position);
                else if (wantsPickup)
                    FaceTowards(pickupPoint);
                return;
            }

            if (wantsPickup)
            {
                FaceTowards(pickupPoint);
                return;
            }

            if (now < pauseUntil)
                return;

            MoveResult result = StepTowards(walkTarget, now);
            if (result == MoveResult.Arrived || now >= targetTimeout)
            {
                ChooseWalkTarget(now);
                if (!IsStandingOnRoad())
                    pauseUntil = now + Random.Range(0.8f, 3f);
            }
            else if (result == MoveResult.Blocked)
            {
                ChooseWalkTarget(now);
            }
        }

        private static int CountActiveRequests()
        {
            pickupRequests.RemoveAll(npc => npc == null || !npc.isActiveAndEnabled || npc.collected ||
                (!npc.wantsPickup && !npc.headingToCurb));
            return pickupRequests.Count;
        }

        private void ChooseWalkTarget(float now)
        {
            walkTarget = SelectWalkTarget();
            Vector3 offset = walkTarget - transform.position;
            offset.y = 0f;
            targetTimeout = now + offset.magnitude / Mathf.Max(0.1f, walkSpeed) * 1.5f + 2f;
            blockedSince = 0f;
        }

        private bool IsStandingOnRoad()
        {
            return UseSidewalks && StreetNetwork.IsOnRoad(transform.position, 0.2f);
        }

        private bool TryStartPickupRequest(float now)
        {
            if (UseSidewalks)
            {
                reservedPickups.Clear();
                foreach (PassengerNpc other in pickupRequests)
                {
                    if (other != null && other != this)
                        reservedPickups.Add(other.pickupPoint);
                }
                Vector3 feet = transform.position - Vector3.up * GroundOffset();
                if (!StreetNetwork.TryFindCurb(feet, streetSearchRadius, curbStandOffset, pickupRadius + 0.05f,
                    allowRoadCrossing, maxCrossingDistance, reservedPickups, pickupRadius * 2f, out Vector3 curb, out Vector3 pickup))
                    return false;
                if (!StreetNetwork.TryFindSidewalkRoute(feet, curb, false, 0f, curbRoute) &&
                    (!allowRoadCrossing || !StreetNetwork.TryFindSidewalkRoute(feet, curb, true, maxCrossingDistance, curbRoute)))
                    return false;
                curbPoint = curb;
                pickupPoint = pickup;
                headingToCurb = true;
                float routeDistance = 0f;
                Vector3 previous = feet;
                foreach (Vector3 waypoint in curbRoute)
                {
                    Vector3 delta = waypoint - previous;
                    delta.y = 0f;
                    routeDistance += delta.magnitude;
                    previous = waypoint;
                }
                curbDeadline = now + Mathf.Max(curbWalkTimeout, routeDistance / Mathf.Max(0.1f, walkSpeed) * 1.5f + 2f);
                blockedSince = 0f;
                if (!pickupRequests.Contains(this))
                    pickupRequests.Add(this);
                if (pickupArea != null)
                {
                    pickupArea.transform.position = pickupPoint;
                    pickupArea.SetActive(true);
                }
                return true;
            }

            if (!StreetNetwork.TryFindStreetPickupPoint(transform.position, streetSearchRadius, pickupRadius + 0.05f, out Vector3 point))
                return false;
            pickupPoint = point;
            BeginWaitingForCab(now);
            return true;
        }

        private void UpdateCurbApproach(float now)
        {
            if (now >= curbDeadline)
            {
                curbRoute.Clear();
                CancelPickupRequest(now);
                return;
            }

            if (curbRoute.Count == 0)
            {
                BeginWaitingForCab(now);
                return;
            }

            MoveResult result = StepTowards(curbRoute[0], now);
            if (result == MoveResult.Arrived)
            {
                curbRoute.RemoveAt(0);
                blockedSince = 0f;
                if (curbRoute.Count == 0)
                    BeginWaitingForCab(now);
                return;
            }
            if (result != MoveResult.Blocked)
                return;

            Vector3 remaining = curbPoint - transform.position;
            remaining.y = 0f;
            if (curbRoute.Count == 1 && remaining.magnitude <= 1.5f &&
                StreetNetwork.TryFindSidewalkRoute(transform.position - Vector3.up * GroundOffset(), curbPoint,
                    allowRoadCrossing, maxCrossingDistance, curbRoute) && curbRoute.Count == 1)
            {
                curbRoute.Clear();
                BeginWaitingForCab(now);
            }
            else
            {
                curbRoute.Clear();
                CancelPickupRequest(now);
            }
        }

        private void BeginWaitingForCab(float now)
        {
            headingToCurb = false;
            wantsPickup = true;
            blockedSince = 0f;
            requestEndTime = now + requestDuration;
            if (!pickupRequests.Contains(this))
                pickupRequests.Add(this);
            if (pickupArea != null)
            {
                pickupArea.transform.position = pickupPoint;
                pickupArea.SetActive(true);
            }
            if (anim != null)
                anim.SetBool("Cab", true); //Eilaf
            SetCabIndicatorActive(true);
        }

        private void CancelPickupRequest(float now)
        {
            ReleasePickupRequest();

            nextRequestTime = now + Random.Range(requestDelayMin, requestDelayMax);
            pauseUntil = now + Random.Range(0.5f, 1.5f);
            ChooseWalkTarget(now);
        }

        private void ReleasePickupRequest()
        {
            pendingRequest = false;
            bool wasRequesting = wantsPickup || headingToCurb;
            wantsPickup = false;
            headingToCurb = false;
            blockedSince = 0f;
            pickupRequests.Remove(this);
            if (pickupArea != null)
                pickupArea.SetActive(false);
            SetCabIndicatorActive(false);
            if (anim != null && anim.isActiveAndEnabled)
            {
                anim.SetBool("Cab", false);
                if (wasRequesting && !collected)
                    anim.SetTrigger("Idle");
            }
        }

        public bool ReactToHonk(Vector3 taxiPosition, Vector3 taxiForward, Vector3 taxiRight)
        {
            if (!isActiveAndEnabled || collected || IsInsideBuilding || isInteracting)
                return false;

            float now = Time.time;
            hurryUntil = now + 3.5f;
            pauseUntil = 0f;

            if (!wantsPickup && !headingToCurb && !IsAfterDelivery)
            {
                Vector3 feet = transform.position - Vector3.up * GroundOffset();
                IReadOnlyList<Vector3> points = UseSidewalks ? StreetNetwork.SidewalkWaypoints : StreetNetwork.RoadEdgeWaypoints;
                float sidePreference = Vector3.Dot(feet - taxiPosition, taxiRight);
                Vector3 bestTarget = walkTarget;
                float bestScore = float.PositiveInfinity;
                bool found = false;

                for (int i = 0; i < points.Count; i++)
                {
                    Vector3 candidate = points[i];
                    Vector3 delta = candidate - feet;
                    delta.y = 0f;
                    float distance = delta.magnitude;
                    if (distance < 0.6f || distance > 18f)
                        continue;
                    if (StreetNetwork.IsOnRoad(candidate, 0.2f))
                        continue;

                    float candidateSide = Vector3.Dot(candidate - taxiPosition, taxiRight);
                    bool crossesFrontOfTaxi = Mathf.Abs(sidePreference) > 0.25f && candidateSide * sidePreference < 0f;
                    float forwardClearance = Mathf.Abs(candidateSide);
                    float score = distance + (crossesFrontOfTaxi ? 12f : 0f) - Mathf.Min(3f, forwardClearance * 0.4f);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestTarget = candidate;
                        found = true;
                    }
                }

                if (found)
                {
                    walkTarget = bestTarget;
                    float dist = Vector3.Distance(feet, walkTarget);
                    targetTimeout = now + dist / Mathf.Max(0.1f, walkSpeed) + 3f;
                    blockedSince = 0f;
                }
            }

            return true;
        }

        private MoveResult StepTowards(Vector3 target, float now)
        {
            Vector3 direction = target - transform.position;
            direction.y = 0f;
            float distance = direction.magnitude;
            if (distance < 0.35f)
                return MoveResult.Arrived;

            Vector3 heading = direction / distance;
            float currentSpeed = now < hurryUntil ? walkSpeed * 2.4f : walkSpeed;
            float step = Mathf.Min(currentSpeed * Time.deltaTime, distance);
            if (IsBlocked(heading, step + 0.25f))
            {
                if (blockedSince <= 0f)
                    blockedSince = now;
                return now - blockedSince > 1.25f ? MoveResult.Blocked : MoveResult.Moving;
            }

            blockedSince = 0f;
            Vector3 next = GroundPoint(transform.position + heading * step);
            if (IsAfterDelivery && Mathf.Abs(next.y - transform.position.y) > 0.5f)
                return MoveResult.Blocked;
            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(heading), 7f * Time.deltaTime);
            lastHeading = heading;
            return MoveResult.Moving;
        }

        private void FaceTowards(Vector3 point)
        {
            Vector3 direction = point - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 7f * Time.deltaTime);
        }

        private Vector3 SelectWalkTarget()
        {
            bool sidewalks = UseSidewalks;
            IReadOnlyList<Vector3> points = sidewalks ? StreetNetwork.SidewalkWaypoints : StreetNetwork.RoadEdgeWaypoints;
            Vector3 feet = transform.position - Vector3.up * GroundOffset();
            bool onNetwork = !sidewalks || StreetNetwork.IsOnSidewalk(feet);
            bool mayCross = sidewalks && allowRoadCrossing && Random.value < roadCrossingChance;
            float searchRadius = Mathf.Min(streetSearchRadius, mayCross ? Mathf.Max(WanderRadius, maxCrossingDistance + 2f) : WanderRadius);
            Vector3 forward = lastHeading;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;

            candidateTargets.Clear();
            candidateWeights.Clear();
            Vector3 nearest = feet;
            float nearestDistance = float.PositiveInfinity;
            float totalWeight = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 point = points[i];
                Vector3 delta = point - feet;
                delta.y = 0f;
                float distance = delta.magnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = point;
                }
                if (!onNetwork || distance <= 0.5f || distance > searchRadius ||
                    Vector3.Distance(point, previousTarget) <= 0.75f)
                    continue;

                float weight;
                if (sidewalks)
                {
                    bool sidewalkOnly = StreetNetwork.IsWalkablePath(feet, point, false, 0f);
                    if (sidewalkOnly && distance <= WanderRadius)
                        weight = 1f + Mathf.Max(0f, Vector3.Dot(forward, delta / distance)) * 3f;
                    else if (!sidewalkOnly && mayCross && StreetNetwork.IsWalkablePath(feet, point, true, maxCrossingDistance))
                        weight = 4f;
                    else
                        continue;
                }
                else
                {
                    if (!StreetNetwork.IsRoadPath(feet, point))
                        continue;
                    weight = 1f;
                }

                candidateTargets.Add(point);
                candidateWeights.Add(weight);
                totalWeight += weight;
            }

            previousTarget = walkTarget;
            for (int attempt = 0; attempt < 4 && candidateTargets.Count > 0; attempt++)
            {
                float roll = Random.value * totalWeight;
                int index = candidateTargets.Count - 1;
                for (int i = 0; i < candidateTargets.Count; i++)
                {
                    roll -= candidateWeights[i];
                    if (roll <= 0f)
                    {
                        index = i;
                        break;
                    }
                }

                Vector3 chosen = candidateTargets[index];
                Vector3 offset = chosen - feet;
                offset.y = 0f;
                if (!IsBlocked(offset.normalized, offset.magnitude))
                    return chosen;
                totalWeight -= candidateWeights[index];
                candidateTargets.RemoveAt(index);
                candidateWeights.RemoveAt(index);
            }

            Vector3 toNearest = nearest - feet;
            toNearest.y = 0f;
            return nearestDistance <= streetSearchRadius && !IsBlocked(toNearest.normalized, toNearest.magnitude)
                ? nearest : feet;
        }

        private Vector3 GroundPoint(Vector3 point)
        {
            foreach (Collider road in StreetNetwork.Roads)
            {
                if (road == null || !StreetNetwork.TryRoadPoint(road, point, 0f, out Vector3 surface))
                    continue;
                Vector3 delta = surface - point;
                delta.y = 0f;
                if (delta.sqrMagnitude < 0.01f)
                {
                    point.y = surface.y + GroundOffset();
                    return point;
                }
            }

            float offset = GroundOffset();
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 0.5f, Vector3.down, groundHits, offset + 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearestDistance = float.PositiveInfinity;
            float groundHeight = 0f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.distance >= nearestDistance || hit.normal.y <= 0.5f ||
                    hit.collider.transform.IsChildOf(transform) || StreetNetwork.IsDynamicActor(hit.collider))
                    continue;
                nearestDistance = hit.distance;
                groundHeight = hit.point.y;
            }
            if (nearestDistance < float.PositiveInfinity)
                point.y = groundHeight + 0.04f + offset;
            return point;
        }

        private float GroundOffset()
        {
            if (IsInsideBuilding)
                return hiddenGroundOffset;
            if (ownCollider == null)
                return 1.04f;
            CapsuleCollider capsule = ownCollider as CapsuleCollider;
            if (capsule != null)
            {
                Vector3 scale = transform.lossyScale;
                Vector3 axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                float axisScale = capsule.direction == 0 ? Mathf.Abs(scale.x) : capsule.direction == 1 ? Mathf.Abs(scale.y) : Mathf.Abs(scale.z);
                float radiusScale = capsule.direction == 0 ? Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)) :
                    capsule.direction == 1 ? Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) : Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                float radius = capsule.radius * radiusScale;
                float extent = Mathf.Abs(transform.TransformDirection(axis).y) * Mathf.Max(0f, capsule.height * axisScale * 0.5f - radius) + radius;
                return extent - transform.TransformVector(capsule.center).y;
            }
            return transform.position.y - ownCollider.bounds.min.y;
        }

        private bool IsBlocked(Vector3 direction, float distance)
        {
            return IsBlockedFrom(transform.position, direction, distance);
        }

        private bool IsBlockedFrom(Vector3 position, Vector3 direction, float distance)
        {
            if (distance <= 0f || direction.sqrMagnitude < 0.001f)
                return false;
            float radius = bodyRadius;
            Vector3 feet = position - Vector3.up * GroundOffset();
            for (int level = 0; level < 2; level++)
            {
                Vector3 origin = feet + Vector3.up * (radius + 0.1f + level * 0.7f);
                int count = Physics.SphereCastNonAlloc(origin, radius, direction, blockHits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = blockHits[i];
                    if (hit.collider == ownCollider || hit.collider.transform.IsChildOf(transform) ||
                        hit.collider.bounds.max.y <= feet.y + 0.1f || IsIgnoredCollider(hit.collider))
                        continue;
                    MeshCollider mesh = hit.collider as MeshCollider;
                    if (hit.distance <= 0f && (mesh == null || mesh.convex))
                    {
                        Vector3 toCollider = hit.collider.ClosestPoint(origin) - origin;
                        toCollider.y = 0f;
                        if (Vector3.Dot(toCollider, direction) <= 0f)
                            continue;
                    }
                    return true;
                }
            }
            return false;
        }

        private bool IsIgnoredCollider(Collider collider)
        {
            return (!IsAfterDelivery && collider.GetComponentInParent<TaxiController>() != null) || StreetNetwork.IsStreetCollider(collider);
        }

        private void CreatePickupArea()
        {
            pickupArea = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pickupArea.name = $"{name} Street Pickup Area";
            pickupArea.SetActive(false);
            pickupArea.transform.position = pickupPoint;
            pickupArea.transform.localScale = new Vector3(pickupRadius * 2f, 0.025f, pickupRadius * 2f);
            Collider areaCollider = pickupArea.GetComponent<Collider>();
            if (areaCollider != null)
            {
                areaCollider.enabled = false;
                Destroy(areaCollider);
            }
            Renderer renderer = pickupArea.GetComponent<Renderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");
            pickupMaterial = new Material(shader);
            pickupMaterial.color = pickupAreaColor;
            renderer.sharedMaterial = pickupMaterial;
        }

        private void HideUnassignedSceneIndicators()
        {
            if (cabCallIndicator != null)
                return;
            Transform legacyStar = transform.Find("StarIndicator");
            if (legacyStar != null)
                legacyStar.gameObject.SetActive(false);
            Transform legacyLight = transform.Find("Spot Light");
            if (legacyLight != null)
                legacyLight.gameObject.SetActive(false);
        }

        private Vector3 GetCabIndicatorPosition()
        {
            float top = transform.position.y + 1f;
            Renderer ownRenderer = GetComponent<Renderer>();
            if (ownRenderer != null && ownRenderer.enabled)
                top = ownRenderer.bounds.max.y;
            else if (ownCollider != null && ownCollider.enabled)
                top = ownCollider.bounds.max.y;
            return new Vector3(transform.position.x, top, transform.position.z) + cabCallIndicatorOffset;
        }

        private void UpdateCabIndicatorTransform()
        {
            if (!wantsPickup || cabIndicatorInstance == null || !cabIndicatorInstance.activeSelf)
                return;
            if (ownsCabIndicator)
                cabIndicatorInstance.transform.position = GetCabIndicatorPosition();
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;
            Vector3 toCamera = mainCamera.transform.position - cabIndicatorInstance.transform.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude > 0.0001f)
                cabIndicatorInstance.transform.rotation = Quaternion.LookRotation(toCamera);
        }

        private void SetCabIndicatorActive(bool active)
        {
            GameObject source = cabCallIndicator;
            if (source == null)
            {
                if (sharedCabIndicatorPrefab == null)
                    sharedCabIndicatorPrefab = Resources.Load<GameObject>("CabCallIndicator");
                source = sharedCabIndicatorPrefab;
            }
            if (source == null)
            {
                if (cabIndicatorInstance != null && cabIndicatorInstance.activeSelf)
                    cabIndicatorInstance.SetActive(false);
                return;
            }
            if (cabIndicatorInstance == null)
            {
                if (source.scene.IsValid() && source.transform.IsChildOf(transform))
                {
                    cabIndicatorInstance = source;
                    ownsCabIndicator = false;
                }
                else
                {
                    if (!active)
                        return;
                    cabIndicatorInstance = Instantiate(source, GetCabIndicatorPosition(), source.transform.rotation);
                    ownsCabIndicator = true;
                }
            }
            if (cabIndicatorInstance.activeSelf != active)
                cabIndicatorInstance.SetActive(active);
            if (active)
                UpdateCabIndicatorTransform();
        }

        private void OnDestroy()
        {
            if (dayClock != null)
                dayClock.OnDayStarted -= ResetArrivalForDay;
            pickupRequests.Remove(this);
            if (ownsCabIndicator && cabIndicatorInstance != null)
                Destroy(cabIndicatorInstance);
            if (pickupArea != null)
            {
                pickupArea.SetActive(false);
                Destroy(pickupArea);
            }
            if (pickupMaterial != null)
                Destroy(pickupMaterial);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(pickupPoint == Vector3.zero ? transform.position : pickupPoint, pickupRadius);
            if (!headingToCurb && !wantsPickup)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(curbPoint, 0.35f);
            Gizmos.DrawLine(transform.position, curbPoint);
        }
    }
}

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
        [SerializeField] [Range(0f, 1f)] private float requestChance = 0.35f;
        [Tooltip("How many NPCs in the whole city may be calling a cab at the same time.")]
        [SerializeField, Min(0)] private int maxNpcsCallingCab = 2;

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
        private GameObject pickupArea;
        private Material pickupMaterial;
        private Vector3 walkTarget;
        private Vector3 lastHeading;
        private float nextRequestTime;
        private float requestEndTime;
        private float curbDeadline;
        private float pauseUntil;
        private float targetTimeout;
        private float blockedSince;
        private float interactionStartTime;
        private bool hasPlayerAttention;
        private Transform attentionLookTarget;
        private Vector3 originalWorldScale = Vector3.one;
        private bool configured;
        private Vector3 previousTarget;

        private enum MoveResult
        {
            Moving,
            Arrived,
            Blocked
        }

        public bool IsCollected => collected;
        public bool WantsPickup => wantsPickup;
        public bool IsHeadingToCurb => headingToCurb;

        public bool IsTaxiInPickupArea(TaxiController taxi)
        {
            if (!isActiveAndEnabled || collected || !wantsPickup || taxi == null)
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
        }

        private void Awake()
        {
            anim = GetComponent<Animator>(); //Eilaf
            originalWorldScale = transform.lossyScale;
        }

        public void Configure()
        {
            if (configured)
                return;
            ownCollider = GetComponent<Collider>();
            originalWorldScale = transform.lossyScale;
            StreetNetwork.EnsureBuilt();
            pickupPoint = transform.position;
            CreatePickupArea();
            pickupArea.SetActive(false);
            lastHeading = transform.forward;
            ChooseWalkTarget(Time.time);
            pauseUntil = Time.time + Random.Range(0.5f, 2.5f);
            nextRequestTime = Time.time + Random.Range(requestDelayMin, requestDelayMax);
            configured = true;
        }

        public void Collect()
        {
            collected = true;
            ReleasePickupRequest();
            if (ownCollider != null)
                ownCollider.enabled = false;
            gameObject.SetActive(false);
        }

        public void BoardTaxi(Transform passengerSeat)
        {
            SetInteracting(false);
            collected = true;
            ReleasePickupRequest();
            if (anim != null)
            {
                anim.SetBool("Collected", true); //Eilaf
                anim.SetBool("Cab", false); //Eilaf
            }
            if (ownCollider != null)
                ownCollider.enabled = false;
            transform.SetParent(passengerSeat, false);
            transform.localPosition = Vector3.up * seatedHeightOffset;
            transform.localRotation = Quaternion.identity;
        }

        public void Disembark(Vector3 streetPosition)
        {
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
                ownCollider.enabled = true;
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

        private void Update()
        {
            if (!GameMenu.IsPlaying) return;
            if (collected)
                return;

            UpdateLife();

            if (!wantsPickup)
                return;

            TaxiController taxi = TaxiController.Instance;
            if (IsTaxiInPickupArea(taxi))
                taxi.TryPickUpNpc(this);
        }

        public void SetInteracting(bool interacting, Transform lookTarget = null)
        {
            bool wasPaused = IsPausedByPlayer;
            isInteracting = interacting;
            interactionLookTarget = interacting ? lookTarget : null;
            UpdatePauseClock(wasPaused);
        }

        public void SetPlayerAttention(Transform lookTarget, bool attention)
        {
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
                nextRequestTime += pausedTime;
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
            if (wantsPickup && now >= requestEndTime)
            {
                CancelPickupRequest(now);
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

            if (headingToCurb)
            {
                UpdateCurbApproach(now);
                return;
            }

            if (now >= nextRequestTime)
            {
                nextRequestTime = now + Random.Range(requestDelayMin, requestDelayMax);
                if (CountActiveRequests() < maxNpcsCallingCab && Random.value <= requestChance && TryStartPickupRequest(now))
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
                if (!StreetNetwork.TryFindCurb(transform.position, streetSearchRadius, curbStandOffset, pickupRadius + 0.05f,
                    allowRoadCrossing, maxCrossingDistance, reservedPickups, pickupRadius * 2f, out Vector3 curb, out Vector3 pickup))
                    return false;
                curbPoint = curb;
                pickupPoint = pickup;
                headingToCurb = true;
                curbDeadline = now + curbWalkTimeout;
                blockedSince = 0f;
                if (!pickupRequests.Contains(this))
                    pickupRequests.Add(this);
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
                CancelPickupRequest(now);
                return;
            }

            MoveResult result = StepTowards(curbPoint, now);
            if (result == MoveResult.Arrived)
            {
                BeginWaitingForCab(now);
                return;
            }
            if (result != MoveResult.Blocked)
                return;

            Vector3 remaining = curbPoint - transform.position;
            remaining.y = 0f;
            if (remaining.magnitude <= 1.5f)
                BeginWaitingForCab(now);
            else
                CancelPickupRequest(now);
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
            bool wasRequesting = wantsPickup || headingToCurb;
            wantsPickup = false;
            headingToCurb = false;
            blockedSince = 0f;
            pickupRequests.Remove(this);
            if (pickupArea != null)
                pickupArea.SetActive(false);
            if (anim != null && anim.isActiveAndEnabled)
            {
                anim.SetBool("Cab", false);
                if (wasRequesting && !collected)
                    anim.SetTrigger("Idle");
            }
        }

        private MoveResult StepTowards(Vector3 target, float now)
        {
            Vector3 direction = target - transform.position;
            direction.y = 0f;
            float distance = direction.magnitude;
            if (distance < 0.35f)
                return MoveResult.Arrived;

            Vector3 heading = direction / distance;
            float step = Mathf.Min(walkSpeed * Time.deltaTime, distance);
            if (IsBlocked(heading, step + 0.25f))
            {
                if (blockedSince <= 0f)
                    blockedSince = now;
                return now - blockedSince > 1.25f ? MoveResult.Blocked : MoveResult.Moving;
            }

            blockedSince = 0f;
            transform.position = GroundPoint(transform.position + heading * step);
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
            if (distance <= 0f || direction.sqrMagnitude < 0.001f)
                return false;
            float radius = ownCollider != null ? Mathf.Max(0.2f, Mathf.Min(ownCollider.bounds.extents.x, ownCollider.bounds.extents.z) * 0.9f) : 0.35f;
            Vector3 feet = transform.position - Vector3.up * GroundOffset();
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
            return collider.GetComponentInParent<TaxiController>() != null || StreetNetwork.IsStreetCollider(collider);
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

        private void OnDestroy()
        {
            pickupRequests.Remove(this);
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

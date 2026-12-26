using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    public sealed class TaxiController : MonoBehaviour
    {
        [Header("==== DRIVING ====")]
        [SerializeField] private float acceleration = 18f;
        [SerializeField] private float maxSpeed = 20f;
        [SerializeField] private float reverseSpeed = 7f;
        [SerializeField] private float steering = 105f;
        [SerializeField] private float braking = 24f;
        [SerializeField] private float steeringWeight = 1f;
        [SerializeField] private float steeringResponse = 8f;
        [SerializeField] private float collisionPadding = 0.15f;
        [SerializeField, Min(0.1f)] private float vehicleWeight = 2f;
        [SerializeField, Min(0f)] private float coastDeceleration = 2.5f;
        [SerializeField, Min(0.1f)] private float wheelbase = 3f;
        [SerializeField, Range(1f, 45f)] private float maxSteerAngle = 32f;
        [SerializeField, Range(0.1f, 1f)] private float highSpeedSteering = 0.45f;
        [SerializeField, Min(0f)] private float maxPickupSpeed = 2f;

        [Header("==== REFERENCES ====")]
        [SerializeField] private Transform driverSeat;
        [SerializeField] private Transform cameraSeat;
        [SerializeField] private Transform exitPoint;
        [SerializeField] private Transform passengerSeat;

        [Header("==== ANIM OBJECTS ====")]
        [SerializeField] public GameObject RearWindow;
        [SerializeField] public GameObject CarUI;
        [SerializeField] public GameObject Balloon;

        [Header("==== SHADERS ====")]
        [SerializeField] private Shader fullscreen_Shader;
        [SerializeField] private Material material;
    

        [Header("==== INTERIOR ====")]
        [SerializeField] private GameObject interiorRoot;
        [SerializeField] private Transform steeringWheel;
        [SerializeField] private float steeringWheelMaxAngle = 135f;
        [SerializeField] private bool hideExteriorWhileDriving = false;

        [Header("==== HORN ====")]
        [SerializeField] private Key honkKey = Key.F;
        [SerializeField] private AudioClip mimeHonkClip;
        [SerializeField] private AudioClip clownHonkClip;
        [SerializeField, Range(0f, 1f)] private float honkVolume = 0.85f;
        [SerializeField, Min(0.05f)] private float honkCooldown = 0.4f;
        [SerializeField, Min(1f)] private float honkRange = 18f;
        [SerializeField, Min(0.5f)] private float honkRadius = 3.2f;
        [SerializeField, Min(0)] private int mimeHonkFavorPenalty = 1;

        private Animator rearWindowAnim;
        private Animator gpsBalloonAnim;

        private FirstPersonPlayer occupant;
        private float speed;
        private float steeringInput;
        private bool cutsceneActive;
        private bool configured;
        private bool interiorVisibleOutside;
        private PassengerNpc boardedPassenger;
        private Vector3 passengerPickupPosition;
        private PassengerDialogue passengerDialogue;
        private NpcInteraction rideInteraction;
        private AccidentDialogue rideAccidents;
        private DialoguePresentation accidentTextStyle;
        private bool interactionChatter;
        private Vector3 localVehicleCenter;
        private Vector3 localVehicleHalfExtents;
        private bool vehicleBoundsCached;
        private string pickupStatus;
        private float pickupStatusUntil;
        private float nextPickupAttemptTime;
        private float nextCollisionPenaltyTime;
        private string collisionStatus;
        private float collisionStatusUntil;
        private AudioSource hornAudio;
        private AudioClip generatedMimeClip;
        private AudioClip generatedClownClip;
        private float nextHonkTime;
        private float nextMimePenaltyTime;
        private readonly HashSet<PassengerNpc> honkedNpcs = new HashSet<PassengerNpc>();

        private Quaternion steeringWheelRestRotation = Quaternion.identity;
        private readonly List<Renderer> exteriorRenderers = new List<Renderer>();
        private readonly List<bool> exteriorRendererStates = new List<bool>();

        public static TaxiController Instance { get; private set; }
        public Transform CameraSeat => cameraSeat;
        public Transform ExitPoint => exitPoint;
        public bool IsOccupied => occupant != null;
        public Transform PassengerSeat => passengerSeat;
        public bool CutsceneActive => cutsceneActive;
        public float Speed => speed;
        public bool HasPassenger => boardedPassenger != null;
        public GameObject InteriorRoot => interiorRoot;
        public float CruiseSpeed => maxSpeed * (CarShop.Instance == null ? 1f : CarShop.Instance.SpeedMultiplier);
        public int DrivingScore { get; private set; } = 100;

        Renderer rend;
        
        public int AwardSafeDeliveryScore(int amount)
        {
            int previous = DrivingScore;
            DrivingScore = Mathf.Clamp(DrivingScore + Mathf.Max(0, amount), 0, 100);
            return DrivingScore - previous;
        }

        public void SetDrivingScore(int score)
        {
            DrivingScore = Mathf.Clamp(score, 0, 100);
        }

        public bool IsNearPickupPoint(Vector3 point, float radius)
        {
            GetWorldVehicleBounds(transform.rotation, out Vector3 center, out Vector3 halfExtents);
            Vector3 local = Quaternion.Inverse(transform.rotation) * (point - center);
            float x = Mathf.Max(0f, Mathf.Abs(local.x) - halfExtents.x);
            float z = Mathf.Max(0f, Mathf.Abs(local.z) - halfExtents.z);
            return Mathf.Abs(point.y - center.y) <= halfExtents.y + 2f && x * x + z * z <= radius * radius;
        }

        private void Awake()
        {


            if (Balloon != null)
                gpsBalloonAnim = Balloon.GetComponent<Animator>();

            if (RearWindow != null)
                rearWindowAnim = RearWindow.GetComponent<Animator>();
            Configure();
        }

        public void Configure()
        {
            if (configured)
                return;
            configured = true;
            Instance = this;

            if (driverSeat == null)
                driverSeat = CreatePoint("Driver Seat", new Vector3(0f, 1.1f, 0.35f));
            if (cameraSeat == null)
                cameraSeat = CreatePoint("Camera Seat", new Vector3(0f, 1.45f, 0.25f));
            if (exitPoint == null)
                exitPoint = CreatePoint("Exit Point", new Vector3(-2.2f, 0f, 0f));
            if (passengerSeat == null)
                passengerSeat = CreatePoint("Passenger Seat", new Vector3(0f, 0.9f, -1.15f));

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            if (colliders.Length == 0)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(2f, 1.5f, 4f);
                box.center = new Vector3(0f, 0.75f, 0f);
            }

            CacheVehicleBounds();

            Rigidbody body = GetComponent<Rigidbody>();
            if (body == null)
                body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            if (interiorRoot == null)
            {
                Transform interior = transform.Find("Car Interior");
                if (interior != null)
                    interiorRoot = interior.gameObject;
            }
            if (steeringWheel == null && interiorRoot != null)
                steeringWheel = interiorRoot.transform.Find("Front/Steering Column/Steering Wheel");

            if (steeringWheel != null)
                steeringWheelRestRotation = steeringWheel.localRotation;

            interiorVisibleOutside = interiorRoot != null && interiorRoot.activeSelf;

            CollectExteriorRenderers();

            SetInteriorVisible(false);
            if (CarUI != null)
                CarUI.SetActive(false);

            hornAudio = GetComponent<AudioSource>();
            if (hornAudio == null)
            {
                hornAudio = gameObject.AddComponent<AudioSource>();
                hornAudio.playOnAwake = false;
                hornAudio.spatialBlend = 0f;
            }

            Debug.Log($"[TaxiController] Configured on {gameObject.name}");
        }

        private void Update()
        {
            //not supposed to be in update, 
            //there was a whole if statement, but im just leaving the important code here:

            if (FavorManager.Instance != null)
                Shader.SetGlobalFloat("_FavorTransition", FavorManager.Instance.CurrentFavor);
            

            //FavorManager.Instance.CurrentFavor

            if (gpsBalloonAnim != null && DayNightSystem.Instance != null)
                gpsBalloonAnim.SetFloat("Energy", DayNightSystem.Instance.Energy);

            if (!GameMenu.IsPlaying) return;
            if (occupant == null)
                return;

            if (cutsceneActive || DayNightSystem.IsResting)
            {
                speed = 0f;
                steeringInput = 0f;
                return;
            }

            rideAccidents?.Tick(Time.deltaTime);
            if (boardedPassenger != null && rideInteraction != null && rideAccidents?.CurrentLine == null)
                rideInteraction.TickRide(Time.deltaTime);
            if (boardedPassenger != null && passengerDialogue != null &&
                rideAccidents?.CurrentLine == null)
                passengerDialogue.Tick(Time.deltaTime);

            float throttle = 0f;
            if (Keyboard.current != null && !CityMap.IsOpen)
            {
                throttle = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);
            }

            bool brakeHeld = CityMap.IsOpen || (Keyboard.current != null && Keyboard.current.spaceKey.isPressed);
            bool changingDirection = throttle != 0f && speed * throttle < 0f;
            float target = brakeHeld || changingDirection ? 0f : throttle >= 0f ? throttle * CruiseSpeed : throttle * reverseSpeed;
            float accelerationBonus = CarShop.Instance == null ? 1f : CarShop.Instance.AccelerationMultiplier;
            float rate = brakeHeld || changingDirection ? braking : throttle == 0f ? coastDeceleration : acceleration * accelerationBonus / Mathf.Max(0.1f, vehicleWeight);
            speed = Mathf.MoveTowards(speed, target, Mathf.Max(0f, rate) * Time.deltaTime);
            if (throttle == 0f && Mathf.Abs(speed) < 0.05f)
                speed = 0f;

            float steeringTarget = 0f;
            if (Keyboard.current != null && !CityMap.IsOpen)
                steeringTarget = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);

            steeringInput = Mathf.MoveTowards(steeringInput, steeringTarget, steeringResponse / Mathf.Max(0.1f, vehicleWeight) * Time.deltaTime);
            float speedRatio = Mathf.Clamp01(Mathf.Abs(speed) / Mathf.Max(0.1f, CruiseSpeed));
            float steerAngle = Mathf.Clamp(steeringInput * maxSteerAngle * (steering / 105f) * steeringWeight,
                -45f, 45f) * Mathf.Lerp(1f, highSpeedSteering, speedRatio);
            float steeringAmount = speed / Mathf.Max(0.1f, wheelbase) * Mathf.Tan(steerAngle * Mathf.Deg2Rad) * Mathf.Rad2Deg;
            Quaternion previousRotation = transform.rotation;
            Quaternion nextRotation = previousRotation * Quaternion.Euler(0f, steeringAmount * Time.deltaTime, 0f);
            TryRotate(nextRotation);
            MoveWithCollision(speed * Time.deltaTime);

            DeliveryManager.Instance?.TryCompleteAtTaxi(transform.position);

            if (Keyboard.current != null && !CityMap.IsOpen && Keyboard.current.qKey.wasPressedThisFrame && rearWindowAnim != null)
            {
                rearWindowAnim.SetTrigger("Close_open");
            }

            if (Keyboard.current != null && !CityMap.IsOpen && honkKey != Key.None && Keyboard.current[honkKey].wasPressedThisFrame)
            {
                Honk();
            }
        }

        private void LateUpdate()
        {
            if (steeringWheel == null)
                return;

            Quaternion targetRotation = steeringWheelRestRotation * Quaternion.Euler(0f, 0f, -steeringInput * steeringWheelMaxAngle);
            steeringWheel.localRotation = Quaternion.Slerp(steeringWheel.localRotation, targetRotation, 1f - Mathf.Exp(-15f * Time.deltaTime));
        }

        private void Honk()
        {
            if (Time.time < nextHonkTime)
                return;
            nextHonkTime = Time.time + honkCooldown;

            bool hasClownHorn = CarShop.ClownHornUnlocked;
            AudioClip clip = hasClownHorn ? GetClownHonkClip() : GetMimeHonkClip();
            if (hornAudio != null && clip != null)
                hornAudio.PlayOneShot(clip, honkVolume);

            honkedNpcs.Clear();
            bool annoyedStreetNpc = false;
            Vector3 origin = transform.position + Vector3.up * 0.9f + transform.forward * 0.6f;

            Collider[] nearHits = Physics.OverlapSphere(origin + transform.forward * (honkRadius * 0.5f), honkRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in nearHits)
                annoyedStreetNpc |= TryAlertNpcFromCollider(hit);

            RaycastHit[] forwardHits = Physics.SphereCastAll(origin, honkRadius, transform.forward, honkRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in forwardHits)
                annoyedStreetNpc |= TryAlertNpcFromCollider(hit.collider);

            if (!hasClownHorn && mimeHonkFavorPenalty > 0 && annoyedStreetNpc && Time.time >= nextMimePenaltyTime)
            {
                nextMimePenaltyTime = Time.time + 2.5f;
                FavorManager.EnsureInstance().AddFavor(-mimeHonkFavorPenalty);
                collisionStatus = $"Mime horn annoyed people! -{mimeHonkFavorPenalty} favor";
                collisionStatusUntil = Time.time + 2.5f;
            }
        }

        private bool TryAlertNpcFromCollider(Collider collider)
        {
            if (collider == null || IsOwnCollider(collider))
                return false;
            PassengerNpc npc = collider.GetComponentInParent<PassengerNpc>();
            if (npc == null || honkedNpcs.Contains(npc))
                return false;
            Vector3 toNpc = npc.transform.position - transform.position;
            toNpc.y = 0f;
            if (Vector3.Dot(toNpc, transform.forward) < -0.5f)
                return false;
            bool onStreet = StreetNetwork.IsOnRoad(npc.transform.position);
            if (!npc.ReactToHonk(transform.position, transform.forward, transform.right))
                return false;
            honkedNpcs.Add(npc);
            return onStreet;
        }

        private AudioClip GetMimeHonkClip()
        {
            if (mimeHonkClip != null)
                return mimeHonkClip;
            if (generatedMimeClip != null)
                return generatedMimeClip;

            const int sampleRate = 44100;
            int sampleCount = Mathf.RoundToInt(sampleRate * 0.32f);
            float[] samples = new float[sampleCount];
            float phase1 = 0f;
            float phase2 = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float progress = i / (float)sampleCount;
                float envelope = Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI);
                envelope *= progress < 0.08f ? progress / 0.08f : 1f;
                float freq = Mathf.Lerp(210f, 165f, progress) + Mathf.Sin(t * 55f) * 18f;
                phase1 += 2f * Mathf.PI * freq / sampleRate;
                phase2 += 2f * Mathf.PI * (freq * 1.41f) / sampleRate;
                float buzz = Mathf.Clamp(Mathf.Sin(phase1) * 2.2f, -0.8f, 0.8f) * 0.55f + Mathf.Sin(phase2) * 0.3f;
                float breath = (Mathf.PerlinNoise(t * 900f, 1.7f) - 0.5f) * 0.5f;
                samples[i] = Mathf.Clamp((buzz + breath) * envelope * 0.7f, -1f, 1f);
            }
            generatedMimeClip = AudioClip.Create("MimeHonk", sampleCount, 1, sampleRate, false);
            generatedMimeClip.SetData(samples, 0);
            return generatedMimeClip;
        }

        private AudioClip GetClownHonkClip()
        {
            if (clownHonkClip != null)
                return clownHonkClip;
            if (generatedClownClip != null)
                return generatedClownClip;

            const int sampleRate = 44100;
            int sampleCount = Mathf.RoundToInt(sampleRate * 0.42f);
            float[] samples = new float[sampleCount];
            float phase = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float env = 0f;
                float baseFreq = 440f;
                if (t < 0.16f)
                {
                    float p = t / 0.16f;
                    env = Mathf.Sin(p * Mathf.PI);
                    baseFreq = Mathf.Lerp(390f, 470f, Mathf.Sin(p * Mathf.PI));
                }
                else if (t >= 0.2f && t < 0.4f)
                {
                    float p = (t - 0.2f) / 0.2f;
                    env = Mathf.Sin(p * Mathf.PI);
                    baseFreq = Mathf.Lerp(430f, 540f, Mathf.Sin(p * Mathf.PI));
                }
                phase += 2f * Mathf.PI * baseFreq / sampleRate;
                float reed = Mathf.Sin(phase) * 0.5f + Mathf.Sin(phase * 2f) * 0.32f +
                    Mathf.Sin(phase * 3f) * 0.18f + Mathf.Sin(phase * 4f) * 0.08f;
                samples[i] = Mathf.Clamp(reed * env * 0.85f, -1f, 1f);
            }
            generatedClownClip = AudioClip.Create("ClownHonk", sampleCount, 1, sampleRate, false);
            generatedClownClip.SetData(samples, 0);
            return generatedClownClip;
        }

        public void TryEnter(FirstPersonPlayer player)
        {
            if (IsOccupied || player == null)
            {
                Debug.Log($"[TaxiController] Entry failed: occupied={IsOccupied}, player={player != null}");
                return;
            }

            Debug.Log($"[TaxiController] Player entering taxi");
            Enter(player);
        }

        public void TryPickUpNpc(PassengerNpc npc)
        {
            if (occupant == null || npc == null || !npc.IsTaxiInPickupArea(this) || cutsceneActive || DayNightSystem.IsResting)
                return;

            pickupStatusUntil = Time.time + 0.25f;
            if (boardedPassenger != null)
            {
                pickupStatus = "Finish your current delivery first";
                return;
            }
            if (Mathf.Abs(speed) > maxPickupSpeed)
            {
                pickupStatus = "Hold SPACE to slow down and pick up the passenger";
                return;
            }
            if (DeliveryManager.Instance == null)
            {
                pickupStatus = "Pickup unavailable: no Delivery Manager in this scene";
                return;
            }
            if (Time.time < nextPickupAttemptTime)
                return;
            nextPickupAttemptTime = Time.time + 1f;

            if (DeliveryManager.Instance.TryPickupNpc(npc))
            {
                pickupStatus = null;
                passengerPickupPosition = npc.transform.position;
                boardedPassenger = npc;
                npc.BoardTaxi(passengerSeat);
                cutsceneActive = true;
                speed = 0f;
                steeringInput = 0f;
                if (occupant.ViewCamera != null)
                    occupant.BeginPickupCutscene(npc, DeliveryManager.Instance.CurrentDestinationName, EndPickupCutscene);
                else
                    EndPickupCutscene();
            }
            else
                pickupStatus = "Pickup unavailable: no clear drop-off location";
        }

        private void EndPickupCutscene()
        {
            cutsceneActive = false;
            if (boardedPassenger == null)
                return;

            rideInteraction = boardedPassenger.GetComponentInChildren<NpcInteraction>();
            passengerDialogue = boardedPassenger.GetComponentInChildren<PassengerDialogue>();
            if (rideInteraction != null && !rideInteraction.isActiveAndEnabled)
                rideInteraction = null;
            if (passengerDialogue != null && !passengerDialogue.isActiveAndEnabled)
                passengerDialogue = null;
            interactionChatter = rideInteraction != null && rideInteraction.BeginRide();
            if (passengerDialogue != null && !interactionChatter)
                passengerDialogue.BeginRide();
            else
                passengerDialogue?.EndRide();
            bool useInteraction = rideInteraction != null && (passengerDialogue == null ||
                rideInteraction.AccidentComments.HasCustomLines ||
                (!passengerDialogue.AccidentComments.HasCustomLines && interactionChatter));
            rideAccidents = useInteraction ? rideInteraction.AccidentComments : passengerDialogue?.AccidentComments;
            accidentTextStyle = useInteraction ? rideInteraction.TextStyle : passengerDialogue?.TextStyle;
            rideAccidents?.Reset();
        }

        private string CurrentRideLine
        {
            get
            {
                if (rideAccidents?.CurrentLine != null)
                    return rideAccidents.CurrentLine;
                if (!interactionChatter && passengerDialogue != null && passengerDialogue.isActiveAndEnabled)
                    return passengerDialogue.CurrentLine;
                if (rideInteraction != null && rideInteraction.isActiveAndEnabled)
                    return rideInteraction.CurrentRideLine;
                return null;
            }
        }

        private void EndRideDialogue()
        {
            rideAccidents?.Reset();
            rideAccidents = null;
            accidentTextStyle = null;
            interactionChatter = false;
            if (passengerDialogue != null)
                passengerDialogue.EndRide();
            passengerDialogue = null;
            if (rideInteraction != null)
                rideInteraction.EndRide();
            rideInteraction = null;
        }

        private void Enter(FirstPersonPlayer player)
        {
            if (CarUI != null)
                CarUI.SetActive(true);
            occupant = player;
            DayNightSystem.EnsureInstance().StartShift();
            SetInteriorVisible(true);
            player.SetDriving(true, driverSeat, this);
            Debug.Log($"[TaxiController] Player is now driving");
        }

        public void TryExit(FirstPersonPlayer player)
        {
            if (!cutsceneActive && !DayNightSystem.IsResting && Mathf.Abs(speed) < 0.5f && player != null && occupant == player)
                Exit();
        }

        public void StopDriving()
        {
            speed = 0f;
            steeringInput = 0f;
        }

        private void Exit()
        {
            if (CarUI != null)
                CarUI.SetActive(false);
            Debug.Log($"[TaxiController] Player exiting taxi");
            FirstPersonPlayer player = occupant;
            occupant = null;
            speed = 0f;
            steeringInput = 0f;
            cutsceneActive = false;
            SetInteriorVisible(false);
            player.SetDriving(false, driverSeat, this);
        }

        public void CompletePassengerRide(Vector3 streetPosition, Transform arrivalBuilding = null, Transform entrance = null)
        {
            EndRideDialogue();

            if (boardedPassenger == null)
                return;

            PassengerNpc passenger = boardedPassenger;
            boardedPassenger = null;
            passenger.Disembark(streetPosition);
            if (arrivalBuilding != null)
                passenger.BeginBuildingArrival(arrivalBuilding, entrance);
        }

        public void CancelPassengerRide()
        {
            CompletePassengerRide(passengerPickupPosition);
        }

        private void OnDisable()
        {
            EndRideDialogue();
        }

        private void OnDestroy()
        {
            if (generatedMimeClip != null)
                Destroy(generatedMimeClip);
            if (generatedClownClip != null)
                Destroy(generatedClownClip);
            if (Instance == this)
                Instance = null;
        }

        public bool HudVisible => isActiveAndEnabled && IsOccupied && !DayNightSystem.IsResting;
        public string CollisionNotice => HudVisible && Time.time < collisionStatusUntil ? collisionStatus : null;
        public string PickupNotice => HudVisible && !cutsceneActive && Time.time < pickupStatusUntil ? pickupStatus : null;
        public string RideLine => HudVisible && !cutsceneActive && boardedPassenger != null ? CurrentRideLine : null;
        public string RideSpeaker => rideInteraction != null ? rideInteraction.DisplayName : boardedPassenger != null ? boardedPassenger.name : null;
        public bool RideAccident => rideAccidents?.CurrentLine != null;
        public DialoguePresentation RideTextStyle => RideAccident ? accidentTextStyle :
            interactionChatter ? rideInteraction?.TextStyle : passengerDialogue?.TextStyle;

        private void CollectExteriorRenderers()
        {
            exteriorRenderers.Clear();
            exteriorRendererStates.Clear();
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;
                if (interiorRoot != null && renderer.transform.IsChildOf(interiorRoot.transform))
                    continue;
                if (steeringWheel != null && renderer.transform.IsChildOf(steeringWheel))
                    continue;
                if (RearWindow != null && renderer.transform.IsChildOf(RearWindow.transform))
                    continue;
                if (CarUI != null && renderer.transform.IsChildOf(CarUI.transform))
                    continue;
                if (passengerSeat != null && renderer.transform.IsChildOf(passengerSeat))
                    continue;
                exteriorRenderers.Add(renderer);
                exteriorRendererStates.Add(renderer.enabled);
            }
        }

        private void SetInteriorVisible(bool visible)
        {
            bool showInterior = visible || interiorVisibleOutside;
            if (interiorRoot != null && interiorRoot != gameObject && interiorRoot.activeSelf != showInterior)
                interiorRoot.SetActive(showInterior);

            if (!hideExteriorWhileDriving)
                return;

            for (int i = 0; i < exteriorRenderers.Count; i++)
            {
                Renderer renderer = exteriorRenderers[i];
                if (renderer != null)
                    renderer.enabled = !visible && exteriorRendererStates[i];
            }
        }

        private void MoveWithCollision(float distance)
        {
            if (Mathf.Abs(distance) < 0.001f)
                return;

            Vector3 direction = transform.forward * Mathf.Sign(distance);
            float remaining = Mathf.Abs(distance);
            float allowed = GetClearDistance(direction, remaining, out Vector3 normal);
            transform.position += direction * allowed;
            if (allowed >= remaining)
                return;

            normal.y = 0f;
            normal.Normalize();
            Vector3 slide = Vector3.ProjectOnPlane(direction, normal);
            RegisterCollision(Mathf.Abs(speed) * Mathf.Abs(Vector3.Dot(direction, normal)));
            if (slide.magnitude < 0.5f)
            {
                speed = 0f;
                return;
            }

            float slideDistance = (remaining - allowed) * slide.magnitude;
            float slideAllowed = GetClearDistance(slide.normalized, slideDistance, out _);
            transform.position += slide.normalized * slideAllowed;
            speed = slideAllowed < slideDistance ? 0f :
                Mathf.MoveTowards(speed, 0f, (1f - slide.magnitude) * braking * Time.deltaTime);
        }

        private float GetClearDistance(Vector3 direction, float distance, out Vector3 normal)
        {
            normal = -direction;
            GetWorldVehicleBounds(transform.rotation, out Vector3 center, out Vector3 halfExtents);
            float skin = Mathf.Max(0f, collisionPadding);
            RaycastHit[] hits = Physics.BoxCastAll(center, halfExtents, direction, transform.rotation,
                distance + skin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closestHit = Mathf.Infinity;
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance >= closestHit || !IsBlocking(hit.collider, hit.normal, center.y - halfExtents.y))
                    continue;
                if (hit.distance <= 0f && IsPedestrian(hit.collider) && Vector3.Dot(direction, hit.collider.bounds.center - center) <= 0f)
                    continue;

                closestHit = hit.distance;
                normal = hit.normal;
            }
            return Mathf.Clamp(closestHit - skin, 0f, distance);
        }

        private void RegisterCollision(float impactSpeed)
        {
            if (impactSpeed < 1.5f || Time.time < nextCollisionPenaltyTime)
                return;
            nextCollisionPenaltyTime = Time.time + 1f;
            float protection = CarShop.Instance == null ? 1f : CarShop.Instance.CollisionPenaltyMultiplier;
            float severity = Mathf.Clamp01(impactSpeed / Mathf.Max(1f, CruiseSpeed));
            int scoreLoss = Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(2f, 10f, severity) * protection));
            DrivingScore = Mathf.Max(0, DrivingScore - scoreLoss);
            collisionStatus = $"Collision! -{scoreLoss} driving score";
            if (HasPassenger)
            {
                int favorLoss = Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(1f, 4f, severity) * protection));
                FavorManager.EnsureInstance().AddFavor(-favorLoss);
                DeliveryManager.Instance?.RecordCollision(severity, protection);
                rideAccidents?.React(impactSpeed);
                collisionStatus += $", -{favorLoss} favor";
            }
            collisionStatusUntil = Time.time + 3f;
        }

        private void CacheVehicleBounds()
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            Bounds localBounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            foreach (Collider collider in colliders)
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger)
                    continue;

                BoxCollider box = collider as BoxCollider;
                Bounds sourceBounds = box != null ? new Bounds(box.center, box.size) : collider.bounds;
                Vector3 min = sourceBounds.min;
                Vector3 max = sourceBounds.max;
                Vector3[] corners =
                {
                    new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
                    new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
                    new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
                    new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z)
                };
                foreach (Vector3 corner in corners)
                {
                    Vector3 worldCorner = box != null ? box.transform.TransformPoint(corner) : corner;
                    Vector3 localCorner = transform.InverseTransformPoint(worldCorner);
                    if (hasBounds)
                        localBounds.Encapsulate(localCorner);
                    else
                    {
                        localBounds = new Bounds(localCorner, Vector3.zero);
                        hasBounds = true;
                    }
                }
            }

            if (!hasBounds)
            {
                localBounds = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(2f, 1.5f, 4f));
            }

            localVehicleCenter = localBounds.center;
            localVehicleHalfExtents = localBounds.extents;
            vehicleBoundsCached = true;
        }

        private bool TryRotate(Quaternion rotation)
        {
            if (CanOccupy(rotation, Vector3.zero))
            {
                transform.rotation = rotation;
                return true;
            }

            float slide = localVehicleHalfExtents.magnitude * Mathf.Sin(Quaternion.Angle(transform.rotation, rotation) * Mathf.Deg2Rad) + 0.02f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 offset = transform.right * (side * slide);
                if (!CanOccupy(rotation, offset))
                    continue;
                transform.position += offset;
                transform.rotation = rotation;
                return true;
            }
            return false;
        }

        private bool CanOccupy(Quaternion rotation, Vector3 offset)
        {
            if (!vehicleBoundsCached)
                CacheVehicleBounds();

            Quaternion startRotation = transform.rotation;
            float angle = Quaternion.Angle(startRotation, rotation);
            if (angle < 0.0001f)
                return true;

            int steps = Mathf.Max(1, Mathf.CeilToInt(angle / 5f));
            GetWorldVehicleBounds(startRotation, out Vector3 startCenter, out Vector3 startExtents);
            float radius = Vector3.Distance(transform.position, startCenter) + startExtents.magnitude;
            float sweepMargin = 2f * radius * Mathf.Sin(angle / steps * Mathf.Deg2Rad * 0.25f);
            for (int i = 1; i <= steps; i++)
            {
                Quaternion testRotation = Quaternion.Slerp(startRotation, rotation, i / (float)steps);
                GetWorldVehicleBounds(testRotation, out Vector3 center, out Vector3 halfExtents);
                Collider[] hits = Physics.OverlapBox(center + offset, halfExtents + Vector3.one * (Mathf.Max(0f, collisionPadding) * 0.25f + sweepMargin),
                    testRotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                foreach (Collider hit in hits)
                {
                    if (IsBlocking(hit, Vector3.zero, center.y - halfExtents.y) && !IsPedestrian(hit))
                        return false;
                }
            }

            return true;
        }

        private void GetWorldVehicleBounds(Quaternion rotation, out Vector3 center, out Vector3 halfExtents)
        {
            Vector3 scale = transform.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            center = transform.position + rotation * Vector3.Scale(localVehicleCenter, scale);
            halfExtents = Vector3.Scale(localVehicleHalfExtents, scale);
        }

        private bool IsBlocking(Collider collider, Vector3 hitNormal, float vehicleBottom)
        {
            if (collider == null || !collider.enabled || collider.isTrigger || IsOwnCollider(collider))
                return false;
            if (collider.bounds.max.y <= vehicleBottom + 0.01f)
                return false;
            if (hitNormal.sqrMagnitude > 0.01f && hitNormal.y > 0.65f)
                return false;
            return true;
        }

        private static bool IsPedestrian(Collider collider)
        {
            return collider.GetComponentInParent<PassengerNpc>() != null;
        }

        private bool IsOwnCollider(Collider collider)
        {
            return collider.transform == transform || collider.transform.IsChildOf(transform);
        }

        private Transform CreatePoint(string pointName, Vector3 localPosition)
        {
            GameObject point = new GameObject(pointName);
            point.transform.SetParent(transform);
            point.transform.localPosition = localPosition;
            point.transform.localRotation = Quaternion.identity;
            return point.transform;
        }
    }
}

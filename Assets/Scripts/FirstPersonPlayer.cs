using UnityEngine;
using UnityEngine.InputSystem;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    public sealed class FirstPersonPlayer : MonoBehaviour
    {
        [Header("==== MOVEMENT ====")]
        [SerializeField] private float walkSpeed = 5f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float interactionDistance = 5f;

        [Header("==== LOOK ====")]
        [SerializeField] private float lookSensitivity = 0.08f;
        [SerializeField] private float lookLimit = 85f;

        [Header("==== LOOK BEHIND ====")]
        [SerializeField] private float lookBehindAngle = 180f;
        [SerializeField] private float lookBehindSpeed = 4f;

        [Header("==== NPC TARGETING ====")]
        [Tooltip("Layers that can be hit when aiming at NPCs. Anything on these layers also blocks line of sight.")]
        [SerializeField] private LayerMask npcTargetMask = Physics.DefaultRaycastLayers;
        [Tooltip("Radius of the forgiving sphere cast used when the crosshair just misses an NPC.")]
        [SerializeField, Min(0f)] private float aimAssistRadius = 0.35f;
        [Tooltip("NPCs within this many degrees of the crosshair can still be targeted if nothing blocks the view.")]
        [SerializeField, Range(0f, 45f)] private float aimAssistAngle = 12f;
        [Tooltip("How strongly the current target is kept while the crosshair drifts, to stop the prompt flickering between NPCs.")]
        [SerializeField, Range(0f, 0.9f)] private float targetStickiness = 0.35f;

        [Header("==== REFERENCES ====")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private GameObject ui;

        private CharacterController controller;
        private Renderer[] bodyRenderers;
        private float verticalVelocity;
        private float pitch;
        private bool driving;
        private bool pickupCutscene;
        private bool configured;
        private System.Action pickupCutsceneFinished;
        private string pickupMessage;
        private float lookBehindBlend;
        private float interiorYaw;
        private float interiorPitch;
        private NpcInteraction hoveredNpc;
        private NpcInteraction activeNpcInteraction;
        private GUIStyle interactionPromptStyle;
        private GUIStyle pickupMessageStyle;
        private NpcInteraction promptNpc;
        private string promptName;
        private string promptText;
        private readonly RaycastHit[] targetHits = new RaycastHit[32];


        public Camera ViewCamera => viewCamera;
        public GameObject UI => ui;
        public bool IsDriving => driving;

        private void Awake()
        {
            if (configured)
                return;
            Configure(viewCamera != null ? viewCamera : Camera.main);
        }

        public void Configure(Camera camera)
        {
            if (configured)
                return;
            configured = true;
            viewCamera = camera != null ? camera : Camera.main;
            if (viewCamera == null)
                return;
            controller = GetComponent<CharacterController>();
            if (controller == null)
                controller = gameObject.AddComponent<CharacterController>();

            controller.height = 3.0f;
            controller.radius = 0.35f;
            controller.center = Vector3.up * 0.9f;
            controller.stepOffset = 0.35f;
            controller.slopeLimit = 50f;

            CapsuleCollider oldCollider = GetComponent<CapsuleCollider>();
            if (oldCollider != null)
                oldCollider.enabled = false;

            bodyRenderers = GetComponentsInChildren<Renderer>(true);
            viewCamera.transform.SetParent(transform);
            viewCamera.transform.localPosition = new Vector3(0f, 0.72f, 0.08f);
            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            viewCamera.enabled = true;

            AudioListener listener = viewCamera.GetComponent<AudioListener>();
            if (listener == null)
                listener = viewCamera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;

            SetBodyVisible(false);
            Debug.Log($"[FirstPersonPlayer] Configured on {gameObject.name}");
        }

        private void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void Update()
        {
            if (!GameMenu.IsPlaying || DayNightSystem.IsResting) return;
            if (driving)
            {
                if (pickupCutscene)
                    return;
                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                    TaxiController.Instance?.TryExit(this);
                return;
            }

            if (controller == null || viewCamera == null)
                return;

            Look();
            Move();

            if (pickupCutscene)
            {
                SetHoveredNpc(null);
                return;
            }

            if (activeNpcInteraction != null)
            {
                if (!activeNpcInteraction.IsInteracting)
                    activeNpcInteraction = null;
                else if (Vector3.Distance(transform.position, activeNpcInteraction.transform.position) >
                    activeNpcInteraction.InteractionRange + 1.5f)
                {
                    activeNpcInteraction.EndInteraction(false);
                    activeNpcInteraction = null;
                    SetHoveredNpc(null);
                    return;
                }
            }

            SetHoveredNpc(activeNpcInteraction == null ? FindHoveredNpc() : null);
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (activeNpcInteraction != null)
                {
                    activeNpcInteraction.AdvanceInteraction();
                    if (activeNpcInteraction != null && !activeNpcInteraction.IsInteracting)
                        activeNpcInteraction = null;
                }
                else if (hoveredNpc != null)
                {
                    activeNpcInteraction = hoveredNpc;
                    hoveredNpc.StartInteraction(this);
                    if (activeNpcInteraction != null && !activeNpcInteraction.IsInteracting)
                        activeNpcInteraction = null;
                    SetHoveredNpc(null);
                }
                else
                    TryEnterTaxi();
            }
        }

        private void SetHoveredNpc(NpcInteraction npc)
        {
            if (npc == hoveredNpc)
                return;
            if (hoveredNpc != null)
                hoveredNpc.SetHovered(false, null);
            hoveredNpc = npc;
            if (hoveredNpc != null)
                hoveredNpc.SetHovered(true, transform);
        }

        private NpcInteraction FindHoveredNpc()
        {
            if (NpcInteraction.Active.Count == 0)
                return null;

            Vector3 origin = viewCamera.transform.position;
            Vector3 forward = viewCamera.transform.forward;
            float reach = interactionDistance;
            foreach (NpcInteraction candidate in NpcInteraction.Active)
            {
                if (candidate != null)
                    reach = Mathf.Max(reach, candidate.InteractionRange + 1f);
            }

            float blockingDistance = reach;
            if (TryGetNearestHit(Physics.RaycastNonAlloc(origin, forward, targetHits, reach, npcTargetMask, QueryTriggerInteraction.Ignore),
                out RaycastHit rayHit))
            {
                NpcInteraction npc = NpcInteraction.FromCollider(rayHit.collider);
                if (npc != null && npc.CanInteract(transform.position))
                    return npc;
                blockingDistance = rayHit.distance;
            }

            if (aimAssistRadius > 0f && TryGetNearestHit(Physics.SphereCastNonAlloc(origin, aimAssistRadius, forward, targetHits, reach,
                npcTargetMask, QueryTriggerInteraction.Ignore), out RaycastHit sphereHit))
            {
                NpcInteraction npc = NpcInteraction.FromCollider(sphereHit.collider);
                if (npc != null && sphereHit.distance <= blockingDistance + aimAssistRadius && npc.CanInteract(transform.position))
                    return npc;
            }

            NpcInteraction best = null;
            float bestScore = float.PositiveInfinity;
            foreach (NpcInteraction candidate in NpcInteraction.Active)
            {
                if (candidate == null || !candidate.CanInteract(transform.position))
                    continue;

                Vector3 focus = candidate.FocusPoint;
                Vector3 toFocus = focus - origin;
                float distance = toFocus.magnitude;
                if (distance < 0.01f)
                    continue;

                bool sticky = candidate == hoveredNpc;
                float allowedAngle = Mathf.Max(aimAssistAngle, Mathf.Atan2(0.45f, distance) * Mathf.Rad2Deg);
                if (sticky)
                    allowedAngle *= 1f + targetStickiness;
                float angle = Vector3.Angle(forward, toFocus);
                if (angle > allowedAngle || !HasLineOfSight(origin, focus, distance, candidate))
                    continue;

                float score = angle / Mathf.Max(0.01f, allowedAngle) + distance / Mathf.Max(0.01f, candidate.InteractionRange) * 0.5f;
                if (sticky)
                    score *= 1f - targetStickiness;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
            return best;
        }

        private bool TryGetNearestHit(int count, out RaycastHit nearest)
        {
            nearest = default;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = targetHits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.distance >= nearestDistance)
                    continue;
                nearest = hit;
                nearestDistance = hit.distance;
            }
            return nearestDistance < float.PositiveInfinity;
        }

        private bool HasLineOfSight(Vector3 origin, Vector3 focus, float distance, NpcInteraction target)
        {
            int count = Physics.RaycastNonAlloc(origin, (focus - origin) / distance, targetHits, distance,
                npcTargetMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = targetHits[i].collider;
                if (hit == null || hit.transform.IsChildOf(transform) || target.Owns(hit))
                    continue;
                return false;
            }
            return true;
        }

        private void OnDisable()
        {
            if (activeNpcInteraction != null)
                activeNpcInteraction.EndInteraction(false);
            activeNpcInteraction = null;
            SetHoveredNpc(null);
        }

        private void LateUpdate()
        {
            if (!GameMenu.IsPlaying || DayNightSystem.IsResting || !driving || pickupCutscene || viewCamera == null)
                return;

            if (Mouse.current != null && Mouse.current.rightButton.isPressed)
            {
                Vector2 delta = Mouse.current.delta.ReadValue() * lookSensitivity;
                interiorYaw = Mathf.Repeat(interiorYaw + delta.x + 180f, 360f) - 180f;
                interiorPitch = Mathf.Clamp(interiorPitch - delta.y, -lookLimit, lookLimit);
            }
            else
            {
                float blend = 1f - Mathf.Exp(-10f * Time.deltaTime);
                interiorYaw = Mathf.LerpAngle(interiorYaw, 0f, blend);
                interiorPitch = Mathf.Lerp(interiorPitch, 0f, blend);
            }

            bool held = Keyboard.current != null && Keyboard.current.fKey.isPressed;
            float target = held ? 1f : 0f;
            lookBehindBlend = Mathf.MoveTowards(lookBehindBlend, target, Mathf.Max(0f, lookBehindSpeed) * Time.deltaTime);
            float eased = Mathf.SmoothStep(0f, 1f, lookBehindBlend);
            viewCamera.transform.localRotation = Quaternion.Euler(interiorPitch, interiorYaw + lookBehindAngle * eased, 0f);
        }

        private void TryEnterTaxi()
        {
            if (TaxiController.Instance == null)
            {
                Debug.Log("[FirstPersonPlayer] No taxi instance found!");
                return;
            }

            float distance = Vector3.Distance(transform.position, TaxiController.Instance.transform.position);
            Debug.Log($"[FirstPersonPlayer] Distance to taxi: {distance:F2}m (max: {interactionDistance}m)");
            
            if (distance <= interactionDistance)
            {
                TaxiController.Instance.TryEnter(this);
            }
            else
            {
                Debug.Log($"[FirstPersonPlayer] Too far from taxi");
            }
        }

        public void SetDriving(bool value, Transform seat, TaxiController taxi)
        {
            if (value)
            {
                if (activeNpcInteraction != null)
                    activeNpcInteraction.EndInteraction(false);
                activeNpcInteraction = null;
                SetHoveredNpc(null);
            }
            Debug.Log($"[FirstPersonPlayer] SetDriving called: value={value}");
            driving = value;
            verticalVelocity = 0f;
            lookBehindBlend = 0f;
            interiorYaw = 0f;
            interiorPitch = 0f;
            if (controller != null)
                controller.enabled = false;

            if (value)
            {
                transform.SetParent(seat, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
                viewCamera.transform.SetParent(taxi.CameraSeat);
                viewCamera.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                viewCamera.transform.localRotation = Quaternion.identity;
                SetBodyVisible(false);
            }
            else
            {
                transform.SetParent(null);
                transform.SetPositionAndRotation(taxi.ExitPoint.position, taxi.ExitPoint.rotation);
                viewCamera.transform.SetParent(transform, false);
                viewCamera.transform.localPosition = new Vector3(0f, 0.72f, 0.08f);
                viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                SetBodyVisible(false);
                if (controller != null)
                    controller.enabled = true;
            }
        }

        private void SetBodyVisible(bool visible)
        {
            if (bodyRenderers == null)
                return;

            foreach (Renderer bodyRenderer in bodyRenderers)
                bodyRenderer.enabled = visible;
        }

        private void Look()
        {
            if (pickupCutscene)
                return;
            if (Mouse.current == null)
                return;

            Vector2 delta = Mouse.current.delta.ReadValue() * lookSensitivity;
            pitch = Mathf.Clamp(pitch - delta.y, -lookLimit, lookLimit);
            transform.Rotate(Vector3.up * delta.x);
            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        public void BeginPickupCutscene(PassengerNpc passenger, string destinationName, System.Action finished)
        {
            if (viewCamera == null || passenger == null)
                return;

            pickupCutscene = true;
            pickupCutsceneFinished = finished;
            pickupMessage = $"Deliver me to {destinationName}";
            StartCoroutine(PickupCutscene(passenger.transform));
        }

        private System.Collections.IEnumerator PickupCutscene(Transform passenger)
        {
            Vector3 passengerPosition = passenger.localPosition;
            Transform originalParent = viewCamera.transform.parent;
            Vector3 originalPosition = viewCamera.transform.localPosition;
            Quaternion originalRotation = viewCamera.transform.localRotation;
            float originalNearClipPlane = viewCamera.nearClipPlane;
            Transform taxi = TaxiController.Instance.transform;
            viewCamera.transform.SetParent(taxi, false);
            viewCamera.transform.localPosition = new Vector3(0f, 1.6f, 0.55f);
            viewCamera.nearClipPlane = 0.05f;
            viewCamera.transform.rotation = Quaternion.LookRotation(passenger.position + taxi.up * 0.15f - viewCamera.transform.position, taxi.up);
            float elapsed = 0f;
            while (elapsed < 2.8f)
            {
                elapsed += Time.deltaTime;
                Vector3 target = passenger.position + taxi.up * 0.15f;
                viewCamera.transform.rotation = Quaternion.Slerp(viewCamera.transform.rotation, Quaternion.LookRotation(target - viewCamera.transform.position, taxi.up), 8f * Time.deltaTime);
                passenger.localRotation = Quaternion.Euler(0f, Mathf.Sin(elapsed * 7f) * 12f, Mathf.Sin(elapsed * 9f) * 5f);
                passenger.localPosition = passengerPosition + Vector3.up * (Mathf.Sin(elapsed * 8f) * 0.06f);
                yield return null;
            }

            passenger.localPosition = passengerPosition;
            passenger.localRotation = Quaternion.identity;
            viewCamera.transform.SetParent(originalParent, false);
            viewCamera.transform.localPosition = originalPosition;
            viewCamera.transform.localRotation = originalRotation;
            viewCamera.nearClipPlane = originalNearClipPlane;
            pickupCutscene = false;
            pickupCutsceneFinished?.Invoke();
            pickupCutsceneFinished = null;
        }

        private void OnGUI()
        {
            if (!GameMenu.IsPlaying) return;
            if (!driving && !pickupCutscene && activeNpcInteraction == null && hoveredNpc != null)
            {
                if (interactionPromptStyle == null)
                {
                    interactionPromptStyle = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 18,
                        fontStyle = FontStyle.Bold,
                        richText = false,
                        normal = { textColor = Color.white }
                    };
                }
                float width = Mathf.Min(480f, Screen.width * 0.85f);
                Rect panel = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.7f, width, 40f);
                Color previousColor = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                GUI.DrawTexture(panel, Texture2D.whiteTexture);
                GUI.color = previousColor;
                if (promptNpc != hoveredNpc || promptName != hoveredNpc.DisplayName)
                {
                    promptNpc = hoveredNpc;
                    promptName = hoveredNpc.DisplayName;
                    promptText = $"[E] Talk to {promptName}";
                }
                GUI.Label(panel, promptText, interactionPromptStyle);
            }
            if (!pickupCutscene || string.IsNullOrEmpty(pickupMessage))
                return;

            if (pickupMessageStyle == null)
            {
                pickupMessageStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }
            GUI.Label(new Rect(Screen.width * 0.5f - 240f, Screen.height * 0.22f, 480f, 42f), pickupMessage, pickupMessageStyle);
        }

        private void Move()
        {
            Vector2 input = Vector2.zero;
            if (Keyboard.current != null)
            {
                input.x = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
                input.y = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);
            }

            Vector3 direction = (transform.right * input.x + transform.forward * input.y).normalized;
            if (controller.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;

            verticalVelocity += gravity * Time.deltaTime;
            controller.Move((direction * walkSpeed + Vector3.up * verticalVelocity) * Time.deltaTime);
        }
    }
}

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
            if (!GameMenu.IsPlaying) return;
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

            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                Debug.Log("[FirstPersonPlayer] E key pressed, attempting to enter taxi");
                TryEnterTaxi();
            }
        }

        private void LateUpdate()
        {
            if (!GameMenu.IsPlaying || !driving || pickupCutscene || viewCamera == null)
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
            if (!pickupCutscene || string.IsNullOrEmpty(pickupMessage))
                return;

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 24,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };
            GUI.Label(new Rect(Screen.width * 0.5f - 240f, Screen.height * 0.22f, 480f, 42f), pickupMessage, style);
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

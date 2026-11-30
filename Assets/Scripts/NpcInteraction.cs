using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace ClownTaxi.Runtime
{
    [System.Serializable]
    public sealed class FavorDialogueSet
    {
        [Tooltip("Show these lines when you are outside on foot and press E to talk to this NPC.")]
        public bool normalInteraction = true;
        [Tooltip("Show these lines as chatter while this NPC rides in your taxi during a delivery.")]
        public bool delivery;
        [TextArea(2, 5)] public string[] lines = new string[0];
        public UnityEvent onDialogueStart = new UnityEvent();
        public UnityEvent onDialogueComplete = new UnityEvent();

        public int LineCount => lines == null ? 0 : lines.Length;
        public bool HasLines => NextLine(-1) < LineCount;

        public bool IsUsedFor(bool forDelivery)
        {
            return forDelivery ? delivery : normalInteraction;
        }

        public int NextLine(int current)
        {
            if (lines == null)
                return 0;
            int next = Mathf.Max(-1, current) + 1;
            while (next < lines.Length && string.IsNullOrWhiteSpace(lines[next]))
                next++;
            return next;
        }

        public string GetLine(int index)
        {
            return lines != null && index >= 0 && index < lines.Length ? lines[index] : string.Empty;
        }
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/NPC Interaction")]
    public sealed class NpcInteraction : MonoBehaviour
    {
        private static readonly List<NpcInteraction> active = new List<NpcInteraction>();

        [SerializeField] private string npcDisplayName = "Clown Citizen";
        [SerializeField, Min(0f)] private float interactionRange = 4f;
        [SerializeField] private bool facePlayerWhileTalking = true;
        [Tooltip("If the section for your current Favor has no lines ticked for that situation, use the highest lower section that does.")]
        [SerializeField] private bool repeatLastTierIfEmpty = true;

        [Header("==== DELIVERY DIALOGUE TIMING ====")]
        [Tooltip("Delivery lines replace any Passenger Dialogue component on the same NPC.")]
        [SerializeField, Min(0f)] private float rideStartDelay = 1f;
        [SerializeField, Min(0.1f)] private float rideLineDuration = 5f;
        [SerializeField, Min(0f)] private float ridePauseBetweenLines = 4f;

        [Header("Default Dialogue (0+ Favor)")]
        [SerializeField] private FavorDialogueSet defaultDialogue = new FavorDialogueSet
        {
            lines = new[] { "Welcome to the neighborhood!" }
        };
        [Header("Friendly Dialogue (25+ Favor)")]
        [SerializeField] private FavorDialogueSet friendlyDialogue = new FavorDialogueSet();
        [Header("Trusted Dialogue (50+ Favor)")]
        [SerializeField] private FavorDialogueSet trustedDialogue = new FavorDialogueSet();
        [Header("VIP / Idol Dialogue (100+ Favor)")]
        [SerializeField] private FavorDialogueSet vipDialogue = new FavorDialogueSet();

        [Header("==== INTERACTION EVENTS ====")]
        [SerializeField] private UnityEvent onAnyInteractionStart = new UnityEvent();
        [SerializeField] private UnityEvent onAnyInteractionComplete = new UnityEvent();

        private PassengerNpc passengerNpc;
        private Collider[] ownColliders;
        private Renderer[] ownRenderers;
        private FirstPersonPlayer interactingPlayer;
        private FavorDialogueSet activeDialogue;
        private int lineIndex;
        private FavorDialogueSet rideDialogue;
        private int rideLineIndex;
        private float rideTimer;
        private GUIStyle dialogueStyle;
        private GUIStyle nameStyle;
        private GUIStyle hintStyle;
        private readonly GUIContent lineContent = new GUIContent();

        public static IReadOnlyList<NpcInteraction> Active => active;
        public string DisplayName => npcDisplayName;
        public float InteractionRange => interactionRange;
        public bool IsInteracting => activeDialogue != null;
        public bool IsRiding => rideDialogue != null;
        public string CurrentRideLine { get; private set; }
        public bool HasNormalInteraction => ResolveDialogue(false) != null;
        public bool HasDeliveryDialogue => ResolveDialogue(true) != null;

        public Vector3 FocusPoint
        {
            get
            {
                if (ownColliders == null)
                    CacheParts();
                foreach (Collider part in ownColliders)
                {
                    if (part != null && part.enabled && !part.isTrigger && part.gameObject.activeInHierarchy)
                        return part.bounds.center;
                }
                foreach (Renderer part in ownRenderers)
                {
                    if (part != null && part.enabled && part.gameObject.activeInHierarchy)
                        return part.bounds.center;
                }
                return transform.position + Vector3.up * 1.2f;
            }
        }

        private Transform OwnerRoot => passengerNpc != null ? passengerNpc.transform : transform;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            active.Clear();
        }

        public static NpcInteraction FromCollider(Collider collider)
        {
            if (collider == null)
                return null;
            NpcInteraction npc = collider.GetComponentInParent<NpcInteraction>();
            if (npc != null)
                return npc;
            PassengerNpc passenger = collider.GetComponentInParent<PassengerNpc>();
            return passenger != null ? passenger.GetComponentInChildren<NpcInteraction>() : null;
        }

        private void Awake()
        {
            useGUILayout = false;
            passengerNpc = GetComponentInParent<PassengerNpc>();
            CacheParts();
        }

        private void OnEnable()
        {
            CacheParts();
            if (!active.Contains(this))
                active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
            SetHovered(false, null);
            EndInteraction(false);
            EndRide();
        }

        public void CacheParts()
        {
            if (passengerNpc == null)
                passengerNpc = GetComponentInParent<PassengerNpc>();
            ownColliders = OwnerRoot.GetComponentsInChildren<Collider>(true);
            ownRenderers = OwnerRoot.GetComponentsInChildren<Renderer>(true);
        }

        public bool Owns(Collider collider)
        {
            return collider != null && collider.transform.IsChildOf(OwnerRoot);
        }

        private FavorDialogueSet GetTierSet(int tier)
        {
            switch (tier)
            {
                case 3: return vipDialogue;
                case 2: return trustedDialogue;
                case 1: return friendlyDialogue;
                default: return defaultDialogue;
            }
        }

        private FavorDialogueSet ResolveDialogue(bool forDelivery)
        {
            int favor = FavorManager.Instance != null ? FavorManager.Instance.CurrentFavor : 0;
            int tier = favor >= 100 ? 3 : favor >= 50 ? 2 : favor >= 25 ? 1 : 0;
            for (int i = tier; i >= 0; i--)
            {
                FavorDialogueSet set = GetTierSet(i);
                if (set != null && set.IsUsedFor(forDelivery) && set.HasLines)
                    return set;
                if (!repeatLastTierIfEmpty)
                    break;
            }
            return null;
        }

        public void SetHovered(bool hovered, Transform viewer)
        {
            if (passengerNpc != null)
                passengerNpc.SetPlayerAttention(hovered && facePlayerWhileTalking ? viewer : null, hovered);
        }

        public bool CanInteract(Vector3 playerPosition)
        {
            return isActiveAndEnabled && !IsInteracting && !IsRiding &&
                (passengerNpc == null || !passengerNpc.IsCollected) &&
                Vector3.Distance(playerPosition, OwnerRoot.position) <= interactionRange && ResolveDialogue(false) != null;
        }

        public void StartInteraction(FirstPersonPlayer player)
        {
            if (!GameMenu.IsPlaying || DayNightSystem.IsResting || player == null || player.IsDriving || !CanInteract(player.transform.position))
                return;

            FavorManager.EnsureInstance();
            activeDialogue = ResolveDialogue(false);
            if (activeDialogue == null)
                return;
            interactingPlayer = player;
            lineIndex = activeDialogue.NextLine(-1);
            if (passengerNpc != null)
                passengerNpc.SetInteracting(true, facePlayerWhileTalking ? player.transform : null);

            FavorDialogueSet startedDialogue = activeDialogue;
            onAnyInteractionStart?.Invoke();
            if (activeDialogue == startedDialogue)
                startedDialogue.onDialogueStart?.Invoke();
        }

        public void AdvanceInteraction()
        {
            if (!GameMenu.IsPlaying || !IsInteracting)
                return;
            int next = activeDialogue.NextLine(lineIndex);
            if (next >= activeDialogue.LineCount)
                EndInteraction(true);
            else
                lineIndex = next;
        }

        public void EndInteraction(bool completed)
        {
            if (!IsInteracting)
                return;

            FavorDialogueSet finishedDialogue = activeDialogue;
            activeDialogue = null;
            interactingPlayer = null;
            if (passengerNpc != null)
                passengerNpc.SetInteracting(false);
            if (completed)
            {
                finishedDialogue.onDialogueComplete?.Invoke();
                onAnyInteractionComplete?.Invoke();
            }
        }

        public bool BeginRide()
        {
            EndInteraction(false);
            EndRide();
            FavorManager.EnsureInstance();
            FavorDialogueSet set = ResolveDialogue(true);
            if (set == null)
                return false;

            rideDialogue = set;
            rideLineIndex = -1;
            rideTimer = Mathf.Max(0f, rideStartDelay);
            CurrentRideLine = null;
            onAnyInteractionStart?.Invoke();
            if (rideDialogue == set)
                set.onDialogueStart?.Invoke();
            return IsRiding;
        }

        public void TickRide(float deltaTime)
        {
            if (!IsRiding)
                return;

            rideTimer -= deltaTime;
            if (rideTimer > 0f)
                return;

            if (CurrentRideLine != null)
            {
                CurrentRideLine = null;
                rideTimer = Mathf.Max(0f, ridePauseBetweenLines);
                return;
            }

            int next = rideDialogue.NextLine(rideLineIndex);
            if (next >= rideDialogue.LineCount)
            {
                EndRide(true);
                return;
            }

            rideLineIndex = next;
            CurrentRideLine = rideDialogue.GetLine(next);
            rideTimer = Mathf.Max(0.1f, rideLineDuration);
        }

        public void EndRide(bool completed = false)
        {
            if (!IsRiding)
                return;

            FavorDialogueSet finishedDialogue = rideDialogue;
            rideDialogue = null;
            CurrentRideLine = null;
            if (completed)
            {
                finishedDialogue.onDialogueComplete?.Invoke();
                onAnyInteractionComplete?.Invoke();
            }
        }

        private void Update()
        {
            if (!GameMenu.IsPlaying || DayNightSystem.IsResting) return;
            if (!IsInteracting)
                return;
            if (interactingPlayer == null || !interactingPlayer.isActiveAndEnabled || interactingPlayer.IsDriving ||
                (passengerNpc != null && passengerNpc.IsCollected) ||
                Vector3.Distance(interactingPlayer.transform.position, OwnerRoot.position) > interactionRange + 1.5f)
            {
                EndInteraction(false);
                return;
            }

            if (facePlayerWhileTalking && passengerNpc == null)
            {
                Vector3 direction = interactingPlayer.transform.position - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.Slerp(transform.rotation,
                        Quaternion.LookRotation(direction), 7f * Time.deltaTime);
            }
        }

        private void OnGUI()
        {
            if (!GameMenu.IsPlaying) return;
            if (!IsInteracting)
                return;

            if (dialogueStyle == null)
            {
                dialogueStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true,
                    richText = false,
                    normal = { textColor = Color.white }
                };
                nameStyle = new GUIStyle(dialogueStyle) { fontSize = 18, fontStyle = FontStyle.Bold };
                hintStyle = new GUIStyle(dialogueStyle) { fontSize = 14 };
            }

            dialogueStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 0.03f), 16, 28);
            float width = Mathf.Min(760f, Screen.width * 0.85f);
            GUIContent content = lineContent;
            content.text = activeDialogue.GetLine(lineIndex);
            float lineHeight = dialogueStyle.CalcHeight(content, width - 32f);
            float height = lineHeight + 84f;
            Rect panel = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.85f - height, width, height);
            Color previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.Label(new Rect(panel.x + 16f, panel.y + 12f, width - 32f, 26f), npcDisplayName, nameStyle);
            GUI.Label(new Rect(panel.x + 16f, panel.y + 40f, width - 32f, lineHeight), content, dialogueStyle);
            GUI.Label(new Rect(panel.x + 16f, panel.yMax - 32f, width - 32f, 24f),
                activeDialogue.NextLine(lineIndex) < activeDialogue.LineCount ? "[E] Continue" : "[E] Close", hintStyle);
        }
    }
}

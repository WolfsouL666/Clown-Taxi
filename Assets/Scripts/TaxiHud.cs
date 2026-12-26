using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("UI/Taxi HUD")]
    [DefaultExecutionOrder(500)]
    public sealed class TaxiHud : MonoBehaviour
    {
        public enum Surface { Favor, Balance, Clock, Driving, Dispatch, DeliveryNotice, CollisionNotice, PickupNotice, Interaction, Conversation, Request, Passenger, SleepHint, Shop, Sleep }

        [Serializable]
        public sealed class View
        {
            public Surface surface;
            public GameObject root;
            public Text heading;
            public Text value;
            public Text detail;
            public Text footer;
            public Image progress;
            public RectTransform direction;
        }

        [SerializeField] private List<View> views = new List<View>();
        [SerializeField] private CanvasGroup sleepFade;
        [SerializeField] private FirstPersonPlayer player;
        [SerializeField] private RectTransform safeArea;
        [SerializeField, Range(0.5f, 1f)] private float dialogueScale = 0.85f;
        [SerializeField, Range(0.3f, 1f)] private float balloonScale = 0.6f;
        [SerializeField] private Vector2 balloonPosition = new Vector2(0.925f, 0.17f);
        public List<View> Views => views;
        public CanvasGroup SleepFade { get => sleepFade; set => sleepFade = value; }
        public FirstPersonPlayer Player { get => player; set => player = value; }
        public RectTransform SafeArea { get => safeArea; set => safeArea = value; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                TaxiHudBuilder.Build(SceneManager.GetSceneAt(i));
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode) => TaxiHudBuilder.Build(scene);

        private void Awake()
        {
            TaxiHudBuilder.Build(gameObject.scene, this);
            foreach (View view in views)
            {
                if (view.root == null)
                    continue;
                if (view.surface == Surface.Passenger || view.surface == Surface.Conversation || view.surface == Surface.Request)
                    view.root.transform.localScale *= dialogueScale;
                if (view.surface == Surface.Dispatch)
                {
                    Transform title = view.root.transform.Find("Title");
                    Animator animator = title != null ? title.GetComponent<Animator>() : null;
                    if (animator != null)
                        animator.enabled = false;
                    if (title != null)
                    {
                        title.localScale *= 0.7f;
                        ((RectTransform)title).anchoredPosition += new Vector2(-12f, 9f);
                    }
                }
            }
        }

        private void Start()
        {
            GameObject balloon = TaxiController.Instance != null ? TaxiController.Instance.Balloon : null;
            if (balloon == null)
                return;
            foreach (Camera view in FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                if (!view.orthographic || view.targetTexture != null)
                    continue;
                view.orthographicSize /= balloonScale;
                Vector3 current = view.WorldToViewportPoint(balloon.transform.position);
                Vector3 wanted = new Vector3(balloonPosition.x, balloonPosition.y, current.z);
                view.transform.position += balloon.transform.position - view.ViewportToWorldPoint(wanted);
            }
        }

        private void LateUpdate()
        {
            if (safeArea != null)
            {
                Rect safe = Screen.safeArea;
                if (safe.width <= 0f || safe.height <= 0f) safe = new Rect(0f, 0f, Screen.width, Screen.height);
                Vector2 min = new Vector2(safe.xMin / Mathf.Max(1, Screen.width), safe.yMin / Mathf.Max(1, Screen.height));
                Vector2 max = new Vector2(safe.xMax / Mathf.Max(1, Screen.width), safe.yMax / Mathf.Max(1, Screen.height));
                if (safeArea.anchorMin != min) safeArea.anchorMin = min;
                if (safeArea.anchorMax != max) safeArea.anchorMax = max;
            }
            if (player == null)
                player = FindAnyObjectByType<FirstPersonPlayer>();
            FavorManager favor = FavorManager.Instance;
            BalanceAccount balance = BalanceAccount.Instance;
            DayNightSystem clock = DayNightSystem.Instance;
            TaxiController taxi = TaxiController.Instance;
            DeliveryManager delivery = DeliveryManager.Instance;
            CarShop shop = GameMenu.IsPlaying ? CarShop.Instance : null;
            //
            //
            //
            NpcInteraction conversation = player != null ? player.ActiveConversation : null;
            if (conversation == null)
                foreach (NpcInteraction npc in NpcInteraction.Active)
                    if (npc != null && npc.ConversationVisible)
                    {
                        conversation = npc;
                        break;
                    }
            foreach (View view in views)
            {
                bool visible = false;
                string heading = null, value = null, detail = null, footer = null;
                float progress = 0f;
                DialoguePresentation style = null;
                switch (view.surface)
                {
                    case Surface.Favor:
                        visible = favor != null && favor.HudVisible;
                        if (visible) { heading = "Favourability"; value = favor.CurrentFavor.ToString(); progress = favor.HudProgress; }
                        break;
                    case Surface.Balance:
                        visible = balance != null && balance.HudVisible;
                        if (visible) value = $"${balance.Balance:0.00}";
                        break;
                    case Surface.Clock:
                        visible = clock != null && clock.HudVisible;
                        if (visible)
                        {
                            int minutes = Mathf.FloorToInt(clock.CurrentHour * 60f);
                            heading = $"DAY {clock.DayNumber} / {minutes / 60:00}:{minutes % 60:00}";
                            value = clock.ComfortModifier < 0 ? $"ENERGY {clock.Energy:0} / {clock.MaximumEnergy:0} ({clock.ComfortModifier} COMFORT)" : $"ENERGY {clock.Energy:0} / {clock.MaximumEnergy:0}";
                            detail = string.Empty;
                            progress = clock.EnergyProgress;
                        }
                        break;
                    case Surface.Driving:
                        visible = taxi != null && taxi.HudVisible;
                        if (visible) { value = $"{taxi.DrivingScore}/100"; detail = string.Empty; progress = taxi.DrivingScore / 100f; }
                        break;
                    case Surface.Dispatch:
                        visible = delivery != null && delivery.HudVisible;
                        if (visible)
                        {
                            heading = delivery.HasArrived ? "DISPATCH / ARRIVED" : "DISPATCH / DROP-OFF";
                            value = delivery.CurrentDestinationName;
                            detail = delivery.HasArrived ? "Park to deliver" : $"{delivery.DestinationDistance:0} m to go";
                            footer = $"{delivery.RideElapsed:0}s / {delivery.ExpectedRideTime:0}s target | {delivery.RideCollisions} crashes";
                            progress = delivery.RideProgress;
                            if (view.direction != null) view.direction.localRotation = Quaternion.Euler(0f, 0f, -delivery.CompassAngle);
                        }
                        break;
                    case Surface.DeliveryNotice: value = delivery != null ? delivery.DeliveryNotice : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.CollisionNotice: value = taxi != null ? taxi.CollisionNotice : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.PickupNotice: value = taxi != null ? taxi.PickupNotice : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.Interaction: value = player != null ? player.InteractionPrompt : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.Conversation:
                        visible = conversation != null && conversation.ConversationVisible;
                        if (visible) { heading = "CARNIVAL DISTRICT / CONVERSATION"; detail = conversation.DisplayName; value = conversation.ConversationLine; footer = conversation.ConversationHasNext ? "[E] Continue conversation" : "[E] Close conversation"; style = conversation.TextStyle; }
                        break;
                    case Surface.Request: value = player != null ? player.PickupMessage : null; style = player != null ? player.PickupTextStyle : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.Passenger:
                        value = taxi != null ? taxi.RideLine : null;
                        style = taxi != null ? taxi.RideTextStyle : null;
                        visible = !string.IsNullOrWhiteSpace(value) && style != null;
                        if (visible) heading = (taxi.RideAccident ? "ACCIDENT / " : "PASSENGER / ") + taxi.RideSpeaker;
                        break;
                    case Surface.SleepHint: value = clock != null ? clock.SleepHint : null; visible = !string.IsNullOrEmpty(value); break;
                    case Surface.Shop:
                        visible = shop != null && shop.HudPromptVisible;
                        if (visible) value = "[E] Open shop";
                        break;
                    case Surface.Sleep:
                        visible = clock != null && clock.isActiveAndEnabled && clock.IsSleeping;
                        if (visible)
                        {
                            value = clock.ForcedSleep ? "LIGHTS OUT" : clock.OvernightSleep ? "RESTING" : "RECHARGING";
                            string penalty = clock.CarSleepComfortPenalty > 0 ? $" (-{clock.CarSleepComfortPenalty} Comfort)" : string.Empty;
                            detail = clock.ForcedSleep ? $"You fell unconscious.\nResting in the taxi until 06:00.{penalty}" : clock.OvernightSleep ? "Resting until 06:00.\nRestoring your energy for the next day." : $"Sleeping in the taxi.\nRestoring your energy for the road ahead.{penalty}";
                            progress = clock.SleepProgress;
                        }
                        break;
                }
                visible &= GameMenu.IsPlaying;
                if (view.root != null && view.root.activeSelf != visible) view.root.SetActive(visible);
                if (!visible) continue;
                SetText(view.heading, heading);
                SetText(view.value, value);
                SetText(view.detail, detail);
                SetText(view.footer, footer);
                if (view.value is TaxiHudText animated) animated.Presentation = style;
                if (view.progress != null) view.progress.fillAmount = Mathf.Clamp01(progress);
            }
            if (sleepFade != null)
            {
                bool sleeping = GameMenu.IsPlaying && clock != null && clock.isActiveAndEnabled && clock.IsSleeping;
                if (sleepFade.gameObject.activeSelf != sleeping) sleepFade.gameObject.SetActive(sleeping);
                sleepFade.alpha = sleeping ? clock.SleepFade : 0f;
            }
        }

        private static void SetText(Text target, string content)
        {
            if (target != null && content != null && target.text != content) target.text = content;
        }
    }
}

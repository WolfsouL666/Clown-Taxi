using System;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    public enum FavorTier
    {
        Tier0 = 0,
        Tier25 = 1,
        Tier50 = 2,
        Tier100 = 3
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Favor Manager")]
    public sealed class FavorManager : MonoBehaviour
    {
        [SerializeField, Min(0)] private int startingFavor = 0;
        [SerializeField, Min(0)] private int favorPerDelivery = 10;
        [SerializeField] private bool showFavorHud = true;

        private bool initialized;
        private GUIStyle hudStyle;

        public static FavorManager Instance { get; private set; }
        public int CurrentFavor { get; private set; }
        public FavorTier CurrentTier => CurrentFavor >= 100 ? FavorTier.Tier100 :
            CurrentFavor >= 50 ? FavorTier.Tier50 : CurrentFavor >= 25 ? FavorTier.Tier25 : FavorTier.Tier0;

        public event Action<int, int> OnFavorChanged;
        public event Action<FavorTier> OnTierChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeScene()
        {
            EnsureInstance();
        }

        public static FavorManager EnsureInstance()
        {
            if (Instance == null)
            {
                FavorManager manager = FindAnyObjectByType<FavorManager>();
                if (manager == null)
                    manager = new GameObject("Favor Manager").AddComponent<FavorManager>();
                manager.Initialize();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Initialize();
        }

        private void Initialize()
        {
            Instance = this;
            if (initialized)
                return;
            initialized = true;
            CurrentFavor = Mathf.Max(0, startingFavor);
        }

        public int GetRequiredFavor(FavorTier tier)
        {
            switch (tier)
            {
                case FavorTier.Tier25: return 25;
                case FavorTier.Tier50: return 50;
                case FavorTier.Tier100: return 100;
                default: return 0;
            }
        }

        public void AddFavor(int amount)
        {
            SetFavor((int)Math.Max(0L, Math.Min(int.MaxValue, (long)CurrentFavor + amount)));
        }

        public void SetFavor(int amount)
        {
            int previousFavor = CurrentFavor;
            FavorTier previousTier = CurrentTier;
            CurrentFavor = Mathf.Max(0, amount);
            FavorTier newTier = CurrentTier;
            if (previousFavor == CurrentFavor)
                return;
            OnFavorChanged?.Invoke(previousFavor, CurrentFavor);
            if (previousTier != newTier && CurrentTier == newTier)
                OnTierChanged?.Invoke(newTier);
        }

        public void AwardDeliveryFavor()
        {
            AddFavor(favorPerDelivery);
        }

        [ContextMenu("+25 Favor")]
        private void AddDebugFavor()
        {
            AddFavor(25);
        }

        [ContextMenu("Reset Favor")]
        private void ResetFavor()
        {
            SetFavor(0);
        }

        private void OnGUI()
        {
            if (!GameMenu.IsPlaying) return;
            if (!showFavorHud || Instance != this)
                return;

            if (hudStyle == null)
            {
                hudStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }
            Rect panel = new Rect(16f, 16f, 250f, 36f);
            Color previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.Label(new Rect(panel.x + 12f, panel.y, panel.width - 24f, panel.height),
                $"FAVOR: {CurrentFavor} (Tier {(int)CurrentTier})", hudStyle);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}

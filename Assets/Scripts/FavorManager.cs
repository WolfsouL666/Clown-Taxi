using System;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        [SerializeField] private bool showFavorHud = true;

        private bool initialized;

        public static FavorManager Instance { get; private set; }
        public int CurrentFavor { get; private set; }
        public FavorTier CurrentTier => CurrentFavor >= 100 ? FavorTier.Tier100 :
            CurrentFavor >= 50 ? FavorTier.Tier50 : CurrentFavor >= 25 ? FavorTier.Tier25 : FavorTier.Tier0;

        public event Action<int, int> OnFavorChanged;
        public event Action<FavorTier> OnTierChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeScene()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureInstance();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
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

        public int AwardDeliveryFavor(float rideQuality, int comfortBonus)
        {
            int amount = Mathf.Max(0, Mathf.RoundToInt(UnityEngine.Random.Range(1, 3) *
                Mathf.Clamp(rideQuality, 0f, 1.5f)) + (rideQuality > 0f ? Mathf.Max(0, comfortBonus) : 0));
            AddFavor(amount);
            return amount;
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

        public bool HudVisible => isActiveAndEnabled && showFavorHud && Instance == this;
        public float HudProgress => (float)CurrentFavor / (CurrentFavor < 25 ? 25 : CurrentFavor < 50 ? 50 : 100);

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}

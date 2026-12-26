using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Balance Account")]
    public sealed class BalanceAccount : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float startingBalance = 0f;
        [SerializeField, Min(0f)] private float bonusPerFavor = 0.01f;
        [SerializeField, Min(0f)] private float maxFavorBonus = 0.5f;
        [SerializeField] private bool showHud = true;

        private bool initialized;

        public static BalanceAccount Instance { get; private set; }
        public decimal Balance { get; private set; }
        public decimal LastDeliveryPayment { get; private set; }

        public event Action<decimal, decimal> OnBalanceChanged;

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

        public static BalanceAccount EnsureInstance()
        {
            if (Instance == null)
            {
                BalanceAccount account = FindAnyObjectByType<BalanceAccount>();
                if (account == null)
                    account = new GameObject("Balance Account").AddComponent<BalanceAccount>();
                account.Initialize();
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
            Balance = Math.Round((decimal)Mathf.Max(0f, startingBalance), 2, MidpointRounding.AwayFromZero);
        }

        public void SetBalance(decimal amount)
        {
            amount = Math.Round(Math.Max(0m, amount), 2, MidpointRounding.AwayFromZero);
            if (amount == Balance)
                return;
            decimal previousBalance = Balance;
            Balance = amount;
            OnBalanceChanged?.Invoke(previousBalance, Balance);
        }

        public void Deposit(decimal amount)
        {
            if (amount < 0m)
                throw new ArgumentOutOfRangeException(nameof(amount));
            amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount == 0m)
                return;
            decimal previousBalance = Balance;
            Balance += amount;
            OnBalanceChanged?.Invoke(previousBalance, Balance);
        }

        public bool TrySpend(decimal amount)
        {
            if (amount < 0m)
                return false;
            amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount > Balance)
                return false;
            if (amount == 0m)
                return true;
            decimal previousBalance = Balance;
            Balance -= amount;
            OnBalanceChanged?.Invoke(previousBalance, Balance);
            return true;
        }

        public void AwardDeliveryPayment(int favor, float rideQuality)
        {
            decimal bonus = Math.Min((decimal)Mathf.Max(0f, maxFavorBonus),
                Math.Max(0, favor) * (decimal)Mathf.Max(0f, bonusPerFavor));
            decimal basePayment = UnityEngine.Random.Range(0, 501) / 100m;
            LastDeliveryPayment = Math.Round(basePayment * (decimal)Mathf.Clamp(rideQuality, 0f, 1.5f) * (1m + bonus),
                2, MidpointRounding.AwayFromZero);
            Deposit(LastDeliveryPayment);
        }

        public bool HudVisible => isActiveAndEnabled && showHud && Instance == this;

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}

using System;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Balance Account")]
    public sealed class BalanceAccount : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float startingBalance = 0f;
        [SerializeField, Min(0f)] private float baseDeliveryPay = 25f;
        [SerializeField, Min(0f)] private float bonusPerFavor = 0.01f;
        [SerializeField, Min(0f)] private float maxFavorBonus = 2f;
        [SerializeField] private bool showHud = true;

        private bool initialized;
        private GUIStyle hudStyle;

        public static BalanceAccount Instance { get; private set; }
        public decimal Balance { get; private set; }
        public decimal LastDeliveryPayment { get; private set; }

        public event Action<decimal, decimal> OnBalanceChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeScene()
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

        public void AwardDeliveryPayment(int favor)
        {
            decimal bonus = Math.Min((decimal)Mathf.Max(0f, maxFavorBonus),
                Math.Max(0, favor) * (decimal)Mathf.Max(0f, bonusPerFavor));
            LastDeliveryPayment = Math.Round((decimal)Mathf.Max(0f, baseDeliveryPay) * (1m + bonus),
                2, MidpointRounding.AwayFromZero);
            Deposit(LastDeliveryPayment);
        }

        private void OnGUI()
        {
            if (!GameMenu.IsPlaying) return;
            if (!showHud || Instance != this)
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
            Rect panel = new Rect(16f, 60f, 250f, 36f);
            Color previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.Label(new Rect(panel.x + 12f, panel.y, panel.width - 24f, panel.height),
                $"BALANCE: ${Balance:0.00}", hudStyle);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}

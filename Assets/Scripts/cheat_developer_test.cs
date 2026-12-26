using System;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/cheat_developer_test")]
    public sealed class cheat_developer_test : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float startingMoney = 100f;
        [SerializeField, Min(0)] private int startingFavorability = 0;

        private void Start()
        {
            if (GameSave.HasSave)
                return;
            ApplyValues();
        }

        [ContextMenu("Apply Test Values")]
        public void ApplyValues()
        {
            if (!Application.isPlaying)
                return;
            decimal money = Math.Round((decimal)Mathf.Clamp(startingMoney, 0f, 1000000000f), 2,
                MidpointRounding.AwayFromZero);
            BalanceAccount account = BalanceAccount.EnsureInstance();
            decimal difference = money - account.Balance;
            if (difference >= 0m)
                account.Deposit(difference);
            else
                account.TrySpend(-difference);
            FavorManager.EnsureInstance().SetFavor(startingFavorability);
        }

        [ContextMenu("Clear Save Data")]
        public void ClearSaveData()
        {
            GameSave.Clear();
        }
    }
}

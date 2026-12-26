using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(300)]
    public sealed class GameSave : MonoBehaviour
    {
        [Serializable]
        private sealed class SaveData
        {
            public int dayNumber = 1;
            public float currentHour = 6f;
            public float energy = 100f;
            public bool sleptInCar;
            public string balance = "0.00";
            public int favor;
            public int drivingScore = 100;
            public List<string> ownedUpgrades = new List<string>();
        }

        private static GameSave instance;

        public static string SavePath => Path.Combine(Application.persistentDataPath, "clown_taxi_save.json");
        public static bool HasSave => File.Exists(SavePath);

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

        public static GameSave EnsureInstance()
        {
            if (instance == null)
            {
                GameSave existing = FindAnyObjectByType<GameSave>();
                if (existing == null)
                    existing = new GameObject("Game Save").AddComponent<GameSave>();
                instance = existing;
            }
            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;
        }

        private void Start()
        {
            if (instance != this || TaxiController.Instance == null)
                return;
            if (HasSave)
                Load();
        }

        public static bool Save()
        {
            if (TaxiController.Instance == null)
                return false;
            DayNightSystem clock = DayNightSystem.Instance;
            if (clock == null)
                return false;
            BalanceAccount account = BalanceAccount.Instance;
            FavorManager favor = FavorManager.Instance;
            SaveData data = new SaveData
            {
                dayNumber = clock.DayNumber,
                currentHour = clock.CurrentHour,
                energy = clock.Energy,
                sleptInCar = clock.SleptInCar,
                balance = (account != null ? account.Balance : 0m).ToString("0.00", CultureInfo.InvariantCulture),
                favor = favor != null ? favor.CurrentFavor : 0,
                drivingScore = TaxiController.Instance.DrivingScore,
                ownedUpgrades = CarShop.GetOwnedItemIds()
            };
            try
            {
                File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
                Debug.Log($"[GameSave] Saved Day {data.dayNumber} to {SavePath}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to save game: {e.Message}");
                return false;
            }
        }

        public static bool Load()
        {
            if (!HasSave || TaxiController.Instance == null)
                return false;
            try
            {
                string json = File.ReadAllText(SavePath);
                SaveData data = JsonUtility.FromJson<SaveData>(json);
                if (data == null)
                    return false;
                DayNightSystem.EnsureInstance().LoadState(data.dayNumber, data.currentHour, data.energy, data.sleptInCar, false);
                if (decimal.TryParse(data.balance, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal savedBalance))
                    BalanceAccount.EnsureInstance().SetBalance(savedBalance);
                FavorManager.EnsureInstance().SetFavor(data.favor);
                TaxiController.Instance.SetDrivingScore(data.drivingScore);
                CarShop.RestoreOwnedItems(data.ownedUpgrades);
                Debug.Log($"[GameSave] Loaded Day {data.dayNumber} from {SavePath}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to load save: {e.Message}");
                return false;
            }
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(SavePath))
                    File.Delete(SavePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to clear save: {e.Message}");
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }
    }
}

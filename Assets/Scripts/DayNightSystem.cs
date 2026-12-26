using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Day Night System")]
    [DefaultExecutionOrder(-100)]
    public sealed class DayNightSystem : MonoBehaviour
    {
        [Header("Clock")]
        [SerializeField, Min(1f)] private float realMinutesPerDay = 18f;
        [SerializeField, Range(0f, 24f)] private float sunriseHour = 6f;
        [SerializeField, Range(0f, 24f)] private float sunsetHour = 20f;
        [SerializeField] private bool showHud = true;

        [Header("Energy and Sleep")]
        [SerializeField, Min(1f)] private float maximumEnergy = 100f;
        [SerializeField, Min(0f)] private float energyDrainPerGameHour = 5f;
        [SerializeField, Min(0f)] private float energyRestoredPerSleepHour = 20f;
        [SerializeField, Range(1f, 12f)] private float napHours = 3f;
        [SerializeField, Min(1f)] private float sleepDurationSeconds = 5f;
        [SerializeField, Min(0)] private int carSleepComfortPenalty = 1;
        [SerializeField] private Key sleepKey = Key.R;

        [Header("Lighting")]
        [SerializeField] private Light sun;
        [SerializeField] private Light moon;
        [SerializeField] private Light[] nightLights = new Light[0];
        [SerializeField] private float sunAzimuth = 170f;
        [SerializeField, Min(0f)] private float daylightIntensity = 1.2f;
        [SerializeField, Min(0f)] private float moonlightIntensity = 0.15f;
        [SerializeField] private Color daylightColor = new Color(1f, 0.95f, 0.85f);
        [SerializeField] private Color twilightColor = new Color(1f, 0.45f, 0.2f);
        [SerializeField] private Color nightColor = new Color(0.15f, 0.2f, 0.35f);
        [SerializeField] private Color dayAmbient = new Color(0.5f, 0.55f, 0.65f);
        [SerializeField] private Color dayFog = new Color(0.55f, 0.65f, 0.75f);
        [SerializeField] private Color nightFog = new Color(0.025f, 0.035f, 0.065f);

        private float sleepElapsed;
        private float sleepWarningUntil;
        private float sleepStartHour;
        private float sleepEndHour;
        private bool forcedSleep;
        private bool overnightSleep;
        private bool sleptInCar;
        private bool initialized;
        private bool ownsMoon;
        private Material originalSkybox;
        private Material skybox;
        private AmbientMode originalAmbientMode;
        private Color originalAmbientLight;
        private Color originalFog;
        private Light originalSun;
        private Quaternion originalSunRotation;
        private Color originalSunColor;
        private float originalSunIntensity;

        public static DayNightSystem Instance { get; private set; }
        public static bool IsResting => Instance != null && Instance.IsSleeping;
        public float CurrentHour { get; private set; } = 6f;
        public int DayNumber { get; private set; } = 1;
        public float Energy { get; private set; }
        public bool HasStarted { get; private set; }
        public bool IsSleeping { get; private set; }
        public bool IsNight => CurrentHour < sunriseHour || CurrentHour >= sunsetHour;
        public event Action<int> OnDayStarted;
        public event Action<bool> OnSleepStarted;
        public event Action OnSleepFinished;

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

        public static DayNightSystem EnsureInstance()
        {
            if (Instance == null)
            {
                DayNightSystem system = FindAnyObjectByType<DayNightSystem>();
                if (system == null)
                    system = new GameObject("Day Night System").AddComponent<DayNightSystem>();
                system.Initialize();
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
            if (initialized)
                return;
            initialized = true;
            Instance = this;
            Energy = maximumEnergy;
            originalAmbientMode = RenderSettings.ambientMode;
            originalAmbientLight = RenderSettings.ambientLight;
            originalFog = RenderSettings.fogColor;
            originalSkybox = RenderSettings.skybox;
            originalSun = RenderSettings.sun;
            if (sun == null)
                sun = RenderSettings.sun;
            if (sun == null)
            {
                foreach (Light light in FindObjectsByType<Light>())
                {
                    if (light.type != LightType.Directional || light == moon)
                        continue;
                    sun = light;
                    break;
                }
            }
            if (sun != null)
            {
                originalSunRotation = sun.transform.rotation;
                originalSunColor = sun.color;
                originalSunIntensity = sun.intensity;
                RenderSettings.sun = sun;
            }
            if (moon == null)
            {
                GameObject moonObject = new GameObject("Moon Light");
                moonObject.transform.SetParent(transform, false);
                moon = moonObject.AddComponent<Light>();
                moon.type = LightType.Directional;
                moon.shadows = LightShadows.Soft;
                ownsMoon = true;
            }
            if (originalSkybox != null)
            {
                skybox = new Material(originalSkybox);
                RenderSettings.skybox = skybox;
            }
            UpdateLighting();
        }

        public void LoadState(int day, float hour, float energy, bool carSleep, bool started)
        {
            DayNumber = Mathf.Max(1, day);
            CurrentHour = Mathf.Clamp(hour, 0f, 24f);
            Energy = Mathf.Clamp(energy, 0f, maximumEnergy);
            sleptInCar = carSleep;
            HasStarted = started;
            IsSleeping = false;
            forcedSleep = false;
            overnightSleep = false;
            UpdateLighting();
            if (HasStarted)
                OnDayStarted?.Invoke(DayNumber);
        }

        public void StartShift()
        {
            if (HasStarted)
                return;
            HasStarted = true;
            OnDayStarted?.Invoke(DayNumber);
        }

        public float RestoreEnergy(float amount)
        {
            if (IsSleeping || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
                return 0f;
            float previous = Energy;
            Energy = Mathf.Clamp(Energy + amount, 0f, maximumEnergy);
            return Energy - previous;
        }

        private void Update()
        {
            if (!GameMenu.IsPlaying)
                return;

            if (IsSleeping)
            {
                sleepElapsed += Time.deltaTime;
                if (sleepElapsed >= sleepDurationSeconds && (TaxiController.Instance == null || !TaxiController.Instance.CutsceneActive))
                    FinishSleep();
                return;
            }

            if (!HasStarted)
                return;

            float hours = Time.deltaTime * 18f / (Mathf.Max(1f, realMinutesPerDay) * 60f);
            CurrentHour = Mathf.Min(24f, CurrentHour + hours);
            Energy = Mathf.Max(0f, Energy - hours * energyDrainPerGameHour);
            UpdateLighting();
            if (CurrentHour >= 24f || Energy <= 0f)
            {
                BeginSleep(true);
                return;
            }
            if (Keyboard.current != null && sleepKey != Key.None && Keyboard.current[sleepKey].wasPressedThisFrame)
                TrySleep();
        }

        public bool CanForceSleep => isActiveAndEnabled && !IsSleeping && (GameMenu.IsPlaying || GameMenu.IsShopOpen) &&
            (TaxiController.Instance == null || !TaxiController.Instance.CutsceneActive);

        public bool ForceSleep(bool unconscious = false)
        {
            if (!CanForceSleep)
                return false;
            if (GameMenu.IsShopOpen)
                GameMenu.CloseShop();
            BeginSleep(unconscious, true);
            return true;
        }

        public bool TrySleep()
        {
            TaxiController taxi = TaxiController.Instance;
            if (!GameMenu.IsPlaying || !HasStarted || IsSleeping || taxi == null || !taxi.IsOccupied ||
                taxi.CutsceneActive)
                return false;
            if (taxi.HasPassenger)
            {
                sleepWarningUntil = Time.time + 3f;
                return false;
            }
            if (Mathf.Abs(taxi.Speed) >= 0.5f)
                return false;
            BeginSleep(false);
            return true;
        }

        private void BeginSleep(bool forced, bool overnight = false)
        {
            IsSleeping = true;
            forcedSleep = forced;
            overnightSleep = forced || overnight;
            sleepElapsed = 0f;
            sleepStartHour = CurrentHour;
            sleepEndHour = overnightSleep ? 30f : CurrentHour + napHours;
            TaxiController.Instance?.StopDriving();
            OnSleepStarted?.Invoke(forced);
        }

        private void FinishSleep()
        {
            TaxiController taxi = TaxiController.Instance;
            if ((forcedSleep || overnightSleep) && taxi != null)
                DeliveryManager.Instance?.CancelRide(taxi);
            if (forcedSleep && taxi != null && !taxi.IsOccupied)
                taxi.TryEnter(FindAnyObjectByType<FirstPersonPlayer>());
            bool nextDay = sleepEndHour >= 24f;
            if (nextDay)
            {
                DayNumber++;
                CurrentHour = 6f;
                Energy = maximumEnergy;
            }
            else
            {
                CurrentHour = sleepEndHour;
                Energy = Mathf.Min(maximumEnergy, Energy + (sleepEndHour - sleepStartHour) * energyRestoredPerSleepHour);
            }
            sleptInCar = forcedSleep || !overnightSleep;
            IsSleeping = false;
            forcedSleep = false;
            overnightSleep = false;
            UpdateLighting();
            if (nextDay)
            {
                OnDayStarted?.Invoke(DayNumber);
                GameSave.Save();
            }
            OnSleepFinished?.Invoke();
        }

        private void UpdateLighting()
        {
            float dayLength = Mathf.Max(0.1f, sunsetHour - sunriseHour);
            float dayProgress = (CurrentHour - sunriseHour) / dayLength;
            float daylight = Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01(dayProgress) * Mathf.PI) * 3f);
            if (IsNight)
                daylight = 0f;
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(dayProgress * 180f, sunAzimuth, 0f);
                sun.intensity = daylightIntensity * daylight;
                sun.color = Color.Lerp(twilightColor, daylightColor, daylight);
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(45f, sunAzimuth + 180f, 0f);
                moon.intensity = moonlightIntensity * (1f - daylight);
                moon.color = new Color(0.55f, 0.65f, 1f);
            }
            foreach (Light light in nightLights)
                if (light != null && light != sun && light != moon)
                    light.enabled = IsNight;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.Lerp(nightColor, dayAmbient, daylight);
            RenderSettings.fogColor = Color.Lerp(nightFog, dayFog, daylight);
            if (skybox != null)
            {
                if (skybox.HasProperty("_Exposure"))
                    skybox.SetFloat("_Exposure", Mathf.Lerp(0.08f, 1.3f, daylight));
                if (skybox.HasProperty("_SkyTint"))
                    skybox.SetColor("_SkyTint", Color.Lerp(nightColor, dayFog, daylight));
            }
        }

        public bool HudVisible => isActiveAndEnabled && showHud && Instance == this;
        public float MaximumEnergy => maximumEnergy;
        public float EnergyProgress => Energy / Mathf.Max(1f, maximumEnergy);
        public float SleepProgress => sleepElapsed / Mathf.Max(1f, sleepDurationSeconds);
        public float SleepFade => Mathf.Clamp01(sleepElapsed / 0.6f);
        public bool ForcedSleep => forcedSleep;
        public bool OvernightSleep => overnightSleep;
        public bool SleptInCar => sleptInCar;
        public int CarSleepComfortPenalty => carSleepComfortPenalty;
        public int ComfortModifier => sleptInCar ? -carSleepComfortPenalty : 0;
        public string SleepHint
        {
            get
            {
                TaxiController taxi = TaxiController.Instance;
                if (!HudVisible || taxi == null || !taxi.IsOccupied || IsSleeping)
                    return null;
                if (taxi.HasPassenger)
                    return Time.time < sleepWarningUntil ? "Finish delivery before sleeping" : null;
                return Mathf.Abs(taxi.Speed) >= 0.5f ? "Park to sleep or exit" :
                    carSleepComfortPenalty > 0 ? $"[{sleepKey}] Sleep in car (-{carSleepComfortPenalty} Comfort)     [E] Exit" :
                    $"[{sleepKey}] Sleep / recharge     [E] Exit";
            }
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;
            Instance = null;
            RenderSettings.ambientMode = originalAmbientMode;
            RenderSettings.ambientLight = originalAmbientLight;
            RenderSettings.fogColor = originalFog;
            RenderSettings.skybox = originalSkybox;
            RenderSettings.sun = originalSun;
            if (sun != null)
            {
                sun.transform.rotation = originalSunRotation;
                sun.color = originalSunColor;
                sun.intensity = originalSunIntensity;
            }
            if (skybox != null)
                Destroy(skybox);
            if (ownsMoon && moon != null)
                Destroy(moon.gameObject);
        }
    }
}

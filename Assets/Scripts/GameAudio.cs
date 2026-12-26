using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    // Plays music and sound effects. Change the clips on Assets/Resources/GameAudio.prefab.
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Game Audio")]
    public sealed class GameAudio : MonoBehaviour
    {
        [Header("Music")]
        [SerializeField] private AudioClip menuMusic;
        [SerializeField] private AudioClip drivingMusic;
        [SerializeField] private AudioClip shopMusic;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.25f;
        [SerializeField, Min(0.1f)] private float musicFadeSpeed = 1.5f;

        [Header("Taxi")]
        [SerializeField] private AudioClip engineLoop;
        [SerializeField, Range(0f, 1f)] private float engineVolume = 0.35f;
        [SerializeField] private float engineIdlePitch = 0.8f;
        [SerializeField] private float engineFastPitch = 1.5f;
        [SerializeField] private AudioClip doorClip;

        [Header("Buttons")]
        [SerializeField] private AudioClip buttonClip;

        [Header("Events")]
        [Tooltip("One is picked at random when a passenger gets in or an NPC says a line.")]
        [SerializeField] private AudioClip[] passengerClips;
        [SerializeField] private AudioClip deliveryClip;
        [SerializeField] private AudioClip sleepClip;
        [SerializeField] private AudioClip purchaseClip;
        [SerializeField, Range(0f, 1f)] private float effectsVolume = 0.7f;

        private static GameAudio instance;
        private AudioSource music;
        private AudioSource engine;
        private AudioSource effects;
        private bool wasOccupied;
        private bool hadPassenger;
        private bool wasShopOpen;
        private bool wasSleeping;
        private bool hadNotice;
        private decimal lastBalance;
        private string lastSpokenLine;
        private float nextButtonScan;
        private readonly HashSet<Button> buttons = new HashSet<Button>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureInstance();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureInstance();

        private static void EnsureInstance()
        {
            if (instance != null || TaxiController.Instance == null)
                return;
            GameAudio prefab = Resources.Load<GameAudio>("GameAudio");
            if (prefab != null)
                Instantiate(prefab).name = prefab.name;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            music = CreateSource(true);
            engine = CreateSource(true);
            effects = CreateSource(false);
            engine.clip = engineLoop;
        }

        private void Start()
        {
            ReadState();
        }

        private AudioSource CreateSource(bool loop)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private void Update()
        {
            UpdateMusic();
            UpdateEngine();
            PlayEvents();
            ReadState();
            if (Time.unscaledTime >= nextButtonScan && (!GameMenu.IsPlaying || CityMap.IsOpen))
            {
                nextButtonScan = Time.unscaledTime + 0.25f;
                BindButtons();
            }
        }

        private void BindButtons()
        {
            buttons.RemoveWhere(button => button == null);
            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
                if (buttons.Add(button))
                    button.onClick.AddListener(PlayButton);
        }

        private void PlayButton() => Play(buttonClip);

        private void PlayPassenger()
        {
            if (passengerClips != null && passengerClips.Length > 0)
                Play(passengerClips[Random.Range(0, passengerClips.Length)]);
        }

        private static string SpokenLine
        {
            get
            {
                foreach (NpcInteraction npc in NpcInteraction.Active)
                    if (npc != null && npc.ConversationVisible)
                        return npc.ConversationLine;
                return TaxiController.Instance == null ? null : TaxiController.Instance.RideLine;
            }
        }

        private void UpdateMusic()
        {
            AudioClip wanted = GameMenu.IsShopOpen ? shopMusic : GameMenu.IsPlaying || HasStarted ? drivingMusic : menuMusic;
            bool switching = music.clip != wanted;
            music.volume = Mathf.MoveTowards(music.volume, switching ? 0f : musicVolume, musicFadeSpeed * Time.unscaledDeltaTime);
            if (!switching || music.volume > 0f)
                return;
            music.clip = wanted;
            if (wanted != null)
                music.Play();
        }

        private void UpdateEngine()
        {
            TaxiController taxi = TaxiController.Instance;
            bool running = engineLoop != null && taxi != null && taxi.IsOccupied && GameMenu.IsPlaying && !DayNightSystem.IsResting;
            float speed = taxi == null ? 0f : Mathf.Clamp01(Mathf.Abs(taxi.Speed) / Mathf.Max(1f, taxi.CruiseSpeed));
            engine.pitch = Mathf.Lerp(engineIdlePitch, engineFastPitch, speed);
            engine.volume = Mathf.MoveTowards(engine.volume, running ? engineVolume * Mathf.Lerp(0.5f, 1f, speed) : 0f, 2f * Time.unscaledDeltaTime);
            if (running && !engine.isPlaying)
                engine.Play();
            else if (!running && engine.isPlaying && engine.volume <= 0f)
                engine.Stop();
        }

        private void PlayEvents()
        {
            TaxiController taxi = TaxiController.Instance;
            if (taxi != null && taxi.IsOccupied != wasOccupied && !DayNightSystem.IsResting)
                Play(doorClip);
            if (taxi != null && taxi.HasPassenger && !hadPassenger)
                PlayPassenger();
            string line = SpokenLine;
            if (!string.IsNullOrEmpty(line) && line != lastSpokenLine)
                PlayPassenger();
            if (HasDeliveryNotice && !hadNotice)
                Play(deliveryClip);
            if (DayNightSystem.IsResting && !wasSleeping)
                Play(sleepClip);
            if (GameMenu.IsShopOpen && wasShopOpen && Balance < lastBalance)
                Play(purchaseClip);
        }

        private void ReadState()
        {
            TaxiController taxi = TaxiController.Instance;
            wasOccupied = taxi != null && taxi.IsOccupied;
            hadPassenger = taxi != null && taxi.HasPassenger;
            wasShopOpen = GameMenu.IsShopOpen;
            wasSleeping = DayNightSystem.IsResting;
            hadNotice = HasDeliveryNotice;
            lastBalance = Balance;
            lastSpokenLine = SpokenLine;
        }

        private static bool HasStarted => DayNightSystem.Instance != null && DayNightSystem.Instance.HasStarted;
        private static bool HasDeliveryNotice => DeliveryManager.Instance != null && !string.IsNullOrEmpty(DeliveryManager.Instance.DeliveryNotice);
        private static decimal Balance => BalanceAccount.Instance == null ? 0m : BalanceAccount.Instance.Balance;

        private void Play(AudioClip clip)
        {
            if (clip == null)
                return;
            effects.volume = effectsVolume;
            effects.PlayOneShot(clip);
        }

        private void OnDestroy()
        {
            foreach (Button button in buttons)
                if (button != null)
                    button.onClick.RemoveListener(PlayButton);
            if (instance == this)
                instance = null;
        }
    }
}

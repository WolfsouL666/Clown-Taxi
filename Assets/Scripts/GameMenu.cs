using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Clown Taxi/Game Menu")]
    [DefaultExecutionOrder(-1000)]
    public sealed class GameMenu : MonoBehaviour
    {
        [SerializeField] private Color backgroundColor = new Color(0.035f, 0.05f, 0.075f, 0.96f);
        [SerializeField] private Color panelColor = new Color(0.065f, 0.085f, 0.12f);
        [SerializeField] private Color accentColor = new Color(1f, 0.77f, 0.19f);

        private enum MenuState
        {
            Main,
            Playing,
            Pause,
            Options,
            Shop
        }

        private static GameMenu instance;
        private MenuState state;
        private MenuState optionsReturnState;
        [Header("Editable Hierarchy")]
        [SerializeField] private Canvas menuCanvas;
        [SerializeField] private GameObject overlay;
        [SerializeField] private GameObject mainPanel;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject optionsPanel;
        [SerializeField] private GameObject shopPanel;
        [SerializeField] private GameObject MainMenuBG1; //eilaf
        [SerializeField] private GameObject MainMenuBG2; //eilaf
        [SerializeField, Min(0)] private int newspaperFavorThreshold = 0;
        [SerializeField, Min(1)] private int certificateFavorThreshold = 100;
        [SerializeField] private Text shopBalance;
        [SerializeField] private Button leaveShopButton;
        [SerializeField] private GameMenuShopRow shopRowTemplate;
        [SerializeField] private GameObject emptyShopMessage;
        [SerializeField] private List<GameMenuShopRow> authoredShopRows = new List<GameMenuShopRow>();
        private readonly List<GameMenuShopRow> shopRows = new List<GameMenuShopRow>();
        private readonly List<GameMenuShopRow> runtimeShopRows = new List<GameMenuShopRow>();
        private readonly List<Button> purchaseButtons = new List<Button>();
        private readonly List<UnityAction> purchaseActions = new List<UnityAction>();
        private readonly List<Text> purchaseLabels = new List<Text>();
        private readonly List<ShopItem> displayedItems = new List<ShopItem>();
        private readonly List<ShopItem> displayedCatalog = new List<ShopItem>();
        [SerializeField] private RectTransform shopContent;
        [SerializeField] private ScrollRect shopScroll;
        private CarShop displayedShop;
        [SerializeField] private Button startButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button newGameButton;
        [SerializeField] private Button mainOptionsButton;
        [SerializeField] private Button mainQuitButton;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button pauseOptionsButton;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button pauseQuitButton;
        [SerializeField] private Button backButton;
        private Font font;
        [SerializeField] private RectTransform safeAreaRoot;
        [SerializeField] private RectTransform fitRoot;
        [SerializeField] private RectTransform layoutRoot;
        [SerializeField, Range(0.1f, 1f)] private float maximumMenuScale = 0.85f;
        private Rect lastSafeArea;
        private Vector2 lastScreenSize;
        private readonly Dictionary<Text, int> textSizes = new Dictionary<Text, int>();
        [SerializeField] private Text volumeValue;
        [SerializeField] private Text scaleValue;
        [SerializeField] private Text motionValue;
        [SerializeField] private Text shopFeedback;
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private Slider scaleSlider;
        [SerializeField] private Button motionButton;
        private readonly List<UnityAction> unbindActions = new List<UnityAction>();
        private GameObject lastShopSelection;
        private bool shopRowsDirty = true;
        private ShopMenuView activeShopView;
        private ShopBindings defaultShopBindings;

        private sealed class ShopBindings
        {
            public GameObject panel;
            public Text balance;
            public Text feedback;
            public Button leave;
            public GameObject empty;
            public GameMenuShopRow template;
            public RectTransform content;
            public ScrollRect scroll;
            public List<GameMenuShopRow> rows;
        }
        private const string VolumeKey = "ClownTaxi.MasterVolume";
        private const string ScaleKey = "ClownTaxi.UiTextScale";
        private const string MotionKey = "ClownTaxi.ReduceDialogueMotion";
        private const string BestFavorKey = "ClownTaxi.BestFavor";
        private const string WinUnlockedKey = "ClownTaxi.WinUnlocked";
        private FavorManager favorManager;
        private Text newGameLabel;
        private bool confirmingNewGame;

        public static bool IsPlaying => instance == null || instance.state == MenuState.Playing;
        public static bool IsShopOpen => instance != null && instance.state == MenuState.Shop;
        public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
        public static float UiTextScale => Mathf.Clamp(PlayerPrefs.GetFloat(ScaleKey, 1f), 0.85f, 1.3f);
        public static bool ReduceDialogueMotion => PlayerPrefs.GetInt(MotionKey, 0) != 0;

        public static GameMenu EnsureInstance()
        {
            if (instance == null)
            {
                GameMenu menu = FindAnyObjectByType<GameMenu>();
                if (menu == null)
                    menu = new GameObject("Game Menu").AddComponent<GameMenu>();
                instance = menu;
            }
            return instance;
        }

        public static void OpenShop()
        {
            CarShop shop = CarShop.Instance;
            if (!IsPlaying || shop == null || !shop.CanOpen)
                return;
            GameMenu menu = EnsureInstance();
            shop.BeginVisit();
            TaxiController.Instance.StopDriving();
            menu.RefreshShop();
            menu.Show(MenuState.Shop);
        }

        public static void CloseShop()
        {
            if (instance != null && instance.state == MenuState.Shop)
                instance.Show(MenuState.Playing);
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }
            instance = this;
            Time.timeScale = 0f;
            AudioListener.volume = MasterVolume;
            BuildMenu();
            EnsureShopHierarchy();
            CreateNewGameButton();
            BindMenu();
            Show(state);
        }

        private void CreateNewGameButton()
        {
            if (mainPanel == null || startButton == null)
                return;
            if (newGameButton == null)
            {
                Transform found = mainPanel.transform.Find("New");
                if (found != null)
                    newGameButton = found.GetComponent<Button>();
            }
            if (newGameButton != null)
            {
                if (font == null)
                    font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                newGameLabel = CreateText(newGameButton.transform, "THIS ERASES YOUR SAVE. CLICK AGAIN", 84f, 20f, 13, Color.white, FontStyle.Bold, 315f);
                newGameLabel.gameObject.SetActive(false);
            }
            if (continueButton == null)
            {
                Button prefab = Resources.Load<Button>("ContinueButton");
                if (prefab == null)
                    return;
                continueButton = Instantiate(prefab, mainPanel.transform, false);
                continueButton.name = "Continue";
                ((RectTransform)continueButton.transform).anchoredPosition = ((RectTransform)startButton.transform).anchoredPosition;
            }
        }

        private static bool HasProgress => GameSave.HasSave || PlayerPrefs.GetInt(WinUnlockedKey, 0) != 0 ||
            PlayerPrefs.GetInt(BestFavorKey, 0) > 0;

        private void UpdateNewGameButton()
        {
            confirmingNewGame = false;
            if (newGameLabel != null)
                newGameLabel.gameObject.SetActive(false);
            if (continueButton == null)
                return;
            continueButton.gameObject.SetActive(GameSave.HasSave);
            startButton.gameObject.SetActive(!GameSave.HasSave);
        }

        private void RequestNewGame()
        {
            if (!HasProgress)
            {
                Show(MenuState.Playing);
                return;
            }
            if (!confirmingNewGame)
            {
                confirmingNewGame = true;
                if (newGameLabel != null)
                    newGameLabel.gameObject.SetActive(true);
                return;
            }
            GameSave.Clear();
            ResetMainMenuProgress();
            ReturnToMainMenu();
        }

        public static void UnlockCertificate()
        {
            PlayerPrefs.SetInt(WinUnlockedKey, 1);
            PlayerPrefs.Save();
            if (instance != null && instance.state == MenuState.Main)
                instance.UpdateMainMenuPanels();
        }

        public static void ResetMainMenuProgress()
        {
            PlayerPrefs.DeleteKey(BestFavorKey);
            PlayerPrefs.DeleteKey(WinUnlockedKey);
            PlayerPrefs.Save();
            if (instance != null && instance.state == MenuState.Main)
                instance.UpdateMainMenuPanels();
        }

        private void Start()
        {
            if (instance != this)
                return;
            favorManager = FavorManager.EnsureInstance();
            favorManager.OnFavorChanged += HandleFavorChanged;
            HandleFavorChanged(0, favorManager.CurrentFavor);
            Show(state);
        }

        private void Update()
        {
            if (instance != this)
                return;
            UpdateSafeArea();
            if (state == MenuState.Shop)
            {
                RefreshShop();
                KeepShopSelectionVisible();
            }
            bool cancel = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            cancel |= Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
            bool pause = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
            if (!cancel && !(pause && (state == MenuState.Playing || state == MenuState.Pause)))
                return;

            switch (state)
            {
                case MenuState.Playing:
                    if (CityMap.IsOpen)
                        CityMap.CloseMap();
                    else
                        Show(MenuState.Pause);
                    break;
                case MenuState.Pause:
                    Show(MenuState.Playing);
                    break;
                case MenuState.Options:
                    Show(optionsReturnState);
                    break;
                case MenuState.Shop:
                    CloseShop();
                    break;
            }
        }

        private void Show(MenuState nextState)
        {
            state = nextState;
            bool playing = state == MenuState.Playing;
            Time.timeScale = playing ? 1f : 0f;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
            if (overlay != null) overlay.SetActive(!playing);
            if (mainPanel != null) mainPanel.SetActive(state == MenuState.Main);
            if (state == MenuState.Main)
            {
                UpdateMainMenuPanels();
                UpdateNewGameButton();
            }
            if (pausePanel != null) pausePanel.SetActive(state == MenuState.Pause);
            if (optionsPanel != null) optionsPanel.SetActive(state == MenuState.Options);
            if (shopPanel != null) shopPanel.SetActive(state == MenuState.Shop);
            if (activeShopView != null) activeShopView.SetVisible(state == MenuState.Shop);
            lastShopSelection = null;

            if (EventSystem.current == null)
                return;

            EventSystem.current.SetSelectedGameObject(null);
            Selectable selected = state == MenuState.Main ? (continueButton != null && continueButton.gameObject.activeSelf ? continueButton : startButton) : state == MenuState.Pause ? resumeButton : state == MenuState.Shop ? leaveShopButton : (Selectable)volumeSlider;
            if (!playing && selected != null)
                EventSystem.current.SetSelectedGameObject(selected.gameObject);
        }

        private void HandleFavorChanged(int previousFavor, int currentFavor)
        {
            bool changed = false;
            if (currentFavor > PlayerPrefs.GetInt(BestFavorKey, 0))
            {
                PlayerPrefs.SetInt(BestFavorKey, currentFavor);
                changed = true;
            }
            if (currentFavor >= certificateFavorThreshold && PlayerPrefs.GetInt(WinUnlockedKey, 0) == 0)
            {
                PlayerPrefs.SetInt(WinUnlockedKey, 1);
                changed = true;
            }
            if (changed)
                PlayerPrefs.Save();
            if (state == MenuState.Main)
                UpdateMainMenuPanels();
        }

        private void UpdateMainMenuPanels()
        {
            int currentFavor = FavorManager.Instance != null ? FavorManager.Instance.CurrentFavor : 0;
            int bestFavor = Mathf.Max(PlayerPrefs.GetInt(BestFavorKey, 0), currentFavor);
            bool won = PlayerPrefs.GetInt(WinUnlockedKey, 0) != 0 || bestFavor >= certificateFavorThreshold;
            bool showNewspaper = !won && bestFavor >= newspaperFavorThreshold;
            if (MainMenuBG1 != null) MainMenuBG1.SetActive(showNewspaper);
            if (MainMenuBG2 != null) MainMenuBG2.SetActive(won);
        }

        private void OpenOptions()
        {
            optionsReturnState = state;
            Show(MenuState.Options);
        }

        private void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(gameObject.scene.path);
        }

        private void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public bool BuildMenu()
        {
            if (menuCanvas != null || overlay != null || mainPanel != null || pausePanel != null || optionsPanel != null || shopPanel != null || GetComponentInChildren<Canvas>(true) != null)
                return false;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject canvasObject = new GameObject("Menu Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            menuCanvas = canvas;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(800f, 800f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            if (FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
            {
                GameObject events = new GameObject("Menu Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            RectTransform backdrop = CreateRect("Backdrop", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            backdrop.gameObject.AddComponent<Image>().color = backgroundColor;
            overlay = backdrop.gameObject;
            safeAreaRoot = CreateRect("Safe Area", backdrop, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fitRoot = CreateRect("Safe Area Fit", safeAreaRoot, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, new Vector2(752f, 732f));
            layoutRoot = CreateRect("Menu Layout", fitRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            mainPanel = CreatePanel("Main Menu", layoutRoot, "CLOWN\nTAXI", "CARNIVAL DISTRICT / TAXI SERVICE", "");
            pausePanel = CreatePanel("Pause Menu", layoutRoot, "ON A\nBREAK", "OFF DUTY / METER PAUSED", "Your shift can wait.");
            optionsPanel = CreatePanel("Options", layoutRoot, "OPTIONS", "THE DASHBOARD / PREFERENCES", "Tune your drive");
            BuildShop(layoutRoot);

            startButton = CreateButton(mainPanel.transform, "Start Shift", 304f, true);
            mainOptionsButton = CreateButton(mainPanel.transform, "Options", 378f, false);
            mainQuitButton = CreateButton(mainPanel.transform, "Exit Game", 452f, false);
            CreateText(mainPanel.transform, "DRIVE  WASD     BRAKE  SPACE\nINTERACT  E     SLEEP  R     PAUSE  ESC", 548f, 66f, 13, new Color(0.68f, 0.74f, 0.82f), FontStyle.Normal, 424f);
            CreateText(mainPanel.transform, "PICK UP. DROP OFF. KEEP THE METER RUNNING.", 628f, 30f, 11, accentColor, FontStyle.Bold, 424f);

            resumeButton = CreateButton(pausePanel.transform, "Back to the Road", 304f, true);
            pauseOptionsButton = CreateButton(pausePanel.transform, "Options", 378f, false);
            restartButton = CreateButton(pausePanel.transform, "Main Menu / Restart Shift", 452f, false);
            pauseQuitButton = CreateButton(pausePanel.transform, "Exit Game", 526f, false);
            CreateText(pausePanel.transform, "ESC / CONTROLLER B TO RESUME", 624f, 32f, 12, accentColor, FontStyle.Bold, 424f);

            BuildOptions();
            mainPanel.SetActive(true);
            pausePanel.SetActive(false);
            optionsPanel.SetActive(false);
            shopPanel.SetActive(false);
            return true;
        }

        public bool EnsureShopHierarchy()
        {
            bool changed = ResolveShopReferences();
            if (shopPanel == null && layoutRoot != null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                BuildShop(layoutRoot);
                changed = true;
            }
            if (shopContent == null)
                return changed;
            changed |= authoredShopRows.RemoveAll(row => row == null || row == shopRowTemplate ||
                !row.transform.IsChildOf(shopContent)) > 0;
            foreach (GameMenuShopRow row in shopContent.GetComponentsInChildren<GameMenuShopRow>(true))
            {
                if (row == shopRowTemplate || authoredShopRows.Contains(row) || runtimeShopRows.Contains(row))
                    continue;
                authoredShopRows.Add(row);
                changed = true;
            }
            if (Application.isPlaying || shopRowTemplate == null)
                return changed;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (CarShop shop in root.GetComponentsInChildren<CarShop>(true))
                {
                    if (shop.MenuView != null)
                        continue;
                    foreach (ShopItem item in shop.Catalog)
                    {
                        if (item == null || authoredShopRows.Exists(row => row != null && row.Item == item))
                            continue;
                        GameMenuShopRow row = Instantiate(shopRowTemplate, shopContent, false);
                        row.name = item.DisplayName;
                        row.SetItem(item);
                        row.gameObject.SetActive(true);
                        authoredShopRows.Add(row);
                        changed = true;
                    }
                }
            return changed;
        }

        private bool ResolveShopReferences()
        {
            bool changed = false;
            if (shopPanel == null)
            {
                Transform root = layoutRoot != null ? layoutRoot : transform;
                foreach (RectTransform candidate in root.GetComponentsInChildren<RectTransform>(true))
                {
                    if (candidate.name != "Car Shop")
                        continue;
                    shopPanel = candidate.gameObject;
                    changed = true;
                    break;
                }
            }
            if (shopPanel == null)
                return changed;
            if (shopScroll == null)
            {
                shopScroll = shopPanel.GetComponentInChildren<ScrollRect>(true);
                changed |= shopScroll != null;
            }
            if (shopContent == null && shopScroll != null)
            {
                shopContent = shopScroll.content;
                changed |= shopContent != null;
            }
            if (shopRowTemplate == null)
            {
                Transform root = shopPanel.transform.parent != null ? shopPanel.transform.parent : shopPanel.transform;
                foreach (GameMenuShopRow candidate in root.GetComponentsInChildren<GameMenuShopRow>(true))
                {
                    if (candidate.Item != null || candidate.name != "Shop Row Template" ||
                        (!candidate.transform.IsChildOf(shopPanel.transform) && candidate.transform.parent != root))
                        continue;
                    shopRowTemplate = candidate;
                    changed = true;
                    break;
                }
            }
            if (leaveShopButton == null)
            {
                foreach (Button candidate in shopPanel.GetComponentsInChildren<Button>(true))
                {
                    if (candidate.GetComponentInParent<GameMenuShopRow>() != null || candidate.name != "Leave Shop / ESC")
                        continue;
                    leaveShopButton = candidate;
                    changed = true;
                    break;
                }
            }
            foreach (Text text in shopPanel.GetComponentsInChildren<Text>(true))
            {
                if (text.GetComponentInParent<GameMenuShopRow>() != null)
                    continue;
                if (emptyShopMessage == null && text.text.StartsWith("NO UPGRADES IN STOCK"))
                {
                    emptyShopMessage = text.gameObject;
                    changed = true;
                }
                if (shopBalance == null && text.text.StartsWith("AVAILABLE BALANCE"))
                {
                    shopBalance = text;
                    changed = true;
                }
                if (shopFeedback == null && text.text.StartsWith("Choose an upgrade."))
                {
                    shopFeedback = text;
                    changed = true;
                }
            }
            return changed;
        }

        private void UpdateSafeArea()
        {
            if (safeAreaRoot == null || fitRoot == null || menuCanvas == null)
                return;
            Vector2 screenSize = new Vector2(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            if (screenSize == lastScreenSize && safe == lastSafeArea)
                return;
            lastScreenSize = screenSize;
            lastSafeArea = safe;
            if (screenSize.x <= 0f || screenSize.y <= 0f)
                return;
            safeAreaRoot.anchorMin = new Vector2(safe.xMin / screenSize.x, safe.yMin / screenSize.y);
            safeAreaRoot.anchorMax = new Vector2(safe.xMax / screenSize.x, safe.yMax / screenSize.y);
            float canvasScale = Mathf.Max(0.01f, menuCanvas.scaleFactor);
            Vector2 available = safe.size / canvasScale;
            Vector2 size = fitRoot.rect.size;
            float fit = Mathf.Min(maximumMenuScale, Mathf.Min(available.x / Mathf.Max(1f, size.x), available.y / Mathf.Max(1f, size.y)));
            fitRoot.localScale = Vector3.one * Mathf.Max(0.01f, fit);
        }

        private void BuildOptions()
        {
            Transform panel = optionsPanel.transform;
            CreateText(panel, "MASTER VOLUME", 202f, 30f, 16, Color.white, FontStyle.Bold, 424f);
            volumeValue = CreateText(panel, "", 236f, 26f, 14, accentColor, FontStyle.Bold, 424f);
            volumeSlider = CreateSlider(panel, 276f, 0f, 1f, 1f);
            CreateText(panel, "UI TEXT SIZE", 326f, 30f, 16, Color.white, FontStyle.Bold, 424f);
            scaleValue = CreateText(panel, "", 360f, 26f, 14, accentColor, FontStyle.Bold, 424f);
            scaleSlider = CreateSlider(panel, 400f, 0.85f, 1.3f, 1f);
            motionButton = CreateButton(panel, "Reduce Dialogue Motion: OFF", 464f, false);
            motionValue = motionButton.GetComponentInChildren<Text>();
            motionValue.fontSize = 16;
            CreateText(panel, "Less animated dialogue presentation.\nPreferences save automatically.", 532f, 54f, 12, new Color(0.68f, 0.74f, 0.82f), FontStyle.Normal, 424f);
            backButton = CreateButton(panel, "Back", 606f, true);
            Navigation navigation = volumeSlider.navigation;
            navigation.mode = Navigation.Mode.Explicit;
            navigation.selectOnUp = backButton;
            navigation.selectOnDown = scaleSlider;
            volumeSlider.navigation = navigation;
            navigation.selectOnUp = volumeSlider;
            navigation.selectOnDown = motionButton;
            scaleSlider.navigation = navigation;
            navigation.selectOnUp = scaleSlider;
            navigation.selectOnDown = backButton;
            motionButton.navigation = navigation;
            navigation.selectOnUp = motionButton;
            navigation.selectOnDown = volumeSlider;
            backButton.navigation = navigation;
        }

        private void BindMenu()
        {
            BindButton(startButton, () => Show(MenuState.Playing));
            BindButton(resumeButton, () => Show(MenuState.Playing));
            BindButton(mainOptionsButton, OpenOptions);
            BindButton(pauseOptionsButton, OpenOptions);
            BindButton(mainQuitButton, QuitGame);
            BindButton(newGameButton, RequestNewGame);
            BindButton(continueButton, () => Show(MenuState.Playing));
            BindButton(pauseQuitButton, QuitGame);
            BindButton(restartButton, ReturnToMainMenu);
            BindButton(backButton, () => Show(optionsReturnState));
            BindButton(leaveShopButton, CloseShop);
            BindButton(motionButton, () =>
            {
                PlayerPrefs.SetInt(MotionKey, ReduceDialogueMotion ? 0 : 1);
                PlayerPrefs.Save();
                UpdateOptionValues();
            });
            if (volumeSlider != null)
            {
                volumeSlider.SetValueWithoutNotify(MasterVolume);
                UnityAction<float> action = value =>
                {
                    AudioListener.volume = Mathf.Clamp01(value);
                    PlayerPrefs.SetFloat(VolumeKey, AudioListener.volume);
                    PlayerPrefs.Save();
                    UpdateOptionValues();
                };
                volumeSlider.onValueChanged.AddListener(action);
                unbindActions.Add(() => { if (volumeSlider != null) volumeSlider.onValueChanged.RemoveListener(action); });
            }
            if (scaleSlider != null)
            {
                scaleSlider.SetValueWithoutNotify(UiTextScale);
                UnityAction<float> action = value =>
                {
                    PlayerPrefs.SetFloat(ScaleKey, Mathf.Clamp(value, 0.85f, 1.3f));
                    PlayerPrefs.Save();
                    UpdateOptionValues();
                    ApplyTextScale();
                };
                scaleSlider.onValueChanged.AddListener(action);
                unbindActions.Add(() => { if (scaleSlider != null) scaleSlider.onValueChanged.RemoveListener(action); });
            }
            foreach (Text text in GetComponentsInChildren<Text>(true))
                if (shopRowTemplate == null || !text.transform.IsChildOf(shopRowTemplate.transform))
                    textSizes[text] = text.fontSize;
            ApplyTextScale();
            UpdateOptionValues();
            if (shopRowTemplate != null && shopRowTemplate.gameObject.scene.IsValid())
                shopRowTemplate.gameObject.SetActive(false);
        }

        private void BindButton(Button button, UnityAction action)
        {
            if (button == null)
                return;
            button.onClick.AddListener(action);
            unbindActions.Add(() => { if (button != null) button.onClick.RemoveListener(action); });
        }

        private void UpdateOptionValues()
        {
            if (volumeValue != null) volumeValue.text = MasterVolume <= 0f ? "MUTED" : $"{Mathf.RoundToInt(MasterVolume * 100f)}%";
            if (scaleValue != null) scaleValue.text = $"{Mathf.RoundToInt(UiTextScale * 100f)}% / MENU + HUD";
            if (motionValue != null) motionValue.text = "Reduce Dialogue Motion: " + (ReduceDialogueMotion ? "ON" : "OFF");
        }

        private void ApplyTextScale()
        {
            foreach (KeyValuePair<Text, int> entry in textSizes)
                if (entry.Key != null)
                    entry.Key.fontSize = Mathf.Max(1, Mathf.RoundToInt(entry.Value * UiTextScale));
        }

        private Slider CreateSlider(Transform parent, float top, float min, float max, float value)
        {
            RectTransform rect = CreateRect("Setting Slider", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -top), new Vector2(376f, 36f));
            rect.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.15f, 0.2f);
            Slider slider = rect.gameObject.AddComponent<Slider>();
            RectTransform track = CreateRect("Track", rect, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24f, -26f));
            track.gameObject.AddComponent<Image>().color = new Color(0.26f, 0.31f, 0.39f);
            RectTransform fill = CreateRect("Fill", track, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill.gameObject.AddComponent<Image>().color = accentColor;
            RectTransform handleArea = CreateRect("Handle Area", rect, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24f, 0f));
            RectTransform handle = CreateRect("Handle", handleArea, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(24f, 0f));
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = Color.white;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            ColorBlock colors = slider.colors;
            colors.selectedColor = accentColor;
            colors.highlightedColor = accentColor;
            slider.colors = colors;
            return slider;
        }

        private void BuildShop(Transform parent)
        {
            shopPanel = CreatePanel("Car Shop", parent, "TAXI UPGRADES", "PIT STOP / CARNIVAL DISTRICT", "");
            RectTransform panel = shopPanel.GetComponent<RectTransform>();
            panel.sizeDelta = new Vector2(720f, 700f);
            shopBalance = CreateText(panel, "", 154f, 34f, 18, accentColor, FontStyle.Bold, 660f);
            RectTransform viewport = CreateRect("Shop Viewport", panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -378f), new Vector2(660f, 360f));
            viewport.gameObject.AddComponent<Image>().color = panelColor;
            viewport.gameObject.AddComponent<RectMask2D>();
            shopContent = CreateRect("Items", viewport, new Vector2(0f, 1f), Vector2.one, Vector2.zero, new Vector2(0f, 360f));
            shopContent.pivot = new Vector2(0.5f, 1f);
            VerticalLayoutGroup contentLayout = shopContent.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = 12f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            ContentSizeFitter contentFitter = shopContent.gameObject.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            shopScroll = viewport.gameObject.AddComponent<ScrollRect>();
            shopScroll.viewport = viewport;
            shopScroll.content = shopContent;
            shopScroll.horizontal = false;
            shopScroll.movementType = ScrollRect.MovementType.Clamped;
            shopScroll.scrollSensitivity = 30f;
            shopFeedback = CreateText(panel, "Choose an upgrade. Scroll for more.", 566f, 30f, 14, accentColor, FontStyle.Bold, 650f);
            shopFeedback.resizeTextForBestFit = true;
            shopFeedback.resizeTextMinSize = 11;
            shopFeedback.resizeTextMaxSize = 18;
            CreateText(panel, "Installed for this shift. Each upgrade can be bought once.", 598f, 26f, 12, new Color(0.68f, 0.74f, 0.82f), FontStyle.Normal, 650f);
            leaveShopButton = CreateButton(panel, "Leave Shop / ESC", 620f, false);
            emptyShopMessage = CreateText(shopContent, "NO UPGRADES IN STOCK\nCome back when the catalog is stocked.", 80f, 100f, 20, Color.white, FontStyle.Normal, 600f).gameObject;
            emptyShopMessage.AddComponent<LayoutElement>().preferredHeight = 160f;
            emptyShopMessage.SetActive(false);
            BuildShopRowTemplate(panel);
            shopPanel.SetActive(false);
        }

        private void BuildShopRowTemplate(Transform parent)
        {
            RectTransform row = CreateRect("Shop Row Template", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(660f, 160f));
            row.pivot = new Vector2(0.5f, 1f);
            row.gameObject.AddComponent<Image>().color = new Color(0.09f, 0.12f, 0.17f);
            VerticalLayoutGroup layout = row.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 16, 16);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            Text name = CreateText(row, "Upgrade Name", 16f, 30f, 19, Color.white, FontStyle.Bold, 624f);
            name.name = "Item Name";
            name.alignment = TextAnchor.UpperLeft;
            name.gameObject.AddComponent<LayoutElement>().minHeight = 30f;
            Text detail = CreateText(row, "Upgrade description", 54f, 24f, 14, new Color(0.74f, 0.8f, 0.88f), FontStyle.Normal, 624f);
            detail.name = "Item Description";
            detail.alignment = TextAnchor.UpperLeft;
            detail.gameObject.AddComponent<LayoutElement>().minHeight = 24f;
            Button button = CreateButton(row, "Buy", 86f, true);
            button.name = "Purchase";
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = 48f;
            Text label = button.GetComponentInChildren<Text>();
            label.fontSize = 16;
            shopRowTemplate = row.gameObject.AddComponent<GameMenuShopRow>();
            shopRowTemplate.SetReferences(name, detail, button, label);
            row.gameObject.SetActive(false);
        }

        private void RebuildShopRows(CarShop shop)
        {
            for (int i = 0; i < purchaseButtons.Count; i++)
                if (purchaseButtons[i] != null)
                    purchaseButtons[i].onClick.RemoveListener(purchaseActions[i]);
            foreach (GameMenuShopRow existing in shopRows)
            {
                if (existing == null)
                    continue;
                existing.gameObject.SetActive(false);
            }
            foreach (GameMenuShopRow row in authoredShopRows)
                if (row != null && row != shopRowTemplate)
                    row.gameObject.SetActive(false);
            shopRows.Clear();
            purchaseButtons.Clear();
            purchaseActions.Clear();
            purchaseLabels.Clear();
            displayedItems.Clear();
            displayedCatalog.Clear();
            displayedShop = shop;
            shopRowsDirty = false;
            if (shop != null && shopContent != null)
                displayedCatalog.AddRange(shop.Catalog);
            foreach (ShopItem item in displayedCatalog)
            {
                if (item == null || displayedItems.Contains(item))
                    continue;
                GameMenuShopRow row = authoredShopRows.Find(candidate => candidate != null && candidate != shopRowTemplate && candidate.Item == item);
                if (row == null)
                    row = runtimeShopRows.Find(candidate => candidate != null && candidate.Item == item && candidate.transform.IsChildOf(shopContent));
                if (row == null)
                {
                    if (shopRowTemplate == null)
                        continue;
                    row = Instantiate(shopRowTemplate, shopContent, false);
                    row.name = item.DisplayName;
                    row.SetItem(item);
                    runtimeShopRows.Add(row);
                    foreach (Text text in row.GetComponentsInChildren<Text>(true))
                        textSizes[text] = text.fontSize;
                }
                row.Refresh();
                row.gameObject.SetActive(true);
                row.transform.SetSiblingIndex(displayedItems.Count);
                shopRows.Add(row);
                displayedItems.Add(item);
                foreach (Text text in row.GetComponentsInChildren<Text>(true))
                    if (!textSizes.ContainsKey(text))
                        textSizes[text] = text.fontSize;
                Button button = row.PurchaseButton;
                UnityAction action = () =>
                {
                    bool purchased = displayedShop != null && displayedShop.TryPurchase(item);
                    if (shopFeedback != null)
                        shopFeedback.text = purchased ? $"{(item.IsConsumable ? "Used" : "Purchased")}: {item.DisplayName}" : "Purchase unavailable. Check your balance, energy and shop access.";
                    if (IsShopOpen)
                        RefreshShop();
                };
                if (button != null)
                    button.onClick.AddListener(action);
                purchaseButtons.Add(button);
                purchaseActions.Add(action);
                purchaseLabels.Add(row.PurchaseLabel);
            }
            ApplyTextScale();
            if (emptyShopMessage != null)
                emptyShopMessage.SetActive(displayedItems.Count == 0);
            if (shopContent != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(shopContent);
            if (shopScroll != null)
            {
                shopScroll.StopMovement();
                if (shopScroll.horizontal)
                    shopScroll.horizontalNormalizedPosition = 0f;
                if (shopScroll.vertical)
                    shopScroll.verticalNormalizedPosition = 1f;
            }
            lastShopSelection = null;
            if (shopFeedback != null)
                shopFeedback.text = displayedItems.Count == 0 ? "This shop is empty." : "Choose an item. Scroll for more.";
        }

        private void UseShopView(CarShop shop)
        {
            ShopMenuView next = shop != null ? shop.MenuView : null;
            if (activeShopView == next)
                return;
            defaultShopBindings ??= new ShopBindings
            {
                panel = shopPanel, balance = shopBalance, feedback = shopFeedback,
                leave = leaveShopButton, empty = emptyShopMessage, template = shopRowTemplate,
                content = shopContent, scroll = shopScroll, rows = authoredShopRows
            };
            if (shopPanel != null)
                shopPanel.SetActive(false);
            if (activeShopView != null)
            {
                activeShopView.SetVisible(false);
                if (leaveShopButton != null)
                    leaveShopButton.onClick.RemoveListener(CloseShop);
            }
            activeShopView = next;
            shopPanel = next != null ? next.Panel : defaultShopBindings.panel;
            shopBalance = next != null ? next.Balance : defaultShopBindings.balance;
            shopFeedback = next != null ? next.Feedback : defaultShopBindings.feedback;
            leaveShopButton = next != null ? next.LeaveButton : defaultShopBindings.leave;
            emptyShopMessage = next != null ? next.EmptyMessage : defaultShopBindings.empty;
            shopRowTemplate = next != null ? next.RowTemplate : defaultShopBindings.template;
            if (shopRowTemplate != null && shopRowTemplate.gameObject.scene.IsValid())
                shopRowTemplate.gameObject.SetActive(false);
            shopContent = next != null ? next.Content : defaultShopBindings.content;
            shopScroll = next != null ? next.Scroll : defaultShopBindings.scroll;
            authoredShopRows = next != null ? next.GetRows() : defaultShopBindings.rows;
            if (next != null && leaveShopButton != null)
                leaveShopButton.onClick.AddListener(CloseShop);
            if (next != null)
                foreach (Text text in next.GetComponentsInChildren<Text>(true))
                    if (!textSizes.ContainsKey(text))
                        textSizes[text] = text.fontSize;
            shopRowsDirty = true;
        }

        private void RefreshShop()
        {
            CarShop shop = CarShop.Instance;
            UseShopView(shop);
            IReadOnlyList<ShopItem> catalog = shop != null && shopContent != null ? shop.Catalog : null;
            bool rebuild = shopRowsDirty || displayedShop != shop || displayedCatalog.Count != (catalog != null ? catalog.Count : 0);
            if (!rebuild && shop != null)
            {
                for (int i = 0; i < displayedCatalog.Count; i++)
                    rebuild |= displayedCatalog[i] != catalog[i];
            }
            if (rebuild)
                RebuildShopRows(shop);
            decimal balance = BalanceAccount.EnsureInstance().Balance;
            if (shopBalance != null) shopBalance.text = $"AVAILABLE BALANCE  ${balance:0.00}";
            for (int i = 0; i < purchaseButtons.Count; i++)
            {
                ShopItem item = displayedItems[i];
                bool owned = shop != null && shop.IsOwned(item);
                decimal price = item != null ? item.Price : 0m;
                bool affordable = balance >= price;
                if (purchaseButtons[i] != null)
                    purchaseButtons[i].interactable = shop != null && item != null && !owned && affordable && shop.CanUse(item);
                if (purchaseLabels[i] != null)
                    purchaseLabels[i].text = item == null ? "UNAVAILABLE" : owned ? "OWNED" : shop != null && !shop.CanUse(item) ? (item.ForcesSleep ? "UNAVAILABLE" : "ENERGY FULL") : affordable ? $"{item.PurchaseVerb} / ${price:0.00}" : $"${price:0.00} / SHORT ${price - balance:0.00}";
                if (purchaseButtons[i] != null && !purchaseButtons[i].interactable && leaveShopButton != null && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == purchaseButtons[i].gameObject)
                    EventSystem.current.SetSelectedGameObject(leaveShopButton.gameObject);
            }
        }

        private void KeepShopSelectionVisible()
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null || selected == lastShopSelection || shopContent == null || shopScroll == null || shopScroll.viewport == null)
                return;
            lastShopSelection = selected;
            if (!selected.transform.IsChildOf(shopContent))
                return;
            GameMenuShopRow selectedRow = selected.GetComponentInParent<GameMenuShopRow>();
            if (selectedRow == null)
                return;
            RectTransform row = selectedRow.transform as RectTransform;
            RectTransform viewport = shopScroll.viewport;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, row);
            Rect visible = viewport.rect;
            Vector2 offset = Vector2.zero;
            if (shopScroll.horizontal)
            {
                if (bounds.size.x > visible.width || bounds.min.x < visible.xMin)
                    offset.x = visible.xMin - bounds.min.x;
                else if (bounds.max.x > visible.xMax)
                    offset.x = visible.xMax - bounds.max.x;
            }
            if (shopScroll.vertical)
            {
                if (bounds.size.y > visible.height || bounds.max.y > visible.yMax)
                    offset.y = visible.yMax - bounds.max.y;
                else if (bounds.min.y < visible.yMin)
                    offset.y = visible.yMin - bounds.min.y;
            }
            shopScroll.StopMovement();
            Vector3 movement = shopContent.parent.InverseTransformVector(viewport.TransformVector(offset));
            shopContent.anchoredPosition += new Vector2(movement.x, movement.y);
        }

        private GameObject CreatePanel(string panelName, Transform parent, string title, string caption, string subtitle)
        {
            RectTransform panel = CreateRect(panelName, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480f, 700f));
            panel.gameObject.AddComponent<Image>().color = panelColor;
            RectTransform stripe = CreateRect("Accent", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -3f), new Vector2(0f, 6f));
            stripe.gameObject.AddComponent<Image>().color = accentColor;
            bool stacked = title.Contains("\n");
            CreateText(panel, caption, 30f, 30f, 12, accentColor, FontStyle.Bold, 424f);
            CreateText(panel, title, 76f, stacked ? 172f : 60f, stacked ? 52 : 32, Color.white, FontStyle.Bold, panelName == "Car Shop" ? 660f : 424f);
            CreateText(panel, subtitle, stacked ? 254f : 144f, 36f, 13, new Color(0.74f, 0.8f, 0.88f), FontStyle.Normal, 424f);

            RectTransform checkers = CreateRect("Checker Band", panel, Vector2.zero, Vector2.right, new Vector2(0f, 10f), new Vector2(0f, 20f));
            for (int i = 0; i < 24; i++)
            {
                for (int row = 0; row < 2; row++)
                {
                    RectTransform tile = CreateRect("Checker", checkers, new Vector2(i / 24f, row * 0.5f), new Vector2((i + 1f) / 24f, (row + 1f) * 0.5f), Vector2.zero, Vector2.zero);
                    Image image = tile.gameObject.AddComponent<Image>();
                    image.color = (i + row) % 2 == 0 ? accentColor : panelColor;
                    image.raycastTarget = false;
                }
            }

            return panel.gameObject;
        }

        private Button CreateButton(Transform parent, string label, float top, bool primary)
        {
            RectTransform rect = CreateRect(label, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -top - 28f), new Vector2(408f, 56f));
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = primary ? accentColor : new Color(0.12f, 0.15f, 0.2f);
            colors.highlightedColor = primary ? new Color(1f, 0.86f, 0.42f) : new Color(0.22f, 0.27f, 0.35f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = primary ? new Color(0.8f, 0.58f, 0.12f) : new Color(0.09f, 0.12f, 0.17f);
            colors.disabledColor = new Color(0.15f, 0.19f, 0.25f);
            colors.fadeDuration = 0.1f;
            button.colors = colors;
            RectTransform textRect = CreateRect("Label", rect, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-20f, -6f));
            Text text = textRect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = label;
            text.fontSize = 17;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = primary ? panelColor : Color.white;
            text.raycastTarget = false;
            text.supportRichText = false;
            return button;
        }

        private Text CreateText(Transform parent, string value, float top, float height, int size, Color color, FontStyle style, float width = 384f)
        {
            RectTransform rect = CreateRect("Text", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -top - height * 0.5f), new Vector2(width, height));
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.supportRichText = false;
            return text;
        }

        private RectTransform CreateRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            RectTransform rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private void OnDestroy()
        {
            if (favorManager != null)
                favorManager.OnFavorChanged -= HandleFavorChanged;
            if (activeShopView != null && leaveShopButton != null)
                leaveShopButton.onClick.RemoveListener(CloseShop);
            for (int i = 0; i < purchaseButtons.Count; i++)
                if (purchaseButtons[i] != null)
                    purchaseButtons[i].onClick.RemoveListener(purchaseActions[i]);
            foreach (UnityAction unbind in unbindActions)
                unbind();
            unbindActions.Clear();
            if (instance != this)
                return;

            instance = null;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

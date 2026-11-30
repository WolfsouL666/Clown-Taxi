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
            Options
        }

        private static GameMenu instance;
        private MenuState state;
        private MenuState optionsReturnState;
        private GameObject overlay;
        private GameObject mainPanel;
        private GameObject pausePanel;
        private GameObject optionsPanel;
        private Button startButton;
        private Button resumeButton;
        private Button backButton;
        private Font font;

        public static bool IsPlaying => instance == null || instance.state == MenuState.Playing;

        private void Awake()
        {
            instance = this;
            Time.timeScale = 0f;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildMenu();
        }

        private void Start()
        {
            Show(MenuState.Main);
        }

        private void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
                return;

            switch (state)
            {
                case MenuState.Playing:
                    Show(MenuState.Pause);
                    break;
                case MenuState.Pause:
                    Show(MenuState.Playing);
                    break;
                case MenuState.Options:
                    Show(optionsReturnState);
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
            overlay.SetActive(!playing);
            mainPanel.SetActive(state == MenuState.Main);
            pausePanel.SetActive(state == MenuState.Pause);
            optionsPanel.SetActive(state == MenuState.Options);

            if (EventSystem.current == null)
                return;

            EventSystem.current.SetSelectedGameObject(null);
            Button selected = state == MenuState.Main ? startButton : state == MenuState.Pause ? resumeButton : backButton;
            if (!playing && selected != null)
                EventSystem.current.SetSelectedGameObject(selected.gameObject);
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

        private void BuildMenu()
        {
            GameObject canvasObject = new GameObject("Menu Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(800f, 800f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                GameObject events = new GameObject("Menu Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }

            RectTransform backdrop = CreateRect("Backdrop", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            backdrop.gameObject.AddComponent<Image>().color = backgroundColor;
            overlay = backdrop.gameObject;
            mainPanel = CreatePanel("Main Menu", backdrop, "CLOWN\nTAXI", "CARNIVAL DISTRICT", "");
            pausePanel = CreatePanel("Pause Menu", backdrop, "ON A\nBREAK", "METER PAUSED", "");
            optionsPanel = CreatePanel("Options", backdrop, "OPTIONS", "THE DASHBOARD", "");

            startButton = CreateButton(mainPanel.transform, "Start Game", 302f, true, () => Show(MenuState.Playing));
            CreateButton(mainPanel.transform, "Options", 370f, false, OpenOptions);
            CreateButton(mainPanel.transform, "Exit Game", 438f, false, QuitGame);
            CreateText(mainPanel.transform, "WASD DRIVE   SPACE BRAKE   R SLEEP\nE INTERACT   ESC PAUSE", 524f, 48f, 13, new Color(0.6f, 0.66f, 0.75f), FontStyle.Normal);

            resumeButton = CreateButton(pausePanel.transform, "Resume", 290f, true, () => Show(MenuState.Playing));
            CreateButton(pausePanel.transform, "Options", 358f, false, OpenOptions);
            CreateButton(pausePanel.transform, "Main Menu", 426f, false, ReturnToMainMenu);
            CreateButton(pausePanel.transform, "Exit Game", 494f, false, QuitGame);

            backButton = CreateButton(optionsPanel.transform, "Back", 494f, true, () => Show(optionsReturnState));
            mainPanel.SetActive(false);
            pausePanel.SetActive(false);
            optionsPanel.SetActive(false);
        }

        private GameObject CreatePanel(string panelName, Transform parent, string title, string caption, string subtitle)
        {
            RectTransform panel = CreateRect(panelName, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(440f, 620f));
            panel.gameObject.AddComponent<Image>().color = panelColor;
            RectTransform stripe = CreateRect("Accent", panel, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -3f), new Vector2(0f, 6f));
            stripe.gameObject.AddComponent<Image>().color = accentColor;
            CreateText(panel, caption, 38f, 26f, 14, accentColor, FontStyle.Bold);
            CreateText(panel, title, 78f, 150f, 58, Color.white, FontStyle.Bold);
            CreateText(panel, subtitle, 230f, 38f, 16, new Color(0.68f, 0.74f, 0.82f), FontStyle.Normal);

            for (int i = 0; i < 22; i++)
            {
                for (int row = 0; row < 2; row++)
                {
                    RectTransform tile = CreateRect("Checker", panel, Vector2.zero, Vector2.zero,
                        new Vector2(i * 20f + 10f, row * 10f + 5f), new Vector2(20f, 10f));
                    Image image = tile.gameObject.AddComponent<Image>();
                    image.color = (i + row) % 2 == 0 ? accentColor : panelColor;
                    image.raycastTarget = false;
                }
            }

            return panel.gameObject;
        }

        private Button CreateButton(Transform parent, string label, float top, bool primary, UnityAction action)
        {
            RectTransform rect = CreateRect(label, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -top - 28f), new Vector2(360f, 56f));
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = primary ? accentColor : new Color(0.12f, 0.15f, 0.2f);
            colors.highlightedColor = primary ? new Color(1f, 0.86f, 0.42f) : new Color(0.22f, 0.27f, 0.35f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = primary ? new Color(0.8f, 0.58f, 0.12f) : new Color(0.09f, 0.12f, 0.17f);
            colors.fadeDuration = 0.1f;
            button.colors = colors;
            button.onClick.AddListener(action);
            RectTransform textRect = CreateRect("Label", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text text = textRect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = label;
            text.fontSize = 20;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = primary ? panelColor : Color.white;
            text.raycastTarget = false;
            return button;
        }

        private void CreateText(Transform parent, string value, float top, float height, int size, Color color, FontStyle style)
        {
            RectTransform rect = CreateRect("Text", parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -top - height * 0.5f), new Vector2(384f, height));
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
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
            if (instance != this)
                return;

            instance = null;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    public static class TaxiHudBuilder
    {
        private static readonly Color Ink = new Color(0.035f, 0.05f, 0.075f, 0.97f);
        private static readonly Color Accent = new Color(1f, 0.77f, 0.19f);
        private static readonly Color Muted = new Color(0.72f, 0.78f, 0.86f);
        private static readonly Color Success = new Color(0.38f, 0.88f, 0.67f);
        private static readonly Color Danger = new Color(1f, 0.4f, 0.38f);

        public static TaxiHud Build(Scene scene, TaxiHud existing = null, bool force = false)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            if (existing == null)
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    existing = root.GetComponentInChildren<TaxiHud>(true);
                    if (existing != null) break;
                }
            if (existing == null)
            {
                bool gameplay = false;
                foreach (GameObject root in scene.GetRootGameObjects())
                    if (root.GetComponentInChildren<TaxiController>(true) != null || root.GetComponentInChildren<FirstPersonPlayer>(true) != null || root.GetComponentInChildren<SceneSetup>(true) != null)
                        gameplay = true;
                if (!gameplay && !force) return null;
                GameObject canvasObject = new GameObject("Taxi HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                SceneManager.MoveGameObjectToScene(canvasObject, scene);
                Canvas canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;
                CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1230f, 923f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                existing = canvasObject.AddComponent<TaxiHud>();
            }
            if (existing.Player == null)
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    FirstPersonPlayer player = root.GetComponentInChildren<FirstPersonPlayer>(true);
                    if (player != null) { existing.Player = player; break; }
                }
            if (existing.SafeArea == null && existing.Views.Count == 0)
            {
                Transform authoredSafeArea = existing.transform.Find("Safe Area");
                if (authoredSafeArea == null)
                {
                    existing.SafeArea = Rect(existing.transform, "Safe Area", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    existing.SafeArea.anchorMax = Vector2.one;
                }
                else existing.SafeArea = authoredSafeArea as RectTransform;
            }
            for (int i = 0; i <= (int)TaxiHud.Surface.Sleep; i++)
            {
                TaxiHud.Surface surface = (TaxiHud.Surface)i;
                TaxiHud.View view = existing.Views.Find(entry => entry.surface == surface);
                if (view != null) continue;
                view = new TaxiHud.View { surface = surface };
                existing.Views.Add(view);
                Transform parent = existing.SafeArea != null && surface != TaxiHud.Surface.Sleep ? existing.SafeArea : existing.transform;
                Transform authored = parent.Find(surface.ToString());
                if (authored != null)
                {
                    view.root = authored.gameObject;
                    view.heading = authored.Find("Heading")?.GetComponent<Text>();
                    view.value = authored.Find("Value")?.GetComponent<Text>();
                    view.detail = authored.Find("Detail")?.GetComponent<Text>();
                    view.footer = authored.Find("Footer")?.GetComponent<Text>();
                    view.progress = authored.Find("Progress/Fill")?.GetComponent<Image>();
                    view.direction = authored.Find("Compass/Direction") as RectTransform;
                    continue;
                }
                CreateView(existing, view);
            }
            return existing;
        }

        private static void CreateView(TaxiHud hud, TaxiHud.View view)
        {
            TaxiHud.Surface surface = view.surface;
            bool left = surface <= TaxiHud.Surface.Driving;
            bool dispatch = surface == TaxiHud.Surface.Dispatch;
            bool notice = surface >= TaxiHud.Surface.DeliveryNotice && surface <= TaxiHud.Surface.PickupNotice;
            bool dialogue = surface == TaxiHud.Surface.Conversation || surface == TaxiHud.Surface.Request || surface == TaxiHud.Surface.Passenger;
            float width = left ? 276f : dispatch ? 420f : notice ? 720f : dialogue ? 760f : surface == TaxiHud.Surface.Sleep ? 600f : 530f;
            Vector2 anchor = left ? new Vector2(0f, 1f) : dispatch ? Vector2.one : surface == TaxiHud.Surface.Sleep ? new Vector2(0.5f, 0.5f) : surface == TaxiHud.Surface.Request ? new Vector2(0.5f, 0.78f) : new Vector2(0.5f, 0f);
            Vector2 pivot = anchor == new Vector2(0.5f, 0.5f) ? anchor : new Vector2(anchor.x, anchor.y > 0f ? 1f : 0f);
            Vector2 position = left ? new Vector2(16f, surface == TaxiHud.Surface.Favor ? -16f : surface == TaxiHud.Surface.Balance ? -96f : surface == TaxiHud.Surface.Clock ? -176f : -296f) : dispatch ? new Vector2(-16f, -16f) : notice ? new Vector2(180f, 342f - ((int)surface - (int)TaxiHud.Surface.DeliveryNotice) * 58f) :
                surface == TaxiHud.Surface.Sleep ? Vector2.zero : surface == TaxiHud.Surface.Request ? Vector2.zero :
                new Vector2(0f, surface == TaxiHud.Surface.Interaction ? 215f : surface == TaxiHud.Surface.SleepHint ? 20f : surface == TaxiHud.Surface.Shop ? 94f : 82f);
            Color accent = surface == TaxiHud.Surface.Balance || surface == TaxiHud.Surface.DeliveryNotice ? Success : surface == TaxiHud.Surface.CollisionNotice ? Danger : Accent;
            Transform parent = hud.SafeArea != null && surface != TaxiHud.Surface.Sleep ? hud.SafeArea : hud.transform;
            RectTransform panel = Rect(parent, surface.ToString(), anchor, pivot, position, new Vector2(width, 0f));
            view.root = panel.gameObject;
            Image background = panel.gameObject.AddComponent<Image>();
            background.color = Ink;
            background.raycastTarget = false;
            RectTransform stripe = Rect(panel, "Accent", new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(4f, 0f));
            stripe.anchorMax = new Vector2(0f, 1f);
            Image stripeImage = stripe.gameObject.AddComponent<Image>();
            stripeImage.color = accent;
            stripeImage.raycastTarget = false;
            stripe.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 10, 12);
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            ContentSizeFitter fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            string heading = surface == TaxiHud.Surface.Favor ? "Favourability" : surface == TaxiHud.Surface.Balance ? "SHIFT EARNINGS" : surface == TaxiHud.Surface.Clock ? "DAY 1 / 06:00" :
                surface == TaxiHud.Surface.Driving ? "DRIVING SCORE" : dispatch ? "DISPATCH / DROP-OFF" : surface == TaxiHud.Surface.Request ? "REQUEST" : surface == TaxiHud.Surface.Conversation ? "CARNIVAL DISTRICT / CONVERSATION" :
                surface == TaxiHud.Surface.Passenger ? "PASSENGER" : surface == TaxiHud.Surface.Shop ? "PIT STOP" : surface == TaxiHud.Surface.Sleep ? "OFF DUTY / TAXI REST" : null;
            if (heading != null) view.heading = Label(panel, "Heading", heading, 12, accent);
            if (surface == TaxiHud.Surface.Conversation) view.detail = Label(panel, "Detail", "Clown Citizen", 20, accent);
            view.value = Label(panel, "Value", surface == TaxiHud.Surface.Balance ? "$0.00" : surface == TaxiHud.Surface.Favor ? "0" : surface == TaxiHud.Surface.Driving ? "100/100" :
                surface == TaxiHud.Surface.Interaction ? "Talk to Clown Citizen" : surface == TaxiHud.Surface.Shop ? "[E] Open car shop" : dialogue ? "Passenger dialogue appears here." : "", dialogue ? 24 : surface == TaxiHud.Surface.Clock ? 14 : left ? 22 : 18, Color.white);
            if (surface == TaxiHud.Surface.Interaction) view.footer = Label(panel, "Footer", "[E] Interact", 12, Muted);
            if (dispatch || surface == TaxiHud.Surface.Sleep)
                view.detail = Label(panel, "Detail", dispatch ? "Distance to destination" : surface == TaxiHud.Surface.Sleep ? "Restoring your energy for the road ahead." : "", 14, Muted);
            if (dispatch || surface == TaxiHud.Surface.Conversation)
                view.footer = Label(panel, "Footer", dispatch ? "0s / 0s target | 0 crashes" : "[E] Continue conversation", 12, Muted);
            if (left && surface != TaxiHud.Surface.Balance || dispatch || surface == TaxiHud.Surface.Sleep)
            {
                RectTransform track = Rect(panel, "Progress", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0f, 8f));
                track.gameObject.AddComponent<LayoutElement>().preferredHeight = 8f;
                Image trackImage = track.gameObject.AddComponent<Image>();
                trackImage.color = new Color(0.2f, 0.26f, 0.35f);
                trackImage.raycastTarget = false;
                RectTransform fill = Rect(track, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                fill.anchorMax = Vector2.one;
                view.progress = fill.gameObject.AddComponent<TaxiHudProgress>();
                view.progress.color = accent;
                view.progress.type = Image.Type.Filled;
                view.progress.fillMethod = Image.FillMethod.Horizontal;
                view.progress.raycastTarget = false;
            }
            if (dispatch)
            {
                RectTransform compass = Rect(panel, "Compass", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -8f), new Vector2(44f, 44f));
                compass.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Image dial = compass.gameObject.AddComponent<Image>();
                dial.color = new Color(0.1f, 0.14f, 0.2f);
                dial.raycastTarget = false;
                view.direction = Rect(compass, "Direction", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(32f, 32f));
                Text arrow = Label(view.direction, "Arrow", "^", 30, accent);
                arrow.alignment = TextAnchor.MiddleCenter;
                arrow.rectTransform.anchorMax = Vector2.one;
                arrow.rectTransform.sizeDelta = Vector2.zero;
                layout.padding.right = 68;
            }
            if (surface == TaxiHud.Surface.Sleep && hud.SleepFade == null)
            {
                RectTransform fade = Rect(hud.transform, "Sleep Fade", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                fade.anchorMax = Vector2.one;
                Image image = fade.gameObject.AddComponent<Image>();
                image.color = new Color(0.015f, 0.025f, 0.045f, 1f);
                image.raycastTarget = false;
                hud.SleepFade = fade.gameObject.AddComponent<CanvasGroup>();
                hud.SleepFade.blocksRaycasts = false;
                panel.SetAsLastSibling();
                fade.gameObject.SetActive(false);
            }
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text Label(Transform parent, string name, string content, int size, Color color)
        {
            RectTransform rect = Rect(parent, name, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            TaxiHudText text = rect.gameObject.AddComponent<TaxiHudText>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.text = content;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }
    }
}

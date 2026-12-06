using System.Collections.Generic;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    public static class TaxiUi
    {
        public const float ReferenceWidth = 800f;
        public const float ReferenceHeight = 600f;
        public static Color Accent => new Color(1f, 0.77f, 0.19f);
        public static Color Ink => new Color(0.035f, 0.05f, 0.075f, 0.97f);
        public static Color Muted => new Color(0.72f, 0.78f, 0.86f);
        public static Color Success => new Color(0.38f, 0.88f, 0.67f);
        public static Color Danger => new Color(1f, 0.4f, 0.38f);
        public static float Width => ScreenArea.width / Scale;
        public static float Height => ScreenArea.height / Scale;

        private struct GuiState
        {
            public Matrix4x4 matrix;
            public Color color, background, content;
            public int depth;
        }

        private static readonly Stack<GuiState> states = new Stack<GuiState>();
        private static readonly Dictionary<(int, TextAnchor, Color, bool), GUIStyle> styles =
            new Dictionary<(int, TextAnchor, Color, bool), GUIStyle>();
        private static GUISkin styleSkin;
        private static Rect ScreenArea
        {
            get
            {
                Rect area = Screen.safeArea;
                return area.width > 0f && area.height > 0f ? area :
                    new Rect(0f, 0f, Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            }
        }
        public static float Scale => Mathf.Max(0.001f,
            Mathf.Min(ScreenArea.width / ReferenceWidth, ScreenArea.height / ReferenceHeight) * 0.65f);

        public static void Begin()
        {
            states.Push(new GuiState
            {
                matrix = GUI.matrix, color = GUI.color, background = GUI.backgroundColor,
                content = GUI.contentColor, depth = GUI.depth
            });
            Rect area = ScreenArea;
            GUI.matrix = Matrix4x4.TRS(new Vector3(area.x, Screen.height - area.yMax, 0f),
                Quaternion.identity, new Vector3(Scale, Scale, 1f));
            GUI.color = GUI.backgroundColor = GUI.contentColor = Color.white;
        }

        public static void End()
        {
            if (states.Count == 0)
                return;
            GuiState state = states.Pop();
            GUI.matrix = state.matrix;
            GUI.color = state.color;
            GUI.backgroundColor = state.background;
            GUI.contentColor = state.content;
            GUI.depth = state.depth;
        }

        public static GUIStyle Style(int size = 16, TextAnchor alignment = TextAnchor.MiddleLeft,
            Color? color = null, bool wrap = false)
        {
            if (styleSkin != GUI.skin)
            {
                styles.Clear();
                styleSkin = GUI.skin;
            }
            int scaledSize = Mathf.Max(10, Mathf.RoundToInt(size * Mathf.Clamp(GameMenu.UiTextScale, 0.8f, 1.5f)));
            var key = (scaledSize, alignment, color ?? Color.white, wrap);
            if (!styles.TryGetValue(key, out GUIStyle style))
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = scaledSize,
                    fontStyle = FontStyle.Bold,
                    alignment = alignment,
                    wordWrap = wrap,
                    richText = false,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(),
                    margin = new RectOffset(),
                    normal = { textColor = key.Item3 }
                };
                styles.Add(key, style);
            }
            return style;
        }

        public static void Label(Rect rect, string text, int size = 16,
            TextAnchor alignment = TextAnchor.MiddleLeft, Color? color = null, bool wrap = false)
        {
            GUI.Label(rect, text, Style(size, alignment, color, wrap));
        }

        public static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            try
            {
                GUI.color = color;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
            }
            finally { GUI.color = previous; }
        }

        public static void Panel(Rect rect, Color? accent = null)
        {
            Fill(new Rect(rect.x + 3f, rect.y + 4f, rect.width, rect.height), new Color(0f, 0f, 0f, 0.35f));
            Fill(rect, new Color(0.24f, 0.3f, 0.4f, 0.95f));
            Fill(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f), Ink);
            Fill(new Rect(rect.x, rect.y, 4f, rect.height), accent ?? Accent);
        }

        public static void Notice(Rect rect, string text, Color? accent = null)
        {
            GUIStyle style = Style(16, TextAnchor.MiddleCenter, null, true);
            rect.height = Mathf.Max(rect.height, style.CalcHeight(new GUIContent(text), rect.width - 32f) + 24f);
            Panel(rect, accent);
            GUI.Label(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f), text, style);
        }

        public static void Meter(Rect rect, float amount, Color color)
        {
            Fill(rect, new Color(0.2f, 0.26f, 0.35f));
            Fill(new Rect(rect.x + 1f, rect.y + 1f, Mathf.Max(0f, rect.width - 2f) * Mathf.Clamp01(amount),
                Mathf.Max(0f, rect.height - 2f)), color);
        }

        public static void Keycap(Rect rect, string key, Color? accent = null)
        {
            Fill(new Rect(rect.x, rect.y + 3f, rect.width, rect.height), new Color(0.36f, 0.29f, 0.1f));
            Fill(rect, accent ?? Accent);
            Label(rect, key, 15, TextAnchor.MiddleCenter, Ink);
        }
    }
}

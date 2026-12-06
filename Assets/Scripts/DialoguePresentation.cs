using System.Collections.Generic;
using UnityEngine;

namespace ClownTaxi.Runtime
{
    [System.Serializable]
    public sealed class DialoguePresentation
    {
        public bool wobbly;
        public bool jittery;
        public bool bouncy;
        public bool pixelated = true;
        public Font font;
        [Min(0f)] public float motionAmount = 2f;
        [Min(0.1f)] public float motionSpeed = 5f;

        public static string FormatPickupRequest(string template, string destinationName, string npcName)
        {
            return (template ?? string.Empty).Replace("{destination}",
                string.IsNullOrWhiteSpace(destinationName) ? "the destination" : destinationName)
                .Replace("{npc}", npcName ?? string.Empty);
        }

        private static readonly Dictionary<char, string> glyphs = new Dictionary<char, string>();
        private const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.!?,:'\"-()/+";
        private static readonly string[] patterns =
        {
            "01110/10001/10001/11111/10001/10001/10001", "11110/10001/10001/11110/10001/10001/11110",
            "01111/10000/10000/10000/10000/10000/01111", "11110/10001/10001/10001/10001/10001/11110",
            "11111/10000/10000/11110/10000/10000/11111", "11111/10000/10000/11110/10000/10000/10000",
            "01111/10000/10000/10111/10001/10001/01111", "10001/10001/10001/11111/10001/10001/10001",
            "11111/00100/00100/00100/00100/00100/11111", "00111/00010/00010/00010/10010/10010/01100",
            "10001/10010/10100/11000/10100/10010/10001", "10000/10000/10000/10000/10000/10000/11111",
            "10001/11011/10101/10101/10001/10001/10001", "10001/11001/10101/10011/10001/10001/10001",
            "01110/10001/10001/10001/10001/10001/01110", "11110/10001/10001/11110/10000/10000/10000",
            "01110/10001/10001/10001/10101/10010/01101", "11110/10001/10001/11110/10100/10010/10001",
            "01111/10000/10000/01110/00001/00001/11110", "11111/00100/00100/00100/00100/00100/00100",
            "10001/10001/10001/10001/10001/10001/01110", "10001/10001/10001/10001/10001/01010/00100",
            "10001/10001/10001/10101/10101/11011/10001", "10001/10001/01010/00100/01010/10001/10001",
            "10001/10001/01010/00100/00100/00100/00100", "11111/00001/00010/00100/01000/10000/11111",
            "01110/10001/10011/10101/11001/10001/01110", "00100/01100/00100/00100/00100/00100/01110",
            "01110/10001/00001/00010/00100/01000/11111", "11110/00001/00001/01110/00001/00001/11110",
            "00010/00110/01010/10010/11111/00010/00010", "11111/10000/10000/11110/00001/00001/11110",
            "01110/10000/10000/11110/10001/10001/01110", "11111/00001/00010/00100/01000/01000/01000",
            "01110/10001/10001/01110/10001/10001/01110", "01110/10001/10001/01111/00001/00001/01110",
            "00000/00000/00000/00000/00000/00100/00100", "00100/00100/00100/00100/00100/00000/00100",
            "01110/10001/00001/00010/00100/00000/00100", "00000/00000/00000/00000/00100/00100/01000",
            "00000/00100/00100/00000/00100/00100/00000", "00100/00100/01000/00000/00000/00000/00000",
            "01010/01010/00000/00000/00000/00000/00000", "00000/00000/00000/11111/00000/00000/00000",
            "00010/00100/01000/01000/01000/00100/00010", "01000/00100/00010/00010/00010/00100/01000",
            "00001/00010/00010/00100/01000/01000/10000", "00000/00100/00100/11111/00100/00100/00000"
        };

        private List<string> Wrap(string text, int columns)
        {
            var result = new List<string>();
            foreach (string paragraph in (text ?? string.Empty).Replace("\r", "").Split('\n'))
            {
                string rest = paragraph;
                while (rest.Length > columns)
                {
                    int split = rest.LastIndexOf(' ', columns, columns + 1);
                    if (split <= 0)
                        split = columns;
                    result.Add(rest.Substring(0, split));
                    rest = rest.Substring(split).TrimStart(' ');
                }
                result.Add(rest);
            }
            return result;
        }

        public float GetHeight(string text, float width, GUIStyle style)
        {
            float motion = GameMenu.ReduceDialogueMotion ? 0f : Mathf.Max(0f, motionAmount);
            if (!pixelated && (GameMenu.ReduceDialogueMotion || (!wobbly && !jittery && !bouncy)))
            {
                GUIStyle readable = new GUIStyle(style) { font = font != null ? font : style.font, wordWrap = true };
                return readable.CalcHeight(new GUIContent(text ?? string.Empty), Mathf.Max(1f, width));
            }
            float pixel = Mathf.Max(1f, style.fontSize / 7f);
            float advance = pixelated ? pixel * 6f : style.fontSize * 0.7f;
            return Wrap(text, Mathf.Max(1, Mathf.FloorToInt(width / advance))).Count *
                (pixelated ? pixel * 10f : style.fontSize * 1.4f) + motion * 4f;
        }

        public void Draw(Rect rect, string text, GUIStyle style)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (!pixelated && (GameMenu.ReduceDialogueMotion || (!wobbly && !jittery && !bouncy)))
            {
                GUIStyle readable = new GUIStyle(style) { font = font != null ? font : style.font, wordWrap = true };
                GUI.Label(rect, text ?? string.Empty, readable);
                return;
            }
            if (glyphs.Count == 0)
                for (int i = 0; i < alphabet.Length; i++)
                    glyphs[alphabet[i]] = patterns[i].Replace("/", "");
            float pixel = Mathf.Max(1f, style.fontSize / 7f);
            float motion = GameMenu.ReduceDialogueMotion ? 0f : Mathf.Max(0f, motionAmount);
            float advance = pixelated ? pixel * 6f : style.fontSize * 0.7f;
            float lineHeight = pixelated ? pixel * 10f : style.fontSize * 1.4f;
            List<string> rows = Wrap(text, Mathf.Max(1, Mathf.FloorToInt(rect.width / advance)));
            Color previous = GUI.color;
            GUIStyle characterStyle = new GUIStyle(style)
            {
                font = font != null ? font : style.font,
                alignment = TextAnchor.UpperCenter,
                wordWrap = false,
                padding = new RectOffset()
            };
            try
            {
                int index = 0;
                float time = Time.time * motionSpeed;
                for (int row = 0; row < rows.Count; row++)
                {
                    string line = rows[row];
                    bool left = style.alignment == TextAnchor.UpperLeft || style.alignment == TextAnchor.MiddleLeft ||
                        style.alignment == TextAnchor.LowerLeft;
                    bool right = style.alignment == TextAnchor.UpperRight || style.alignment == TextAnchor.MiddleRight ||
                        style.alignment == TextAnchor.LowerRight;
                    float start = left ? rect.x : right ? rect.xMax - line.Length * advance :
                        rect.center.x - line.Length * advance * 0.5f;
                    for (int col = 0; col < line.Length; col++, index++)
                    {
                        float x = start + col * advance;
                        float y = rect.y + motion * 2f + row * lineHeight;
                        if (wobbly)
                            y += Mathf.Sin(time + index * 0.65f) * motion;
                        if (bouncy)
                            y -= Mathf.Abs(Mathf.Sin(time + index * 0.35f)) * motion * 2f;
                        if (jittery)
                        {
                            float tick = Mathf.Floor(time * 3f);
                            x += (Mathf.PerlinNoise(index * 3.7f, tick) - 0.5f) * motion * 2f;
                            y += (Mathf.PerlinNoise(tick, index * 5.3f) - 0.5f) * motion * 2f;
                        }
                        char c = char.ToUpperInvariant(line[col]);
                        if (char.IsWhiteSpace(c))
                            continue;
                        if (pixelated && glyphs.TryGetValue(c, out string glyph))
                        {
                            GUI.color = previous * style.normal.textColor;
                            for (int bit = 0; bit < glyph.Length; bit++)
                                if (glyph[bit] == '1')
                                    GUI.DrawTexture(new Rect(Mathf.Round(x) + bit % 5 * pixel,
                                        Mathf.Round(y) + bit / 5 * pixel, pixel, pixel), Texture2D.whiteTexture);
                            GUI.color = previous;
                        }
                        else
                            GUI.Label(new Rect(x, y, advance, lineHeight), line[col].ToString(), characterStyle);
                    }
                }
            }
            finally { GUI.color = previous; }
        }
    }

    [System.Serializable]
    public sealed class AccidentDialogue
    {
        public bool enabled = true;
        [TextArea(2, 6)] public string[] lines = new string[0];
        private static readonly string[] baseline = { "Whoa! Watch the road!", "I ordered a taxi, not a bumper car!" };
        [Min(0.1f)] public float duration = 4f;
        [Min(0f)] public float cooldown = 8f;
        [Min(0f)] public float minimumImpactSpeed = 1.5f;
        private float remaining;
        private float cooldownRemaining;
        private int nextLine;
        public string CurrentLine { get; private set; }

        public bool HasCustomLines
        {
            get
            {
                if (lines != null)
                    foreach (string line in lines)
                        if (!string.IsNullOrWhiteSpace(line))
                            return true;
                return false;
            }
        }

        public bool React(float impactSpeed)
        {
            if (!enabled || impactSpeed < minimumImpactSpeed || cooldownRemaining > 0f)
                return false;
            string[] available = HasCustomLines ? lines : baseline;
            for (int i = 0; i < available.Length; i++)
            {
                nextLine %= available.Length;
                string line = available[nextLine++];
                if (!string.IsNullOrWhiteSpace(line))
                {
                    CurrentLine = line;
                    break;
                }
            }
            remaining = Mathf.Max(0.1f, duration);
            cooldownRemaining = Mathf.Max(remaining, cooldown);
            return true;
        }

        public void Tick(float deltaTime)
        {
            cooldownRemaining = Mathf.Max(0f, cooldownRemaining - deltaTime);
            remaining -= deltaTime;
            if (remaining <= 0f || !enabled)
                CurrentLine = null;
        }

        public void Reset()
        {
            CurrentLine = null;
            remaining = 0f;
            cooldownRemaining = 0f;
        }
    }
}

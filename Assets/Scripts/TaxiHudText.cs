using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [AddComponentMenu("UI/Taxi HUD Text")]
    public sealed class TaxiHudText : Text
    {
        private DialoguePresentation presentation;
        private float lastScale = -1f;
        private bool lastReducedMotion;
        private readonly TextGenerator generator = new TextGenerator();
        public override Texture mainTexture => presentation != null && presentation.font != null ? presentation.font.material.mainTexture : base.mainTexture;
        public DialoguePresentation Presentation
        {
            get => presentation;
            set
            {
                if (presentation == value) return;
                presentation = value;
                SetAllDirty();
            }
        }

        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.!?,:'\"-()/+";
        private static readonly string[] Patterns =
        {
            "01110100011000111111100011000110001", "11110100011000111110100011000111110",
            "01111100001000010000100001000001111", "11110100011000110001100011000111110",
            "11111100001000011110100001000011111", "11111100001000011110100001000010000",
            "01111100001000010111100011000101111", "10001100011000111111100011000110001",
            "11111001000010000100001000010011111", "00111000100001000010100101001001100",
            "10001100101010011000101001001010001", "10000100001000010000100001000011111",
            "10001110111010110101100011000110001", "10001110011010110011100011000110001",
            "01110100011000110001100011000101110", "11110100011000111110100001000010000",
            "01110100011000110001101011001001101", "11110100011000111110101001001010001",
            "01111100001000001110000010000111110", "11111001000010000100001000010000100",
            "10001100011000110001100011000101110", "10001100011000110001100010101000100",
            "10001100011000110101101011101110001", "10001100010101000100010101000110001",
            "10001100010101000100001000010000100", "11111000010001000100010001000011111",
            "01110100011001110101110011000101110", "00100011000010000100001000010001110",
            "01110100010000100010001000100011111", "11110000010000101110000010000111110",
            "00010001100101010010111110001000010", "11111100001000011110000010000111110",
            "01110100001000011110100011000101110", "11111000010001000100010000100001000",
            "01110100011000101110100011000101110", "01110100011000101111000010000101110",
            "00000000000000000000000000010000100", "00100001000010000100001000000000100",
            "01110100010000100010001000000000100", "00000000000000000000001000010001000",
            "00000001000010000000001000010000000", "00100001000100000000000000000000000",
            "01010010100000000000000000000000000", "00000000000000011111000000000000000",
            "00010001000100001000010000010000010", "01000001000001000010000100010001000",
            "00001000100001000100010000100010000", "00000001000010011111001000010000000"
        };

        private float Scale => Application.isPlaying ? GameMenu.UiTextScale : 1f;
        private float Pixel => Mathf.Max(1f, fontSize * Scale / 7f);
        private float Motion => presentation == null || GameMenu.ReduceDialogueMotion ? 0f : Mathf.Max(0f, presentation.motionAmount);

        private void Update()
        {
            if (lastScale != Scale || lastReducedMotion != GameMenu.ReduceDialogueMotion)
            {
                lastScale = Scale;
                lastReducedMotion = GameMenu.ReduceDialogueMotion;
                SetAllDirty();
            }
            if (Application.isPlaying && presentation != null && !GameMenu.ReduceDialogueMotion &&
                (presentation.wobbly || presentation.jittery || presentation.bouncy)) SetVerticesDirty();
        }

        private TextGenerationSettings Settings(Vector2 extents)
        {
            TextGenerationSettings settings = GetGenerationSettings(extents);
            settings.fontSize = Mathf.Max(1, Mathf.RoundToInt(fontSize * Scale));
            if (presentation != null && presentation.font != null) settings.font = presentation.font;
            return settings;
        }

        public override float preferredHeight => presentation != null && presentation.pixelated ?
            Rows().Count * Pixel * 10f + Motion * 4f :
            generator.GetPreferredHeight(text, Settings(new Vector2(rectTransform.rect.width, 0f))) / pixelsPerUnit + Motion * 4f;

        public override float preferredWidth => presentation != null && presentation.pixelated ? text.Length * Pixel * 6f :
            generator.GetPreferredWidth(text, Settings(Vector2.zero)) / pixelsPerUnit;

        private List<string> Rows()
        {
            List<string> rows = new List<string>();
            int columns = Mathf.Max(1, Mathf.FloorToInt(rectTransform.rect.width / (Pixel * 6f)));
            foreach (string paragraph in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string rest = paragraph;
                while (rest.Length > columns)
                {
                    int split = rest.LastIndexOf(' ', columns, columns + 1);
                    if (split <= 0) split = columns;
                    rows.Add(rest.Substring(0, split));
                    rest = rest.Substring(split).TrimStart(' ');
                }
                rows.Add(rest);
            }
            return rows;
        }

        private Vector2 Offset(int index)
        {
            if (presentation == null) return Vector2.zero;
            float time = Time.time * presentation.motionSpeed;
            float motion = Motion;
            Vector2 offset = Vector2.zero;
            if (presentation.wobbly) offset.y -= Mathf.Sin(time + index * 0.65f) * motion;
            if (presentation.bouncy) offset.y += Mathf.Abs(Mathf.Sin(time + index * 0.35f)) * motion * 2f;
            if (presentation.jittery)
            {
                float tick = Mathf.Floor(time * 3f);
                offset.x += (Mathf.PerlinNoise(index * 3.7f, tick) - 0.5f) * motion * 2f;
                offset.y -= (Mathf.PerlinNoise(tick, index * 5.3f) - 0.5f) * motion * 2f;
            }
            return offset;
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            if (font == null) { helper.Clear(); return; }
            if (presentation == null || !presentation.pixelated)
            {
                generator.Populate(text, Settings(rectTransform.rect.size));
                helper.Clear();
                IList<UIVertex> vertices = generator.verts;
                Vector2 rounding = PixelAdjustPoint(Vector2.zero);
                for (int i = 0; i + 3 < vertices.Count; i += 4)
                {
                    UIVertex[] quad = new UIVertex[4];
                    Vector2 offset = Offset(i / 4) + rounding;
                    for (int j = 0; j < 4; j++)
                    {
                        quad[j] = vertices[i + j];
                        quad[j].position = quad[j].position / pixelsPerUnit + (Vector3)offset;
                    }
                    helper.AddUIVertexQuad(quad);
                }
                return;
            }
            helper.Clear();
            List<string> rows = Rows();
            Rect rect = rectTransform.rect;
            float height = rows.Count * Pixel * 10f + Motion * 4f;
            int vertical = (int)alignment / 3;
            float top = vertical == 0 ? rect.yMax : vertical == 1 ? rect.center.y + height * 0.5f : rect.yMin + height;
            int index = 0;
            for (int row = 0; row < rows.Count; row++)
            {
                string line = rows[row];
                float width = line.Length * Pixel * 6f;
                int horizontal = (int)alignment % 3;
                float start = horizontal == 0 ? rect.xMin : horizontal == 1 ? rect.center.x - width * 0.5f : rect.xMax - width;
                for (int col = 0; col < line.Length; col++, index++)
                {
                    if (char.IsWhiteSpace(line[col])) continue;
                    Vector2 origin = new Vector2(start + col * Pixel * 6f, top - Motion * 2f - row * Pixel * 10f) + Offset(index);
                    int glyph = Alphabet.IndexOf(char.ToUpperInvariant(line[col]));
                    if (glyph < 0)
                    {
                        TextGenerationSettings settings = Settings(new Vector2(Pixel * 6f, Pixel * 10f));
                        settings.textAnchor = TextAnchor.UpperLeft;
                        settings.pivot = new Vector2(0f, 1f);
                        generator.Populate(line[col].ToString(), settings);
                        for (int v = 0; v + 3 < generator.verts.Count; v += 4)
                        {
                            UIVertex[] quad = new UIVertex[4];
                            for (int j = 0; j < 4; j++) { quad[j] = generator.verts[v + j]; quad[j].position = quad[j].position / pixelsPerUnit + (Vector3)origin; }
                            helper.AddUIVertexQuad(quad);
                        }
                        continue;
                    }
                    Vector2 uv = Vector2.zero;
                    Font activeFont = presentation.font != null ? presentation.font : font;
                    activeFont.RequestCharactersInTexture("_", Mathf.RoundToInt(fontSize * Scale), fontStyle);
                    if (activeFont.GetCharacterInfo('_', out CharacterInfo info, Mathf.RoundToInt(fontSize * Scale), fontStyle))
                        uv = (info.uvBottomLeft + info.uvTopRight) * 0.5f;
                    string pattern = Patterns[glyph];
                    for (int bit = 0; bit < pattern.Length; bit++)
                    {
                        if (pattern[bit] != '1') continue;
                        float x = Mathf.Round(origin.x) + bit % 5 * Pixel;
                        float y = Mathf.Round(origin.y) - bit / 5 * Pixel;
                        int first = helper.currentVertCount;
                        helper.AddVert(new Vector3(x, y), color, uv);
                        helper.AddVert(new Vector3(x + Pixel, y), color, uv);
                        helper.AddVert(new Vector3(x + Pixel, y - Pixel), color, uv);
                        helper.AddVert(new Vector3(x, y - Pixel), color, uv);
                        helper.AddTriangle(first, first + 1, first + 2);
                        helper.AddTriangle(first + 2, first + 3, first);
                    }
                }
            }
        }
    }
}

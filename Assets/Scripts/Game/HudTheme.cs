using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Colours, styles and small drawing helpers for the interface.</summary>
    public sealed class HudTheme
    {
        public static readonly Color PanelColor = new Color(0.055f, 0.07f, 0.10f, 1f);
        public static readonly Color BoxColor = new Color(0.09f, 0.115f, 0.155f, 1f);
        public static readonly Color LineColor = new Color(0.20f, 0.27f, 0.35f, 1f);
        public static readonly Color TextColor = new Color(0.80f, 0.86f, 0.92f);
        public static readonly Color FaintColor = new Color(0.50f, 0.58f, 0.67f);
        public static readonly Color Accent = new Color(0.47f, 0.76f, 0.93f);
        public static readonly Color Good = new Color(0.36f, 0.85f, 0.70f);
        public static readonly Color Warn = new Color(0.95f, 0.68f, 0.32f);
        public static readonly Color Bad = new Color(0.90f, 0.36f, 0.36f);

        public readonly GUIStyle Title, Heading, Label, Small, Value, Button, SmallButton, DangerButton, Field, Toggle, BigTitle, Centered, NameTag;

        // Must be created inside OnGUI, where GUI.skin exists.
        public HudTheme()
        {
            Label = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, richText = false, padding = new RectOffset(0, 0, 1, 1), margin = new RectOffset(0, 0, 1, 1) };
            Label.normal.textColor = Label.hover.textColor = ForText(TextColor);
            Small = Tinted(Label, 12, FaintColor);
            Value = new GUIStyle(Label) { alignment = TextAnchor.UpperRight };
            Heading = new GUIStyle(Tinted(Label, 12, Accent)) { fontStyle = FontStyle.Bold };
            Title = new GUIStyle(Tinted(Label, 18, TextColor)) { fontStyle = FontStyle.Bold };
            BigTitle = new GUIStyle(Tinted(Label, 44, TextColor)) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            NameTag = new GUIStyle(Label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            Centered = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter };

            Button = MakeButton(14, 28, new Color(0.14f, 0.19f, 0.26f), new Color(0.20f, 0.29f, 0.38f), new Color(0.27f, 0.42f, 0.54f));
            SmallButton = new GUIStyle(Button) { fontSize = 12, fixedHeight = 22 };
            DangerButton = MakeButton(14, 34, new Color(0.35f, 0.12f, 0.17f), new Color(0.48f, 0.16f, 0.22f), new Color(0.6f, 0.22f, 0.28f));

            Field = new GUIStyle(GUI.skin.textField) { fontSize = 14, fixedHeight = 26, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 2, 2) };
            Toggle = new GUIStyle(GUI.skin.toggle) { fontSize = 14 };
            Toggle.normal.textColor = Toggle.onNormal.textColor = Toggle.hover.textColor = Toggle.onHover.textColor = ForText(TextColor);
        }

        /// <summary>In linear colour space Unity darkens style text colours twice, but fills only once. This cancels the extra step.</summary>
        private static Color ForText(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.gamma : c;

        private static GUIStyle Tinted(GUIStyle from, int size, Color color)
        {
            var s = new GUIStyle(from) { fontSize = size };
            s.normal.textColor = s.hover.textColor = ForText(color);
            return s;
        }

        private static GUIStyle MakeButton(int size, float height, Color normal, Color hover, Color active)
        {
            var s = new GUIStyle(GUI.skin.button)
            {
                fontSize = size, fixedHeight = height, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0), margin = new RectOffset(2, 2, 2, 2), padding = new RectOffset(6, 6, 2, 2)
            };
            Set(s.normal, normal, TextColor);
            Set(s.focused, normal, TextColor);
            Set(s.hover, hover, Color.white);
            Set(s.active, active, Color.white);
            return s;
        }

        private static void Set(GUIStyleState state, Color background, Color text)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, background);
            t.Apply();
            state.background = t;
            state.textColor = ForText(text);
        }

        public static void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c)
        {
            Fill(new Rect(r.x, r.y, r.width, 1), c);
            Fill(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            Fill(new Rect(r.x, r.y, 1, r.height), c);
            Fill(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }

        public static void Meter(Rect r, float value, Color c)
        {
            Fill(r, new Color(0.03f, 0.04f, 0.06f, 1f));
            Fill(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(value), r.height - 2), c);
        }

        /// <summary>The standard five-bar battery indicator.</summary>
        public static void BatteryBars(Rect r, int bars, bool charging, bool glowing)
        {
            if (glowing)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 3.2f);
                Color halo = Good;
                halo.a = 0.08f + 0.27f * pulse;
                Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), halo);
            }
            Fill(r, new Color(0.03f, 0.04f, 0.06f, 0.95f));
            float w = (r.width - 2f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                bool lit = i < bars || charging && i == bars && Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
                Color c = !lit ? new Color(0.14f, 0.18f, 0.23f) : bars <= 1 ? Warn : Good;
                Fill(new Rect(r.x + 2 + i * w, r.y + 2, w - 2, r.height - 4), c);
            }
        }

        public static Color HealthColor(float percent) => percent > 60 ? Good : percent > 30 ? Warn : Bad;
    }
}

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace OpenTabletArtist.Services;

/// <summary>Build R2: user-adjustable lightness (Settings › Theme), from an Affinity-style near-black look
/// (default) up to a soft light grey. Applied live by overriding the surface, text, border and Fluent control
/// brushes at the application level (top-level resources shadow the theme dictionaries). Never pure white:
/// the lightest surface is #E4E4E4 and the lightest text #E0E0E0. Text is chosen per step for WCAG AA
/// (≥ 4.5:1 for primary and secondary text, ≥ 3:1 for muted) on every surface. Only the neutral themes
/// (Wacom, Light, Dark, System) are driven; Sakura/Custom keep their own palettes.</summary>
public static class LightnessService
{
    public const string Key = "UiLightness";
    /// <summary>Window background grey per step. The gap between 0x2F and 0x84 skips the mid greys where
    /// neither light nor dark text reaches 4.5:1.</summary>
    public static readonly byte[] BaseGreys = { 0x18, 0x1D, 0x22, 0x28, 0x2F, 0x84, 0x92, 0xA0, 0xAE };
    public static int Steps => BaseGreys.Length;
    public const int DefaultStep = 0;   // #181818 window (R3)
    public static readonly ThemeVariant DarkVariant = new("LightnessDark", ThemeVariant.Dark);
    public static readonly ThemeVariant LightVariant = new("LightnessLight", ThemeVariant.Light);
    public static readonly Color Accent = Color.FromRgb(0x64, 0x64, 0x64);   // R12: neutral grey accent — no blue outlines or slider knobs; 4.7:1 with its #E4E4E4 label

    /// <summary>Build R5: selected/highlighted = light grey fill with near-black text (dark text on
    /// a light highlight; no pure white). On the dark steps the fill is #D8D8D8; on the light steps, where
    /// controls are already pale, it is the lightest grey #E4E4E4 with a dark outline so it still stands out.</summary>
    public static readonly Color SelectionText = Color.FromRgb(0x14, 0x14, 0x14);
    public static Color SelectionFill(int step) => For(step).Dark ? Color.FromRgb(0xD8, 0xD8, 0xD8) : G(0xE4);
    public static Color SelectionBorder(int step) => For(step).Dark ? SelectionFill(step) : G(0x30);

    public static event Action? Changed;

    // ── V31 (task list L7.1-L7.11, Digital Groceries 25 Nov 2026: "The theme sliders dont work properly if any other than the default factory
    // theme is tried. I cant add any value in their boxes too."; Burgundy, Custom and Rose had unreadable tab words, buttons
    // without their raised look, an invisible Save, washed-out switches) ──
    // Until Version 30 only the grey themes were driven; Rose, Burgundy and Custom kept their own fixed colours, so the Lightness
    // slider was greyed there and every colour added since (raised buttons, tabs, switches, the pen picture) was missing. Now
    // every theme goes through the same palette. A skin keeps what makes it that skin - its backdrop, petals, cards and accent -
    // and stays on its own side: Burgundy and Custom are dark (nine dark steps), Rose is light (nine light steps), because their
    // backdrops are dark and light and the words on the window must stay readable. Their greys are tinted with the skin's accent.

    /// <summary>Rose, Burgundy and Custom: the themes with a backdrop of their own.</summary>
    public static bool IsSkin(string choice) => choice is ThemeService.Anime or ThemeService.DarkSakura or ThemeService.Custom;

    /// <summary>Nine dark steps for the dark skins (Burgundy, Custom) and nine light ones for Rose; the light ones stop where
    /// a control's hover grey reaches the lightest grey allowed (#E4).</summary>
    public static readonly byte[] DarkSkinGreys = { 0x10, 0x14, 0x18, 0x1C, 0x20, 0x24, 0x28, 0x2C, 0x30 };
    public static readonly byte[] LightSkinGreys = { 0x84, 0x89, 0x8E, 0x94, 0x99, 0x9E, 0xA4, 0xA9, 0xAE };

    /// <summary>V32: the two metal looks. Light brushed metal keeps nine light steps (its backdrop is light), Dark brushed metal nine dark steps.</summary>
    public static readonly byte[] LightMaterialGreys = { 0x84, 0x89, 0x8E, 0x94, 0x99, 0x9E, 0xA4, 0xA9, 0xAE };
    public static readonly byte[] DarkMaterialGreys = { 0x10, 0x14, 0x18, 0x1C, 0x20, 0x24, 0x28, 0x2C, 0x30 };

    public static byte[] GreysFor(string theme) => theme switch
    {
        ThemeService.MetalLight => LightMaterialGreys,
        ThemeService.MetalDark => DarkMaterialGreys,
        ThemeService.Anime => LightSkinGreys,
        ThemeService.DarkSakura or ThemeService.Custom => DarkSkinGreys,
        _ => BaseGreys,
    };

    /// <summary>The step a theme starts on: the grey themes on their darkest, Burgundy and Custom on the same window grey
    /// (#181818), Rose on its lightest.</summary>
    public static int DefaultStepFor(string theme) => theme switch
    {
        ThemeService.MetalLight => 6,
        ThemeService.MetalDark => 4,
        ThemeService.Anime => LightSkinGreys.Length - 1,
        ThemeService.DarkSakura or ThemeService.Custom => 2,
        _ => DefaultStep,
    };

    /// <summary>Each skin remembers its own step; the grey themes share one (the key since build R2).</summary>
    public static string KeyFor(string theme) => IsSkin(theme) || ThemeService.IsMaterial(theme) ? Key + ":" + theme : Key;

    static string Theme => ThemeService.SavedChoice;

    public static int Saved
    {
        get => int.TryParse(AppSettings.Get(KeyFor(Theme)), out var v) ? Math.Clamp(v, 0, Steps - 1) : DefaultStepFor(Theme);
    }

    public static void Set(int step)
    {
        Store(step);
        ApplySaved();
    }

    /// <summary>Remembers the step for the theme in use without drawing it: for a skin, whose own refresh (accent and cards over
    /// the palette, ThemeViewModel.RefreshSkin) draws the palette once itself.</summary>
    public static void Store(int step)
    {
        step = Math.Clamp(step, 0, Steps - 1);
        AppSettings.Set(KeyFor(Theme), step.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>How strongly a skin's greys take its accent's hue (0 = plain grey).</summary>
    public static double TintStrength(string theme) => theme switch
    {
        ThemeService.Anime => 0.20,
        ThemeService.DarkSakura => 0.16,
        ThemeService.Custom => 0.14,
        // V32: metal greys lean a little to cool steel
        ThemeService.MetalLight or ThemeService.MetalDark => 0.08,
        _ => 0,
    };

    /// <summary>The colour a skin's greys lean towards: the accent chosen for that skin (Settings › Theme › Colours).</summary>
    public static Color TintHue(string theme)
    {
        string hex = theme switch
        {
            ThemeService.Anime => SkinColorSettings.SakuraAccentHex,
            ThemeService.DarkSakura => SkinColorSettings.DarkSakuraAccentHex,
            ThemeService.Custom => CustomThemeSettings.AccentHex,
            ThemeService.MetalLight or ThemeService.MetalDark => "#6F8296",
            _ => "#808080",
        };
        return Color.TryParse(hex, out var c) ? c : Color.FromRgb(0xE0, 0x21, 0x8A);
    }

    /// <summary>A grey, leaned towards the skin's hue and brought back to the grey's own brightness (WCAG luminance), so every
    /// contrast the palette was picked for still holds. Colours that are not grey (yellow, green, red) and the grey themes are
    /// returned as they are. No channel goes above #E4.</summary>
    public static Color Tint(Color c, string theme)
    {
        double k = TintStrength(theme);
        if (k <= 0 || c.R != c.G || c.G != c.B) return c;
        var h = TintHue(theme);
        double r = c.R + (h.R - c.R) * k, g = c.G + (h.G - c.G) * k, b = c.B + (h.B - c.B) * k;
        double want = Luminance(c);
        double lo = 0, hi = 4;
        Color best = c;
        for (int i = 0; i < 24; i++)
        {
            double f = (lo + hi) / 2;
            best = Color.FromArgb(c.A, Ch(r * f), Ch(g * f), Ch(b * f));
            if (Luminance(best) < want) lo = f; else hi = f;
        }
        return best;
        static byte Ch(double v) => (byte)Math.Clamp(Math.Round(v), 0, NoNearWhite.Max);
    }
    static Color T(Color c) => Tint(c, Theme);

    public sealed record Palette(bool Dark, Color Base, Color Elevated, Color Surface, Color Pane, Color Well,
        Color Control, Color Border, Color Divider, Color Text, Color TextSecondary, Color TextMuted, Color Canvas,
        Color Ink, Color OnAccent)
    {
        /// <summary>Build R3: hover is one step lighter than a raised control.</summary>
        public Color ControlHover { get; init; }
        /// <summary>The stacked layers, back to front: window, panel, well/list row, control, control hover.</summary>
        public Color[] Layers => new[] { Base, Pane, Well, Control, ControlHover };
    }

    private static Color G(int v) { var b = (byte)Math.Clamp(v, 0, 0xE4); return Color.FromRgb(b, b, b); }

    // Build R3 ("too flat"): clear steps between layers, Wacom-panel style. Default step 0 is
    // #181818 window, #2A2A2A panels, #353535 wells/list rows, #414141 controls (#4D4D4D hover), #4A4A4A borders.
    // Each layer is at least 10 grey levels above the one behind it at every step.
    private const int PaneOff = 0x12, WellOff = 0x1D, ControlOff = 0x29, HoverOff = 0x35;

    public static Palette For(int step)
    {
        int g = GreysFor(Theme)[Math.Clamp(step, 0, Steps - 1)];
        bool dark = g < 0x80;
        var pane = G(g + PaneOff);
        var p = new Palette(dark,
            Base: G(g), Elevated: pane, Surface: pane, Pane: pane, Well: G(g + WellOff), Control: G(g + ControlOff),
            Border: dark ? G(g + 0x32) : G(g - 0x1E), Divider: dark ? G(g + 0x2C) : G(g - 0x16),
            Text: default, TextSecondary: default, TextMuted: default,
            Canvas: G(dark ? 0xA8 : Math.Min(g + 0x18, 0xE4)), Ink: G(0x22), OnAccent: G(0xE4))
        { ControlHover = G(g + HoverOff) };
        // V31 (L7.12): and the tinted box of Advanced › Driver ("This app": the accent at a quarter strength over the window),
        // the darkest surface a word sits on in the light looks - quiet text measured 2.94:1 there.
        Color[] surfaces = p.Layers.Append(ShadeAt(p.Base, Accent, 0x40 / 255.0)).ToArray();
        return p with
        {
            Text = Pick(surfaces, dark, 4.5, dark ? 0xE0 : 0x10),
            TextSecondary = Pick(surfaces, dark, 4.5, dark ? 0xC8 : 0x30),
            TextMuted = Pick(surfaces, dark, 3.0, dark ? 0xA0 : 0x50),
        };
    }

    /// <summary>Start at the preferred grey and move towards the extreme until every surface passes.</summary>
    private static Color Pick(Color[] surfaces, bool dark, double ratio, int start)
    {
        for (int v = start; dark ? v <= 0xE4 : v >= 0x00; v += dark ? 4 : -4)
        {
            var c = G(v); bool ok = true;
            foreach (var s in surfaces) if (Contrast(c, s) < ratio) { ok = false; break; }
            if (ok) return c;
        }
        return G(dark ? 0xE4 : 0);
    }

    public static double Luminance(Color c)
    {
        static double L(byte b) { double s = b / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    // V32 (Digital Groceries, 1 Dec 2026, a hint over the Calibration text: "See how this overlay card is very hard to read from the text
    // underneath?"): a hint was the panel's own grey with no edge, so it ran into the words around it. It is now a clearly
    // different card - light on the dark looks, dark on the light looks - with a visible edge.
    // Mid-grey panels leave no grey that is both clearly apart from the page and readable with light text, so the card is the
    // page turned round: a light card with dark words on the dark looks, a dark card with light words on the light looks.
    public static Color TipFill(Palette p) => p.Dark ? G(0xC8) : G(0x34);
    public static Color TipText(Palette p) => p.Dark ? G(0x1C) : G(0xE4);
    public static Color TipEdge(Palette p) => p.Dark ? G(0x70) : G(0x10);

    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static readonly Color Warning = Color.FromRgb(0xF5, 0x9E, 0x0B);

    /// <summary>Item 14 (#23): warning TEXT (Setup's hints, Wacom removal errors) in the warning hue, scaled
    /// darker (light steps) or towards white (dark steps) until it has 4.5:1 on the sheet background
    /// (BgElevated) and the window (BgBase). The plain amber had about 1.6:1 on the light steps.</summary>
    public static Color WarningText(int step) => Readable(Warning, step);

    /// <summary>V30 (Digital Groceries 23 Nov 2026: "These warning texts must be in bold yellow"): the yellow of a control with nothing on
    /// it ("Not set up"), kept readable on every step the same way as <see cref="WarningText"/>.</summary>
    public static readonly Color Attention = Color.FromRgb(0xFA, 0xCC, 0x15);
    /// <summary>The dark ink on the yellow highlight (light steps).</summary>
    public static readonly Color AttentionInk = Color.FromRgb(0x1C, 0x16, 0x00);
    /// <summary>Dark steps: yellow text. Light steps: yellow cannot be read as text on a light window (made readable it turned
    /// dark brown - the fresh check of test build 2's pictures, 23 Nov 2026), so the text is dark ink on a yellow highlight
    /// (<see cref="AttentionFill"/>): still yellow, still bold, and 4.5:1 or better.</summary>
    public static Color AttentionText(int step) => For(step).Dark ? Readable(Attention, step) : AttentionInk;
    /// <remarks>Transparent black, not Colors.Transparent (whose R, G and B are full white): the no-white check reads R, G and B only (CI, 23 Nov 2026).</remarks>
    public static Color AttentionFill(int step) => For(step).Dark ? Color.FromArgb(0, 0, 0, 0) : Attention;

    /// <summary>A switch that is On. Dark steps: a light track with a black knob. Light steps: the light track vanished into
    /// the light window (only the knob showed, test build 2 check, 23 Nov 2026), so the track is dark and the knob light.</summary>
    /// <summary>V30 build 4 (Digital Groceries 24 Nov 2026: "change the word CONNECTED to be in green"): Home's CONNECTED, in bold. Green, made
    /// lighter (dark steps) or darker (light steps) until it reads on the window and on a pane: 4.5:1 on the dark steps; on the
    /// mid-grey light steps 4.5:1 is only reached by a green so dark it reads as black, so there it is large bold text (22 px
    /// bold, WCAG "large text") at 3:1 or better.</summary>
    public static readonly Color Connected = Color.FromRgb(0x22, 0xC5, 0x5E);
    public static Color ConnectedText(int step)
    {
        var p = For(step);
        var c = Connected;
        for (int i = 0; i <= 100; i++)
        {
            double f = i / 100.0;
            c = p.Dark
                ? Color.FromRgb(Mix(Connected.R, 255, f), Mix(Connected.G, 255, f), Mix(Connected.B, 255, f))
                : Color.FromRgb(Mix(Connected.R, 0, f), Mix(Connected.G, 0, f), Mix(Connected.B, 0, f));
            if (new[] { p.Base, p.Pane }.All(b => Contrast(c, b) >= (p.Dark ? 4.5 : 3.0))) return c;
        }
        return c;
        static byte Mix(byte a, byte b, double f) => (byte)Math.Round(a + (b - a) * f);
    }

    /// <summary>V30 build 4 (Digital Groceries 24 Nov 2026: "Again 2 designs of buttons"): tabs are drawn as raised buttons; the tab you are on
    /// is lit. Dark steps: the light selection fill with dark text, as before. Light steps: dark with light text, because a
    /// light tab would not stand out among light raised buttons.</summary>
    /// <summary>V30 build 4 (Digital Groceries 24 Nov 2026, the light-look picture of Tablet › Pen: "All the text in the black frame is not
    /// readable"): the Movement / Pen input inset was a fixed #262626 on every look. Dark steps keep it; light steps use the window
    /// grey (darker than the pane around it, and a surface the text colours are picked for), with the step's border.</summary>
    public static Color PenBasicsInset(int step) => For(step).Dark ? G(0x26) : For(step).Base;
    public static Color PenBasicsInsetBorder(int step) => For(step).Dark ? G(0x4A) : For(step).Border;

    public static Color TabOnFill(int step) => For(step).Dark ? SelectionFill(step) : G(0x30);
    public static Color TabOnText(int step) => For(step).Dark ? SelectionText : G(0xE4);

    /// <summary>V30 (task list L6.5, Digital Groceries 24 Nov 2026: "All of our app buttons need to look a bit more 3D now they all look like
    /// speech bubbles"): a raised button - an outline, a soft top-to-bottom shade and a small shadow; pressed, it looks pushed in.
    /// Three strengths were drawn for Digital Groceries to choose from; <see cref="RaisedVariant"/> is the one in use.</summary>
    public static int RaisedVariant { get; set; } = 3;   // Digital Groceries 24 Nov: Version 3 for light and dark

    static Color Shift(Color c, int by) => G(Math.Clamp(c.R + by, 0, 0xE4));

    /// <summary>A raised button for a step and strength 1-3: fill top and bottom, outline, outline thickness, shadow, pressed shadow.
    /// 1 Outline: a clear edge and a light shade. 2 Raised: a stronger shade, a light top edge and a shadow. 3 Key: like a keyboard key,
    /// a deep shade, a light top edge, a thick dark bottom edge and a deeper shadow.</summary>
    public static (Color Top, Color Bottom, Color Outline, Thickness Edge, string Shadow, string PressedShadow) Raised(int step, int variant)
    {
        var p = For(step);
        var r = RaisedAsDrawnFor(step, variant);
        if (!p.Dark) return r;
        // V31 (task list L7.12): a word must be readable where it really sits. Measured on the real pages (ReadabilityAudit):
        // one line of text sits around the middle of its button, but the three lines of Home's big button start a fifth of the
        // way down, where a shaded fill is still near its light top. On the darkest steps the light word had its 4.5:1 there
        // (4.55 at step 1); on the higher dark steps the fill's top grew lighter while the word could not (nothing is brighter
        // than #E4), down to 3.5:1 at Lightness 5. So the top of the shade is held back until the word has 4.5:1 a fifth of
        // the way down. The darkest step is drawn exactly as before.
        var top = r.Top;
        double need = IsSkin(Theme) || ThemeService.IsMaterial(Theme) ? WordContrast + 0.1 : WordContrast;   // a skin's greys are tinted afterwards: room for the rounding
        while (top.R > p.Control.R + 8 && Contrast(p.Text, ShadeAt(top, r.Bottom, WordBandTop)) < need) top = Shift(top, -1);
        return (top, r.Bottom, r.Outline, r.Edge, r.Shadow, r.PressedShadow);
    }

    /// <summary>Where the words of a button can sit on its shaded fill, as a share of its height from the top: measured on the
    /// real pages, the ink of a one-line button runs from about 0.27 to 0.75, that of Home's three-line button from 0.20.</summary>
    public const double WordBandTop = 0.20, WordBandBottom = 0.80;
    /// <summary>The palette's rule for text (WCAG AA). Checked a fifth of the way down the shade, which is a little above
    /// where the worst of a word's ink really lies (measured: 4.84:1 for Home's big button at the darkest step, where this point
    /// gives 4.55), so a skin's tint and rounding have room.</summary>
    public const double WordContrast = 4.5;

    /// <summary>The colour of a top-to-bottom shade at a share of its height.</summary>
    public static Color ShadeAt(Color top, Color bottom, double share)
    {
        byte M(byte a, byte b) => (byte)Math.Round(a + (b - a) * share);
        return Color.FromRgb(M(top.R, bottom.R), M(top.G, bottom.G), M(top.B, bottom.B));
    }

    static (Color Top, Color Bottom, Color Outline, Thickness Edge, string Shadow, string PressedShadow) RaisedAsDrawnFor(int step, int variant)
    {
        var p = For(step); var c = p.Control;
        string A(string dark, string light) => p.Dark ? dark : light;
        // Test build 2 (Digital Groceries, 27 Nov 2026: every button has "shadow on one side and highlight on the other
        // side", like a photograph of real hardware). The light comes from the top left, so a raised button is lit along
        // its top and left edges, in shadow along its bottom and right edges, and throws its shadow down and to the right.
        // The two edge lines are sharp shadows just outside the button, one pushed up and left (light), one down and
        // right (dark): a shadow INSIDE a button's edge is not drawn by the renderer (tried again on 30 Nov, with bright
        // test colours), and one outline brush cannot be light on two sides and dark on the other two for every shape.
        return variant switch
        {
            1 => (Shift(c, 0x10), Shift(c, -0x06), p.Dark ? Shift(c, 0x30) : Shift(c, -0x58), new Thickness(1),
                  $"-0.8 -0.8 0 0 #{A("30", "A0")}E4E4E4, 0.8 0.8 0 0 #{A("70", "38")}000000, 1 1.5 1.5 0 #{A("60", "30")}000000", "inset 0 1 3 0 #73000000"),
            3 => (Shift(c, 0x30), Shift(c, -0x14), p.Dark ? Shift(c, -0x22) : Shift(c, -0x6A), new Thickness(1, 1, 1, 3),
                  $"-1.2 -1.2 0 0 #{A("5C", "D0")}E4E4E4, 1.2 1.2 0 0 #{A("C0", "50")}000000, 3 4 6 0 #{A("C8", "66")}000000", "inset 0 2 4 0 #8C000000"),
            _ => (Shift(c, 0x22), Shift(c, -0x0C), p.Dark ? Shift(c, 0x2C) : Shift(c, -0x60), new Thickness(1),
                  $"-1 -1 0 0 #{A("48", "B8")}E4E4E4, 1 1 0 0 #{A("A0", "44")}000000, 2.5 3 4 0 #{A("A8", "58")}000000", "inset 0 1 3 0 #80000000"),
        };
    }

    static LinearGradientBrush Shade(Color top, Color bottom) => new()
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(T(top), 0), new GradientStop(T(bottom), 1) },
    };

    /// <summary>The button's outline. Dark steps (Digital Groceries 24 Nov on Version 3: "In the dark GUI perhaps add a highlight line on the top
    /// line of the buttons"): the top edge is a light line that fades into the dark outline down the sides, so the button's top
    /// stands out from a dark window. An inset BoxShadow was tried first and is not drawn by the renderer (pixels unchanged).
    /// Item 35 (Digital Groceries 22 Dec 2026: "The new buttons look better", "The right picture looks so much better"): lit from the
    /// top left on every look, the light ones too (they had one flat outline): top and left light, bottom and right the outline.
    /// The brush is a template that <see cref="TopLeftEdge"/> sizes to each button.</summary>
    static IBrush Edge(int step, (Color Top, Color Bottom, Color Outline, Thickness Edge, string Shadow, string PressedShadow) r)
    {
        var hi = For(step).Dark ? T(Shift(r.Top, 0x4C)) : T(Lift(r.Top, 0x30));
        return TopLeftEdge.Template(hi, T(r.Outline));
    }

    /// <summary>Digital Groceries 22 Dec 2026 (screenshot of Home's Donation / Earlier versions / Check for updates: "Fix these buttons text
    /// alignment"): the words sat about 4 px above the middle of the button, because the raised edge is thicker at the bottom (the lip,
    /// 3 px) than at the top (1 px) and the theme's padding (8,5,8,6) did not make up for it. The same total space, split so the edge
    /// and padding above the words equal those below them.</summary>
    internal static Thickness CentredPadding(Thickness edge)
    {
        const double side = 8, top = 5, bottom = 6;
        double half = (top + bottom + edge.Top + edge.Bottom) / 2;
        return new Thickness(side, half - edge.Top, side, half - edge.Bottom);
    }

    /// <summary>Item 35 (Grok Bot's review 22 Dec 2026; Digital Groceries on the picture: "The right picture looks so much better"): the tab
    /// you are on has a fill unlike every other tab (light on the dark looks, dark on the light ones), so the shared edge would read wrong
    /// on it: it gets its own two colours made from its fill, still lit from the top left.</summary>
    /// <summary>V36 item 34 (Digital Groceries 21 Dec 2026: "if anything in the GUI can get highlight/shade then most likely it should"):
    /// the tab you are on is shaded top to bottom like every raised part, not one flat colour.</summary>
    static IBrush TabOnShade(int step)
    {
        var on = T(TabOnFill(step));
        return Shade(Lift(on, 0x14), Lift(on, -0x1C));
    }

    static IBrush TabOnEdge(int step)
    {
        var on = T(TabOnFill(step));
        bool dark = For(step).Dark;
        return TopLeftEdge.Template(Lift(on, dark ? 0x26 : 0x40), Lift(on, dark ? -0x60 : -0x20));
    }

    /// <summary>Lighter by <paramref name="by"/>, up to white (Shift stops at the palette's lightest grey).</summary>
    static Color Lift(Color c, int by)
    {
        byte f(byte v) => (byte)Math.Clamp(v + by, 0, 0xFF);   // a negative step darkens
        return Color.FromArgb(c.A, f(c.R), f(c.G), f(c.B));
    }

    /// <summary>Home's Donation button (Digital Groceries, 30 Nov 2026: its word in the green of CONNECTED). That green is
    /// made for the page, not for a grey button: on the ordinary button face it had 2.9:1 to 4.3:1, under the palette's
    /// rule for words (4.5:1). So this one button keeps the raised shape, edge and shadow, and gets a face the green can
    /// be read on: darker than the other buttons on the dark looks, lighter on the light ones.</summary>
    /// <summary>Home's "Tell a friend" button (Digital Groceries, 1 Dec 2026: its word in yellow, to stand out from the
    /// other buttons). The yellow of "Not set up" can only be read on a dark face, so this one button keeps the raised
    /// shape, edge and shadow and gets a face dark enough for it on every look, the light ones too (4.5:1 or better).</summary>
    public static (Color Top, Color Bottom) RecommendFill(int step)
    {
        var r = Raised(step, RaisedVariant);
        Color top = r.Top;
        double need = WordContrast + 0.25;
        while (top.R > 0x06 && Contrast(Attention, T(top)) < need) top = Shift(top, -1);
        return (top, Shift(top, -0x12));
    }

    public static (Color Top, Color Bottom) DonationFill(int step)
    {
        var p = For(step); var ink = ConnectedText(step);
        var r = Raised(step, RaisedVariant);
        Color top = r.Top, bottom = r.Bottom;
        double need = WordContrast + 0.25;
        if (p.Dark)
        {
            while (top.R > 0x06 && Contrast(ink, T(top)) < need) top = Shift(top, -1);
            bottom = Shift(top, -0x12);
        }
        else
        {
            while (bottom.R < 0xE4 && Contrast(ink, T(bottom)) < need) bottom = Shift(bottom, 1);
            top = Shift(bottom, 0x10);
        }
        return (top, bottom);
    }

    /// <summary>The raised-button resources (brushes and shadows) for a step, applied with the other colours.</summary>
    public static (string Key, object Value)[] RaisedResources(int step, int variant)
    {
        var r = Raised(step, variant); var h = For(step).ControlHover;
        int d = r.Top.R - For(step).Control.R;
        return new (string, object)[]
        {
            ("ButtonRaisedFillBrush", Shade(r.Top, r.Bottom)),
            ("ButtonRaisedFillHoverBrush", Shade(Shift(h, d), Shift(h, -(For(step).Control.R - r.Bottom.R)))),
            ("ButtonRaisedPressedBrush", new SolidColorBrush(T(r.Bottom))),
            ("ButtonRaisedBorderBrush", Edge(step, r)),
            ("ButtonRaisedBorderThickness", r.Edge),
            ("ButtonPadding", CentredPadding(r.Edge)),
            ("TabOnFillBrush", TabOnShade(step)), ("TabOnTextBrush", new SolidColorBrush(TabOnText(step))),
            ("TabOnBorderBrush", TabOnEdge(step)),
            // V36 item 34 (Digital Groceries 21 Dec 2026: "if anything in the GUI can get highlight/shade then most likely it should"):
            // the selection colour as a raised, top-lit fill, for parts that sit up (the chosen Wacom tile, the pen badges).
            ("SelectionShadeBrush", Shade(Lift(T(SelectionFill(step)), 0x14), Lift(T(SelectionFill(step)), -0x1C))),
            ("TabOffTextBrush", new SolidColorBrush(For(step).Text)),
            ("DangerFillBrush", Shade(Danger(step).Top, Danger(step).Bottom)),
            ("DangerFillHoverBrush", Shade(Danger(step).HoverTop, Danger(step).HoverBottom)),
            ("DangerPressedBrush", new SolidColorBrush(Danger(step).Bottom)),
            // V36 item 35: the red button's edge is lit from the top left too (light red top/left, its dark red outline bottom/right).
            ("DangerBorderBrush", TopLeftEdge.Template(Lift(Danger(step).Top, 0x38), Danger(step).Outline)),
            // V36 item 31: the Record buttons' red edge, lit from the top left (light red top/left, dark red bottom/right), every look.
            ("RecordEdgeBrush", TopLeftEdge.Template(Color.FromRgb(0xF4, 0x8A, 0x80), Color.FromRgb(0x8E, 0x1E, 0x16))),
            ("TextControlPlaceholderOpacity", 1.0),
            ("DonationFillBrush", Shade(DonationFill(step).Top, DonationFill(step).Bottom)),
            ("RecommendFillBrush", Shade(RecommendFill(step).Top, RecommendFill(step).Bottom)),
            ("RecommendTextBrush", new SolidColorBrush(Attention)),
            ("ButtonRaisedShadow", BoxShadows.Parse(r.Shadow)),
            ("ButtonPressedShadow", BoxShadows.Parse(r.PressedShadow)),
        };
    }

    static LinearGradientBrush Shade(params (Color Color, double At)[] stops)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        };
        foreach (var (c, at) in stops) b.GradientStops.Add(new GradientStop(T(c), at));
        return b;
    }

    static LinearGradientBrush Across(params (Color Color, double At)[] stops)
    {
        var b = Shade(stops);
        b.StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative); b.EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative);
        return b;
    }

    static LinearGradientBrush Diagonal(params (Color Color, double At)[] stops)
    {
        var b = Shade(stops);
        b.StartPoint = new RelativePoint(0.15, 0.15, RelativeUnit.Relative); b.EndPoint = new RelativePoint(0.85, 0.85, RelativeUnit.Relative);
        return b;
    }

    /// <summary>V31 (task list L7.14-L7.22, Digital Groceries' mockup of 25 Nov 2026): the parts that are sunk into the page.
    /// Measured on his mockup, whose window is #222222 and whose page is #343434 (the palette's pane):
    /// a slider is a pill-shaped recess 22 high with a dark outline (#111111), a grey rim that is lighter towards its lower
    /// half (#575757, #7E7E7E, #8A8A8A, #6E6E6E), a black groove 6 high (#060606 to #212121) and a flat dark oval handle
    /// 38 x 20 (#424242) with a thin warm-white line; a panel is filled #2B2B2B, darker than the page, with a soft shadow
    /// inside its top and left edges and a light band 3 wide (#5A5A5A) outside its right and bottom edges. (His picture has
    /// 1.276 dots for each point of the app: 1314 dots across a window of 1030 points.)
    /// Every colour is taken from the page's grey, so it follows the Lightness step, and is tinted in a skin like the rest.
    /// The light looks follow his light sample: a grey rim, a dark-grey groove and a white handle.</summary>
    /// <summary>The grey of a value screen (LCD) under its glass: on the dark looks a little darker than the panel it sits
    /// in, on the light looks a fixed dark grey (a dark screen in a light front).</summary>
    public static int Lcd(bool dark, int pane) => dark ? Math.Max(pane - 0x0A, 0x12) : 0x26;

    public static (string Key, object Value)[] SunkenResources(int step)
    {
        var p = For(step); int pane = p.Pane.R; bool d = p.Dark;
        SolidColorBrush B(Color c) => new(T(c));
        // nothing is brighter than #E4 (NoNearWhite); his line is #FAF4E3, the same warm white at that limit
        var line = Color.FromRgb(0xE4, 0xDF, 0xCF);
        return new (string, object)[]
        {
            ("SliderOutlineBrush", B(d ? G(Math.Max(pane - 0x23, 0x06)) : G(pane - 0x58))),
            // Test build 2 (Digital Groceries, 27 Nov 2026: every button and slider channel has "shadow on one side and
            // highlight on the other side", or they "look flat and not realistic"). The channel is a groove cut into the
            // page: its rim lies in shadow along the top and catches the light along the bottom; the slot is darkest under
            // its top edge. The handle is a solid piece lying in it: lit at the top left, in shadow at the bottom right.
            ("SliderRimBrush", d
                ? Shade((G(Math.Max(pane - 0x1C, 0x08)), 0), (G(pane + 0x08), 0.3), (G(pane + 0x46), 0.7), (G(pane + 0x7C), 1))
                : Shade((G(pane - 0x58), 0), (G(pane - 0x3C), 0.3), (G(pane - 0x20), 0.7), (G(0xE4), 1))),
            ("SliderGrooveBrush", d
                ? Shade((G(0x02), 0), (G(Math.Max(pane - 0x2A, 0x06)), 0.45), (G(Math.Max(pane - 0x0C, 0x14)), 1))
                : Shade((G(Math.Max(pane - 0xA8, 0x20)), 0), (G(Math.Max(pane - 0x90, 0x34)), 0.45), (G(Math.Max(pane - 0x70, 0x50)), 1))),
            ("SliderRimShadow", BoxShadows.Parse(d ? "0 1.6 0.6 0 #66E4E4E4, 0 -1.6 0.6 0 #A0000000" : "0 1.6 0.6 0 #C0E4E4E4, 0 -1.6 0.6 0 #48000000")),
            ("SliderThumbBrush", d
                ? Diagonal((G(pane + 0x52), 0), (G(pane + 0x22), 0.3), (G(pane + 0x0A), 0.7), (G(Math.Max(pane - 0x12, 0x0A)), 1))
                : Diagonal((G(0xE4), 0), (G(0xE0), 0.3), (G(0xCC), 0.7), (G(0xA8), 1))),
            ("SliderThumbHoverBrush", d
                ? Diagonal((G(pane + 0x5E), 0), (G(pane + 0x2E), 0.3), (G(pane + 0x16), 0.7), (G(Math.Max(pane - 0x06, 0x0A)), 1))
                : Diagonal((G(0xE4), 0), (G(0xD8), 0.3), (G(0xC2), 0.7), (G(0x9E), 1))),
            ("SliderThumbOutlineBrush", B(d ? G(Math.Max(pane - 0x23, 0x06)) : G(pane - 0x66))),
            ("SliderThumbShadow", BoxShadows.Parse(d ? "1.5 2 2.5 0 #B0000000, inset 1 1 0 0 #4CE4E4E4, inset -1 -1 0 0 #70000000"
                                                      : "1.5 2 2.5 0 #70000000, inset 1 1 0 0 #C0E4E4E4, inset -1 -1 0 0 #38000000")),
            ("SliderThumbLineBrush", B(d ? line : Color.FromRgb(0xB9, 0xA8, 0x96))),
            ("SliderThumbLineGlow", BoxShadows.Parse(d ? "0 0 3 0 #99E4DCC4" : "0 0 2 0 #66C8B49C")),
            ("SliderTickBrush", B(d ? G(pane + 0x5C) : G(pane - 0x70))),       // his long sliders' notches: #909090 on #343434
            ("SliderTickFineBrush", B(d ? G(pane + 0x5C) : G(pane - 0x70))),   // the small boxes' sliders: thinner notches, as easy to see (Digital Groceries, 26 Nov)
            // Version 31 test build 2 (Digital Groceries, 27 Nov 2026: "Do not follow the pixels for pixels. Follow the logic of
            // the mockup." - "How many sides a squared sunken menu should have?"). A box pressed into the page has FOUR
            // sloping sides, and with the light coming from the top left each one shows: the top and left slopes lie in
            // shadow (dark), the bottom and right slopes catch the light. All four are the same kind of band, clearly
            // seen, and each pair is as wide as the other. (The app drew only the two light ones before.)
            ("SunkenPanelBrush", B(d ? G(pane - 0x09) : G(pane - 0x0C))),
            ("SunkenPanelShadow", BoxShadows.Parse(d
                ? "inset -8 0 0 0 #3EE4E4E4, inset 0 -6.5 0 0 #2BE4E4E4, inset 8 0 0 0 #6E000000, inset 0 6.5 0 0 #8A000000"
                : "inset -8 0 0 0 #B0E4E4E4, inset 0 -6.5 0 0 #80E4E4E4, inset 8 0 0 0 #2E000000, inset 0 6.5 0 0 #3C000000")),
            ("SunkenTrayBrush", B(d ? G(pane - 0x0E) : G(pane - 0x10))),
            ("SunkenTrayShadow", BoxShadows.Parse(d
                ? "inset -12.5 0 0.8 0 #3BE4E4E4, inset 0 -9.5 0.8 0 #2EE4E4E4, inset 12.5 0 0.8 0 #6E000000, inset 0 9.5 0.8 0 #8A000000"
                : "inset -12.5 0 0.8 0 #B0E4E4E4, inset 0 -9.5 0.8 0 #80E4E4E4, inset 12.5 0 0.8 0 #2E000000, inset 0 9.5 0.8 0 #3C000000")),
            // V32 (Digital Groceries, 1 Dec 2026 ~15:45 UTC): "The pen 'what it does' boxes (Default (erase), and the boxes under
            // BUTTON 2 and BUTTON 1) should look like the way they look as sunken LCD panels and not with embossed effect. They
            // and all number value windows should look the same as if they are one level down and covered with glass."
            // (Also his 1 Dec V31 decision: the dark LCD look, NO sloped sides.) So in EVERY look these are small dark screens:
            // set one level into the page (a soft shade inside along the top and left, a hair of light on the lip below
            // and right - no bevel), and a sheet of glass over the screen: a faint reflection on its upper part that stops at a
            // soft line, darker glass below. On the light looks the screen stays dark too, as on a silver hi-fi front.
            ("InsetBoxBrush", Shade((G(Lcd(d, pane) + 0x10), 0), (G(Lcd(d, pane) + 0x08), 0.44),
                                     (G(Lcd(d, pane) + 0x02), 0.48), (G(Math.Max(Lcd(d, pane) - 0x06, 0x08)), 1))),
            ("InsetBoxShadow", BoxShadows.Parse(d
                ? "inset 1 1 5 1 #D0000000, 0.8 0.8 0 0 #30E4E4E4"
                : "inset 1 1 5 1 #D0000000, 0.8 0.8 0 0 #C0E4E4E4")),
            ("LcdTextBrush", B(G(0xE4))),
            ("LcdGreenTextBrush", new SolidColorBrush(Color.FromRgb(0x50, 0xE8, 0x8A))),
            ("LcdHintTextBrush", new SolidColorBrush(Color.FromRgb(0x3F, 0xA8, 0x66))),   // V33 3 Dec: "Custom label" hint, dimmer green   // V32 2 Dec: Touch Ring mode names, green on the dark screens
            // the pen's outline (measured again on the mockup after Grok's check, 26 Nov 2026): light all round on the dark
            // looks - brightest on the left (#979797 on #343434), quieter on the right (#666666) - over a soft dark shadow
            ("PenEmbossEdgeBrush", Across((d ? G(pane + 0x63) : G(0xE4), 0), (d ? G(pane + 0x63) : G(0xE4), 0.3),
                (d ? G(pane + 0x32) : G(pane - 0x78), 0.7), (d ? G(pane + 0x32) : G(pane - 0x78), 1))),
            // the bevel all round the round menus (EmbossRing). They are RAISED above the page, like the buttons (Digital
            // Groceries, 27 Nov 2026): the slope is lit all along the top left and in shadow all along the bottom right,
            // and outside it lies the thin dark line of the menu's shadow on the page, darkest at the bottom right. That
            // line is darker than the page all the way round, so the circle is never broken.
            ("EmbossRingBrush", d
                ? Diagonal((G(pane + 0x6C), 0), (G(pane + 0x6C), 0.15), (G(pane + 0x30), 0.48), (G(Math.Max(pane - 0x20, 0x06)), 0.62), (G(Math.Max(pane - 0x2C, 0x04)), 1))
                : Diagonal((G(0xE4), 0), (G(0xE4), 0.15), (G(pane - 0x10), 0.48), (G(pane - 0x48), 0.62), (G(pane - 0x60), 1))),
            ("EmbossRingEdgeBrush", d
                ? Diagonal((G(Math.Max(pane - 0x14, 0x0A)), 0), (G(Math.Max(pane - 0x14, 0x0A)), 0.2), (G(0x04), 0.8), (G(0x04), 1))
                : Diagonal((G(pane - 0x24), 0), (G(pane - 0x24), 0.2), (G(pane - 0x74), 0.8), (G(pane - 0x74), 1))),
        };
    }

    public static Color SwitchOnFill(int step) => For(step).Dark ? SelectionFill(step) : G(0x30);
    public static Color SwitchOnKnob(int step) => For(step).Dark ? SelectionText : G(0xE4);

    /// <summary>V30 build 3 (task list L6.2, Digital Groceries 24 Nov: "Forget this tablet" as its own smaller, quieter red button): a deep red
    /// raised fill (top, bottom), its outline and hover fill. Red WORDS on the grey raised button could not reach 4.5:1 (the
    /// button's top is a mid grey), so the button is red and its word is the light on-accent grey (5:1 or more on both looks).</summary>
    public static (Color Top, Color Bottom, Color Outline, Color HoverTop, Color HoverBottom) Danger(int step) => For(step).Dark
        ? (Color.FromRgb(0x8A, 0x28, 0x28), Color.FromRgb(0x5C, 0x18, 0x18), Color.FromRgb(0x3A, 0x0E, 0x0E), Color.FromRgb(0x9C, 0x30, 0x30), Color.FromRgb(0x6A, 0x1C, 0x1C))
        : (Color.FromRgb(0xA8, 0x30, 0x30), Color.FromRgb(0x7A, 0x1E, 0x1E), Color.FromRgb(0x5A, 0x14, 0x14), Color.FromRgb(0xB4, 0x36, 0x36), Color.FromRgb(0x86, 0x22, 0x22));
    public static Color DangerText(int step) => For(step).OnAccent;

    /// <summary>The hue, scaled darker (light steps) or towards white (dark steps) until it has 4.5:1 on BgElevated and BgBase.</summary>
    private static Color Readable(Color hue, int step)
    {
        var p = For(step);
        var c = hue;
        for (int i = 0; i <= 100; i++)
        {
            double f = i / 100.0;
            c = p.Dark
                ? Color.FromRgb(Mix(hue.R, 255, f), Mix(hue.G, 255, f), Mix(hue.B, 255, f))
                : Color.FromRgb(Mix(hue.R, 0, f), Mix(hue.G, 0, f), Mix(hue.B, 0, f));
            if (Contrast(c, p.Elevated) >= 4.5 && Contrast(c, p.Base) >= 4.5) return c;
        }
        return c;
        static byte Mix(byte a, byte b, double f) => (byte)Math.Round(a + (b - a) * f);
    }

    public static bool DrivesTheme(string choice) =>
        choice is ThemeService.Wacom or ThemeService.Light or ThemeService.Dark or ThemeService.System || ThemeService.IsMaterial(choice);

    /// <summary>The keys this service sets, with their colours, for the given step.</summary>
    public static (string Key, Color Color)[] Resources(int step)
    {
        var p = For(step);
        return new[]
        {
            ("BgBase", p.Base), ("BgElevated", p.Elevated), ("BgSurface", p.Surface),
            ("GlassBg", p.Surface), ("GlassBgHover", p.ControlHover), ("GlassBorder", p.Border),
            ("TextPrimary", p.Text), ("TextSecondary", p.TextSecondary), ("TextMuted", p.TextMuted), ("Divider", p.Divider),
            ("TextInverse", p.OnAccent), ("Accent", Accent), ("SystemAccentColor", Accent),
            ("SystemAccentColorLight1", Color.FromRgb(0x84, 0x84, 0x84)), ("SystemAccentColorDark1", Color.FromRgb(0x58, 0x58, 0x58)),
        };
    }

    public static (string Key, Color Color)[] BrushResources(int step)
    {
        var p = For(step);
        var accentMuted = Color.FromArgb(0x40, Accent.R, Accent.G, Accent.B);
        return new[]
        {
            ("BgBaseBrush", p.Base), ("BgElevatedBrush", p.Elevated), ("BgSurfaceBrush", p.Surface),
            ("GlassBgBrush", p.Surface), ("GlassBgHoverBrush", p.ControlHover), ("GlassBorderBrush", p.Border),
            ("TextPrimaryBrush", p.Text), ("TextSecondaryBrush", p.TextSecondary), ("TextMutedBrush", p.TextMuted),
            // V33 (Digital Groceries 2 Dec 2026: About ExpressKeys gets "the default LCD screen look without bevels" but keeps its text colour):
            // the screen is dark in every look, so on the dark looks the words keep the page's text colour, on the light ones the screens' light text.
            ("LcdPanelTextBrush", p.Dark ? p.Text : G(0xE4)),
            ("DividerBrush", p.Divider), ("TextInverseBrush", p.OnAccent), ("WarningTextBrush", WarningText(step)), ("AttentionTextBrush", AttentionText(step)),
            ("AttentionFillBrush", AttentionFill(step)), ("SwitchOnFillBrush", SwitchOnFill(step)), ("ConnectedTextBrush", ConnectedText(step)),
            ("PenBasicsInsetBrush", PenBasicsInset(step)), ("PenBasicsInsetBorderBrush", PenBasicsInsetBorder(step)),
            ("DangerTextBrush", DangerText(step)),
            // V31 (L7.8, Digital Groceries 25 Nov: in Rose "the pen picture's Eraser and Tip circles are missing"): the circles were a fixed light
            // grey, invisible on a light page. Light on the dark steps (as before), dark on the light ones; the selected end stronger.
            ("PenEndCircleBrush", p.Dark ? Color.FromArgb(0x3B, 0xE4, 0xE4, 0xE4) : Color.FromArgb(0x55, 0x14, 0x14, 0x14)),
            ("PenEndCircleSelectedBrush", p.Dark ? Color.FromArgb(0xD9, 0xE4, 0xE4, 0xE4) : Color.FromArgb(0xE6, 0x14, 0x14, 0x14)),
            // V31 (L7.9, Rose: "the radial menu is flat grey with pale words"): the radial menu is dark and see-through, so on a light
            // page its picture washed out. On the light steps the picture sits on a dark disc, as the menu does over dark artwork.
            ("RadialPictureBackingBrush", p.Dark ? Color.FromArgb(0, 0, 0, 0) : Color.FromRgb(0x14, 0x14, 0x14)),
            ("AttentionBubbleBrush", Attention), ("AttentionBubbleTextBrush", AttentionInk),   // L6.3: the same in both looks
            ("PenDiagramFillBrush", p.Dark ? G(0x4A) : G(0x5A)), ("PenDiagramButtonFillBrush", p.Dark ? G(0x5E) : G(0x70)),
            ("PenDiagramStrokeBrush", p.Dark ? G(0xB0) : G(0x20)),
            ("WacomPaneBrush", p.Pane), ("WacomTileWellBrush", p.Well), ("ScribbleCanvasBrush", p.Canvas),
            ("AccentBrush", Accent), ("AccentMutedBrush", accentMuted), ("NavActiveBrush", accentMuted),
            // V31 (L7.5 / L7.12): Save is drawn as a raised button like the others, so on the dark steps its word is the text colour
            // (it was a slightly dimmer #D8, 3.6:1 on the raised fill at Lightness 5).
            ("AccentButtonFillBrush", accentMuted), ("AccentButtonForegroundBrush", p.Dark ? p.Text : G(0x24)),
            ("AccentButtonFillHoverBrush", Accent), ("AccentButtonForegroundHoverBrush", p.OnAccent),
            ("SelectionFillBrush", SelectionFill(step)), ("SelectionTextBrush", SelectionText), ("SelectionBorderBrush", SelectionBorder(step)),
            ("CheckBoxCheckGlyphForegroundChecked", SelectionText), ("CheckBoxCheckGlyphForegroundCheckedPointerOver", SelectionText),
            ("CheckBoxCheckGlyphForegroundCheckedPressed", SelectionText),
            ("ToggleSwitchKnobFillOn", SwitchOnKnob(step)), ("ToggleSwitchKnobFillOnPointerOver", SwitchOnKnob(step)), ("ToggleSwitchKnobFillOnPressed", SwitchOnKnob(step)),
            // Fluent controls: text fields, lists, combo boxes, buttons, dialogs.
            ("TextControlBackground", p.Well), ("TextControlBackgroundPointerOver", p.Control),
            ("TextControlBackgroundFocused", p.Well), ("TextControlForeground", p.Text),
            ("TextControlForegroundPointerOver", p.Text), ("TextControlForegroundFocused", p.Text),
            ("TextControlBorderBrush", p.Border), ("TextControlBorderBrushPointerOver", p.Border), ("ButtonBorderBrush", p.Border), ("ComboBoxBorderBrush", p.Border),
            // V31 (L7.12): the grey hint inside an empty box ("Setting search") measured 2.1:1 on every look; it is the quiet text
            // colour now (3:1 or more on every surface), drawn at full strength (TextControlPlaceholderOpacity, RaisedResources).
            ("TextControlPlaceholderForeground", p.TextMuted), ("TextControlPlaceholderForegroundPointerOver", p.TextMuted),
            ("TextControlPlaceholderForegroundFocused", p.TextMuted),
            ("ComboBoxBackground", p.Control), ("ComboBoxBackgroundPointerOver", p.ControlHover),
            // V33 #280 (Digital Groceries, 2 Dec 2026: an open drop-down list "blurs with the menu behind it. It needs outline or different
            // colour"): the list has the closed box's own fill (not the page's) and the tooltip's clear edge; Styles.axaml adds its shadow.
            ("ComboBoxDropDownBackground", p.Control), ("ComboBoxDropDownBorderBrush", TipEdge(p)), ("ComboBoxForeground", p.Text),
            ("ButtonBackground", p.Control), ("ButtonBackgroundPointerOver", p.ControlHover), ("ButtonForeground", p.Text),
            ("ListBoxBackground", p.Pane), ("ListBoxItemBackground", p.Well), ("ListBoxItemBackgroundPointerOver", p.Control), ("ListBoxItemForeground", p.Text),
            ("FlyoutPresenterBackground", p.Elevated), ("MenuFlyoutPresenterBackground", p.Elevated),
            ("SystemControlBackgroundAltHighBrush", p.Base), ("SystemControlPageBackgroundAltHighBrush", p.Base),
            ("SystemControlForegroundBaseHighBrush", p.Text), ("ToolTipBackground", TipFill(p)), ("ToolTipForeground", TipText(p)), ("ToolTipBorderBrush", TipEdge(p)),
        };
    }

    /// <summary>The palette as it is applied now: ONE dictionary among the app's merged ones. V31: until Version 30 each of
    /// its 120 colours was set on the app one by one, and every single change made every control on screen look its colours up
    /// again - about 240 rounds for one move of the Lightness slider (4 s on the Pen page in a test window). Now a new dictionary is
    /// built and swapped in: one round. A colour set directly on the app (a skin's accent, ThemeViewModel) still comes first, as before.</summary>
    private static ResourceDictionary? _palette;

    /// <summary>What a skin keeps for itself: its accent (sliders, ticks, the accent button) and its translucent cards. The
    /// Theme page sets these (ThemeViewModel.RefreshSkin); the palette leaves them alone.</summary>
    static readonly System.Collections.Generic.HashSet<string> SkinOwned = new()
    {
        "Accent", "AccentBrush", "AccentMutedBrush", "NavActiveBrush",
        "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorDark1",
        "GlassBg", "GlassBgBrush",
    };

    /// <summary>Apply the saved step to the running app. Live; call on change. The grey themes also get their light or dark
    /// variant; a skin keeps its own variant and what is in <see cref="SkinOwned"/>.</summary>
    public static void ApplySaved()
    {
        if (Application.Current is not { } app) return;
        string theme = Theme;
        bool skin = IsSkin(theme);
        var palette = new ResourceDictionary();
        if (DrivesTheme(theme) || skin)
        {
            int step = Saved;
            if (!skin) app.RequestedThemeVariant = For(step).Dark ? DarkVariant : LightVariant;
            foreach (var (k, c) in Resources(step))
                if (!(skin && SkinOwned.Contains(k))) palette[k] = T(c);
            foreach (var (k, c) in BrushResources(step))
                if (!(skin && SkinOwned.Contains(k))) palette[k] = new SolidColorBrush(T(c));
            foreach (var (k, v) in RaisedResources(step, RaisedVariant)) palette[k] = v;
            foreach (var (k, v) in SunkenResources(step)) palette[k] = v;
            if (ThemeService.IsMaterial(theme) && MaterialBackdrop(theme) is { } backdrop)
            {
                palette["AppBackdropImageBrush"] = backdrop;
            }
        }
        // in place of the last palette (it keeps its place: after the app's own colour files, so it comes before them, and
        // before NoNearWhite's dictionary, which stays last)
        var merged = app.Resources.MergedDictionaries;
        int at = _palette is null ? -1 : merged.IndexOf(_palette);
        if (at >= 0) merged[at] = palette; else merged.Add(palette);
        _palette = palette;
        NoNearWhite.Apply(app);   // R12
        Changed?.Invoke();
    }

    /// <summary>V32: the picture behind the window in a material look (Assets/themes, drawn by tools/make_theme_textures.py),
    /// filling the window. Null if the picture cannot be read - then the look's plain greys show, nothing breaks.</summary>
    public static IBrush? MaterialBackdrop(string theme)
    {
        string? file = theme switch
        {
            ThemeService.MetalLight => "metal-light.jpg", ThemeService.MetalDark => "metal-dark.jpg",
            _ => null,
        };
        if (file is null) return null;
        try
        {
            if (!MaterialPictures.TryGetValue(file, out var bmp))
            {
                using var s = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://OpenTabletArtist/Assets/themes/{file}"));
                MaterialPictures[file] = bmp = new Avalonia.Media.Imaging.Bitmap(s);
            }
            return new ImageBrush(bmp) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
        }
        catch (Exception e)
        {
            AppLog.Warn($"Theme picture {file} could not be read", e);
            return null;
        }
    }
    static readonly System.Collections.Generic.Dictionary<string, Avalonia.Media.Imaging.Bitmap> MaterialPictures = new();

    /// <summary>Scribble canvas paper for the current step (soft grey, never white).</summary>
    public static Color CanvasColor => For(Saved).Canvas;
}

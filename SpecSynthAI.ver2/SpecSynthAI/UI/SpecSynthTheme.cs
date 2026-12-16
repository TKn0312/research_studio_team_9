using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// SpecSynth.AI promo-video look (SpecSynth_AI_Promo_v6_60s): black-first ground with a soft blue
    /// glow and faint grid, charcoal 12 px panels, mono uppercase labels, blue italic serif accent word.
    /// Brand colours: #0A0A0B ground, #4361EE blue, #2EC4B6 teal (pass), #FF5A6E red (fail), #8892B0 muted.
    /// Brand fonts (Inter, IBM Plex Mono, Instrument Serif) are not installed on this PC, so the closest
    /// Windows fonts are used: Segoe UI Variable, Cascadia Mono, Georgia italic.
    /// </summary>
    public static partial class SpecSynthTheme
    {
        // ---------------------------------------------------------------- theme switch
        /// <summary>
        /// true = light grey look (grey ground, white cards, dark text, deeper PASS/FAIL/CANNOT VERIFY colours).
        /// false = the original black SpecSynth promo look. The black colours below are never changed; in light
        /// mode each one is swapped via <see cref="LightPalette"/>.
        /// Chosen with the Light / Dark switch in the Assistant header (saved in
        /// %LOCALAPPDATA%\SpecSynthAI\ver2_theme.txt) and fixed for the Revit session: a new choice applies
        /// the next time Revit starts. No file = light grey.
        /// </summary>
        public static bool UseLightTheme => ThemeChoice.SessionLight.Value;

        /// <summary>The look saved for the next Revit start (may differ from the running one).</summary>
        public static bool SavedLightTheme => ThemeChoice.ReadSaved();

        /// <summary>Saves the look for the next Revit start. Returns false if the file could not be written.</summary>
        public static bool SaveThemeChoice(bool light)
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ThemeChoice.FilePath)!);
                System.IO.File.WriteAllText(ThemeChoice.FilePath, light ? "light" : "dark");
                return true;
            }
            catch { return false; }
        }

        private static class ThemeChoice
        {
            public static readonly string FilePath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpecSynthAI", "ver2_theme.txt");

            public static readonly Lazy<bool> SessionLight = new(ReadSaved);

            public static bool ReadSaved()
            {
                try
                {
                    return !System.IO.File.Exists(FilePath)
                        || !System.IO.File.ReadAllText(FilePath).Trim().Equals("dark", StringComparison.OrdinalIgnoreCase);
                }
                catch { return true; }
            }
        }

        /// <summary>Black-theme colour -> light-grey-theme colour. Only used when <see cref="UseLightTheme"/> is true.</summary>
        private static class LightPalette
        {
            public static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
            {
                // surfaces: ground, cards, raised, headers, inputs, grid rows, hover, selection
                ["#0A0A0B"] = "#E5E5E5", ["#17181D"] = "#FFFFFF", ["#111215"] = "#F7F7F8", ["#141519"] = "#FFFFFF",
                ["#1C1E25"] = "#ECEDEF", ["#151B33"] = "#E3E8FB",
                // (header bars #161B33 -> #101219 are not listed, so they stay black in both themes)
                ["#101114"] = "#FFFFFF", ["#0F1014"] = "#FFFFFF", ["#121317"] = "#FFFFFF", ["#16171C"] = "#F4F5F7",
                ["#1A1C23"] = "#E4E6EB", ["#1E2A5E"] = "#C9D2FA", ["#1A2148"] = "#DCE2FB",
                // lines / borders
                ["#262830"] = "#B9BCC4", ["#20222A"] = "#DADCE1", ["#343744"] = "#A3A7B2", ["#343846"] = "#A3A7B2",
                // text: ink, secondary, muted, eyebrow, disabled
                ["#F2F3F5"] = "#1A1A1A", ["#D7DAE3"] = "#2A2D36", ["#C5CAD8"] = "#343844", ["#A3ABC4"] = "#3F4558",
                ["#8892B0"] = "#4A4F63", ["#6B7390"] = "#5A6078", ["#5C627A"] = "#8A8F9E",
                // accents and PASS / FAIL / CANNOT VERIFY (deeper shades so they read on grey)
                ["#7D8CFF"] = "#3A4FD0", ["#2EC4B6"] = "#13867B", ["#FF5A6E"] = "#C8243A", ["#FFB547"] = "#9A6400",
                ["#0F2A27"] = "#DDF3EF", ["#1D4D47"] = "#8CCFC6", ["#2A1216"] = "#FBE0E4", ["#5C2430"] = "#E8A1AC",
                ["#2A2112"] = "#FFF1D6", ["#54401C"] = "#D9B26A",
                // CANNOT VERIFY beige JPMA J19-70C (2026-12-11): text/fill, badge background, badge border
                ["#B8A898"] = "#7A6D5E", ["#23201C"] = "#F1EDE7", ["#4D463D"] = "#CBBFAF",
            };
        }

        /// <summary>Returns the light-grey version of a black-theme colour when the light theme is on.</summary>
        public static string Themed(string hex) =>
            UseLightTheme && LightPalette.Map.TryGetValue(hex.Trim(), out string? light) ? light : hex;

        // ---------------------------------------------------------------- palette
        public static readonly Color GroundColor = Hex("#0A0A0B");
        public static readonly Color BlueColor = Hex("#4361EE");
        public static readonly Color AccentColor = Hex("#7D8CFF");
        public static readonly Color TealColor = Hex("#2EC4B6");
        public static readonly Color RedColor = Hex("#FF5A6E");
        public static readonly Color AmberColor = Hex("#FFB547");

        public static readonly Brush Ground = Freeze(new SolidColorBrush(GroundColor));
        public static readonly Brush Panel = Freeze(new LinearGradientBrush(Hex("#17181D"), Hex("#111215"), 90));
        public static readonly Brush PanelFlat = Freeze(new SolidColorBrush(Hex("#141519")));
        public static readonly Brush Raised = Freeze(new SolidColorBrush(Hex("#1C1E25")));
        public static readonly Brush Header = Freeze(new LinearGradientBrush(Hex("#161B33"), Hex("#101219"), 0));
        public static readonly Brush Line = Freeze(new SolidColorBrush(Hex("#262830")));
        public static readonly Brush Ink = Freeze(new SolidColorBrush(Hex("#F2F3F5")));
        public static readonly Brush Muted = Freeze(new SolidColorBrush(Hex("#8892B0")));
        public static readonly Brush Blue = Freeze(new SolidColorBrush(BlueColor));
        public static readonly Brush Accent = Freeze(new SolidColorBrush(AccentColor));
        public static readonly Brush Teal = Freeze(new SolidColorBrush(TealColor));
        public static readonly Brush Red = Freeze(new SolidColorBrush(RedColor));
        public static readonly Brush Amber = Freeze(new SolidColorBrush(AmberColor));

        /// <summary>
        /// CANNOT VERIFY status colour (2026-12-11, user: JPMA J19-70C = #B8A898 (from A19-70C, same colour code, earlier edition; JPMA gives no official RGB), before: grey #9A9498, at first amber #FFB547). Only the status
        /// (badges, bars, boxes, wall colours in Revit) uses it; warning notes keep Amber.
        /// </summary>
        public static readonly Color CannotVerifyColor = Hex("#B8A898");
        public static readonly Brush CannotVerify = Freeze(new SolidColorBrush(CannotVerifyColor));
        public static readonly Brush CannotVerifyBg = Freeze(new SolidColorBrush(Hex("#23201C")));
        public static readonly Brush CannotVerifyBorder = Freeze(new SolidColorBrush(Hex("#4D463D")));

        // 2026-12-14 (user: "various font styles used in app. Be consistent throughout the app. Use the font style that is
        // used for materials"): every text uses the materials' font (Segoe UI Variable Text). The four names stay so no caller
        // changes; before: Display = Segoe UI Variable Display, Mono = Cascadia Mono / Consolas, Serif = Georgia / Cambria.
        public static readonly FontFamily Sans = new("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Display = Sans;
        public static readonly FontFamily Mono = Sans;
        public static readonly FontFamily Serif = Sans;

        /// <summary>Maps the previous light-theme hex colours onto the dark promo palette.</summary>
        private static readonly Dictionary<string, string> LightToDark = new(StringComparer.OrdinalIgnoreCase)
        {
            // ink / headings
            ["#172B4D"] = "#F2F3F5", ["#142B45"] = "#F2F3F5", ["#243447"] = "#F2F3F5", ["#344054"] = "#D7DAE3",
            // muted text
            ["#667085"] = "#8892B0", ["#475467"] = "#A3ABC4", ["#98A2B3"] = "#6B7390", ["#68788A"] = "#8892B0",
            // accent blues / teal accents
            ["#2685A6"] = "#4361EE", ["#3478BE"] = "#4361EE", ["#087E8B"] = "#4361EE",
            ["#70E1C1"] = "#2EC4B6", ["#8ED3D6"] = "#7D8CFF",
            // pass / green
            ["#239B75"] = "#2EC4B6", ["#269B70"] = "#2EC4B6", ["#2EA05A"] = "#2EC4B6", ["#168451"] = "#2EC4B6",
            ["#26734D"] = "#2EC4B6",
            // fail / red
            ["#D9534F"] = "#FF5A6E", ["#DC3545"] = "#FF5A6E", ["#D92D20"] = "#FF5A6E", ["#C43D4D"] = "#FF5A6E",
            ["#C0392B"] = "#FF5A6E",
            // cannot verify / amber
            ["#D99A32"] = "#FFB547", ["#F5A623"] = "#FFB547", ["#A96B0A"] = "#FFB547", ["#9A5B13"] = "#FFB547",
            ["#B54708"] = "#FFB547", ["#8A641D"] = "#FFB547",
            // light surfaces -> dark surfaces
            ["#F4F6F8"] = "#0A0A0B", ["#F3F6FA"] = "#0A0A0B", ["#F5F7FA"] = "#0A0A0B", ["#F7F9FB"] = "#141519",
            ["#F0F5FA"] = "#141519", ["#EDF0F4"] = "#1C1E25", ["#E8EEF5"] = "#1C1E25", ["#EAF4F8"] = "#151B33",
            ["#FFF4E5"] = "#2A2112", ["#FFF9EB"] = "#2A2112",["#EAF7F0"] = "#0F2A27", ["#FFFFFF"] = "#141519",
            // borders
            ["#DCE3EA"] = "#262830", ["#D9E0E7"] = "#262830", ["#DCE4ED"] = "#262830",
            // light greys used as text on the old navy header bars
            ["#B8C2CC"] = "#8892B0", ["#D6E1EB"] = "#C5CAD8", ["#D6DFEA"] = "#C5CAD8", ["#D8E4EF"] = "#262830", ["#E4E9EF"] = "#262830",
            ["#E4E7EC"] = "#262830",
        };

        /// <summary>Text colours used only inside the black header bars: they stay light in both themes.</summary>
        private static readonly HashSet<string> HeaderBarText = new(StringComparer.OrdinalIgnoreCase)
        {
            "#B8C2CC", "#D6E1EB", "#D6DFEA", "#70E1C1"
        };

        public static string MapHex(string hex)
        {
            string dark = LightToDark.TryGetValue(hex.Trim(), out string? d) ? d : hex;
            return HeaderBarText.Contains(hex.Trim()) ? dark : Themed(dark);
        }

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush(RawHex(MapHex(hex)));
            b.Freeze();
            return b;
        }

        public static Color Hex(string hex) => RawHex(Themed(hex));

        /// <summary>Exact colour, never swapped by the light theme (used for the Revit ribbon icons).</summary>
        private static Color RawHex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

        // ---------------------------------------------------------------- apply

        /// <summary>Adds the dark control styles to a window or pane and paints the promo background.</summary>
        public static void Apply(Control root)
        {
            if (root.Resources.MergedDictionaries.Contains(Styles()))
                return;
            root.Resources.MergedDictionaries.Add(Styles());
            root.PreviewMouseWheel += ForwardWheel;
            root.Foreground = Ink;
            root.FontFamily = Sans;
            root.Background = Ground;

            if (root is ContentControl host && host.Content is UIElement content && content is not BackdropHost)
            {
                host.Content = null;
                host.Content = new BackdropHost(content);
            }
        }

        /// <summary>
        /// Tables, lists and charts inside a scrolling page swallow the mouse wheel even when they cannot
        /// scroll, so the page got stuck under the cursor (seen in Revit on the optimisation results).
        /// The wheel now goes to the innermost scroll area that can still move in that direction.
        /// </summary>
        private static void ForwardWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (e.Handled || e.OriginalSource is not DependencyObject source)
                return;

            // Inside Revit's dockable panes WPF's own wheel handling is unreliable (the step gets lost),
            // so the nearest scroll area that can move is scrolled here directly, every time.
            bool down = e.Delta < 0;
            double notches = Math.Max(1, Math.Abs(e.Delta) / 120.0);
            for (DependencyObject? node = source; node != null; node = Parent(node))
            {
                if (node is not ScrollViewer viewer)
                    continue;

                bool canMove = down
                    ? viewer.VerticalOffset < viewer.ScrollableHeight - 0.5
                    : viewer.VerticalOffset > 0.5;
                if (!canMove)
                    continue;

                if (viewer.CanContentScroll)
                {
                    // item-based scrolling (DataGrid, ListBox): 3 rows per notch
                    for (int i = 0; i < (int)Math.Round(notches * 3); i++)
                    {
                        if (down) viewer.LineDown(); else viewer.LineUp();
                    }
                }
                else
                {
                    // 48 px per notch, like a normal Windows list.
                    viewer.ScrollToVerticalOffset(viewer.VerticalOffset + (down ? 1 : -1) * notches * 48.0);
                }
                e.Handled = true;
                return;
            }
        }

        private static DependencyObject? Parent(DependencyObject node) =>
            node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);

        /// <summary>Ground + soft blue radial glow + faint 32 px grid, under the original content.</summary>
        private sealed class BackdropHost : Grid
        {
            public BackdropHost(UIElement content)
            {
                Background = Ground;
                Children.Add(new Border { Background = Glow(), IsHitTestVisible = false });
                Children.Add(new Border { Background = GridLines(), IsHitTestVisible = false });
                Children.Add(content);
            }
        }

        private static Brush Glow()
        {
            var g = new RadialGradientBrush
            {
                Center = new Point(0.18, 0.0), GradientOrigin = new Point(0.18, 0.0),
                RadiusX = 0.9, RadiusY = 0.75
            };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0x43, 0x61, 0xEE), 0.0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0x43, 0x61, 0xEE), 0.45));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x43, 0x61, 0xEE), 1.0));
            g.Freeze();
            return g;
        }

        private static Brush GridLines()
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)), 1);
            var group = new GeometryGroup();
            group.Children.Add(new LineGeometry(new Point(0, 0), new Point(32, 0)));
            group.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, 32)));
            var brush = new DrawingBrush(new GeometryDrawing(null, pen, group))
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 32, 32),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 32, 32),
                ViewboxUnits = BrushMappingMode.Absolute
            };
            brush.Freeze();
            return brush;
        }

        // ---------------------------------------------------------------- typography helpers

        /// <summary>Heading with the promo's blue italic serif accent word, e.g. "Material <em>Library</em>".</summary>
        /// <param name="onHeader">true when the heading sits on a black header bar: keeps its text light.</param>
        public static TextBlock Heading(string plain, string accent, double size = 26, bool onHeader = false)
        {
            var t = new TextBlock { FontSize = size, FontFamily = Display, FontWeight = FontWeights.SemiBold, Foreground = onHeader ? BrandHeaderInk : Ink };
            t.Inlines.Add(new Run(plain + " "));
            t.Inlines.Add(new Run(accent)
            {
                FontFamily = Serif, FontWeight = FontWeights.Normal, Foreground = onHeader ? BrandHeaderAccent : Accent   // 2026-12-14: no italic (one font style)
            });
            return t;
        }

        /// <summary>Promo panel: charcoal gradient, 12 px radius, hairline border.</summary>
        public static Border Card(UIElement child, Thickness margin) => new()
        {
            Child = child, Margin = margin, Background = Panel, BorderBrush = Line,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(4)
        };

        /// <summary>Mono uppercase label with wide letter-spacing (the promo's section labels).</summary>
        public static TextBlock Label(string text, Brush? colour = null) => new()
        {
            Text = Spaced(text.ToUpperInvariant()),
            FontFamily = Mono,
            FontSize = 11,
            Foreground = colour ?? Muted,
        };

        /// <summary>WPF has no letter-spacing, so thin spaces approximate the .2em tracking.</summary>
        public static string Spaced(string text) => string.Join(" ", text.ToCharArray());

        /// <summary>Brand mark: hexagon cube outline in blue.</summary>
        public static FrameworkElement Logo(double size = 22)
        {
            var canvas = new Canvas { Width = size, Height = size };
            var path = new System.Windows.Shapes.Path
            {
                Data = CubeGeometry(size), Stroke = Blue, StrokeThickness = Math.Max(1.4, size / 14),
                StrokeLineJoin = PenLineJoin.Round
            };
            canvas.Children.Add(path);
            return canvas;
        }

        private static Geometry CubeGeometry(double s)
        {
            double cx = s / 2, r = s * 0.46, h = r * Math.Sqrt(3) / 2;
            var top = new Point(cx, cx - r); var bottom = new Point(cx, cx + r);
            var tl = new Point(cx - h, cx - r / 2); var tr = new Point(cx + h, cx - r / 2);
            var bl = new Point(cx - h, cx + r / 2); var br = new Point(cx + h, cx + r / 2);
            var mid = new Point(cx, cx);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(top, false, true);
                ctx.PolyLineTo(new[] { tr, br, bottom, bl, tl }, true, true);
                ctx.BeginFigure(tl, false, false); ctx.LineTo(mid, true, true); ctx.LineTo(tr, true, true);
                ctx.BeginFigure(mid, false, false); ctx.LineTo(bottom, true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>2026-12-15: false = light windows show the title without the black strip. true = the old black strip.</summary>
        private static readonly bool BlackBrandbarInLight = false;

        /// <summary>Title bar: logo, "SpecSynth.AI" wordmark and a mono module label.</summary>
        public static FrameworkElement Brandbar(string module)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            row.Children.Add(Logo(20));
            row.Children.Add(new TextBlock
            {
                Text = "SpecSynth.AI", FontFamily = Display, FontWeight = FontWeights.SemiBold, FontSize = 14,
                Foreground = BrandHeaderInk, Margin = new Thickness(8, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center
            });
            var label = Label(module, BrandHeaderAccent);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            if (!UseLightTheme)
                return row;

            // 2026-12-15 (user: "Material importer has the title in black still. change it to be consistent with light mode"):
            // in the light look the strip is see-through with dark text and the light accent, like the assistant's header
            // (CreateBrandHeader). All windows using Brandbar follow. Dark look unchanged.
            if (!BlackBrandbarInLight)
            {
                ((TextBlock)row.Children[1]).Foreground = Ink;
                label.Foreground = Accent;
                return row;
            }

            // Before 2026-12-15 (BlackBrandbarInLight = true) — light theme: the logo + title strip keeps its black background.
            Thickness outer = row.Margin;
            row.Margin = new Thickness(0);
            return new Border
            {
                Child = row, Background = BrandHeaderBg, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 5, 12, 5), Margin = outer, HorizontalAlignment = HorizontalAlignment.Left
            };
        }

        // ---------------------------------------------------------------- ribbon icons

        public enum Glyph { Inspect, Wall, Compliance, Dashboard, Requirements, Library, Schedule, Export, Assistant, Tools }

        /// <summary>32 px ribbon icon: dark rounded tile, blue glyph (Revit's ribbon itself cannot be themed).</summary>
        public static BitmapSource RibbonIcon(Glyph glyph, int size = 32)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double s = size;
                // 2026-12-15 (user: "For the light color mode, the button could have gradient blue background and the icons
                // could be current blue color if it is readable"): light look = light-blue gradient tile, brand blue lines
                // (teal accents in the deeper light-theme teal). Dark look unchanged (dark tile, blue lines).
                bool light = UseLightTheme;
                var tile = light ? new LinearGradientBrush(RawHex("#F2F5FF"), RawHex("#C9D2FA"), 90) : new LinearGradientBrush(RawHex("#1B1F33"), RawHex("#0A0A0B"), 90);
                dc.DrawRoundedRectangle(tile, new Pen(new SolidColorBrush(RawHex(light ? "#8FA0EE" : "#2B3466")), 1),
                    new Rect(0.5, 0.5, s - 1, s - 1), s * 0.22, s * 0.22);
                var pen = new Pen(new SolidColorBrush(BlueColor), s / 14) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                var teal = new Pen(new SolidColorBrush(light ? RawHex("#13867B") : TealColor), s / 14) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                double u = s / 32.0;
                Point P(double x, double y) => new(x * u, y * u);
                switch (glyph)
                {
                    case Glyph.Inspect:
                        dc.DrawEllipse(null, pen, P(14, 14), 7 * u, 7 * u);
                        dc.DrawLine(pen, P(19, 19), P(25, 25));
                        break;
                    case Glyph.Wall:
                        for (int i = 0; i < 4; i++) dc.DrawLine(i == 2 ? teal : pen, P(9 + i * 5, 8), P(9 + i * 5, 24));
                        break;
                    case Glyph.Compliance:
                        dc.DrawGeometry(null, pen, new RectangleGeometry(new Rect(P(7, 7), P(25, 25)), 3 * u, 3 * u));
                        dc.DrawLine(teal, P(11, 16), P(15, 20)); dc.DrawLine(teal, P(15, 20), P(22, 11));
                        break;
                    case Glyph.Dashboard:
                        dc.DrawLine(pen, P(9, 24), P(9, 17)); dc.DrawLine(pen, P(14, 24), P(14, 11));
                        dc.DrawLine(teal, P(19, 24), P(19, 14)); dc.DrawLine(pen, P(24, 24), P(24, 8));
                        break;
                    case Glyph.Requirements:
                        for (int i = 0; i < 3; i++)
                        {
                            dc.DrawEllipse(new SolidColorBrush(TealColor), null, P(9, 10 + i * 6), 1.5 * u, 1.5 * u);
                            dc.DrawLine(pen, P(13, 10 + i * 6), P(24, 10 + i * 6));
                        }
                        break;
                    case Glyph.Library:
                        dc.PushTransform(new TranslateTransform(s * 0.16, s * 0.16));
                        dc.DrawGeometry(null, pen, CubeGeometry(s * 0.68));
                        dc.Pop();
                        break;
                    case Glyph.Schedule:
                        dc.DrawGeometry(null, pen, new RectangleGeometry(new Rect(P(7, 8), P(25, 24)), 2 * u, 2 * u));
                        dc.DrawLine(pen, P(7, 13), P(25, 13)); dc.DrawLine(pen, P(14, 13), P(14, 24));
                        break;
                    case Glyph.Export:
                        dc.DrawLine(pen, P(16, 7), P(16, 20)); dc.DrawLine(pen, P(11, 15), P(16, 20));
                        dc.DrawLine(pen, P(21, 15), P(16, 20)); dc.DrawLine(teal, P(9, 25), P(23, 25));
                        break;
                    case Glyph.Assistant:
                        // speech bubble with a teal spark: natural-language spec query
                        dc.DrawGeometry(null, pen, new RectangleGeometry(new Rect(P(6, 8), P(26, 21)), 3 * u, 3 * u));
                        dc.DrawLine(pen, P(11, 21), P(10, 26)); dc.DrawLine(pen, P(10, 26), P(16, 21));
                        dc.DrawLine(teal, P(16, 11), P(16, 18)); dc.DrawLine(teal, P(12.5, 14.5), P(19.5, 14.5));
                        break;
                    default:
                        dc.DrawEllipse(null, pen, P(16, 16), 6 * u, 6 * u);
                        dc.DrawEllipse(new SolidColorBrush(TealColor), null, P(16, 16), 2 * u, 2 * u);
                        break;
                }
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }

        // ---------------------------------------------------------------- control styles

        private static ResourceDictionary? _styles;

        private static ResourceDictionary Styles() => _styles ??= (ResourceDictionary)XamlReader.Parse(
            System.Text.RegularExpressions.Regex.Replace(StylesXaml, "#[0-9A-Fa-f]{6}\\b", m => Themed(m.Value)));

        private const string StylesXaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <SolidColorBrush x:Key='SsGround' Color='#0A0A0B'/>
  <SolidColorBrush x:Key='SsPanel' Color='#141519'/>
  <SolidColorBrush x:Key='SsRaised' Color='#1C1E25'/>
  <SolidColorBrush x:Key='SsLine' Color='#262830'/>
  <SolidColorBrush x:Key='SsInk' Color='#F2F3F5'/>
  <SolidColorBrush x:Key='SsMuted' Color='#8892B0'/>
  <SolidColorBrush x:Key='SsBlue' Color='#4361EE'/>
  <SolidColorBrush x:Key='SsBlueHover' Color='#5A75F2'/>
  <SolidColorBrush x:Key='SsSelect' Color='#1E2A5E'/>

  <SolidColorBrush x:Key='{x:Static SystemColors.HighlightBrushKey}' Color='#1E2A5E'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.HighlightTextBrushKey}' Color='#F2F3F5'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.InactiveSelectionHighlightBrushKey}' Color='#1A2148'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.InactiveSelectionHighlightTextBrushKey}' Color='#F2F3F5'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.WindowBrushKey}' Color='#141519'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.ControlBrushKey}' Color='#1C1E25'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.ControlTextBrushKey}' Color='#F2F3F5'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.WindowTextBrushKey}' Color='#F2F3F5'/>
  <SolidColorBrush x:Key='{x:Static SystemColors.GrayTextBrushKey}' Color='#6B7390'/>

  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='#FFFFFF'/>
    <Setter Property='Background' Value='{StaticResource SsBlue}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsBlue}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='14,7'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                              VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.86'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='b' Property='Background' Value='#1C1E25'/>
              <Setter TargetName='b' Property='BorderBrush' Value='#262830'/>
              <Setter Property='Foreground' Value='#5C627A'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='Background' Value='{StaticResource SsRaised}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
  </Style>

  <Style TargetType='TextBox'>
    <Setter Property='Background' Value='#101114'/>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
    <Setter Property='CaretBrush' Value='#7D8CFF'/>
    <Setter Property='SelectionBrush' Value='#4361EE'/>
    <Setter Property='Padding' Value='6,4'/>
  </Style>
  <Style TargetType='PasswordBox'>
    <Setter Property='Background' Value='#101114'/>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
  </Style>

  <Style TargetType='ListBox'>
    <Setter Property='Background' Value='#101114'/>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
  </Style>
  <Style TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='Padding' Value='8,5'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}' Margin='2,1'>
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#1A1C23'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#1E2A5E'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='SsComboToggle' TargetType='ToggleButton'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToggleButton'>
          <Border Background='#101114' BorderBrush='#262830' BorderThickness='1' CornerRadius='6'>
            <Path HorizontalAlignment='Right' Margin='0,0,10,0' VerticalAlignment='Center'
                  Data='M0,0 L4,4 L8,0' Stroke='#8892B0' StrokeThickness='1.5'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='MinHeight' Value='30'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBox'>
          <Grid>
            <ToggleButton Style='{StaticResource SsComboToggle}' Focusable='False'
                          IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'/>
            <ContentPresenter Margin='10,4,28,4' VerticalAlignment='Center' IsHitTestVisible='False'
                              Content='{TemplateBinding SelectionBoxItem}'
                              ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
            <Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'>
              <Border Background='#141519' BorderBrush='#343744' BorderThickness='1' CornerRadius='6'
                      MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                <ScrollViewer><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='Padding' Value='10,5'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBoxItem'>
          <Border x:Name='b' Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#1E2A5E'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='CheckBox'><Setter Property='Foreground' Value='{StaticResource SsInk}'/></Style>
  <Style TargetType='RadioButton'><Setter Property='Foreground' Value='{StaticResource SsInk}'/></Style>
  <Style TargetType='Label'><Setter Property='Foreground' Value='{StaticResource SsInk}'/></Style>
  <Style TargetType='GroupBox'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
  </Style>
  <Style TargetType='Expander'><Setter Property='Foreground' Value='{StaticResource SsInk}'/></Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#1C1E25'/>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='#343744'/>
  </Style>
  <Style TargetType='Separator'><Setter Property='Background' Value='{StaticResource SsLine}'/></Style>

  <Style TargetType='DataGrid'>
    <Setter Property='Background' Value='#101114'/>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
    <Setter Property='RowBackground' Value='#121317'/>
    <Setter Property='AlternatingRowBackground' Value='#16171C'/>
    <Setter Property='HorizontalGridLinesBrush' Value='#20222A'/>
    <Setter Property='VerticalGridLinesBrush' Value='#20222A'/>
    <Setter Property='GridLinesVisibility' Value='Horizontal'/>
    <Setter Property='HeadersVisibility' Value='Column'/>
  </Style>
  <Style TargetType='DataGridColumnHeader'>
    <Setter Property='Background' Value='#17181D'/>
    <Setter Property='Foreground' Value='#8892B0'/>
    <Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/>
    <Setter Property='FontSize' Value='11'/>
    <Setter Property='Padding' Value='8,6'/>
    <Setter Property='BorderBrush' Value='#262830'/>
    <Setter Property='BorderThickness' Value='0,0,0,1'/>
  </Style>
  <Style TargetType='DataGridCell'>
    <Setter Property='BorderThickness' Value='0'/>
    <Style.Triggers>
      <Trigger Property='IsSelected' Value='True'>
        <Setter Property='Background' Value='#1E2A5E'/>
        <Setter Property='Foreground' Value='#F2F3F5'/>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType='TabControl'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='BorderBrush' Value='{StaticResource SsLine}'/>
  </Style>
  <Style TargetType='TabItem'>
    <Setter Property='Foreground' Value='{StaticResource SsInk}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabItem'>
          <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='0,0,0,2' Padding='12,6' Margin='0,0,4,0'>
            <ContentPresenter ContentSource='Header'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4361EE'/></Trigger>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#1A1C23'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='SsThumb' TargetType='Thumb'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Thumb'>
          <Border x:Name='t' Background='#343744' CornerRadius='4' Margin='2'/>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#4361EE'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Width' Value='10'/>
    <Setter Property='MinWidth' Value='10'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.Thumb><Thumb Style='{StaticResource SsThumb}'/></Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='Height' Value='10'/>
        <Setter Property='MinHeight' Value='10'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
              <Track x:Name='PART_Track' IsDirectionReversed='False'>
                <Track.Thumb><Thumb Style='{StaticResource SsThumb}'/></Track.Thumb>
              </Track>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
</ResourceDictionary>";
    }
}

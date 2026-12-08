using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// The team repo (GitHub, commit 03cc32b and later) styles its AI Spec Assistant pane with its own
    /// "obsidian" SpecSynthTheme API (BgCanvas, CreateCard, CreatePrimaryButton, ...). ver2 has a different
    /// SpecSynthTheme, so this file adds the same names on top of the ver2 brand palette. The team files
    /// (UI/AiAssistantPane.cs, Services/AiBackendClient.cs) can then be copied from GitHub unchanged and
    /// still match the ver2 look: #0A0A0B ground, #4361EE blue, #2EC4B6 pass, #FF5A6E fail, #8892B0 muted.
    /// Only the members the team panes use are provided. Re-check this list when copying newer team files.
    /// </summary>
    public static partial class SpecSynthTheme
    {
        // ---- surfaces
        public static Brush BgCanvas => Ground;
        public static Brush BgSurface => PanelFlat;
        public static Brush BgSurfaceElevated => Raised;
        public static readonly Brush BgInput = Freeze(new SolidColorBrush(Hex("#0F1014")));

        // ---- lines
        public static Brush BorderSubtle => Line;
        public static readonly Brush BorderStrong = Freeze(new SolidColorBrush(Hex("#343846")));

        // ---- accents
        public static Brush AccentCobalt => Blue;
        public static readonly Brush AccentCobaltHover = Freeze(new SolidColorBrush(Hex("#5A75F2")));
        public static Brush AccentPeriwinkle => Accent;

        // ---- text
        public static Brush TextPrimary => Ink;
        public static Brush TextSecondary => Muted;
        public static readonly Brush TextEyebrow = Freeze(new SolidColorBrush(Hex("#6B7390")));

        // ---- PASS / FAIL / CANNOT VERIFY
        public static Brush PassText => Teal;
        public static readonly Brush PassBg = Freeze(new SolidColorBrush(Hex("#0F2A27")));
        public static readonly Brush PassBorder = Freeze(new SolidColorBrush(Hex("#1D4D47")));
        public static Brush FailText => Red;
        public static readonly Brush FailBg = Freeze(new SolidColorBrush(Hex("#2A1216")));
        public static readonly Brush FailBorder = Freeze(new SolidColorBrush(Hex("#5C2430")));
        public static Brush CvText => Amber;
        public static readonly Brush CvBg = Freeze(new SolidColorBrush(Hex("#2A2112")));
        public static readonly Brush CvBorder = Freeze(new SolidColorBrush(Hex("#54401C")));

        // ---- brand header bar: stays black with light text in both themes (exact colours, never swapped)
        private static readonly Brush BrandHeaderBg = Freeze(new LinearGradientBrush(RawHex("#161B33"), RawHex("#101219"), 0));
        private static readonly Brush BrandHeaderInk = Freeze(new SolidColorBrush(RawHex("#F2F3F5")));
        private static readonly Brush BrandHeaderMuted = Freeze(new SolidColorBrush(RawHex("#8892B0")));
        private static readonly Brush BrandHeaderAccent = Freeze(new SolidColorBrush(RawHex("#7D8CFF")));
        private static readonly Brush BrandHeaderRaised = Freeze(new SolidColorBrush(RawHex("#1C1E25")));
        private static readonly Brush BrandHeaderLine = Freeze(new SolidColorBrush(RawHex("#262830")));

        // ---- fonts
        public static FontFamily UiFont => Sans;
        public static FontFamily MonoFont => Mono;

        // ---- building blocks

        /// <summary>Pane header: ver2 logo, "SpecSynth.AI" wordmark, module badge, subtitle and an optional status pill.</summary>
        public static Border CreateBrandHeader(string sectionTitle, string? subtitle = null, TextBlock? liveStatusTarget = null)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = Logo(24);
            logo.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(logo);

            var titles = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var brand = new StackPanel { Orientation = Orientation.Horizontal };
            brand.Children.Add(new TextBlock
            {
                Text = "SpecSynth.AI", FontFamily = Display, FontWeight = FontWeights.SemiBold, FontSize = 15,
                Foreground = BrandHeaderInk, VerticalAlignment = VerticalAlignment.Center
            });
            var badge = Label(sectionTitle, BrandHeaderAccent);
            badge.FontSize = 9.5;
            brand.Children.Add(new Border
            {
                Background = BrandHeaderRaised, BorderBrush = BrandHeaderLine, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = badge
            });
            titles.Children.Add(brand);
            titles.Children.Add(new TextBlock
            {
                Text = subtitle ?? "The AI-Empowered Enterprise Data Engine", Foreground = BrandHeaderMuted, FontSize = 10.5,
                Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(titles, 1);
            row.Children.Add(titles);

            if (liveStatusTarget != null)
            {
                var pill = new Border
                {
                    Background = BgInput, BorderBrush = Line, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 3, 8, 3),
                    VerticalAlignment = VerticalAlignment.Center, Child = liveStatusTarget
                };
                Grid.SetColumn(pill, 2);
                row.Children.Add(pill);
            }

            return new Border
            {
                Background = BrandHeaderBg, BorderBrush = BrandHeaderLine, BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 14, 16, 14), Child = row
            };
        }

        /// <summary>
        /// "Background: LIGHT / DARK" switch for the window look, placed below a pane's title bar. Click to choose
        /// the other look; the choice is saved and applies the next time Revit starts (a note says so until then).
        /// rightInset lines its right edge up with the status pill's text in the title bar above.
        /// </summary>
        public static FrameworkElement CreateThemeSwitch(double rightInset)
        {
            var light = new Run("LIGHT");
            var dark = new Run("DARK");
            var toggle = new TextBlock
            {
                FontFamily = Mono, FontSize = 9.5, Foreground = Muted, Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center, Tag = "ThemeSwitch",
                ToolTip = "Window background: light grey or dark. Click to switch. Applies the next time Revit starts."
            };
            toggle.Inlines.Add(new Run("Background: "));
            toggle.Inlines.Add(light);
            toggle.Inlines.Add(new Run(" / "));
            toggle.Inlines.Add(dark);
            var note = new TextBlock
            {
                FontSize = 9, Foreground = Accent, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0), Text = "restart Revit to apply"
            };

            void Refresh()
            {
                bool saved = SavedLightTheme;
                light.Foreground = saved ? Ink : Muted;
                light.FontWeight = saved ? FontWeights.Bold : FontWeights.Normal;
                dark.Foreground = saved ? Muted : Ink;
                dark.FontWeight = saved ? FontWeights.Normal : FontWeights.Bold;
                note.Visibility = saved == UseLightTheme ? Visibility.Collapsed : Visibility.Visible;
            }

            toggle.MouseLeftButtonUp += (_, _) =>
            {
                if (!SaveThemeChoice(!SavedLightTheme))
                    note.Text = "could not save the choice";
                Refresh();
            };
            Refresh();

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, rightInset, 0)
            };
            stack.Children.Add(note);
            stack.Children.Add(toggle);
            return stack;
        }

        /// <summary>Mono uppercase section label (same as <see cref="Label"/>, with spacing below).</summary>
        public static TextBlock CreateEyebrow(string text)
        {
            var label = Label(text);
            label.FontSize = 10;
            label.Margin = new Thickness(0, 0, 0, 6);
            return label;
        }

        /// <summary>Promo panel card with inner padding.</summary>
        public static Border CreateCard(UIElement child, Thickness? padding = null) => new()
        {
            Child = child, Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = padding ?? new Thickness(12),
            Margin = new Thickness(0, 0, 0, 10)
        };

        public static Button CreatePrimaryButton(string text) => new()
        {
            Content = text, Background = Blue, Foreground = Brushes.White, BorderBrush = AccentCobaltHover,
            BorderThickness = new Thickness(1), FontWeight = FontWeights.SemiBold, FontSize = 12,
            Padding = new Thickness(12, 7, 12, 7), Cursor = System.Windows.Input.Cursors.Hand
        };

        public static Button CreateSecondaryButton(string text) => new()
        {
            Content = text, Background = Raised, Foreground = Ink, BorderBrush = BorderStrong,
            BorderThickness = new Thickness(1), FontWeight = FontWeights.Medium, FontSize = 12,
            Padding = new Thickness(12, 7, 12, 7), Cursor = System.Windows.Input.Cursors.Hand
        };

        /// <summary>Small status badge. statusKind: PASS, FAIL, anything else = CANNOT VERIFY (amber).</summary>
        public static Border CreateStatusPill(string text, string statusKind)
        {
            var (fg, bg, br) = statusKind.ToUpperInvariant() switch
            {
                "PASS" => (PassText, PassBg, PassBorder),
                "FAIL" => (FailText, FailBg, FailBorder),
                _ => (CvText, CvBg, CvBorder)
            };
            return new Border
            {
                Background = bg, BorderBrush = br, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0),
                Child = new TextBlock { Text = text, Foreground = fg, FontFamily = Mono, FontSize = 10, FontWeight = FontWeights.Bold }
            };
        }
    }
}

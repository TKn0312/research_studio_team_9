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
            // 2026-12-14 (user: "for the light mode, let's omit the black title bar"): in the light look the bar is white with
            // dark text (the light palette's card colours); the dark look keeps the exact black bar as before.
            bool light = UseLightTheme;
            // Later the same day (user: "continue the blue/grey gradient background instead of white strip"): in the light look
            // the bar is see-through (no fill, no line), so the window's grey ground and blue glow run under the title.
            Brush hdrBg = light ? Brushes.Transparent : BrandHeaderBg, hdrInk = light ? Ink : BrandHeaderInk, hdrAccent = light ? Accent : BrandHeaderAccent,
                  hdrRaised = light ? Raised : BrandHeaderRaised, hdrLine = light ? Line : BrandHeaderLine;
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = Logo(24);
            logo.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(logo);

            var titles = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var brand = new WrapPanel { Orientation = Orientation.Horizontal };   // 2026-12-09: badge wraps below the name in a narrow pane
            brand.Children.Add(new TextBlock
            {
                Text = "SpecSynth.AI", FontFamily = Display, FontWeight = FontWeights.Bold, FontSize = 17,
                Foreground = hdrInk, VerticalAlignment = VerticalAlignment.Center
            });
            var badge = Label(sectionTitle, hdrAccent);
            badge.FontSize = 10.5;
            badge.FontWeight = FontWeights.Bold;
            brand.Children.Add(new Border
            {
                // 2026-12-14 (user: "no white hatch for 'ASSISTANT'"): light look = no fill, no edge
                Background = light ? Brushes.Transparent : hdrRaised, BorderBrush = hdrLine, BorderThickness = light ? new Thickness(0) : new Thickness(1),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = badge
            });
            titles.Children.Add(brand);
            titles.Children.Add(new TextBlock
            {
                Text = subtitle ?? "The AI-Empowered Enterprise Data Engine", Foreground = hdrInk, FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(titles, 1);
            row.Children.Add(titles);

            if (liveStatusTarget != null)
            {
                var pill = new Border
                {
                    Background = BgInput, BorderBrush = Line, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 3),
                    VerticalAlignment = VerticalAlignment.Center, Child = liveStatusTarget
                };
                Grid.SetColumn(pill, 2);
                row.Children.Add(pill);
            }

            return new Border
            {
                Background = hdrBg, BorderBrush = hdrLine, BorderThickness = light ? new Thickness(0) : new Thickness(0, 0, 0, 1),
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
            // 2026-12-11 later (user): text 10 pt like the "live" badge in the title bar, no check mark: the blue fill shows the choice.
            // 2026-12-11 (user: "enlarge … easier to understand which mode"): two buttons in one pill, the chosen one
            // filled brand blue with white text and a ✓ (was 9.5 pt mono text where only bold showed the choice).
            var label = new TextBlock
            {
                Text = "Background", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            };
            var note = new TextBlock
            {
                FontSize = 10, Foreground = Accent, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0), Text = "restart Revit to apply"
            };

            var lightText = new TextBlock { FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            var darkText = new TextBlock { FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            Border Segment(TextBlock text, CornerRadius radius) => new()
            {
                Child = text, CornerRadius = radius, Padding = new Thickness(10, 3, 10, 3), MinWidth = 52,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            Border light = Segment(lightText, new CornerRadius(7, 0, 0, 7));
            Border dark = Segment(darkText, new CornerRadius(0, 7, 7, 0));
            lightText.HorizontalAlignment = HorizontalAlignment.Center;
            darkText.HorizontalAlignment = HorizontalAlignment.Center;

            void Paint(Border seg, TextBlock text, string name, bool on)
            {
                seg.Background = on ? Blue : Brushes.Transparent;
                text.Text = name;
                text.Foreground = on ? Brushes.White : Muted;
                text.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            }

            void Refresh()
            {
                bool saved = SavedLightTheme;
                Paint(light, lightText, "Light", saved);
                Paint(dark, darkText, "Dark", !saved);
                note.Visibility = saved == UseLightTheme ? Visibility.Collapsed : Visibility.Visible;
            }

            void Choose(bool wantLight)
            {
                if (wantLight == SavedLightTheme) return;
                if (!SaveThemeChoice(wantLight))
                    note.Text = "could not save the choice";
                Refresh();
            }

            // On press, like the pane's links: mouse-up does not always arrive in the Revit dock.
            light.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; Choose(true); };
            dark.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; Choose(false); };
            Refresh();

            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            pair.Children.Add(light);
            pair.Children.Add(dark);
            var toggle = new Border
            {
                Child = pair, BorderBrush = Blue, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                VerticalAlignment = VerticalAlignment.Center, Tag = "ThemeSwitch",
                ToolTip = "Window background: light grey or dark. Click one to choose it. Applies the next time Revit starts."
            };
            var labelled = new StackPanel { Orientation = Orientation.Horizontal };
            labelled.Children.Add(label);
            labelled.Children.Add(toggle);

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, rightInset, 0)
            };
            stack.Children.Add(note);
            stack.Children.Add(labelled);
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

        /// <summary>
        /// Pill button, Apple style (2026-12-11, user: "Check compliance" / "Show all" like Apple's "Learn more" / "Shop iPhone").
        /// filled = solid brand blue, white text; outline = white background, blue border, blue text. New helper: the
        /// existing CreatePrimaryButton / CreateSecondaryButton and the global Button style are unchanged.
        /// </summary>
        public static Button CreatePillButton(string text, bool filled)
        {
            var border = new FrameworkElementFactory(typeof(Border), "b");
            // 2026-12-11 (user): back to the previous shape, a rectangle with rounded corners (8, as the global Button style)
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            // named "c": hover / disabled set the text colour here (TextElement.Foreground), because a trigger setter on the
            // Button's own Foreground loses to the colour set on the Button → the white hover text never showed (user, 2026-12-11)
            var content = new FrameworkElementFactory(typeof(ContentPresenter), "c");
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            // hover (user: "the button should change colour when the cursor is on it, so you know which you are selecting"):
            // filled → clearly lighter blue (#7D8CFF) with a white edge; outline → fills solid blue, text turns white
            var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (filled)
            {
                over.Setters.Add(new Setter(Border.BackgroundProperty, Accent, "b"));
                over.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.White, "b"));
            }
            else
            {
                over.Setters.Add(new Setter(Border.BackgroundProperty, Blue, "b"));
                over.Setters.Add(new Setter(System.Windows.Documents.TextElement.ForegroundProperty, Brushes.White, "c"));
            }
            var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.75, "b"));
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Border.BackgroundProperty, filled ? Hex2("#1C1E25") : Brushes.Transparent, "b"));
            disabled.Setters.Add(new Setter(Border.BorderBrushProperty, Hex2("#262830"), "b"));
            disabled.Setters.Add(new Setter(System.Windows.Documents.TextElement.ForegroundProperty, Hex2("#5C627A"), "c"));
            template.Triggers.Add(over);
            template.Triggers.Add(pressed);
            template.Triggers.Add(disabled);

            return new Button
            {
                Content = text, Template = template,
                // outline (user, 2026-12-11): white background, blue text; on hover blue with white text (trigger above)
                Background = filled ? Blue : Brushes.White,
                Foreground = filled ? Brushes.White : Blue,
                BorderBrush = Blue,
                BorderThickness = new Thickness(1), FontWeight = FontWeights.Medium, FontSize = 12.5,
                Padding = new Thickness(18, 7, 18, 7), Cursor = System.Windows.Input.Cursors.Hand
            };

            static Brush Hex2(string hex) => Freeze(new SolidColorBrush(Hex(hex)));
        }

        /// <summary>
        /// 2026-12-15 (user: "through out the app, Text and hatch color for Pass, cannot verify, fail should be consistent …
        /// should match with the color pallet of 'CANNOT VERIFY' on the top right"): the one look of a status, the same as
        /// the status badge: text colour, fill, edge. statusKind: PASS, FAIL, anything else = CANNOT VERIFY.
        /// </summary>
        public static (Brush Text, Brush Fill, Brush Edge) StatusLook(string statusKind) => statusKind.ToUpperInvariant() switch
        {
            "PASS" => (PassText, PassBg, PassBorder),
            "FAIL" => (FailText, FailBg, FailBorder),
            _ => (CannotVerify, CannotVerifyBg, CannotVerifyBorder)
        };

        /// <summary>The status look for a status colour (Teal = PASS, Red = FAIL, CannotVerify = CANNOT VERIFY); null for any other colour.</summary>
        public static (Brush Text, Brush Fill, Brush Edge)? StatusLookFor(Brush? colour) =>
            colour == Teal ? StatusLook("PASS") : colour == Red ? StatusLook("FAIL") : colour == CannotVerify ? StatusLook("CV") : null;

        /// <summary>Small status badge. statusKind: PASS, FAIL, anything else = CANNOT VERIFY (beige #B8A898 (JPMA J19-70C) since 2026-12-11, was amber).</summary>
        public static Border CreateStatusPill(string text, string statusKind)
        {
            var (fg, bg, br) = StatusLook(statusKind);
            return new Border
            {
                Background = bg, BorderBrush = br, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0),
                Child = new TextBlock { Text = text, Foreground = fg, FontFamily = Mono, FontSize = 10, FontWeight = FontWeights.Bold }
            };
        }
    }
}

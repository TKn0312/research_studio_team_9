using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Centralized visual system for SpecSynth.AI matching the obsidian-and-cobalt
    /// brand identity across all dockable panes and modal dialogs.
    /// </summary>
    public static class SpecSynthTheme
    {
        // Core Palette
        public static readonly Brush BgCanvas = Hex("#080A10");
        public static readonly Brush BgSurface = Hex("#10131C");
        public static readonly Brush BgSurfaceElevated = Hex("#151926");
        public static readonly Brush BgInput = Hex("#0B0E16");

        public static readonly Brush BorderSubtle = Hex("#1F2433");
        public static readonly Brush BorderStrong = Hex("#2E364D");

        public static readonly Brush AccentCobalt = Hex("#3B5BFF");
        public static readonly Brush AccentCobaltHover = Hex("#4F6BF7");
        public static readonly Brush AccentPeriwinkle = Hex("#7C8CFF");

        public static readonly Brush TextPrimary = Hex("#F9FAFB");
        public static readonly Brush TextSecondary = Hex("#9CA3AF");
        public static readonly Brush TextEyebrow = Hex("#6E778B");

        // Semantic Status Colors
        public static readonly Brush PassText = Hex("#10B981");
        public static readonly Brush PassBg = Hex("#0D2B26");
        public static readonly Brush PassBorder = Hex("#1E4E45");

        public static readonly Brush FailText = Hex("#F87171");
        public static readonly Brush FailBg = Hex("#2E1418");
        public static readonly Brush FailBorder = Hex("#5C2229");

        public static readonly Brush CvText = Hex("#FBBF24");
        public static readonly Brush CvBg = Hex("#2A2012");
        public static readonly Brush CvBorder = Hex("#543E1A");

        public static readonly FontFamily UiFont = new FontFamily("Segoe UI, Inter, sans-serif");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas, Cascadia Mono, monospace");

        public static Brush Hex(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }

        public static void StyleWindow(Window window, string title)
        {
            window.Title = title;
            window.Background = BgCanvas;
            window.Foreground = TextPrimary;
            window.FontFamily = UiFont;
        }

        /// <summary>
        /// Draws the isometric wireframe hexagon cube with 6 radial spokes and center node.
        /// </summary>
        public static UIElement CreateHexagonLogo(double size = 28)
        {
            var canvas = new Canvas
            {
                Width = size,
                Height = size,
                VerticalAlignment = VerticalAlignment.Center
            };

            double cx = size / 2.0;
            double cy = size / 2.0;
            double r = size * 0.44;
            var pts = new PointCollection();
            for (int i = 0; i < 6; i++)
            {
                double angle = (Math.PI / 180.0) * (60 * i - 90);
                pts.Add(new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle)));
            }

            var hex = new Polygon
            {
                Points = pts,
                Stroke = AccentCobaltHover,
                StrokeThickness = Math.Max(1.3, size * 0.055),
                Fill = Hex("#121B38")
            };
            canvas.Children.Add(hex);

            for (int i = 0; i < 6; i++)
            {
                canvas.Children.Add(new Line
                {
                    X1 = cx,
                    Y1 = cy,
                    X2 = pts[i].X,
                    Y2 = pts[i].Y,
                    Stroke = AccentCobaltHover,
                    StrokeThickness = Math.Max(0.9, size * 0.038),
                    Opacity = 0.85
                });
            }

            double nodeR = Math.Max(2.2, size * 0.11);
            var centerDot = new Ellipse
            {
                Width = nodeR * 2,
                Height = nodeR * 2,
                Fill = AccentCobaltHover
            };
            Canvas.SetLeft(centerDot, cx - nodeR);
            Canvas.SetTop(centerDot, cy - nodeR);
            canvas.Children.Add(centerDot);

            return canvas;
        }

        public static Border CreateBrandHeader(
            string sectionTitle,
            string? subtitle = null,
            TextBlock? liveStatusTarget = null)
        {
            var header = new Border
            {
                Background = BgSurface,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 14, 16, 14)
            };

            var rootStack = new StackPanel();

            // Top row: Logo + SpecSynth.AI + VER4 badge + Live status pill
            var topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = CreateHexagonLogo(28);
            Grid.SetColumn(logo, 0);
            topRow.Children.Add(logo);

            var titleStack = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var brandRow = new StackPanel { Orientation = Orientation.Horizontal };
            brandRow.Children.Add(new TextBlock
            {
                Text = "SpecSynth.AI",
                Foreground = TextPrimary,
                FontSize = 15,
                FontWeight = FontWeights.Bold
            });
            brandRow.Children.Add(new Border
            {
                Background = BgSurfaceElevated,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(7, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = sectionTitle.ToUpperInvariant(),
                    Foreground = AccentPeriwinkle,
                    FontFamily = MonoFont,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold
                }
            });
            titleStack.Children.Add(brandRow);

            titleStack.Children.Add(new TextBlock
            {
                Text = subtitle ?? "The AI-Empowered Enterprise Data Engine",
                Foreground = TextEyebrow,
                FontSize = 10.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(titleStack, 1);
            topRow.Children.Add(titleStack);

            if (liveStatusTarget != null)
            {
                var statusPill = new Border
                {
                    Background = BgInput,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(8, 3, 8, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = liveStatusTarget
                };
                Grid.SetColumn(statusPill, 2);
                topRow.Children.Add(statusPill);
            }

            rootStack.Children.Add(topRow);
            header.Child = rootStack;
            return header;
        }

        public static TextBlock CreateEyebrow(string text)
        {
            return new TextBlock
            {
                Text = text.ToUpperInvariant(),
                Foreground = TextEyebrow,
                FontFamily = MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        public static Border CreateCard(UIElement child, Thickness? padding = null)
        {
            return new Border
            {
                Background = BgSurface,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = padding ?? new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                Child = child
            };
        }

        public static Button CreatePrimaryButton(string text)
        {
            return new Button
            {
                Content = text,
                Background = AccentCobalt,
                Foreground = Brushes.White,
                BorderBrush = AccentCobaltHover,
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Padding = new Thickness(12, 7, 12, 7),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        public static Button CreateSecondaryButton(string text)
        {
            return new Button
            {
                Content = text,
                Background = BgSurfaceElevated,
                Foreground = TextPrimary,
                BorderBrush = BorderStrong,
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.Medium,
                FontSize = 12,
                Padding = new Thickness(12, 7, 12, 7),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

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
                Background = bg,
                BorderBrush = br,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Child = new TextBlock
                {
                    Text = text,
                    Foreground = fg,
                    FontFamily = MonoFont,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold
                }
            };
        }
    }
}

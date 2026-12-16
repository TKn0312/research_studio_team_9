using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>Material groups used to colour layers. Colours are muted so the drawing sits on the dark brand ground.</summary>
    public enum MaterialKind { Insulation, Board, Masonry, Concrete, Timber, Render, Membrane, Metal, Cavity, Glass, Other }

    public static class LayerVisuals
    {
        public static MaterialKind Classify(AssemblyLayer l)
        {
            string t = (l.Material + " " + l.Product + " " + l.Role).ToLowerInvariant();
            bool Has(params string[] w) => w.Any(t.Contains);
            if (Has("air gap", "air cavity", "air layer", "ventilated cavity", "unventilated")) return MaterialKind.Cavity;
            if (Has("wool", "insulat", "pir", "pur ", "polyiso", "eps", "xps", "polystyrene", "cork", "mineral fib", "rockwool", "phenolic", "aerogel", "wood fibre", "woodfibre", "cellulose", "hemp")) return MaterialKind.Insulation;
            if (Has("membrane", "vapour", "vapor", "breather", "foil", "barrier", "sheathing paper", "film")) return MaterialKind.Membrane;
            if (Has("render", "plaster", "stucco", "skim")) return MaterialKind.Render;
            if (Has("gypsum", "plasterboard", "drywall", "board", "lining", "cement particle", "fibre cement", "fiber cement")) return MaterialKind.Board;
            if (Has("brick", "block", "masonry", "cmu", "ceramic", "clay", "stone", "calcium silicate", "aac", "aerated")) return MaterialKind.Masonry;
            if (Has("concrete", "screed", "mortar")) return MaterialKind.Concrete;
            if (Has("timber", "wood", "clt", "osb", "plywood", "lvl", "glulam")) return MaterialKind.Timber;
            if (Has("steel", "metal", "stud", "alumin", "zinc", "copper", "sheet")) return MaterialKind.Metal;
            if (Has("glass", "glazing")) return MaterialKind.Glass;
            if (Has("cavity")) return MaterialKind.Cavity;
            return MaterialKind.Other;
        }

        public static string Name(MaterialKind k) => k switch
        {
            MaterialKind.Insulation => "Insulation",
            MaterialKind.Board => "Board / lining",
            MaterialKind.Masonry => "Masonry",
            MaterialKind.Concrete => "Concrete",
            MaterialKind.Timber => "Timber",
            MaterialKind.Render => "Render / plaster",
            MaterialKind.Membrane => "Membrane",
            MaterialKind.Metal => "Metal",
            MaterialKind.Cavity => "Air cavity",
            MaterialKind.Glass => "Glass",
            _ => "Other"
        };

        public static Color ColourOf(MaterialKind k) => k switch
        {
            MaterialKind.Insulation => SpecSynthTheme.AmberColor,
            MaterialKind.Board => SpecSynthTheme.Hex("#D5D9E3"),
            MaterialKind.Masonry => SpecSynthTheme.Hex("#9C7B6B"),
            MaterialKind.Concrete => SpecSynthTheme.Hex("#6E7488"),
            MaterialKind.Timber => SpecSynthTheme.Hex("#B08A60"),
            MaterialKind.Render => SpecSynthTheme.Hex("#B9BFCE"),
            MaterialKind.Membrane => SpecSynthTheme.AccentColor,
            MaterialKind.Metal => SpecSynthTheme.Hex("#56607A"),
            MaterialKind.Cavity => SpecSynthTheme.Hex("#1C1E25"),
            MaterialKind.Glass => SpecSynthTheme.TealColor,
            _ => SpecSynthTheme.Hex("#4A4F60")
        };

        /// <summary>Fill for a layer band: flat colour, with hatching for insulation and masonry (like a drawn section).</summary>
        public static Brush Fill(MaterialKind k)
        {
            Color c = ColourOf(k);
            if (k != MaterialKind.Insulation && k != MaterialKind.Masonry) return Freeze(new SolidColorBrush(c));

            var tile = new DrawingGroup();
            tile.Children.Add(new GeometryDrawing(new SolidColorBrush(c), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 1);
            Geometry g = k == MaterialKind.Insulation
                ? Geometry.Parse("M0,6 Q2,2 4,6 T8,6")          // soft wave = insulation
                : Geometry.Parse("M0,8 L8,0");                  // diagonal = masonry
            tile.Children.Add(new GeometryDrawing(null, pen, g));
            return Freeze(new DrawingBrush(tile)
            {
                TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute
            });
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }

        private static List<(AssemblyLayer Layer, double Share)> Shares(AssemblyDetail d)
        {
            var layers = d.Layers.Where(l => (l.ThicknessMm ?? 0) > 0).ToList();
            double total = layers.Sum(l => l.ThicknessMm!.Value);
            if (total <= 0) return new();
            // Very thin layers (membranes, 1 mm) still get a visible sliver.
            return layers.Select(l => (l, Math.Max(l.ThicknessMm!.Value / total, 0.025))).ToList();
        }

        /// <summary>Small square thumbnail: vertical bands, outside on the left.</summary>
        public static FrameworkElement Thumbnail(AssemblyDetail? d, double size = 42)
        {
            var frame = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                BorderBrush = SpecSynthTheme.BorderStrong, BorderThickness = new Thickness(1),
                Background = SpecSynthTheme.Raised
            };
            if (d == null || d.Layers.Count == 0)
            {
                frame.Child = new TextBlock
                {
                    Text = "…", Foreground = SpecSynthTheme.Muted, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                return frame;
            }
            var grid = new Grid();
            foreach (var (layer, share) in Shares(d))
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
                var band = new Rectangle { Fill = Fill(Classify(layer)) };
                Grid.SetColumn(band, grid.ColumnDefinitions.Count - 1);
                grid.Children.Add(band);
            }
            frame.Child = grid;
            return frame;
        }

        /// <summary>Wall section (cut in plan): one band per layer, width proportional to thickness, numbered.</summary>
        /// <param name="readable">2026-12-12 (user, stage 2: "make the numbers on the wall image more visible … remove [◂ layer 1 / layer N ▸]"):
        /// each number in a dark round badge with white bold text (readable on every material colour, light and dark theme),
        /// and no "◂ layer 1 / layer N ▸" line under the drawing. Default false = the drawing as before for every other caller.</param>
        public static FrameworkElement Section(AssemblyDetail d, double height = 96, bool readable = false)
        {
            var grid = new Grid { Height = height };
            foreach (var (layer, share) in Shares(d))
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
                MaterialKind kind = Classify(layer);
                string num = layer.Index.ToString(CultureInfo.InvariantCulture);
                UIElement label = readable
                    ? NumberBadge(layer.Index)
                    : new TextBlock
                    {
                        Text = num, FontFamily = SpecSynthTheme.Mono,
                        FontSize = 9.5, FontWeight = FontWeights.Bold,
                        Foreground = kind is MaterialKind.Board or MaterialKind.Insulation or MaterialKind.Render or MaterialKind.Glass
                            ? new SolidColorBrush(Color.FromRgb(20, 21, 25)) : SpecSynthTheme.Ink,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 4)
                    };
                var band = new Border
                {
                    Background = Fill(kind),
                    BorderBrush = kind == MaterialKind.Cavity ? SpecSynthTheme.BorderStrong : SpecSynthTheme.Ground,
                    BorderThickness = new Thickness(0.5, 0, 0.5, 0),
                    ToolTip = $"{layer.Index}. {layer.Material} – {Mm(layer.ThicknessMm)}",
                    Child = label
                };
                Grid.SetColumn(band, grid.ColumnDefinitions.Count - 1);
                grid.Children.Add(band);
            }

            var box = new StackPanel();
            box.Children.Add(new Border
            {
                Child = grid, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                BorderBrush = SpecSynthTheme.BorderStrong, BorderThickness = new Thickness(1)
            });
            if (readable) return box;
            var sides = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            sides.Children.Add(Tiny("◂ layer 1"));
            var right = Tiny($"layer {d.Layers.Count} ▸");
            right.HorizontalAlignment = HorizontalAlignment.Right;
            sides.Children.Add(right);
            box.Children.Add(sides);
            return box;
        }

        /// <summary>The layer number in a dark circle, white bold (the readable drawing's label; 2026-12-14 also the lists).</summary>
        /// <param name="inList">a list row: in the dark look the circle is mid grey, so it shows on the dark rows.</param>
        public static Border NumberBadge(int index, bool inList = false) => new()
        {
            Background = inList && !SpecSynthTheme.UseLightTheme ? new SolidColorBrush(Color.FromRgb(0x4A, 0x4F, 0x63)) : new SolidColorBrush(Color.FromArgb(225, 10, 10, 11)), CornerRadius = new CornerRadius(9),
            MinWidth = 18, Height = 18, Padding = new Thickness(4, 0, 4, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = index.ToString(CultureInfo.InvariantCulture), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };

        /// <summary>
        /// Row marker of a layer list. 2026-12-14 (user: "for the list of materials, remove square colors. Use the same number
        /// style, number in circle"): the layer number in a circle (<see cref="NumberBadge"/>), with the material kind as tooltip.
        /// Before: a 12 px square in the material colour.
        /// </summary>
        public static FrameworkElement Swatch(AssemblyLayer l)
        {
            var b = NumberBadge(l.Index, inList: true);
            b.ToolTip = Name(Classify(l));
            return b;
        }

        public static string Mm(double? v) => v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) + " mm" : "– mm";

        public static TextBlock Tiny(string text, Brush? colour = null) => new()
        {
            Text = text, FontFamily = SpecSynthTheme.Mono, FontSize = 9.5, Foreground = colour ?? SpecSynthTheme.TextEyebrow
        };
    }

    /// <summary>
    /// "Explore patterns" map: catalogue clusters as bubbles at their median thickness (x) and median U-value (y),
    /// the current results as dots, the query limits as dashed lines. Real values only (no PCA coordinates exist).
    /// </summary>
    public class ClusterMap : Canvas
    {
        public sealed record Point2(string Id, string Label, double ThicknessMm, double U, int? ClusterId);

        private List<CatalogueCluster> _clusters = new();
        private List<Point2> _points = new();
        private HashSet<int> _hitClusters = new();
        private string? _selectedId;
        private double? _maxThickness, _maxU;

        public event Action<string>? PointClicked;

        public ClusterMap()
        {
            Height = 220;
            ClipToBounds = true;
            Background = Brushes.Transparent;
            SizeChanged += (_, _) => Redraw();
        }

        public void SetData(List<CatalogueCluster> clusters, List<Point2> points, double? maxThicknessMm, double? maxU, string? selectedId)
        {
            _clusters = clusters;
            _points = points;
            _hitClusters = points.Where(p => p.ClusterId.HasValue).Select(p => p.ClusterId!.Value).ToHashSet();
            _maxThickness = maxThicknessMm;
            _maxU = maxU;
            _selectedId = selectedId;
            Redraw();
        }

        private void Redraw()
        {
            Children.Clear();
            double w = ActualWidth, h = ActualHeight;
            if (w < 80 || h < 80) return;

            const double left = 34, bottom = 26, top = 8, right = 8;
            var xs = _clusters.Where(c => c.MedianThicknessMm.HasValue).Select(c => c.MedianThicknessMm!.Value)
                .Concat(_points.Select(p => p.ThicknessMm)).Concat(_maxThickness.HasValue ? new[] { _maxThickness.Value } : Array.Empty<double>()).ToList();
            var ys = _clusters.Where(c => c.MedianU.HasValue).Select(c => c.MedianU!.Value)
                .Concat(_points.Select(p => p.U)).Concat(_maxU.HasValue ? new[] { _maxU.Value } : Array.Empty<double>()).ToList();
            if (xs.Count == 0 || ys.Count == 0)
            {
                Add(new TextBlock { Text = "No data to plot yet.", Foreground = SpecSynthTheme.Muted, FontSize = 11 }, left, top);
                return;
            }
            double xMax = Nice(xs.Max() * 1.1), yMax = Nice(ys.Max() * 1.15);
            double X(double v) => left + v / xMax * (w - left - right);
            double Y(double v) => h - bottom - v / yMax * (h - bottom - top);

            // axes + 3 gridlines each way
            for (int i = 0; i <= 3; i++)
            {
                double gx = xMax * i / 3, gy = yMax * i / 3;
                Children.Add(new Line { X1 = X(gx), X2 = X(gx), Y1 = top, Y2 = h - bottom, Stroke = SpecSynthTheme.Line, StrokeThickness = 1 });
                Children.Add(new Line { X1 = left, X2 = w - right, Y1 = Y(gy), Y2 = Y(gy), Stroke = SpecSynthTheme.Line, StrokeThickness = 1 });
                Add(LayerVisuals.Tiny(gx.ToString("0", CultureInfo.InvariantCulture)), X(gx) - 8, h - bottom + 3);
                Add(LayerVisuals.Tiny(gy.ToString("0.0#", CultureInfo.InvariantCulture)), 2, Y(gy) - 7);
            }
            Add(LayerVisuals.Tiny("thickness mm →"), w - right - 84, h - 12);
            Add(LayerVisuals.Tiny("U W/m²K"), left + 3, top);

            // query limits: dashed, the allowed zone is bottom-left
            if (_maxThickness.HasValue)
                Children.Add(new Line
                {
                    X1 = X(_maxThickness.Value), X2 = X(_maxThickness.Value), Y1 = top, Y2 = h - bottom,
                    Stroke = SpecSynthTheme.Teal, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 },
                    ToolTip = $"Query limit: max {_maxThickness.Value:0.#} mm"
                });
            if (_maxU.HasValue)
                Children.Add(new Line
                {
                    X1 = left, X2 = w - right, Y1 = Y(_maxU.Value), Y2 = Y(_maxU.Value),
                    Stroke = SpecSynthTheme.Teal, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 },
                    ToolTip = $"Query limit: max U {_maxU.Value:0.###} W/m²K"
                });

            // clusters
            int maxCount = Math.Max(1, _clusters.Select(c => c.Count).DefaultIfEmpty(1).Max());
            foreach (CatalogueCluster c in _clusters.Where(c => c.MedianThicknessMm.HasValue && c.MedianU.HasValue))
            {
                double r = 7 + 17 * Math.Sqrt((double)c.Count / maxCount);
                bool hit = _hitClusters.Contains(c.Id);
                var e = new Ellipse
                {
                    Width = 2 * r, Height = 2 * r,
                    Fill = new SolidColorBrush(Color.FromArgb(hit ? (byte)60 : (byte)28, SpecSynthTheme.BlueColor.R, SpecSynthTheme.BlueColor.G, SpecSynthTheme.BlueColor.B)),
                    Stroke = hit ? SpecSynthTheme.Blue : SpecSynthTheme.BorderStrong, StrokeThickness = hit ? 1.5 : 1,
                    ToolTip = $"Cluster {c.Id} · {c.Label}\n{c.Count} assemblies · median {c.MedianThicknessMm:0} mm · median U {c.MedianU:0.###} W/m²K\n{c.Description}"
                };
                Add(e, X(c.MedianThicknessMm!.Value) - r, Y(c.MedianU!.Value) - r);
            }

            // result assemblies
            foreach (Point2 p in _points)
            {
                bool sel = p.Id == _selectedId;
                double r = sel ? 6 : 4;
                var dot = new Ellipse
                {
                    Width = 2 * r, Height = 2 * r, Fill = sel ? SpecSynthTheme.Ink : SpecSynthTheme.Teal,
                    Stroke = sel ? SpecSynthTheme.Blue : SpecSynthTheme.Ground, StrokeThickness = sel ? 2 : 1,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{p.Label}\n{p.ThicknessMm:0.#} mm · U {p.U:0.###} W/m²K\nClick to open"
                };
                string id = p.Id;
                dot.MouseLeftButtonUp += (_, _) => PointClicked?.Invoke(id);
                Add(dot, X(p.ThicknessMm) - r, Y(p.U) - r);
            }
        }

        private void Add(UIElement e, double x, double y)
        {
            SetLeft(e, x);
            SetTop(e, y);
            Children.Add(e);
        }

        private static double Nice(double v)
        {
            if (v <= 0) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 })
                if (m * p >= v) return m * p;
            return 10 * p;
        }
    }
}

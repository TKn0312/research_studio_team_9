using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>One optimiser option on the trade-off chart.</summary>
    public readonly record struct ChartPoint(int Index, double X, double Y, Brush Fill, string Tip);

    /// <summary>
    /// The optimiser's trade-off chart (Pareto front): every option as a dot, the current wall as a hollow diamond
    /// ("now"), and the question's limits as dashed lines, so "which options are good enough" is visible at a glance.
    /// Lower-left is better on both axes. Click a dot to open that option.
    /// </summary>
    public class OptimiseChart : FrameworkElement
    {
        private List<ChartPoint> _points = new();
        private (double X, double Y)? _now;
        private double? _nowXOnly;   // 2026-12-13: your wall's thickness when it has no U-value (drawn as a red line)
        private double? _xLimit, _yLimit;
        private string _xLabel = "", _yLabel = "";
        private int? _selected;
        private double _x0, _x1, _y0, _y1;
        private readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };
        private int? _hover;

        private const double Left = 40, Right = 10, Top = 10, Bottom = 30;

        public event Action<int>? PointClicked;

        /// <summary>Label of the dashed max-thickness line (default "max N"); e.g. "max 350 mm · default (no rule)".</summary>
        public string? XLimitLabel { get; set; }

        /// <summary>2026-12-13 (user: "hatch with green color to show 'pass' zone … nice and soft"): the area inside every
        /// limit (thinner than max wall and below max U) gets a faint green hatch. On by default; no limits = no zone.</summary>
        public bool ShowPassZone { get; set; } = true;

        public static readonly Color PassZoneColour = Color.FromRgb(0x5A, 0xC7, 0x7A);
        private static readonly Brush PassFill = Freeze(new SolidColorBrush(Color.FromArgb(0x16, 0x5A, 0xC7, 0x7A)));
        private static readonly Brush PassHatch = MakeHatch();

        private static Brush MakeHatch()
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x5A, 0xC7, 0x7A)), 1);
            var g = new GeometryGroup();
            g.Children.Add(new LineGeometry(new Point(0, 8), new Point(8, 0)));
            g.Children.Add(new LineGeometry(new Point(-1, 1), new Point(1, -1)));
            g.Children.Add(new LineGeometry(new Point(7, 9), new Point(9, 7)));
            var b = new DrawingBrush(new GeometryDrawing(null, pen, g))
            {
                TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 8, 8), ViewboxUnits = BrushMappingMode.Absolute
            };
            return Freeze(b);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }

        /// <summary>A small swatch of the pass-zone hatch, for legends.</summary>
        public static UIElement PassZoneSwatch() => new Border
        {
            Width = 12, Height = 9, Background = PassHatch, BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0x5A, 0xC7, 0x7A)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center
        };

        public OptimiseChart(double height = 210)
        {
            Height = height;
            _tip.PlacementTarget = this;   // opened by hand only (an owned ToolTip also pops up empty on hover)
            ToolTipService.SetInitialShowDelay(this, 0);
        }

        public void SetData(IEnumerable<ChartPoint> points, (double X, double Y)? now, double? xLimit, double? yLimit,
                            string xLabel, string yLabel, int? selected, double? nowXOnly = null)
        {
            _points = points.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToList();
            _now = now is { } n && double.IsFinite(n.X) && double.IsFinite(n.Y) ? n : null;
            _nowXOnly = _now == null && nowXOnly is double nx && double.IsFinite(nx) && nx > 0 ? nx : null;
            _xLimit = xLimit; _yLimit = yLimit; _xLabel = xLabel; _yLabel = yLabel; _selected = selected;

            var xs = _points.Select(p => p.X).ToList();
            var ys = _points.Select(p => p.Y).ToList();
            if (_now is { } b) { xs.Add(b.X); ys.Add(b.Y); }
            if (_nowXOnly is double bx) xs.Add(bx);
            if (_xLimit is double xl) xs.Add(xl);
            if (_yLimit is double yl) ys.Add(yl);
            if (xs.Count == 0) { xs.Add(0); xs.Add(1); ys.Add(0); ys.Add(1); }
            (_x0, _x1) = Range(xs);
            (_y0, _y1) = Range(ys);
            InvalidateVisual();
        }

        public void Select(int? index) { _selected = index; InvalidateVisual(); }

        /// <summary>2026-12-13 (user: "let users select a couple of them in the graph"): dots on the shortlist, ringed in blue.</summary>
        public HashSet<int> Marked { get; } = new();

        /// <summary>
        /// 2026-12-13 (user: "keep circles for selected ones only"): when set, asked at every redraw whether a dot is
        /// on the shortlist, so a dot removed from the shortlist loses its ring (and the dark focus ring) right away.
        /// Overrides <see cref="Marked"/>.
        /// </summary>
        public Func<int, bool>? IsMarked { get; set; }

        private bool MarkedNow(int i) => IsMarked?.Invoke(i) ?? Marked.Contains(i);

        private static (double, double) Range(List<double> v)
        {
            double lo = v.Min(), hi = v.Max();
            if (hi - lo < 1e-9) { lo -= 1; hi += 1; }
            double pad = (hi - lo) * 0.08;
            return (Math.Max(0, lo - pad), hi + pad);
        }

        private Point ToScreen(double x, double y)
        {
            double w = ActualWidth - Left - Right, h = ActualHeight - Top - Bottom;
            return new Point(Left + (x - _x0) / (_x1 - _x0) * w, Top + (1 - (y - _y0) / (_y1 - _y0)) * h);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(SpecSynthTheme.PanelFlat, new Pen(SpecSynthTheme.Line, 1), new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
            if (ActualWidth < 80 || ActualHeight < 60) return;

            // grid + ticks
            var grid = new Pen(SpecSynthTheme.Line, 1);
            var axis = new Pen(SpecSynthTheme.BorderStrong, 1);
            foreach (double t in Ticks(_x0, _x1))
            {
                Point p = ToScreen(t, _y0);
                dc.DrawLine(grid, new Point(p.X, Top), new Point(p.X, ActualHeight - Bottom));
                Text(dc, Fmt(t), p.X - 10, ActualHeight - Bottom + 3, SpecSynthTheme.TextEyebrow);
            }
            foreach (double t in Ticks(_y0, _y1))
            {
                Point p = ToScreen(_x0, t);
                dc.DrawLine(grid, new Point(Left, p.Y), new Point(ActualWidth - Right, p.Y));
                Text(dc, Fmt(t), 4, p.Y - 6, SpecSynthTheme.TextEyebrow);
            }
            dc.DrawLine(axis, new Point(Left, Top), new Point(Left, ActualHeight - Bottom));
            dc.DrawLine(axis, new Point(Left, ActualHeight - Bottom), new Point(ActualWidth - Right, ActualHeight - Bottom));
            Text(dc, _xLabel + " →", ActualWidth - Right - 6 - Measure(_xLabel + " →"), ActualHeight - 13, SpecSynthTheme.Muted);
            Text(dc, "↑ " + _yLabel, Left + 4, Top - 1, SpecSynthTheme.Muted);

            // pass zone: inside every limit (lower-left of the dashed lines), under the dots
            if (ShowPassZone && (_xLimit != null || _yLimit != null))
            {
                double xr = _xLimit is double xz ? Math.Min(ToScreen(xz, _y0).X, ActualWidth - Right) : ActualWidth - Right;
                double yt = _yLimit is double yz ? Math.Max(ToScreen(_x0, yz).Y, Top) : Top;
                double yb = ActualHeight - Bottom;
                if (xr > Left && yb > yt)
                {
                    var zone = new Rect(Left, yt, xr - Left, yb - yt);
                    dc.DrawRectangle(PassFill, null, zone);
                    dc.DrawRectangle(PassHatch, null, zone);
                }
            }

            // limits from the question
            var dash = new Pen(SpecSynthTheme.Accent, 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
            if (_yLimit is double yl)
            {
                Point p = ToScreen(_x0, yl);
                dc.DrawLine(dash, new Point(Left, p.Y), new Point(ActualWidth - Right, p.Y));
            }
            if (_xLimit is double xl)
            {
                Point p = ToScreen(xl, _y0);
                dc.DrawLine(dash, new Point(p.X, Top), new Point(p.X, ActualHeight - Bottom));
            }

            // options
            var ring = new Pen(SpecSynthTheme.Ground, 1);
            foreach (ChartPoint p in _points)
                dc.DrawEllipse(p.Fill, ring, ToScreen(p.X, p.Y), 4.2, 4.2);

            var markPen = new Pen(SpecSynthTheme.Blue, 2);
            foreach (ChartPoint mp in _points.Where(p => MarkedNow(p.Index)))
                dc.DrawEllipse(null, markPen, ToScreen(mp.X, mp.Y), 7, 7);

            if (_selected is int s && (IsMarked == null || IsMarked(s)) && _points.FirstOrDefault(p => p.Index == s) is { Fill: not null } sp)
            {
                Point c = ToScreen(sp.X, sp.Y);
                dc.DrawEllipse(null, new Pen(SpecSynthTheme.Ink, 2), c, 8, 8);
            }

            // limit labels on a dark backing, drawn over the dots so they stay readable
            if (_yLimit is double yl2)
            {
                Point p = ToScreen(_x0, yl2);
                // 2026-12-13 (user: "move 'your max U 0.3' to the right above the dashed line"): clear of the dots
                string sy = "your max U " + Fmt(yl2);
                Label(dc, sy, ActualWidth - Right - 4 - Measure(sy), Math.Max(Top, p.Y - 14), SpecSynthTheme.Accent);
            }
            if (_xLimit is double xl2)
            {
                Point p = ToScreen(xl2, _y0);
                string s2 = XLimitLabel ?? "max " + Fmt(xl2);
                // 2026-12-13 (user: "Move the text to the right"): right of the dashed line, left of it only if no room
                double sx = p.X + 5 + Measure(s2) < ActualWidth - Right ? p.X + 5 : Math.Max(Left + 2, p.X - 5 - Measure(s2));
                Label(dc, s2, sx, Top + 12, SpecSynthTheme.Accent);
            }

            // 2026-12-13 (user: "Identify where the selected wall in revit sits in the graph. It could be red and say
            // your wall"): the wall picked in Revit, red. Without a U-value it has no height, so a red line at its thickness.
            if (_nowXOnly is double nx2)
            {
                Point p = ToScreen(nx2, _y0);
                dc.DrawLine(new Pen(SpecSynthTheme.Red, 2) { DashStyle = new DashStyle(new double[] { 2, 2 }, 0) }, new Point(p.X, Top), new Point(p.X, ActualHeight - Bottom));
                // 2026-12-15 (user: "220mm thickness but in the graph 'your wall' dashed line shows differently"): the line has
                // no tick of its own, so its thickness is written on it (right of the line, left if no room)
                string sw = "your wall " + Fmt(nx2) + " mm";
                double wx = p.X + 5 + Measure(sw) < ActualWidth - Right ? p.X + 5 : Math.Max(Left + 2, p.X - 5 - Measure(sw));
                Label(dc, sw, wx, ActualHeight - Bottom - 18, SpecSynthTheme.Red);
            }

            // the wall as it is now
            if (_now is { } now)
            {
                Point c = ToScreen(now.X, now.Y);
                var g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(c.X, c.Y - 7), true, true);
                    ctx.LineTo(new Point(c.X + 7, c.Y), true, false);
                    ctx.LineTo(new Point(c.X, c.Y + 7), true, false);
                    ctx.LineTo(new Point(c.X - 7, c.Y), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(SpecSynthTheme.Red, new Pen(SpecSynthTheme.Ink, 1.6), g);
                // 2026-12-13 (user: "show only red mark in the graph, and remove the text"): no label; the legend says "your wall"
            }
        }

        private static IEnumerable<double> Ticks(double lo, double hi)
        {
            double span = hi - lo, raw = span / 4, mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double step = new[] { 1, 2, 2.5, 5, 10 }.Select(m => m * mag).First(s => s >= raw);
            for (double t = Math.Ceiling(lo / step) * step; t <= hi + 1e-9; t += step) yield return t;
        }

        private static string Fmt(double v) => Math.Abs(v) >= 10
            ? v.ToString("0", CultureInfo.InvariantCulture)
            : v.ToString("0.##", CultureInfo.InvariantCulture);

        private FormattedText Ft(string s, Brush b) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(SpecSynthTheme.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 9.5, b,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        private double Measure(string s) => Ft(s, SpecSynthTheme.Muted).Width;
        private void Text(DrawingContext dc, string s, double x, double y, Brush b) => dc.DrawText(Ft(s, b), new Point(x, y));

        /// <summary>Label drawn over the dots so they don't hide it. 2026-12-13 (user: "Remove black hatch"): no dark backing box.</summary>
        private void Label(DrawingContext dc, string s, double x, double y, Brush b) => dc.DrawText(Ft(s, b), new Point(x, y));

        private ChartPoint? Nearest(Point m)
        {
            ChartPoint? best = null;
            double bestD = 100; // within 10 px
            foreach (ChartPoint p in _points)
            {
                double d = (ToScreen(p.X, p.Y) - m).LengthSquared;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ChartPoint? p = Nearest(e.GetPosition(this));
            Cursor = p != null ? Cursors.Hand : Cursors.Arrow;
            if (p?.Index == _hover) return;
            _hover = p?.Index;
            if (p is not ChartPoint q) { _tip.IsOpen = false; return; }
            _tip.Content = q.Tip + "\nClick the dot to select it";
            _tip.IsOpen = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = null;
            _tip.IsOpen = false;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (Nearest(e.GetPosition(this)) is ChartPoint p) PointClicked?.Invoke(p.Index);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            InvalidateVisual();
        }
    }
}

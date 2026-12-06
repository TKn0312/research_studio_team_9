using SpecSynthAI.Services;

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
    /// <summary>
    /// The team's clustering, drawn like the poster's step 4: every catalogue wall (4,984) as a dot on the 2-D PCA map,
    /// coloured by its K-Means cluster. Your search results are bigger dots, the opened wall is ringed.
    /// One OnRender pass (fast for ~5,000 dots); hover shows the nearest wall, clicking a result opens it.
    /// </summary>
    public class ClusterScatter : FrameworkElement
    {
        /// <summary>Categorical cluster colours. Teal and red are kept for PASS / FAIL, so they are not used here.</summary>
        public static readonly Color[] Palette =
        {
            SpecSynthTheme.Hex("#4361EE"), SpecSynthTheme.Hex("#8FB3FF"), SpecSynthTheme.Hex("#7D8CFF"),
            SpecSynthTheme.Hex("#B084F5"), SpecSynthTheme.Hex("#E879C5"), SpecSynthTheme.Hex("#FFB547"),
            SpecSynthTheme.Hex("#6FA8DC"), SpecSynthTheme.Hex("#D9C27A"), SpecSynthTheme.Hex("#A0A8C0")
        };

        public static Color ColourOf(int clusterId) => Palette[((clusterId % Palette.Length) + Palette.Length) % Palette.Length];

        private ClusterMapData? _data;
        private HashSet<string> _results = new();
        private Dictionary<string, string> _names = new();
        private string? _selected;
        private int? _focus;
        private readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };
        private string? _hoverId;

        private const double Pad = 10, AxisBottom = 18, AxisLeft = 18;
        private double _xMin, _xMax, _yMin, _yMax;

        public event Action<string>? ResultClicked;

        /// <summary>Optional short code for a group in the hover text (v3.1: "R0" / "W2", same as the legend). Null: "Cluster N" (team map).</summary>
        public Func<int, string>? ClusterCodeFor { get; set; }

        public ClusterScatter(double height = 240)
        {
            Height = height;
            _tip.PlacementTarget = this;   // opened by hand only (an owned ToolTip also pops up empty on hover)
            ToolTipService.SetInitialShowDelay(this, 0);
            Cursor = Cursors.Cross;
        }

        public void SetData(ClusterMapData data, IEnumerable<string> resultIds, Dictionary<string, string> names, string? selectedId)
        {
            _data = data;
            _results = resultIds.ToHashSet();
            _names = names;
            _selected = selectedId;
            _xMin = data.Points.Min(p => p.Pca1); _xMax = data.Points.Max(p => p.Pca1);
            _yMin = data.Points.Min(p => p.Pca2); _yMax = data.Points.Max(p => p.Pca2);
            double dx = (_xMax - _xMin) * 0.04, dy = (_yMax - _yMin) * 0.06;
            _xMin -= dx; _xMax += dx; _yMin -= dy; _yMax += dy;
            InvalidateVisual();
        }

        /// <summary>Show one cluster strongly and fade the others (null = all).</summary>
        public void Focus(int? clusterId)
        {
            _focus = clusterId;
            InvalidateVisual();
        }

        private Point ToScreen(ClusterPoint p)
        {
            double w = ActualWidth - AxisLeft - Pad, h = ActualHeight - AxisBottom - Pad;
            return new Point(AxisLeft + (p.Pca1 - _xMin) / (_xMax - _xMin) * w,
                             Pad + (1 - (p.Pca2 - _yMin) / (_yMax - _yMin)) * h);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
            dc.DrawRoundedRectangle(SpecSynthTheme.PanelFlat, new Pen(SpecSynthTheme.Line, 1), bounds, 8, 8);
            if (_data == null || ActualWidth < 60) return;

            // axes (PCA axes have no unit: they summarise thickness, layers, insulation, U, R and mass)
            var axisPen = new Pen(SpecSynthTheme.BorderStrong, 1);
            dc.DrawLine(axisPen, new Point(AxisLeft, Pad), new Point(AxisLeft, ActualHeight - AxisBottom));
            dc.DrawLine(axisPen, new Point(AxisLeft, ActualHeight - AxisBottom), new Point(ActualWidth - Pad, ActualHeight - AxisBottom));
            string axis = _data?.Axis ?? "PCA";
            Text(dc, axis + " 1 →", ActualWidth - Pad - 44 - (axis.Length - 3) * 6.5, ActualHeight - AxisBottom + 3);
            var rot = new RotateTransform(-90, 4, ActualHeight / 2);
            dc.PushTransform(rot);
            Text(dc, axis + " 2 →", 4 - 20, ActualHeight / 2 - 2);
            dc.Pop();

            // all catalogue walls
            var brushes = Palette.Select(c => Frozen(Color.FromArgb(120, c.R, c.G, c.B))).ToArray();
            var faded = Palette.Select(c => Frozen(Color.FromArgb(28, c.R, c.G, c.B))).ToArray();
            foreach (ClusterPoint p in _data.Points)
            {
                if (_results.Contains(p.Id)) continue;
                int k = ((p.ClusterId % Palette.Length) + Palette.Length) % Palette.Length;
                Brush b = _focus == null || _focus == p.ClusterId ? brushes[k] : faded[k];
                dc.DrawEllipse(b, null, ToScreen(p), 1.7, 1.7);
            }

            // your results on top
            var outline = new Pen(SpecSynthTheme.Ink, 1.2);
            foreach (ClusterPoint p in _data.Points.Where(p => _results.Contains(p.Id)))
                dc.DrawEllipse(Frozen(ColourOf(p.ClusterId)), outline, ToScreen(p), 4.5, 4.5);

            // the opened wall
            ClusterPoint? sel = _data.Points.FirstOrDefault(p => p.Id == _selected);
            if (sel is ClusterPoint s && s.Id != null)
            {
                Point c = ToScreen(s);
                dc.DrawEllipse(null, new Pen(SpecSynthTheme.Ink, 2), c, 9, 9);
                dc.DrawEllipse(null, new Pen(SpecSynthTheme.Blue, 1.5), c, 12, 12);
            }
        }

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void Text(DrawingContext dc, string s, double x, double y)
        {
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(SpecSynthTheme.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 9.5,
                SpecSynthTheme.TextEyebrow, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, new Point(x, y));
        }

        private ClusterPoint? Nearest(Point m, out bool isResult)
        {
            isResult = false;
            if (_data == null) return null;
            ClusterPoint? best = null;
            double bestD = 81; // results: within 9 px
            foreach (ClusterPoint p in _data.Points.Where(p => _results.Contains(p.Id)))
            {
                double d = (ToScreen(p) - m).LengthSquared;
                if (d < bestD) { bestD = d; best = p; isResult = true; }
            }
            if (best != null) return best;
            bestD = 25; // other walls: within 5 px
            foreach (ClusterPoint p in _data.Points)
            {
                double d = (ToScreen(p) - m).LengthSquared;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ClusterPoint? p = Nearest(e.GetPosition(this), out bool isResult);
            Cursor = isResult ? Cursors.Hand : Cursors.Cross;
            if (p?.Id == _hoverId) return;
            _hoverId = p?.Id;
            if (p is not ClusterPoint q || _data == null) { _tip.IsOpen = false; return; }
            string cluster = _data.Clusters.FirstOrDefault(c => c.Id == q.ClusterId)?.Label ?? "";
            _tip.Content = (isResult && _names.TryGetValue(q.Id, out string? n) ? n + "\n" : "") + q.Id +
                           $"\n{ClusterCodeFor?.Invoke(q.ClusterId) ?? $"Cluster {q.ClusterId}"} · {cluster}" + (isResult ? "\nIn your results · click to open" : "");
            _tip.IsOpen = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverId = null;
            _tip.IsOpen = false;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            ClusterPoint? p = Nearest(e.GetPosition(this), out bool isResult);
            if (isResult && p is ClusterPoint q) ResultClicked?.Invoke(q.Id);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            InvalidateVisual();
        }
    }
}

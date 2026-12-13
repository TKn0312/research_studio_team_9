using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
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
    /// <summary>
    /// Optimise step, "Explore live" card: drag the thickness of the chosen layer (or try a generic insulation in it)
    /// and see the U-value, PASS / FAIL against the limit and the wall thickness at once. Same U rule as the optimiser
    /// (Services/LiveDesignExplorer.cs). Carbon and cost are not shown for generic materials: their values are synthetic.
    /// Catalogue mode (2026-12-05): catalogue insulations with λ and an EPD declared per m³ (backend carbon_ver2.py)
    /// also show the carbon of this layer, EPD GWP-total A1-A3 × thickness, with the EPD reference and status.
    /// Nothing in the model is changed. The existing optimiser run below is unchanged.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private bool _expOpen;
        private string _expKey = "";
        private string _expMaterial = LiveDesignExplorer.CurrentId;
        private double _expMm;
        private List<ExplorerMaterial>? _expGeneric;
        private string _expGenericProblem = "";
        private List<EpdInsulation>? _expEpd;
        private string _expEpdProblem = "";
        private bool _expEpdLoading;
        private const string EpdPrefix = "epd:";

        private async void LoadEpdInsulations()
        {
            if (_expEpdLoading || _expEpd != null) return;
            _expEpdLoading = true;
            try { _expEpd = await Ver2BackendClient.GetEpdInsulationsAsync(); _expEpdProblem = ""; }
            catch (Exception ex) { _expEpdProblem = ex.Message; }
            finally { _expEpdLoading = false; }
            if (_current == Step.Optimise) RenderOptimise();
        }

        private UIElement ExplorerCard()
        {
            var body = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var exp = new Expander
            {
                Header = new TextBlock { Text = "Explore live: drag a thickness, see the U-value", Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold },
                Content = body, IsExpanded = _expOpen, Foreground = SpecSynthTheme.Muted
            };
            // opening the card by hand doesn't redraw it, so start the EPD list load here (it redraws when done)
            exp.Expanded += (_, _) => { _expOpen = true; if (_expEpd == null) LoadEpdInsulations(); };
            exp.Collapsed += (_, _) => _expOpen = false;

            if (_optWall == null || _optLayer is not int order) { body.Children.Add(Note("Pick a wall and a layer first.", SpecSynthTheme.Muted)); return Panel(exp); }
            BaselineAssemblyLayer? layer = _optWall.Layers.FirstOrDefault(l => l.LayerOrder == order);
            if (layer == null) return Panel(exp);

            // reset when the wall or the layer changes
            if (_expGeneric == null)
                _expGeneric = LiveDesignExplorer.LoadGeneric(
                    LiveDesignExplorer.GenericCataloguePath(SpecSynthSettings.Current.ResearchProjectRoot), out _expGenericProblem);

            // 2026-12-09: an added insulation layer (Fix dialog) has no "current" material: start on a real product, else a generic one
            bool added = IsAddedLayer(order);
            string key = _optWall.AssemblyId + "#" + order;
            if (key != _expKey)
            {
                _expKey = key;
                _expMaterial = added ? (_expEpd?.FirstOrDefault() is EpdInsulation e0 ? EpdPrefix + e0.ProductId : _expGeneric.FirstOrDefault()?.Id ?? LiveDesignExplorer.CurrentId) : LiveDesignExplorer.CurrentId;
                _expMm = added ? 60 : Math.Round(layer.ThicknessMm);
            }

            body.Children.Add(new TextBlock
            {
                Text = added ? $"New insulation added on the {AddedSide()} side of your wall; the existing layers stay. Choose a material, then drag the thickness."
                             : $"Layer {order}: {layer.MaterialName} (change it in “Layer to improve” above).",
                Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap
            });

            // ---- material chips
            var mats = new List<ExplorerMaterial>();
            if (!added)
                mats.Add(new(LiveDesignExplorer.CurrentId, "Current material", layer.ThermalConductivityWmK,
                    layer.ThermalConductivityWmK is > 0 ? SourceText(layer.ConductivitySource) : "no λ in Revit"));
            mats.AddRange(_expGeneric);
            if (_expEpd == null && _expOpen) LoadEpdInsulations();
            var epdMats = (_expEpd ?? new List<EpdInsulation>())
                .Select(e => new ExplorerMaterial(EpdPrefix + e.ProductId, e.ProductName, e.LambdaWmK, "SpecSynth catalogue")).ToList();
            ExplorerMaterial? found = mats.Concat(epdMats).FirstOrDefault(m => m.Id == _expMaterial) ?? mats.Concat(epdMats).FirstOrDefault();
            if (found == null) { body.Children.Add(Note(_expGenericProblem != "" ? _expGenericProblem : "Loading materials…", SpecSynthTheme.Muted)); return Panel(exp); }
            ExplorerMaterial mat = found;
            EpdInsulation? epd = mat.Id.StartsWith(EpdPrefix, StringComparison.Ordinal)
                ? _expEpd?.FirstOrDefault(e => EpdPrefix + e.ProductId == mat.Id) : null;
            var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (ExplorerMaterial m in mats)
            {
                string text = m.Id == LiveDesignExplorer.CurrentId ? "Current" : ShortArchetype(m.Label);
                if (m.LambdaWmK is double l) text += " · λ " + l.ToString("0.###", CultureInfo.InvariantCulture);
                ExplorerMaterial pick = m;
                chips.Children.Add(Chip(text, m.Id == mat.Id, () => { _expMaterial = pick.Id; RenderOptimise(); }));
            }
            // 2026-12-09: real catalogue products first; generic materials are illustrative (not products)
            var genHead = LayerVisuals.Tiny(added ? "GENERIC MATERIALS · ILLUSTRATIVE λ, NOT PRODUCTS" : "CURRENT · GENERIC MATERIALS (ILLUSTRATIVE λ, NOT PRODUCTS)", SpecSynthTheme.Muted);
            genHead.Margin = new Thickness(0, 8, 0, 0);

            // ---- catalogue insulations with an EPD (carbon of this layer)
            var epdHead = LayerVisuals.Tiny("REAL CATALOGUE PRODUCTS · WITH EPD", SpecSynthTheme.Muted);
            epdHead.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(epdHead);
            if (epdMats.Count > 0)
            {
                var epdChips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (ExplorerMaterial m in epdMats)
                {
                    ExplorerMaterial pick = m;
                    string label = m.Label.Length > 26 ? m.Label.Substring(0, 25) + "…" : m.Label;
                    epdChips.Children.Add(Chip(label + " · λ " + m.LambdaWmK!.Value.ToString("0.###", CultureInfo.InvariantCulture),
                        m.Id == mat.Id, () => { _expMaterial = pick.Id; RenderOptimise(); }));
                }
                body.Children.Add(epdChips);
            }
            else
                body.Children.Add(Note(_expEpdLoading || (_expEpd == null && _expEpdProblem == "") ? "Loading catalogue products…"
                    : _expEpdProblem != "" ? "Catalogue products not available (is the AI backend running?): " + _expEpdProblem : "No catalogue insulation has both λ and an EPD per m³.", SpecSynthTheme.Muted));
            body.Children.Add(genHead);
            body.Children.Add(chips);

            body.Children.Add(Note(mat.Id == LiveDesignExplorer.CurrentId
                ? mat.Source
                : epd != null
                    ? $"{epd.ProductName}{(epd.Manufacturer == "" ? "" : " (" + epd.Manufacturer + ")")}: λ {epd.LambdaWmK.ToString("0.###", CultureInfo.InvariantCulture)} W/(m·K) from the SpecSynth catalogue ({epd.LambdaEvidence.Replace('_', ' ').ToLowerInvariant()}). " +
                      $"EPD {epd.EpdReference}, valid until {epd.EpdValidUntil}, {epd.Status.Replace('_', ' ')}." + (epd.Notes == "" ? "" : " " + epd.Notes + ".")
                    : $"{mat.Label}: {mat.Source}, the optimiser's generic material, not a product.", epd != null && epd.Notes != "" ? SpecSynthTheme.Amber : SpecSynthTheme.Muted));
            if (_expGenericProblem != "") body.Children.Add(Note(_expGenericProblem, SpecSynthTheme.Amber));

            if (mat.LambdaWmK is not > 0)
            {
                body.Children.Add(SpecSynthTheme.CreateStatusPill("CANNOT VERIFY", "CV"));
                body.Children.Add(Note("This layer has no λ in Revit, so its U can't be explored. Choose a generic insulation above, or give the Revit material a thermal asset.", SpecSynthTheme.Amber));
                return Panel(exp);
            }

            // ---- slider + live read-out (only the read-out updates while dragging)
            double max = added ? 300 : Math.Max(300, Math.Ceiling(layer.ThicknessMm * 1.5 / 10) * 10);
            var slider = new Slider
            {
                Minimum = 0, Maximum = max, Value = Math.Min(_expMm, max), TickFrequency = 5, IsSnapToTickEnabled = true,
                SmallChange = 5, LargeChange = 20, Margin = new Thickness(0, 10, 0, 0)
            };
            var mmText = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 11, Foreground = SpecSynthTheme.Ink };
            var uText = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink };
            var uPill = new ContentControl();
            var wallText = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 11, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 6, 0, 0) };
            var wallPill = new ContentControl();
            var needText = new TextBlock { FontSize = 10.5, Foreground = SpecSynthTheme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            var carbonText = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 11, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var chart = new Canvas { Height = 92, Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true, Background = Brushes.Transparent };

            List<BaselineAssemblyLayer> layers = _optWall.Layers;
            double? maxU = _optHandOff?.MaxUValue;
            double? maxWall = double.TryParse(_optMaxWallText.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double mw) && mw > 0 ? mw : null;
            double lambda = mat.LambdaWmK!.Value;

            double? need = maxU is double lim ? LiveDesignExplorer.ThicknessForU(layers, order, lambda, lim) : null;
            needText.Text = need is double n
                ? (n <= 0 ? "The other layers already reach your max U without this layer."
                    : $"Needs at least {Math.Ceiling(n).ToString("0", CultureInfo.InvariantCulture)} mm of this material for U ≤ {maxU!.Value.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K.")
                : "No U-limit set (ask a question or choose project requirements), so there is nothing to PASS or FAIL.";

            void Update()
            {
                _expMm = slider.Value;
                double mm = slider.Value;
                mmText.Text = added ? $"added insulation: {mm.ToString("0", CultureInfo.InvariantCulture)} mm"
                                    : $"layer {order}: {mm.ToString("0", CultureInfo.InvariantCulture)} mm (was {layer.ThicknessMm.ToString("0.#", CultureInfo.InvariantCulture)} mm)";
                double? u = LiveDesignExplorer.UValue(layers, order, lambda, mm);
                uText.Text = u is double uu ? uu.ToString("0.000", CultureInfo.InvariantCulture) + " W/m²K" : "–";
                uPill.Content = maxU is double m && u is double uv
                    ? SpecSynthTheme.CreateStatusPill(uv <= m + 0.0005 ? "PASS" : "FAIL", uv <= m + 0.0005 ? "PASS" : "FAIL")
                    : LayerVisuals.Tiny("no U-limit", SpecSynthTheme.TextEyebrow);
                double wall = LiveDesignExplorer.WallThickness(layers, order, mm);
                wallText.Text = $"wall {wall.ToString("0", CultureInfo.InvariantCulture)} mm" + (maxWall is double x ? $" · your max {x.ToString("0.#", CultureInfo.InvariantCulture)} mm" : "");
                wallPill.Content = maxWall is double mx
                    ? SpecSynthTheme.CreateStatusPill(wall <= mx + 0.05 ? "PASS" : "FAIL", wall <= mx + 0.05 ? "PASS" : "FAIL")
                    : null;
                carbonText.Text = epd != null
                    ? $"this layer: {(epd.GwpPerM3 * mm / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)} kg CO2e/m² (EPD A1–A3, {epd.GwpPerM3.ToString("0.##", CultureInfo.InvariantCulture)} kg CO2e/m³ × {mm.ToString("0", CultureInfo.InvariantCulture)} mm)"
                    : "carbon: CANNOT VERIFY (no EPD for this material)";
                DrawCurve(chart, layers, order, lambda, max, mm, maxU);
            }
            slider.ValueChanged += (_, _) => Update();
            chart.SizeChanged += (_, _) => DrawCurve(chart, layers, order, lambda, max, slider.Value, maxU);

            body.Children.Add(slider);
            body.Children.Add(mmText);
            var uRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            uRow.Children.Add(uText);
            uPill.Margin = new Thickness(10, 6, 0, 0);
            uRow.Children.Add(uPill);
            body.Children.Add(uRow);
            var wRow = new StackPanel { Orientation = Orientation.Horizontal };
            wRow.Children.Add(wallText);
            wallPill.Margin = new Thickness(10, 5, 0, 0);
            wRow.Children.Add(wallPill);
            body.Children.Add(wRow);
            body.Children.Add(needText);
            body.Children.Add(carbonText);
            if (epd != null)
                body.Children.Add(Note("Carbon of this layer only; the other layers are not counted. GWP-total counts carbon stored in bio-based materials as negative in A1–A3; it is released again at end of life.", SpecSynthTheme.Muted));
            body.Children.Add(chart);
            body.Children.Add(LayerVisuals.Tiny(added ? "U-VALUE vs ADDED INSULATION · DASHED = YOUR MAX U" : "U-VALUE vs LAYER THICKNESS · DASHED = YOUR MAX U", SpecSynthTheme.Muted));
            Update();
            if (!_classicMode) body.Children.Add(UseExplorerChoiceButton(mat, epd, order));   // what-if → option (FixDialog.cs)

            // same rule as the optimiser; say so when the wall's own U came from the full thermal engine and differs
            double? here = LiveDesignExplorer.UValue(layers, order, layer.ThermalConductivityWmK, layer.ThicknessMm);
            if (_optWallU is double w && here is double h && Math.Abs(w - h) > 0.0005)
                body.Children.Add(Note($"At today's thickness this rule gives {h:0.000} W/m²K; the wall's U above ({w:0.000}) comes from the full thermal engine. The difference is how layers without λ or air gaps are counted.", SpecSynthTheme.Muted));
            body.Children.Add(Note("Same U rule as the optimiser: Rsi 0.13 + Σ thickness/λ + Rse 0.04 (EN ISO 6946, 1-D); layers without λ count as R = 0, so the real wall is the same or better. Your model is not changed.", SpecSynthTheme.Muted));
            return Panel(exp);
        }

        private static string SourceText(string source) => source switch
        {
            "RevitThermalAsset" => "λ from the Revit material's thermal asset",
            "VerifiedManufacturerProduct" => "λ from a verified catalogue product",
            _ => "λ from Revit (" + source + ")"
        };

        private static string ShortArchetype(string label) =>
            System.Text.RegularExpressions.Regex.Replace(
                label.Replace("Synthetic ", "", StringComparison.OrdinalIgnoreCase).Replace(" archetype", "", StringComparison.OrdinalIgnoreCase),
                @"\s+[A-Z]$", "") + " (generic)";

        private static void DrawCurve(Canvas c, List<BaselineAssemblyLayer> layers, int order, double lambda, double maxMm, double mm, double? maxU)
        {
            c.Children.Clear();
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w < 20 || h < 20) return;
            const int n = 60;
            var pts = new List<(double X, double U)>();
            for (int i = 0; i <= n; i++)
            {
                double t = maxMm * i / n;
                if (LiveDesignExplorer.UValue(layers, order, lambda, t) is double u) pts.Add((t, u));
            }
            if (pts.Count < 2) return;
            double uMax = Math.Max(pts.Max(p => p.U), maxU ?? 0) * 1.05, uMin = 0;
            double X(double t) => t / maxMm * (w - 2) + 1;
            double Y(double u) => h - 2 - (u - uMin) / (uMax - uMin) * (h - 4);

            c.Children.Add(new Line { X1 = 0, X2 = w, Y1 = h - 1, Y2 = h - 1, Stroke = SpecSynthTheme.Line, StrokeThickness = 1 });
            if (maxU is double m)
                c.Children.Add(new Line { X1 = 0, X2 = w, Y1 = Y(m), Y2 = Y(m), Stroke = SpecSynthTheme.Teal, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 } });
            var line = new Polyline { Stroke = SpecSynthTheme.Blue, StrokeThickness = 2 };
            foreach (var (t, u) in pts) line.Points.Add(new Point(X(t), Y(u)));
            c.Children.Add(line);
            if (LiveDesignExplorer.UValue(layers, order, lambda, mm) is double cu)
            {
                bool pass = maxU is not double lim || cu <= lim + 0.0005;
                var dot = new Ellipse { Width = 9, Height = 9, Fill = maxU == null ? SpecSynthTheme.Ink : pass ? SpecSynthTheme.Teal : SpecSynthTheme.Red };
                Canvas.SetLeft(dot, X(mm) - 4.5);
                Canvas.SetTop(dot, Y(cu) - 4.5);
                c.Children.Add(dot);
            }
        }
    }
}

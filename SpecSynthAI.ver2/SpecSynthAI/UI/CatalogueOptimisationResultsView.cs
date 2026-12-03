using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Shows a saved catalogue (discrete product variant) result: counts, the Pareto front of real
    /// catalogue variants, their evidence and why other variants were excluded. Read-only: it never
    /// reruns or recalculates the optimiser.
    /// </summary>
    public sealed class CatalogueOptimisationResultsView : UserControl
    {
        private static Brush BrushFromHex(string hex) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(SpecSynthTheme.MapHex(hex))!);

        public CatalogueOptimisationResultsView(OptimisationResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            Loaded += (_, _) => SpecSynthTheme.Apply(this);

            var root = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };

            root.Children.Add(new TextBlock
            {
                Text = "CATALOGUE RESULTS — PRODUCT VARIANT FRONT",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 0, 0, 4)
            });
            root.Children.Add(Note(
                "Values below are read from the saved catalogue result. The chart does not rerun or recalculate the optimiser.",
                "#667085"));

            var summary = result.Summary;
            var tiles = new UniformGrid4();
            tiles.Add(Tile("CANDIDATES",summary.CandidateCount.ToString(CultureInfo.InvariantCulture), "#172B4D"));
            tiles.Add(Tile("EVALUATED", Format(summary.EvaluatedVariantCount), "#2685A6"));
            tiles.Add(Tile("EXCLUDED", Format(summary.ExcludedByAssemblyConstraints), "#D99A32"));
            tiles.Add(Tile("PARETO SOLUTIONS", result.ParetoSolutions.Count.ToString(CultureInfo.InvariantCulture), "#269B70"));
            root.Children.Add(tiles.Panel);

            var assembly = result.Assembly;
            string baselineLine = summary.BaselineUValueWm2K is double baselineU
                ? $"Existing wall U-value: {baselineU:F3} W/(m²·K). " +
                  $"{summary.BaselineImprovingVariantCount ?? 0} of {summary.EvaluatedVariantCount ?? 0} evaluated variants improve on it."
                : "No baseline U-value was sent with this run, so variants are not compared with the existing wall.";

            root.Children.Add(Note(
                $"Wall: {assembly?.AssemblyName ?? "not recorded"}  |  Replaced layer {assembly?.ReplaceableLayerOrder?.ToString(CultureInfo.InvariantCulture) ?? "?"}: " +
                $"{assembly?.ReplacedLayerMaterialName ?? "not recorded"}\n" +
                $"Fixed layers: {Format(assembly?.FixedLayerThicknessMm, "F1")} mm, R = {Format(assembly?.FixedLayerResistance, "F3")} m²·K/W\n" +
                baselineLine + "\n" +
                $"Objectives: {string.Join(" + ", (summary.SelectedObjectives ?? new List<string>()).Select(ObjectiveLabel))}  |  " +
                $"Method: {summary.ParetoMethod ?? "not recorded"}\n" +
                $"Catalogue: {result.Catalogue?.DatasetName ?? "not recorded"} {result.Catalogue?.DatasetVersion ?? ""}  |  " +
                $"Pool: {result.Catalogue?.CandidateFile ?? "not recorded"}",
                "#344054"));

            if (result.ParetoSolutions.Count > 0)
                root.Children.Add(BuildChart(result));

            root.Children.Add(BuildGrid(result.ParetoSolutions));

            if (result.ExclusionSample.Count > 0)
            {
                var reasons = result.ExclusionSample
                    .GroupBy(x => x.Reason)
                    .OrderByDescending(g => g.Count())
                    .Select(g => $"• {ReasonLabel(g.Key)}: {g.Count()}");
                root.Children.Add(Note(
                    $"EXCLUDED VARIANTS (sample of {result.ExclusionSample.Count} of {Format(summary.ExcludedByAssemblyConstraints)})\n" +
                    string.Join("\n", reasons),
                    "#9A5B13", "#FFF4E5"));
            }

            root.Children.Add(Note(
                "RESEARCH LIMITATIONS: each variant is evaluated at its declared catalogue thickness with its declared thermal " +
                "resistance (1D layer method, Rsi 0.13 + Rse 0.04). Carbon and cost come only from variants with evidence IDs; " +
                "missing values are never filled in. Check PARTIALLY_VERIFIED records against their sources before use. " +
                "These are decision-support results, not certified product recommendations.",
                "#9A5B13", "#FFF4E5"));

            Content = root;
        }

        // =========================================================
        // CHART: U-value against the second objective (Pareto front)
        // =========================================================

        private static UIElement BuildChart(OptimisationResult result)
        {
            var solutions = result.ParetoSolutions;
            var objectives = result.Summary.SelectedObjectives ?? new List<string>();
            bool useCarbon = objectives.Contains("minimise_carbon") && solutions.All(s => s.GwpPerM2.HasValue);
            bool useCost = !useCarbon && objectives.Contains("minimise_cost") && solutions.All(s => s.PricePerM2.HasValue);

            const double width = 420, height = 210, left = 52, bottom = 34, top = 10, right = 12;
            var canvas = new Canvas { Width = width, Height = height, Background = SpecSynthTheme.Panel };

            double[] xs = solutions.Select(s => s.UValueWm2K).ToArray();
            double[] ys = useCarbon ? solutions.Select(s => s.GwpPerM2!.Value).ToArray()
                        : useCost ? solutions.Select(s => s.PricePerM2!.Value).ToArray()
                        : solutions.Select(s => s.ThicknessMm).ToArray();
            string yLabel = useCarbon ? "GWP A1–A3 kgCO₂e/m²"
                          : useCost ? $"Price per m² ({solutions.First().PriceCurrency ?? "currency not recorded"})"
                          : "Declared thickness (mm)";

            (double xMin, double xMax) = Range(xs);
            (double yMin, double yMax) = Range(ys);
            double X(double v) => left + (v - xMin) / (xMax - xMin) * (width - left - right);
            double Y(double v) => height - bottom - (v - yMin) / (yMax - yMin) * (height - bottom - top);

            var axis = BrushFromHex("#98A2B3");
            canvas.Children.Add(new Line { X1 = left, Y1 = height - bottom, X2 = width - right, Y2 = height - bottom, Stroke = axis });
            canvas.Children.Add(new Line { X1 = left, Y1 = top, X2 = left, Y2 = height - bottom, Stroke = axis });

            AddText(canvas, xMin.ToString("F3", CultureInfo.InvariantCulture), left - 4, height - bottom + 4);
            AddText(canvas, xMax.ToString("F3", CultureInfo.InvariantCulture), width - right - 34, height - bottom + 4);
            AddText(canvas, "U-value W/(m²·K)", left + (width - left) / 2 - 44, height - 16);
            AddText(canvas, yMax.ToString("0.##", CultureInfo.InvariantCulture), 4, top - 2);
            AddText(canvas, yMin.ToString("0.##", CultureInfo.InvariantCulture), 4, height - bottom - 12);

            var ordered = solutions.Select((s, i) => (x: xs[i], y: ys[i], s)).OrderBy(p => p.x).ToList();
            var line = new Polyline { Stroke = BrushFromHex("#2685A6"), StrokeThickness = 1.5 };
            foreach (var p in ordered) line.Points.Add(new Point(X(p.x), Y(p.y)));
            if (ordered.Count > 1) canvas.Children.Add(line);

            foreach (var p in ordered)
            {
                var dot = new Ellipse
                {
                    Width = 8, Height = 8,
                    Fill = BrushFromHex(p.s.DataStatus == "VERIFIED" ? "#269B70" : "#D99A32"),
                    ToolTip = $"#{p.s.ParetoRank} {p.s.VariantName}\nU = {p.s.UValueWm2K:F3} W/(m²·K)\n" +
                              $"{yLabel}: {p.y:0.###}\n{p.s.DataStatus}  |  {p.s.Evidence}"
                };
                Canvas.SetLeft(dot, X(p.x) - 4);
                Canvas.SetTop(dot, Y(p.y) - 4);
                canvas.Children.Add(dot);
            }

            var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };
            stack.Children.Add(new TextBlock
            {
                Text = $"PARETO FRONT — U-value vs {yLabel}",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#475467"),
                Margin = new Thickness(0, 0, 0, 4)
            });
            stack.Children.Add(new Border
            {
                Child = canvas,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Left
            });
            stack.Children.Add(new TextBlock
            {
                Text = "Green: VERIFIED data  ·  Amber: PARTIALLY_VERIFIED or other. Hover a point for its evidence.",
                FontSize = 9,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 4, 0, 0)
            });
            return stack;
        }

        private static (double, double) Range(double[] values)
        {
            double min = values.Min(), max = values.Max();
            if (Math.Abs(max - min) < 1e-9) { min -= Math.Max(Math.Abs(min) * 0.05, 0.01); max += Math.Max(Math.Abs(max) * 0.05, 0.01); }
            double pad = (max - min) * 0.06;
            return (min - pad, max + pad);
        }

        private static void AddText(Canvas canvas, string text, double x, double y)
        {
            var block = new TextBlock { Text = text, FontSize = 9, Foreground = BrushFromHex("#667085") };
            Canvas.SetLeft(block, x);
            Canvas.SetTop(block, y);
            canvas.Children.Add(block);
        }

        // =========================================================
        // TABLE
        // =========================================================

        private static UIElement BuildGrid(List<CatalogueParetoSolution> solutions)
        {
            var grid = new DataGrid
            {
                ItemsSource = solutions,
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                Background = SpecSynthTheme.Panel,
                RowBackground = SpecSynthTheme.PanelFlat,
                AlternatingRowBackground = BrushFromHex("#F4F6F8"),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                MaxHeight = 380,
                MinHeight = 120,
                Margin = new Thickness(0, 4, 0, 8)
            };
            // Key numbers first so they fit in a narrow dock pane; the product name wraps.
            bool hasCarbon = solutions.Any(s => s.GwpPerM2.HasValue);
            bool hasPrice = solutions.Any(s => s.PricePerM2.HasValue);
            AddColumn(grid, "#", nameof(CatalogueParetoSolution.ParetoRank), 26);
            AddColumn(grid, "U W/(m²·K)", nameof(CatalogueParetoSolution.UValueWm2K), 84, "F3");
            if (hasCarbon) AddColumn(grid, "kgCO₂e/m²", nameof(CatalogueParetoSolution.GwpPerM2), 80, "F2");
            if (hasPrice) AddColumn(grid, "Price /m²", nameof(CatalogueParetoSolution.PricePerM2), 64, "F2");
            AddColumn(grid, "t (mm)", nameof(CatalogueParetoSolution.ThicknessMm), 56, "F0");
            AddColumn(grid, "Product variant", nameof(CatalogueParetoSolution.VariantName), 190, wrap: true);
            AddColumn(grid, "vs wall %", nameof(CatalogueParetoSolution.ImprovementPercent), 65, "+0.0;-0.0");
            AddColumn(grid, "Wall (mm)", nameof(CatalogueParetoSolution.WallThicknessMm), 70, "F1");
            AddColumn(grid, "λ W/(m·K)", nameof(CatalogueParetoSolution.ThermalConductivityWmK), 70, "F3");
            if (hasPrice) AddColumn(grid, "Currency", nameof(CatalogueParetoSolution.PriceCurrency), 60);
            AddColumn(grid, "Data status", nameof(CatalogueParetoSolution.DataStatus), 125);
            AddColumn(grid, "Evidence", nameof(CatalogueParetoSolution.Evidence), 200);
            return grid;
        }

        private static void AddColumn(DataGrid grid, string header, string property, double width, string? format = null, bool wrap = false)
        {
            var binding = new Binding(property) { TargetNullValue = "—" };
            if (!string.IsNullOrWhiteSpace(format)) binding.StringFormat = format;
            var column = new DataGridTextColumn { Header = header, Binding = binding, Width = new DataGridLength(width) };
            if (wrap)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                column.ElementStyle = style;
            }
            grid.Columns.Add(column);
        }

        // =========================================================
        // HELPERS
        // =========================================================

        private static TextBlock Note(string text, string foreground, string? background = null) => new()
        {
            Text = text,
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = BrushFromHex(foreground),
            Background = background == null ? Brushes.Transparent : BrushFromHex(background),
            Padding = background == null ? new Thickness(0) : new Thickness(10),
            Margin = new Thickness(0, 4, 0, 8)
        };

        private static Border Tile(string label, string value, string colour)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = label, FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = BrushFromHex("#667085") });
            stack.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = BrushFromHex(colour), Margin = new Thickness(0, 4, 0, 0) });
            return new Border
            {
                Child = stack,
                Background = SpecSynthTheme.Panel,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 6, 6)
            };
        }

        private static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "—";

        private static string Format(double? value, string format) =>
            value?.ToString(format, CultureInfo.InvariantCulture) ?? "—";

        internal static string ObjectiveLabel(string objective) => objective switch
        {
            "minimise_u_value" => "U-value",
            "minimise_carbon" => "Carbon",
            "minimise_cost" => "Cost",
            _ => objective
        };

        internal static string ReasonLabel(string reason) => reason switch
        {
            "below_minimum_declared_thickness" => "Declared thickness below the minimum insulation thickness",
            "above_maximum_declared_thickness" => "Declared thickness above the maximum insulation thickness",
            "maximum_wall_thickness_exceeded" => "Wall would exceed the maximum wall thickness",
            "missing_declared_thickness" => "No declared thickness",
            "missing_declared_thermal_resistance" => "No declared thermal resistance",
            "missing_evidenced_carbon" => "No evidenced carbon value",
            "missing_evidenced_cost" => "No evidenced cost value",
            _ => reason
        };

        /// <summary>Four equal columns that wrap to two on narrow panes.</summary>
        private sealed class UniformGrid4
        {
            public WrapPanel Panel { get; } = new() { Margin = new Thickness(0, 6, 0, 4) };

            public void Add(Border tile)
            {
                tile.Width = 116;
                Panel.Children.Add(tile);
            }
        }
    }
}

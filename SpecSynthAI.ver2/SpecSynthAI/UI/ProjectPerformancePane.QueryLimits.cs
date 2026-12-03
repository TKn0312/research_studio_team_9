using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Services;

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// ver2 query -> model plan step 4: hand the AI Assistant's last query limits to the OPTIMISE tab.
    /// Max wall thickness becomes the optimiser constraint; max U is checked on every Pareto solution after the run
    /// (the optimiser minimises U, it has no U limit). TLD / fire / mass are not optimised here and are listed as such.
    /// </summary>
    public partial class ProjectPerformancePane
    {
        private OptimiserHandOff? _queryHandOff;
        private string _queryHandOffQuestion = "";
        private TextBlock? _queryLimitsText;
        private TabControl? _mainTabs;

        /// <summary>ver2 Assistant step 5: show the OPTIMISE tab and fill in the last query's limits.</summary>
        public void OpenOptimiseWithQueryLimits()
        {
            if (_mainTabs != null) _mainTabs.SelectedIndex = 2;   // OVERVIEW | WALL | OPTIMISE | RUNS | AI INSIGHTS
            _ = ApplyQueryLimitsFromAssistantAsync();
        }

        private UIElement BuildQueryLimitsRow()
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

            var button = SpecSynthTheme.CreateSecondaryButton("Use limits from AI Assistant query");
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.FontSize = 11;
            button.Padding = new Thickness(10, 5, 10, 5);
            button.Click += async (_, _) => await ApplyQueryLimitsAsync(button);
            box.Children.Add(button);

            _queryLimitsText = new TextBlock
            {
                Text = "Takes the max wall thickness and max U-value from the last question in the AI Spec Assistant.",
                FontSize = 10, TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Muted,
                Margin = new Thickness(0, 5, 0, 0)
            };
            box.Children.Add(_queryLimitsText);
            return box;
        }

        /// <summary>Called by the ver2 Assistant's Optimise step (same as pressing the button).</summary>
        public System.Threading.Tasks.Task ApplyQueryLimitsFromAssistantAsync() => ApplyQueryLimitsAsync(null);

        private async System.Threading.Tasks.Task ApplyQueryLimitsAsync(Button? button)
        {
            if (button != null) button.IsEnabled = false;
            try
            {
                var (query, problem) = await LastQueryClient.GetAsync();
                if (query == null)
                {
                    SetQueryLimitsText(problem, SpecSynthTheme.Amber);
                    return;
                }

                OptimiserHandOff handOff = OptimiserHandOff.From(query);
                if (handOff.MaxWallThicknessMm == null && handOff.MaxUValue == null)
                {
                    _queryHandOff = null;
                    SetQueryLimitsText(
                        $"\"{query.Query}\" has no max thickness or max U-value, so nothing was changed." +
                        (handOff.NotOptimised.Count > 0
                            ? $" Not optimised here: {string.Join(" · ", handOff.NotOptimised)} (use Check model in the Assistant)."
                            : ""),
                        SpecSynthTheme.Amber);
                    return;
                }

                if (handOff.MaxWallThicknessMm.HasValue)
                    _maxWallBox.Text = handOff.MaxWallThicknessMm.Value.ToString("0.#", CultureInfo.InvariantCulture);

                _queryHandOff = handOff;
                _queryHandOffQuestion = query.Query;
                SetQueryLimitsText(
                    $"From \"{query.Query}\":\n• " + string.Join("\n• ", handOff.Applied) +
                    (handOff.NotOptimised.Count > 0
                        ? $"\nNot optimised here: {string.Join(" · ", handOff.NotOptimised)}. Check those with 'Check model' in the Assistant."
                        : ""),
                    SpecSynthTheme.Ink);
            }
            finally
            {
                if (button != null) button.IsEnabled = true;
            }
        }

        private void SetQueryLimitsText(string text, System.Windows.Media.Brush colour)
        {
            if (_queryLimitsText == null) return;
            _queryLimitsText.Text = text;
            _queryLimitsText.Foreground = colour;
        }

        /// <summary>
        /// After a run: a banner above the results that checks every Pareto solution against the query's limits
        /// (max U, and max wall thickness as an independent check of the optimiser's constraint), and names the
        /// limits the optimiser does not look at.
        /// </summary>
        private void ShowQueryLimitCheck(StackPanel host, OptimisationResult result)
        {
            if (_queryHandOff == null) return;

            var solutions = result.IsCatalogue
                ? result.ParetoSolutions.Select(s => (U: s.UValueWm2K, Wall: s.WallThicknessMm)).ToList()
                : result.Solutions.Select(s => (U: s.UValueWm2K, Wall: s.WallThicknessMm)).ToList();
            if (solutions.Count == 0) return;

            var lines = new System.Collections.Generic.List<string>();
            bool anyFail = false;

            if (_queryHandOff.MaxUValue is double maxU)
            {
                var (pass, fail) = OptimiserHandOff.CountAgainstMaxU(solutions.Select(s => s.U), maxU);
                lines.Add($"max U {F(maxU)} W/m²K: {pass} of {solutions.Count} PASS, {fail} FAIL (best U {F(solutions.Min(s => s.U))} W/m²K)." +
                          (pass == 0 ? " None meets it: allow a thicker wall or a better layer." : ""));
                anyFail |= fail > 0;
            }
            if (_queryHandOff.MaxWallThicknessMm is double maxWall)
            {
                var walls = solutions.Where(s => s.Wall > 0).Select(s => s.Wall).ToList();
                if (walls.Count == 0)
                    lines.Add($"max thickness {F(maxWall)} mm: CANNOT VERIFY (the run reports no wall thickness).");
                else
                {
                    var (pass, fail) = OptimiserHandOff.CountAtOrBelow(walls, maxWall, 0.05);
                    lines.Add($"max thickness {F(maxWall)} mm: {pass} of {walls.Count} PASS, {fail} FAIL (thickest {F(walls.Max())} mm)." +
                              (fail > 0 ? " The optimiser broke its own constraint: report this run." : ""));
                    anyFail |= fail > 0;
                }
            }
            if (lines.Count == 0) return;

            string notChecked = _queryHandOff.NotOptimised.Count > 0
                ? $"\nNot checked here: {string.Join(" · ", _queryHandOff.NotOptimised)}. Changing a layer can change these, so check them again (Assistant step 4)."
                : "";

            var text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 11,
                Foreground = anyFail ? SpecSynthTheme.Red : SpecSynthTheme.Teal,
                Text = $"Your question \"{_queryHandOffQuestion}\":\n• " + string.Join("\n• ", lines) + notChecked +
                       "\nU-values and thicknesses are calculated by the optimiser (see each solution's evidence)."
            };
            host.Children.Insert(0, new Border
            {
                Child = text, Background = SpecSynthTheme.Raised,
                BorderBrush = anyFail ? SpecSynthTheme.FailBorder : SpecSynthTheme.PassBorder,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8)
            });
        }

        private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}

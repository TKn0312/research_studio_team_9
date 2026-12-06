using SpecSynthAI.Requirements;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// "Requirements from": the limits for step 4 (model check) and step 5 (optimise) come from the question,
    /// the project requirements (team store, REQ-THERMAL-00x) or the Spanish building code (CTE DB-HE, by climate zone).
    /// Project and code limits are per wall Function (Exterior / Interior), each with its source.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private readonly RequirementChoice _req = RequirementChoice.Load();

        private static readonly string[] SourceLabels = { "My question", "Project", "Building code" };

        private static string SourceLabel(RequirementSource s) => SourceLabels[(int)s];

        /// <summary>The limits as chosen now (uses the last question already loaded in the pane).</summary>
        private (LastQuery? Limits, string Problem, string Summary) CurrentLimits() => RequirementBuilder.Build(_req, _lastQuery);

        /// <summary>For the model check: fetches the last question first if the pane has none yet.</summary>
        private async Task<(LastQuery? Query, string Problem)> CurrentLimitsAsync()
        {
            if (_lastQuery == null)
            {
                var (q, _) = await LastQueryClient.GetAsync();
                if (q != null) _lastQuery = q;
            }
            var (limits, problem, _) = CurrentLimits();
            return (limits, problem);
        }

        private void RequirementsChanged()
        {
            _req.Save();
            if (_current == Step.Model) RenderModelRequirements();
            if (_current == Step.Optimise) RenderOptimise();
            if (_current == Step.Project) RenderProject();
            if (!_classicMode) { RenderOptimise(); RenderProject(); }   // stages share one rules bar
        }

        private UIElement RequirementsCard(bool compact)
        {
            var sp = new StackPanel();
            sp.Children.Add(LayerVisuals.Tiny("REQUIREMENTS FROM", SpecSynthTheme.Muted));
            sp.Children.Add(Segmented(SourceLabels, SourceLabel(_req.Source), pick =>
            {
                _req.Source = (RequirementSource)Array.IndexOf(SourceLabels, pick);
                RequirementsChanged();
            }, stretch: true));

            var (limits, problem, _) = CurrentLimits();
            switch (_req.Source)
            {
                case RequirementSource.Question:
                    if (limits == null) sp.Children.Add(Note(problem, SpecSynthTheme.Amber));
                    else
                    {
                        sp.Children.Add(Note($"“{limits.Query}”", SpecSynthTheme.Ink));
                        var pills = new WrapPanel();
                        foreach (QueryLimit l in limits.Limits.Where(l => !QueryCheckRules.CatalogueOnly.Contains(l.Field)))
                            pills.Children.Add(Pill(PillText(l), SpecSynthTheme.Accent));
                        if (pills.Children.Count == 0) sp.Children.Add(Note("No limit the model can be checked against.", SpecSynthTheme.Amber));
                        sp.Children.Add(pills);
                    }
                    break;

                case RequirementSource.Project:
                    if (limits != null) foreach (QueryLimit l in limits.Limits) sp.Children.Add(LimitRow(l, null));
                    if (!System.IO.File.Exists(ProjectRequirementsStore.FilePath))
                        sp.Children.Add(Note("These are the default values: nobody has saved project requirements on this computer yet.", SpecSynthTheme.Amber));
                    var edit = new TextBlock { Text = "Edit project requirements…", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
                    edit.MouseLeftButtonUp += (_, _) =>
                    {
                        var dialog = new RequirementsDialog();
                        Window? owner = Window.GetWindow(this);
                        if (owner != null && owner.IsVisible) dialog.Owner = owner;
                        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                        dialog.ShowDialog();
                        RequirementsChanged();
                    };
                    sp.Children.Add(edit);
                    break;

                default:
                    sp.Children.Add(CodeInputs(compact));
                    if (limits == null) sp.Children.Add(Note(problem, SpecSynthTheme.Amber));
                    else
                    {
                        string url = CteData.Load(out _)?.HeSourceUrl ?? "";
                        foreach (QueryLimit l in limits.Limits) sp.Children.Add(LimitRow(l, url));
                        sp.Children.Add(Note("Only U-values come from the code here. Fire (DB-SI) and sound (DB-HR) depend on use, height and rooms; " +
                                             "check them with the project's fire and acoustic engineer.", SpecSynthTheme.TextEyebrow));
                    }
                    break;
            }
            return Panel(sp);
        }

        private UIElement CodeInputs(bool compact)
        {
            var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            CteData? cte = CteData.Load(out string problem);
            if (cte == null) { box.Children.Add(Note(problem, SpecSynthTheme.Amber)); return box; }

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var province = new ComboBox { FontSize = 11.5, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Province (DB-HE Anejo B)" };
            province.Items.Add(new ComboBoxItem { Content = "Choose province…", Tag = "" });
            foreach (string p in cte.Provinces()) province.Items.Add(new ComboBoxItem { Content = p, Tag = p });
            province.SelectedItem = province.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _req.Province) ?? province.Items[0];
            province.SelectionChanged += (_, _) =>
            {
                _req.Province = (province.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
                RequirementsChanged();
            };
            row.Children.Add(province);

            var alt = new StackPanel { Orientation = Orientation.Horizontal };
            var altBox = new TextBox
            {
                Text = _req.AltitudeM.ToString("0", CultureInfo.InvariantCulture), Width = 52, FontFamily = SpecSynthTheme.Mono, FontSize = 11.5,
                Background = SpecSynthTheme.Raised, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink,
                HorizontalContentAlignment = HorizontalAlignment.Right, Padding = new Thickness(3, 2, 3, 2), ToolTip = "Altitude above sea level (m). Press Enter."
            };
            void Commit()
            {
                if (double.TryParse(altBox.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double a) && a >= 0 && Math.Abs(a - _req.AltitudeM) > 1e-9)
                {
                    _req.AltitudeM = a;
                    RequirementsChanged();
                }
            }
            altBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
            altBox.LostFocus += (_, _) => Commit();
            alt.Children.Add(altBox);
            alt.Children.Add(new TextBlock { Text = " m alt.", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(alt, 1);
            row.Children.Add(alt);
            box.Children.Add(row);

            if (_req.Province != "" && cte.ZoneFor(_req.Province, _req.AltitudeM) is CteClimateZone z)
            {
                var zone = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Muted };
                zone.Inlines.Add(new Run("Climate zone "));
                zone.Inlines.Add(new Run(z.Zone) { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontFamily = SpecSynthTheme.Mono });
                zone.Inlines.Add(new Run($" · {z.Source}") { FontSize = 10 });
                box.Children.Add(zone);
            }

            if (!compact)
            {
                var label = LayerVisuals.Tiny("INTERIOR WALLS SEPARATE", SpecSynthTheme.Muted);
                label.Margin = new Thickness(0, 8, 0, 4);
                box.Children.Add(label);
                var chips = new WrapPanel();
                foreach (var (text, value) in new[] { ("different units / common area", InteriorCase.DifferentUse), ("units of the same use", InteriorCase.SameUse), ("no limit", InteriorCase.NotLimited) })
                    chips.Children.Add(Chip(text, _req.Interior == value, () => { _req.Interior = value; RequirementsChanged(); }));
                box.Children.Add(chips);
            }
            return box;
        }

        /// <summary>"Exterior walls  max U ≤ 0.49 W/m²K" with its source underneath (and a link to the code PDF).</summary>
        private static UIElement LimitRow(QueryLimit l, string? url)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
            var top = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
            top.Inlines.Add(new Run((l.AppliesTo == "" ? "All" : l.AppliesTo) + " walls  ") { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            top.Inlines.Add(new Run($"U ≤ {l.Number?.ToString("0.###", CultureInfo.InvariantCulture)}") { Foreground = SpecSynthTheme.Accent, FontFamily = SpecSynthTheme.Mono });
            top.Inlines.Add(new Run(" " + l.Unit) { Foreground = SpecSynthTheme.Muted, FontSize = 10.5 });
            sp.Children.Add(top);

            string ev = l.Evidence;
            if (url != null && url != "") ev = ev.Replace("; " + url, "");
            int cut = ev.IndexOf(": “", StringComparison.Ordinal);
            var src = new TextBlock { FontSize = 10, Foreground = SpecSynthTheme.TextEyebrow, TextWrapping = TextWrapping.Wrap, ToolTip = l.Evidence };
            src.Inlines.Add(new Run(cut > 0 ? ev[..cut] : ev));
            if (!string.IsNullOrEmpty(url))
            {
                var link = new Hyperlink(new Run("  PDF ↗")) { Foreground = SpecSynthTheme.Accent, ToolTip = url };
                link.Click += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch { /* no browser */ }
                };
                src.Inlines.Add(link);
            }
            sp.Children.Add(src);
            return sp;
        }

        // ---------------------------------------------------------------- step 4 header

        private readonly ContentControl _modelRequirements = new();

        private void RenderModelRequirements()
        {
            _modelRequirements.Content = RequirementsCard(compact: false);
            var (limits, _, summary) = CurrentLimits();
            _modelQuery.Text = limits == null ? "" : $"Check every wall type in the model against: {summary}.";
        }
    }
}

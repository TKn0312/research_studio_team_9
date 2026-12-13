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

        /// <summary>The workflow pane offers only Project requirement / Building code (2026-12-11): a saved "My question" becomes Project.</summary>
        private void NoQuestionSourceInWorkflow()
        {
            if (_classicMode || _req.Source != RequirementSource.Question) return;
            _req.Source = RequirementSource.Project;
            _req.Save();
        }

        /// <param name="bare">true inside the stage rules box (2026-12-11, user: "omit another grey box"): no grey panel around the card.</param>
        private UIElement RequirementsCard(bool compact, bool bare = false)
        {
            var sp = new StackPanel();
            // 2026-12-11 (workflow pane, user): no "REQUIREMENTS FROM" label, no "My question", "Project" reads "Project requirement",
            // bigger limit values and a real button to edit them. The classic 6-step view keeps the old card (all three sources).
            bool workflow = !_classicMode;
            NoQuestionSourceInWorkflow();
            if (!workflow)
                sp.Children.Add(LayerVisuals.Tiny("REQUIREMENTS FROM", SpecSynthTheme.Muted));
            RequirementSource[] shown = workflow
                ? new[] { RequirementSource.Project, RequirementSource.Code }
                : new[] { RequirementSource.Question, RequirementSource.Project, RequirementSource.Code };
            string Label(RequirementSource s) => workflow && s == RequirementSource.Project ? "Project requirement" : SourceLabel(s);
            string[] labels = shown.Select(Label).ToArray();
            sp.Children.Add(Segmented(labels, Label(_req.Source), pick =>
            {
                _req.Source = shown[Array.IndexOf(labels, pick)];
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
                {
                    // 2026-12-13: U (large), then the optional wall thickness and embodied carbon rows, exterior first.
                    // Carbon is not a model-check limit (see RequirementBuilder.ProjectCarbonLimit); it is shown as a row here.
                    var rows = new List<QueryLimit>(limits?.Limits ?? new List<QueryLimit>());
                    foreach (string fn in new[] { "Exterior", "Interior" })
                        if (RequirementBuilder.ProjectCarbonLimit(_req, fn) is ProjectRequirement cr)
                            rows.Add(new QueryLimit
                            {
                                Field = "max_gwp_kg_m2", Label = "max carbon", Operator = "<=", Number = cr.MaximumAllowedValue, Unit = cr.Unit,
                                AppliesTo = fn, Evidence = $"Project requirement {cr.RequirementId} ({cr.Description})"
                            });
                    if (workflow) sp.Children.Add(FunctionBoxes(rows, null));   // 2026-12-13: one box per Function, one text size
                    else
                        foreach (QueryLimit l in rows.OrderBy(l => l.AppliesTo == "Interior" ? 1 : 0))
                            sp.Children.Add(LimitRow(l, null));
                }
                    if (limits != null && !limits.Limits.Any(l => l.Field is "max_thickness_mm" or "min_thickness_mm") &&
                        RequirementBuilder.ProjectCarbonLimit(_req, "Exterior") == null && RequirementBuilder.ProjectCarbonLimit(_req, "Interior") == null)
                        sp.Children.Add(Note("Wall thickness and embodied carbon: no limit set.", SpecSynthTheme.TextEyebrow));
                    if (!System.IO.File.Exists(ProjectRequirementsStore.FilePath))
                        sp.Children.Add(Note("These are the default values: nobody has saved project requirements on this computer yet.", SpecSynthTheme.Amber));
                    void OpenEditor()
                    {
                        var dialog = new RequirementsDialog();
                        Window? owner = Window.GetWindow(this);
                        if (owner != null && owner.IsVisible) dialog.Owner = owner;
                        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                        dialog.ShowDialog();
                        RequirementsChanged();
                    }
                    if (workflow)
                    {
                        // 2026-12-11 (user): same text size as the switch above (11), but an outline button so it does not
                        // look like a tab: brand-blue border and text, no fill; light blue tint under the mouse.
                        var editText = new TextBlock
                        {
                            Text = "✎  Edit project requirements", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Blue
                        };
                        var editButton = new Border
                        {
                            Child = editText, Background = Brushes.Transparent, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1.5),
                            CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 5, 12, 5), Cursor = Cursors.Hand,
                            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 2),
                            ToolTip = "Change the maximum U-values, wall thickness and embodied carbon for exterior and interior walls"
                        };
                        Brush hover = new SolidColorBrush(Color.FromArgb(0x22, 0x43, 0x61, 0xEE));
                        editButton.MouseEnter += (_, _) => editButton.Background = hover;
                        editButton.MouseLeave += (_, _) => editButton.Background = Brushes.Transparent;
                        OnPress(editButton, OpenEditor);
                        sp.Children.Add(editButton);
                    }
                    else
                    {
                        var edit = new TextBlock { Text = "Edit project requirements…", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
                        edit.MouseLeftButtonUp += (_, _) => OpenEditor();
                        sp.Children.Add(edit);
                    }
                    break;

                default:
                    sp.Children.Add(CodeInputs(compact));
                    if (limits == null) sp.Children.Add(Note(problem, SpecSynthTheme.Amber));
                    else
                    {
                        string url = CteData.Load(out _)?.HeSourceUrl ?? "";
                        if (workflow) sp.Children.Add(FunctionBoxes(limits.Limits, url));   // 2026-12-13: same boxes as Project requirement
                        else foreach (QueryLimit l in limits.Limits) sp.Children.Add(LimitRow(l, url));
                        sp.Children.Add(Note("Only U-values come from the code here. Fire (DB-SI) and sound (DB-HR) depend on use, height and rooms; " +
                                             "check them with the project's fire and acoustic engineer.", SpecSynthTheme.TextEyebrow));
                    }
                    break;
            }
            return bare ? sp : Panel(sp);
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

        /// <summary>
        /// 2026-12-13 (user: "Change the text size to be consistent. Use the text size for the thickness, carbon" and "make a box
        /// to organize information for exterior and interior"): workflow pane only. One box per wall Function with an
        /// "EXTERIOR WALLS" / "INTERIOR WALLS" label; inside, every limit (U, thickness, carbon) in the same size, without
        /// repeating the Function. The file path stays out of the source line (it is in the tooltip).
        /// </summary>
        private static UIElement FunctionBoxes(IEnumerable<QueryLimit> rows, string? url)
        {
            var sp = new StackPanel();
            foreach (IGrouping<string, QueryLimit> g in rows.GroupBy(l => l.AppliesTo == "" ? "All" : l.AppliesTo)
                                                            .OrderBy(g => g.Key == "Exterior" ? 0 : g.Key == "Interior" ? 1 : 2))
            {
                var inner = new StackPanel();
                inner.Children.Add(LayerVisuals.Tiny((g.Key + " walls").ToUpperInvariant(), SpecSynthTheme.Muted));
                foreach (QueryLimit l in g) inner.Children.Add(LimitRow(l, url, shortEvidence: true, showFunction: false));
                sp.Children.Add(new Border
                {
                    Child = inner, Background = Brushes.Transparent, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 9), Margin = new Thickness(0, 8, 0, 0)
                });
            }
            return sp;
        }

        /// <summary>"Exterior walls  max U ≤ 0.49 W/m²K" with its source underneath (and a link to the code PDF).</summary>
        /// <param name="large">Workflow pane (2026-12-11): bigger name and value, and no file path under a project requirement
        /// (the full evidence, path included, stays in the tooltip).</param>
        /// <param name="showFunction">false inside a Function box (FunctionBoxes): no "Exterior walls" in front.</param>
        private static UIElement LimitRow(QueryLimit l, string? url, bool large = false, bool shortEvidence = false, bool showFunction = true)
        {
            var sp = new StackPanel { Margin = new Thickness(0, large ? 10 : showFunction ? 7 : 6, 0, 0) };
            var top = new TextBlock { FontSize = large ? 15 : 12, TextWrapping = TextWrapping.Wrap };
            if (showFunction)
                top.Inlines.Add(new Run((l.AppliesTo == "" ? "All" : l.AppliesTo) + " walls  ") { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            // 2026-12-13: also wall thickness (min / max) and embodied carbon rows from the project requirements
            string what = l.Field switch
            {
                "max_thickness_mm" => "thickness ≤",
                "min_thickness_mm" => "thickness ≥",
                "max_gwp_kg_m2" => "carbon A1–A3 ≤",
                _ => "U ≤"
            };
            top.Inlines.Add(new Run($"{what} {l.Number?.ToString("0.###", CultureInfo.InvariantCulture)}")
            {
                Foreground = SpecSynthTheme.Accent, FontFamily = SpecSynthTheme.Mono, FontSize = large ? 20 : 12, FontWeight = large ? FontWeights.Bold : FontWeights.Normal
            });
            top.Inlines.Add(new Run(" " + l.Unit) { Foreground = SpecSynthTheme.Muted, FontSize = large ? 13 : 10.5 });
            sp.Children.Add(top);

            string ev = l.Evidence;
            if (url != null && url != "") ev = ev.Replace("; " + url, "");
            if (large || shortEvidence)
            {
                int path = ev.IndexOf(", saved in ", StringComparison.Ordinal);
                if (path > 0) ev = ev[..path];
            }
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

        // ---------------------------------------------------------------- embodied carbon limit (2026-12-13)

        /// <summary>
        /// PASS / FAIL / CANNOT VERIFY of a whole-wall carbon value (kg CO2e/m², EPD GWP-total A1–A3) against the project's
        /// carbon limit for that Function; null when no carbon limit applies. Not part of the wall type's overall status
        /// (that is the model check: U and thickness); carbon comes later from the backend and is shown as its own line.
        /// </summary>
        private (QueryCheckStatus Status, string Requirement, string Value)? CarbonCheck(string function, CarbonResult? carbon, string missing)
        {
            if (RequirementBuilder.ProjectCarbonLimit(_req, function) is not ProjectRequirement lim) return null;
            string req = $"carbon A1–A3 ≤ {lim.MaximumAllowedValue.ToString("0.#", CultureInfo.InvariantCulture)} {lim.Unit}" +
                         (function == "" ? "" : $" ({function.ToLowerInvariant()} walls)");
            if (carbon?.KgCo2eM2 is not double v)
                return (QueryCheckStatus.CannotVerify, req,
                    carbon == null ? missing : $"{carbon.CoveredLayers} of {carbon.TotalLayers} layers have an EPD");
            return (v <= lim.MaximumAllowedValue + 0.05 ? QueryCheckStatus.Pass : QueryCheckStatus.Fail, req,
                    v.ToString("0.#", CultureInfo.InvariantCulture) + " " + lim.Unit);
        }

        /// <summary>Stage 1 wall type row: "✓ carbon A1–A3 ≤ 40 kg CO2e/m² (exterior walls) · model: 35 kg CO2e/m²".</summary>
        private UIElement? CarbonCheckLine(InsightType t)
        {
            string missing = t.LayerProducts.Any(p => p.VariantId != null)
                ? (_typeCarbonLoading ? "reading EPD values…" : "EPD values not read (backend not reachable?)")
                : "no layer uses a material imported by SpecSynth, so no EPD is linked";
            _typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c);
            if (CarbonCheck(t.Facts.Function, c, missing) is not var (s, req, value)) return null;
            // EPD values are normally read when stage 1's carbon section opens; with a carbon limit they are needed here too.
            if (c == null && !_typeCarbonLoading && _insightsData != null && t.LayerProducts.Any(p => p.VariantId != null) && !_typeCarbon.ContainsKey(t.Facts.TypeId))
            {
                List<InsightType> linked = _insightsData.Types.Where(x => x.LayerProducts.Any(p => p.VariantId != null)).ToList();
                _typeCarbonLoading = true;   // shows "reading EPD values…" now; LoadTypeCarbon sets it again
                missing = "reading EPD values…";
                (s, value) = (QueryCheckStatus.CannotVerify, missing);
                Dispatcher.BeginInvoke(new Action(() => { _typeCarbonLoading = false; LoadTypeCarbon(linked); }));
            }
            Brush b = s == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : s == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.CannotVerify;
            var why = new TextBlock
            {
                FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
                ToolTip = "Project embodied-carbon requirement. EPD GWP-total A1–A3 per m² of wall, only when every layer has an EPD (backend carbon_ver2.py). " +
                          "Shown on its own: the wall's PASS / FAIL badge is the model check (U-value and thickness)."
            };
            why.Inlines.Add(new Run((s == QueryCheckStatus.Pass ? "✓ " : s == QueryCheckStatus.Fail ? "✕ " : "? ") + req) { Foreground = b });
            why.Inlines.Add(new Run("  ·  model: " + value) { Foreground = SpecSynthTheme.Muted });
            return why;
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

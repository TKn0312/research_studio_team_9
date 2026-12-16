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
    /// Step 6 "Project" (Project Insights, 2026-12-05): read-only overview of every wall in the model.
    /// Wall types with count, area and U; area share PASS / FAIL / CANNOT VERIFY against the U limit of the chosen
    /// requirements (same QueryCheckRules as the Model step); exterior area by facing direction (with yearly sun when a
    /// weather file is chosen); EPD carbon where every layer has an EPD; and how complete the layer data is (λ).
    /// Nothing in the model is changed. "Show" only selects and zooms, like the Model step.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private readonly StackPanel _projectBody = new() { Margin = new Thickness(14, 6, 14, 14) };
        private ProjectInsightsData? _insightsData;
        private string _insightsMessage = "";
        private bool _insightsRunning;
        private readonly Dictionary<long, CarbonResult?> _typeCarbon = new();
        private bool _typeCarbonLoading;

        private void RenderProject()
        {
            RenderProjectClassic();
            RefreshStage(Stage.Project);
            RefreshStage(Stage.Results);
        }

        private void RenderProjectClassic()
        {
            _projectBody.Children.Clear();
            _projectBody.Children.Add(SpecSynthTheme.Heading("Your", "project", 19));
            _projectBody.Children.Add(new TextBlock
            {
                Text = "All walls in the model at a glance: how much passes the U limit, which way the walls face, carbon where EPDs exist, and how complete the data is. Your model is not changed.",
                Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8)
            });
            _projectBody.Children.Add(RequirementsCard(compact: true));

            var read = SpecSynthTheme.CreatePrimaryButton(_insightsRunning ? "Reading the walls…" : _insightsData == null ? "Read all walls in the model  ›" : "Read again  ›");
            read.HorizontalAlignment = HorizontalAlignment.Stretch;
            read.Margin = new Thickness(0, 8, 0, 0);
            read.IsEnabled = !_insightsRunning && _event != null;
            read.Click += (_, _) => ReadProject();
            _projectBody.Children.Add(read);
            if (_event == null) _projectBody.Children.Add(Note("Only works inside Revit.", SpecSynthTheme.Muted));
            if (_insightsMessage != "") _projectBody.Children.Add(Note(_insightsMessage, SpecSynthTheme.Amber));
            if (_insightsData == null || _insightsData.Types.Count == 0) return;

            ProjectInsightsData d = _insightsData;
            var (req, _, reqSummary) = CurrentLimits();
            List<InsightType> ext = d.Types.Where(t => t.Facts.Function == "Exterior").ToList();

            // ---- headline tiles
            var (uMean, uArea, uLeft) = ProjectInsightsCalc.AreaWeightedU(ext);
            var tiles = new UniformGrid2();
            tiles.Add(Tile("WALLS", d.WallCount.ToString(CultureInfo.InvariantCulture), "", null, $"{d.Types.Count} wall types"));
            tiles.Add(Tile("WALL AREA", d.AreaM2.ToString("0", CultureInfo.InvariantCulture), "m²", null, $"exterior {ext.Sum(t => t.AreaM2):0} m² · net, openings cut"));
            tiles.Add(Tile("MEAN U · EXTERIOR", uMean is double um ? um.ToString("0.###", CultureInfo.InvariantCulture) : "–", "W/m²K", null,
                uMean == null ? "CANNOT VERIFY: no exterior wall with U and area" : $"area-weighted over {uArea:0} m²" + (uLeft > 0 ? $" · {uLeft:0} m² without U left out" : "")));
            double? lam = ProjectInsightsCalc.LambdaCompleteness(d.Types);
            tiles.Add(Tile("LAYERS WITH λ", lam is double l ? (l * 100).ToString("0", CultureInfo.InvariantCulture) : "–", "%",
                lam is double l2 && l2 < 0.999 ? SpecSynthTheme.Amber : null,
                $"{d.Types.Sum(t => t.LayersWithLambda)} of {d.Types.Sum(t => t.LayerCount)} layers · λ is needed for U"));
            _projectBody.Children.Add(tiles.Build());

            // ---- PASS / FAIL / CANNOT VERIFY by area (U limit only)
            var checks = new List<(InsightType, QueryCheckStatus)>();
            var noLimit = new List<InsightType>();
            foreach (InsightType t in d.Types)
            {
                List<QueryLimit> lim = req == null ? new() : RequirementBuilder.ForFunction(req, t.Facts.Function).Limits.Where(x => x.Field == "max_u_value").ToList();
                if (lim.Count == 0) { noLimit.Add(t); continue; }
                checks.Add((t, QueryCheckRules.Check(t.Facts, lim).Overall));
            }
            _projectBody.Children.Add(Section("U-VALUE CHECK BY AREA"));
            if (checks.Count == 0)
                _projectBody.Children.Add(Note(req == null ? "Choose requirements above (for example Building code) to check the walls." : "No U limit applies to these walls' Function.", SpecSynthTheme.Muted));
            else
            {
                Dictionary<QueryCheckStatus, double> by = ProjectInsightsCalc.AreaByStatus(checks);
                _projectBody.Children.Add(StatusBar(by));
                _projectBody.Children.Add(Note($"Checked against: {reqSummary}. Each wall type gets one status; its whole area counts." +
                    (noLimit.Count > 0 ? $" {noLimit.Sum(t => t.AreaM2):0} m² ({noLimit.Count} types, e.g. interior) have no U limit and are left out." : ""), SpecSynthTheme.Muted));
            }

            // ---- orientation (+ sun from the weather file)
            _projectBody.Children.Add(Section("EXTERIOR WALL AREA BY FACING DIRECTION"));
            _projectBody.Children.Add(CompassBars(ProjectInsightsCalc.AreaByCompass(ext)));
            _projectBody.Children.Add(EpwButton(RenderProject));
            _projectBody.Children.Add(EpwLine());
            if (_epw != null)
            {
                double loss = ext.Where(t => t.Facts.UValue != null).Sum(t => t.Facts.UValue!.Value * t.AreaM2) * _epwHdd * 24 / 1000.0;
                double lossLeft = ext.Where(t => t.Facts.UValue == null).Sum(t => t.AreaM2);
                double sun = ext.SelectMany(t => t.Walls).Where(w => w.AzimuthDeg != null && w.AreaM2 != null)
                    .Sum(w => ClimateEstimator.FacadeIrradianceKWhM2(_epw, w.AzimuthDeg!.Value) * w.AreaM2!.Value);
                var ct = new UniformGrid2();
                ct.Add(Tile("HEAT LOSS · EXTERIOR", loss.ToString("0", CultureInfo.InvariantCulture), "kWh/yr", null,
                    "Σ U·A × HDD" + (lossLeft > 0 ? $" · {lossLeft:0} m² without U not counted" : "")));
                ct.Add(Tile("SUN · EXTERIOR", (sun / 1000).ToString("0.#", CultureInfo.InvariantCulture), "MWh/yr", null, "each wall by the way it faces"));
                _projectBody.Children.Add(ct.Build());
                _projectBody.Children.Add(Note("Simplified estimate (steady state, HDD base 18 °C, isotropic sky), not an energy simulation.", SpecSynthTheme.Muted));
            }

            // ---- carbon
            _projectBody.Children.Add(Section("EMBODIED CARBON · EPD A1–A3"));
            _projectBody.Children.Add(CarbonSummary(d));

            // ---- wall types
            _projectBody.Children.Add(Section("WALL TYPES"));
            foreach (InsightType t in d.Types.OrderByDescending(t => t.AreaM2))
            {
                QueryCheckStatus? st = checks.Where(c => c.Item1 == t).Select(c => (QueryCheckStatus?)c.Item2).FirstOrDefault();
                _projectBody.Children.Add(TypeRow(t, st));
            }
        }

        /// <param name="then">Runs after a successful reading (2026-12-11: "Show in 3D" reads the model first, then shows it).
        /// Not run when the read failed or already timed out.</param>
        private void ReadProject(Action? then = null)
        {
            if (_event == null) return;
            _insightsRunning = true; _insightsMessage = "";
            _projectStageMsg = "";   // 2026-12-11: an old "Selected … wall(s)" line must not look like this reading's result
            RenderProject();
            StartReadTimeout();   // stage 1 (2026-12-09): never stays on "Reading…" for ever
            _handler.RequestInsights((data, msg) => Dispatcher.BeginInvoke(new Action(() =>
            {
                bool stillWaiting = _insightsRunning;   // false when the 30 s timeout already gave up
                ReadFinished();
                _insightsRunning = false;
                _insightsData = data;
                _insightsMessage = msg;
                _typeCarbon.Clear();
                OnInsightsRead(data);   // stages: keeps the first reading for before / after
                if (_current == Step.Project || !_classicMode) RenderProject();
                if (!_classicMode) RefreshStage(Stage.Fix);   // 2026-12-11: stage 2 now lists the walls (FixWallLists)
                if (then != null && stillWaiting && data != null && data.Types.Count > 0) then();
            })));
            _event.Raise();
        }

        private UIElement CarbonSummary(ProjectInsightsData d)
        {
            List<InsightType> linked = d.Types.Where(t => t.LayerProducts.Any(p => p.VariantId != null)).ToList();
            if (linked.Count == 0)
                return Note("CANNOT VERIFY: no wall layer uses a material imported by SpecSynth, so no EPD is linked. Import products with the Material Importer to see carbon.", SpecSynthTheme.Muted);
            if (!_typeCarbonLoading && linked.Any(t => !_typeCarbon.ContainsKey(t.Facts.TypeId))) LoadTypeCarbon(linked);
            if (linked.Any(t => !_typeCarbon.ContainsKey(t.Facts.TypeId))) return Note("Reading EPD values…", SpecSynthTheme.Muted);

            var full = linked.Where(t => _typeCarbon[t.Facts.TypeId]?.KgCo2eM2 != null).ToList();
            double total = full.Sum(t => _typeCarbon[t.Facts.TypeId]!.KgCo2eM2!.Value * t.AreaM2);
            double fullArea = full.Sum(t => t.AreaM2);
            var sp = new StackPanel();
            if (full.Count > 0)
            {
                var ct = new UniformGrid2();
                ct.Add(Tile("CARBON A1–A3", (total / 1000).ToString("0.0", CultureInfo.InvariantCulture), "t CO2e", null, $"{full.Count} wall types · {fullArea:0} m²"));
                ct.Add(Tile("NOT COUNTED", (d.AreaM2 - fullArea).ToString("0", CultureInfo.InvariantCulture), "m²", SpecSynthTheme.Amber, "walls without an EPD for every layer: CANNOT VERIFY"));
                sp.Children.Add(ct.Build());
            }
            else
                sp.Children.Add(Note($"CANNOT VERIFY: {linked.Count} wall type(s) have some SpecSynth materials, but none has an EPD for every layer.", SpecSynthTheme.Muted));
            sp.Children.Add(Note("A total only for wall types where every layer has an EPD. GWP-total counts carbon stored in bio-based layers as negative in A1–A3.", SpecSynthTheme.Muted));

            // 2026-12-13: against the project's embodied-carbon limit (per m² of wall, by Function), when one is set
            var byStatus = new Dictionary<QueryCheckStatus, (int Types, double Area)>();
            foreach (InsightType t in d.Types)
            {
                _typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c);
                if (CarbonCheck(t.Facts.Function, c, "no EPD") is not var (s, _, _)) continue;
                byStatus.TryGetValue(s, out var n);
                byStatus[s] = (n.Types + 1, n.Area + t.AreaM2);
            }
            if (byStatus.Count > 0)
            {
                string Part(QueryCheckStatus s, string label) =>
                    byStatus.TryGetValue(s, out var n) ? $"{label} {n.Types} type(s), {n.Area:0} m²" : "";
                string text = string.Join(" · ", new[] { Part(QueryCheckStatus.Pass, "PASS"), Part(QueryCheckStatus.Fail, "FAIL"), Part(QueryCheckStatus.CannotVerify, "CANNOT VERIFY") }.Where(x => x != ""));
                string limits = string.Join(", ", new[] { "Exterior", "Interior" }
                    .Select(fn => RequirementBuilder.ProjectCarbonLimit(_req, fn) is SpecSynthAI.Requirements.ProjectRequirement r
                        ? $"{fn.ToLowerInvariant()} ≤ {r.MaximumAllowedValue.ToString("0.#", CultureInfo.InvariantCulture)}" : null)
                    .Where(x => x != null));
                sp.Children.Add(Note($"Project carbon limit ({limits} kg CO2e/m²): {text}.",
                    byStatus.ContainsKey(QueryCheckStatus.Fail) ? SpecSynthTheme.Red : SpecSynthTheme.Muted));
            }
            return sp;
        }

        private async void LoadTypeCarbon(List<InsightType> linked)
        {
            _typeCarbonLoading = true;
            foreach (InsightType t in linked)
            {
                if (_typeCarbon.ContainsKey(t.Facts.TypeId)) continue;
                try { _typeCarbon[t.Facts.TypeId] = await Ver2BackendClient.GetLayersCarbonAsync(t.LayerProducts); }
                catch { _typeCarbon[t.Facts.TypeId] = null; }
            }
            _typeCarbonLoading = false;
            if (_current == Step.Project || !_classicMode) RenderProject();
            if (_fixWin != null) RenderFixWindow();   // 2026-12-13: the Fix window shows the project carbon limit check
        }

        private static TextBlock Section(string text)
        {
            var t = LayerVisuals.Tiny(text, SpecSynthTheme.Muted);
            t.Margin = new Thickness(0, 14, 0, 4);
            return t;
        }

        private static UIElement StatusBar(Dictionary<QueryCheckStatus, double> by)
        {
            double sum = by.Values.Sum();
            var sp = new StackPanel();
            var g = new Grid { Height = 12, Margin = new Thickness(0, 2, 0, 4) };
            var parts = new[] { (QueryCheckStatus.Pass, SpecSynthTheme.Teal, "PASS"), (QueryCheckStatus.Fail, SpecSynthTheme.Red, "FAIL"), (QueryCheckStatus.CannotVerify, SpecSynthTheme.CannotVerify, "CANNOT VERIFY") };
            int col = 0;
            foreach (var (s, brush, _) in parts)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, by[s]), GridUnitType.Star) });
                var b = new Border { Background = brush, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 1, 0) };
                Grid.SetColumn(b, col++);
                g.Children.Add(b);
            }
            sp.Children.Add(g);
            var legend = new WrapPanel();
            foreach (var (s, brush, label) in parts)
                legend.Children.Add(Pill($"{label} {by[s]:0} m² · {(sum > 0 ? by[s] / sum * 100 : 0):0}%", brush));
            sp.Children.Add(legend);
            return sp;
        }

        private static UIElement CompassBars(Dictionary<string, double> area)
        {
            double max = Math.Max(1, area.Values.Max());
            var sp = new StackPanel();
            foreach (string k in ProjectInsightsCalc.Compass8.Append("?"))
            {
                if (k == "?" && area[k] <= 0) continue;
                var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                row.Children.Add(new TextBlock { Text = k == "?" ? "n/a" : k, FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Foreground = SpecSynthTheme.Muted, ToolTip = k == "?" ? "curved walls or no direction" : null });
                var bar = new Grid();
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(area[k], GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(max - area[k], GridUnitType.Star) });
                bar.Children.Add(new Border { Background = SpecSynthTheme.Blue, Height = 9, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center });
                Grid.SetColumn(bar, 1);
                row.Children.Add(bar);
                var v = new TextBlock { Text = area[k].ToString("0", CultureInfo.InvariantCulture) + " m²", FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Foreground = SpecSynthTheme.Ink, HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetColumn(v, 2);
                row.Children.Add(v);
                sp.Children.Add(row);
            }
            return sp;
        }

        private UIElement TypeRow(InsightType t, QueryCheckStatus? st)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            var show = new TextBlock { Text = "Show", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(8, 0, 0, 0) };
            show.MouseLeftButtonUp += (_, _) =>
            {
                if (_event == null) return;
                _handler.RequestShow(t.Walls.Select(w => w.Id), _ => { });
                _event.Raise();
            };
            DockPanel.SetDock(show, Dock.Right);
            head.Children.Add(show);
            if (st is QueryCheckStatus s)
            {
                var pill = SpecSynthTheme.CreateStatusPill(QueryCheckRules.StatusText(s), s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CV");
                pill.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(pill, Dock.Right);
                head.Children.Add(pill);
            }
            head.Children.Add(new TextBlock { Text = t.Facts.TypeName, Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(head);
            string u = t.Facts.UValue is double uv ? $"U {uv:0.###} W/m²K"
                : t.Facts.UValueUpperBound is double ub ? $"U ≤ {ub:0.###} W/m²K (safe side: layers without λ counted as 0)"   // 2026-12-16
                : "U: CANNOT VERIFY" + (t.Facts.UProblem == "" ? "" : $" ({t.Facts.UProblem})");
            string carbon = _typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c) && c != null
                ? c.KgCo2eM2 is double k ? $" · {k:0.#} kg CO2e/m²" : $" · carbon {c.CoveredLayers}/{c.TotalLayers} layers"
                : "";
            sp.Children.Add(new TextBlock
            {
                Text = $"{(t.Facts.Function == "" ? "?" : t.Facts.Function)} · {t.Walls.Count} wall(s) · {t.AreaM2:0.#} m²" + (t.WallsWithoutArea > 0 ? $" ({t.WallsWithoutArea} without area)" : "") +
                       $" · {u} · λ {t.LayersWithLambda}/{t.LayerCount} layers{carbon}",
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });
            if (CarbonCheckLine(t) is UIElement carbonLine) sp.Children.Add(carbonLine);   // 2026-12-13: project carbon limit
            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5)
            };
        }
    }
}

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Events;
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
    /// The architect's workflow (user request 2026-12-05), on top of the 6 classic steps (kept under "Advanced"):
    /// 1 Project  - read the model on open; every wall type with PASS / FAIL / CANNOT VERIFY and why, code, values, EPD carbon.
    /// 2 Fix      - one wall: why it fails, the question asked for it, options filtered Real products / Computed / Web,
    ///              personalise, then "Create wall type in Revit" (asks first, undo-able; placed walls are NOT changed).
    /// 3 Results  - before / after, the new types, export pointer, and the Companion (website unchanged).
    /// Uses the same rules (QueryCheckRules, RequirementBuilder), optimiser and U rule as the classic steps.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private enum Stage { Project, Fix, Results }

        private static bool _classicMode;   // session-wide: the pane opens the way it was left
        private Stage _stage = Stage.Project;
        private readonly Dictionary<Stage, ScrollViewer> _stageViews = new();
        private readonly Dictionary<Stage, StackPanel> _stageBodies = new();
        private readonly ContentControl _stageBar = new() { Margin = new Thickness(14, 10, 14, 4) };
        private readonly TextBlock _classicBack = new()
        {
            Text = "‹  Back to the 3-stage view", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand,
            Margin = new Thickness(14, 8, 14, 0)
        };
        private bool _rulesOpen, _autoReadDone;
        private string _projectStageMsg = "";
        private ProjectInsightsData? _insightsFirst;

        private const string KindReal = "Real products", KindComputed = "Computed", KindWeb = "Web";

        // ================================================================ chrome

        private void BuildStageChrome(DockPanel root)
        {
            DockPanel.SetDock(_classicBack, Dock.Top);
            root.Children.Add(_classicBack);
            _classicBack.MouseLeftButtonUp += (_, _) => SetClassic(false);
            DockPanel.SetDock(_stageBar, Dock.Top);
            root.Children.Add(_stageBar);
        }

        private void AddStageViews(Grid host)
        {
            foreach (Stage s in new[] { Stage.Project, Stage.Fix, Stage.Results })
            {
                var body = new StackPanel { Margin = new Thickness(14, 6, 14, 14) };
                var sv = new ScrollViewer
                {
                    Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed
                };
                _stageBodies[s] = body;
                _stageViews[s] = sv;
                host.Children.Add(sv);
            }
        }

        private static string StageLabel(Stage s) => s switch { Stage.Project => "1 · Project", Stage.Fix => "2 · Fix a wall", _ => "3 · Results" };

        private void PaintChrome()
        {
            _stepper.Visibility = _classicMode ? Visibility.Visible : Visibility.Collapsed;
            _classicBack.Visibility = _classicMode ? Visibility.Visible : Visibility.Collapsed;
            _stageBar.Visibility = _classicMode ? Visibility.Collapsed : Visibility.Visible;
            _stageBar.Content = StageTabs();
        }

        /// <summary>
        /// The 1 · 2 · 3 tab strip. Looks like <see cref="Segmented"/> but switches on mouse-DOWN (tab behaviour):
        /// in Revit the mouse-up of the shared Segmented did not reach this strip after a while (2026-12-05 test),
        /// while it worked offline. Errors are written to %TEMP%\SpecSynth_ver2_pane.log instead of being lost.
        /// </summary>
        private UIElement StageTabs()
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            var outer = new Border
            {
                Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = g, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Stage[] stages = { Stage.Project, Stage.Fix, Stage.Results };
            for (int i = 0; i < stages.Length; i++)
            {
                Stage s = stages[i];
                bool on = s == _stage;
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var b = new Border
                {
                    Background = on ? SpecSynthTheme.Blue : Brushes.Transparent, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 3, 10, 4), Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = StageLabel(s), FontSize = 11, Foreground = on ? Brushes.White : SpecSynthTheme.Muted, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, IsHitTestVisible = false }
                };
                b.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    if (s == _stage && !_classicMode) return;
                    // Let the press finish first, then rebuild (the strip itself is replaced by ShowStage).
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { ShowStage(s); }
                        catch (Exception ex) { PaneLog("ShowStage(" + s + ") failed: " + ex); }
                    }));
                };
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            return outer;
        }

        private static void PaneLog(string text)
        {
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SpecSynth_ver2_pane.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}"); }
            catch { /* logging must never break the pane */ }
        }

        private void SetClassic(bool on, bool show = true)
        {
            _classicMode = on;
            PaintChrome();
            if (!show) return;
            if (on) Show(Step.Ask);
            else ShowStage(_stage);
        }

        private void ShowStage(Stage s)
        {
            _classicMode = false;
            _stage = s;
            foreach (ScrollViewer v in _views.Values) v.Visibility = Visibility.Collapsed;
            foreach (var (st, v) in _stageViews) v.Visibility = st == s ? Visibility.Visible : Visibility.Collapsed;
            PaintChrome();
            if (s == Stage.Project) AutoReadProject();
            if (s == Stage.Project) RenderProject();          // refreshes this stage too
            else if (s == Stage.Fix) RenderOptimise();       // computes the limits, then refreshes this stage
            else RenderResultsStage();
            _stageViews[s].ScrollToTop();
        }

        /// <summary>Rebuild a stage if it is the one on screen (called after the classic renders).</summary>
        private void RefreshStage(Stage s)
        {
            if (_classicMode || _stage != s || !_stageBodies.ContainsKey(s)) return;
            if (s == Stage.Project) RenderProjectStage();
            else if (s == Stage.Fix) RenderFixStage();
            else RenderResultsStage();
        }

        private void AutoReadProject()
        {
            if (_classicMode || _autoReadDone || _event == null || _insightsData != null || _insightsRunning) return;
            _autoReadDone = true;   // once per pane; "Read again" is always there
            ReadProject();
        }

        private void OnInsightsRead(ProjectInsightsData? data)
        {
            if (data != null && data.Types.Count > 0 && _insightsFirst == null) _insightsFirst = data;
            if (data == null) _autoReadDone = false;   // e.g. no project open yet: try again next time stage 1 is shown
        }

        /// <summary>One line with the rules every stage uses; opens the full "Requirements from" card.</summary>
        private UIElement RulesBar()
        {
            var (limits, problem, summary) = CurrentLimits();
            var head = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            head.Inlines.Add(new Run("RULES  ") { FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = SpecSynthTheme.Muted });
            head.Inlines.Add(new Run(limits == null ? problem : summary) { Foreground = limits == null ? SpecSynthTheme.Amber : SpecSynthTheme.Ink });
            head.Inlines.Add(new Run(_rulesOpen ? "   close" : "   change") { Foreground = SpecSynthTheme.Accent });
            var exp = new Expander { Header = head, IsExpanded = _rulesOpen, Foreground = SpecSynthTheme.Muted, Content = _rulesOpen ? RequirementsCard(compact: false) : null };
            exp.Expanded += (_, _) => { _rulesOpen = true; exp.Content = RequirementsCard(compact: false); };
            exp.Collapsed += (_, _) => _rulesOpen = false;
            return new Border
            {
                Child = exp, Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 4, 0, 8)
            };
        }

        private UIElement StageFooter()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            sp.Children.Add(Section("ADVANCED"));
            var classic = new TextBlock
            {
                Text = "Classic 6-step view (ask a question, cluster map, PDF cutsheet, model check) ›", Foreground = SpecSynthTheme.TextEyebrow,
                FontSize = 10.5, Cursor = Cursors.Hand, TextWrapping = TextWrapping.Wrap
            };
            classic.MouseLeftButtonUp += (_, _) => SetClassic(true);
            sp.Children.Add(classic);
            sp.Children.Add(AdvancedLink());
            return sp;
        }

        private static UIElement Status(QueryCheckStatus s)
        {
            var p = SpecSynthTheme.CreateStatusPill(QueryCheckRules.StatusText(s), s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CV");
            p.Margin = new Thickness(8, 0, 0, 0);
            return p;
        }

        // ================================================================ 1 project

        /// <summary>Full check of one wall type against the current rules (all limits that apply to its Function), or null when none applies.</summary>
        private WallTypeCheckResult? CheckType(ModelWallFacts facts, LastQuery? req)
        {
            if (req == null) return null;
            List<QueryLimit> lim = RequirementBuilder.ForFunction(req, facts.Function).Limits.Where(l => !QueryCheckRules.CatalogueOnly.Contains(l.Field)).ToList();
            return lim.Count == 0 ? null : QueryCheckRules.Check(facts, lim);
        }

        private void RenderProjectStage()
        {
            StackPanel body = _stageBodies[Stage.Project];
            body.Children.Clear();
            body.Children.Add(SpecSynthTheme.Heading("Your", "project", 19));
            body.Children.Add(RulesBar());

            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var read = new TextBlock
            {
                Text = _insightsRunning ? "Reading the walls…" : _insightsData == null ? "Read my project  ›" : "Read again",
                Foreground = SpecSynthTheme.Accent, FontSize = 11.5, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 16, 0)
            };
            read.MouseLeftButtonUp += (_, _) => { if (!_insightsRunning) ReadProject(); };
            actions.Children.Add(read);
            if (_insightsData != null)
            {
                var colour = new TextBlock { Text = "◐ Colour walls in view", Foreground = SpecSynthTheme.Accent, FontSize = 11.5, Cursor = Cursors.Hand, ToolTip = "Green PASS, red FAIL, blue CANNOT VERIFY in the active view. Only view graphics; reset with Check › Compliance Mode." };
                colour.MouseLeftButtonUp += (_, _) => ColourWallsInView();
                actions.Children.Add(colour);
            }
            body.Children.Add(actions);
            if (_event == null) body.Children.Add(Note("Reading the model only works inside Revit.", SpecSynthTheme.Muted));
            if (_insightsMessage != "") body.Children.Add(Note(_insightsMessage, SpecSynthTheme.Amber));
            if (_projectStageMsg != "") body.Children.Add(Note(_projectStageMsg, SpecSynthTheme.Muted));

            ProjectInsightsData? d = _insightsData;
            if (d == null || d.Types.Count == 0) { body.Children.Add(StageFooter()); return; }

            var (req, _, reqSummary) = CurrentLimits();
            List<InsightType> ext = d.Types.Where(t => t.Facts.Function == "Exterior").ToList();
            body.Children.Add(Note(d.DocumentTitle, SpecSynthTheme.Muted));

            // headline values (same calculations as the classic Project step)
            var (uMean, uArea, uLeft) = ProjectInsightsCalc.AreaWeightedU(ext);
            var tiles = new UniformGrid2();
            tiles.Add(Tile("WALLS", d.WallCount.ToString(CultureInfo.InvariantCulture), "", null, $"{d.Types.Count} wall types"));
            tiles.Add(Tile("WALL AREA", d.AreaM2.ToString("0", CultureInfo.InvariantCulture), "m²", null, $"exterior {ext.Sum(t => t.AreaM2):0} m²"));
            tiles.Add(Tile("MEAN U · EXTERIOR", uMean is double um ? um.ToString("0.###", CultureInfo.InvariantCulture) : "–", "W/m²K", null,
                uMean == null ? "CANNOT VERIFY: no exterior wall with U and area" : $"area-weighted over {uArea:0} m²" + (uLeft > 0 ? $" · {uLeft:0} m² without U left out" : "")));
            double? lam = ProjectInsightsCalc.LambdaCompleteness(d.Types);
            tiles.Add(Tile("LAYERS WITH λ", lam is double l ? (l * 100).ToString("0", CultureInfo.InvariantCulture) : "–", "%",
                lam is double l2 && l2 < 0.999 ? SpecSynthTheme.Amber : null, $"{d.Types.Sum(t => t.LayersWithLambda)} of {d.Types.Sum(t => t.LayerCount)} layers"));
            body.Children.Add(tiles.Build());

            // PASS / FAIL / CANNOT VERIFY by area (U limit, as in the classic step)
            var uChecks = new List<(InsightType, QueryCheckStatus)>();
            foreach (InsightType t in d.Types)
            {
                List<QueryLimit> lim = req == null ? new() : RequirementBuilder.ForFunction(req, t.Facts.Function).Limits.Where(x => x.Field == "max_u_value").ToList();
                if (lim.Count > 0) uChecks.Add((t, QueryCheckRules.Check(t.Facts, lim).Overall));
            }
            body.Children.Add(Section("U-VALUE CHECK BY AREA"));
            if (uChecks.Count == 0) body.Children.Add(Note(req == null ? "Choose the rules above to check the walls." : "No U limit applies to these walls' Function.", SpecSynthTheme.Muted));
            else
            {
                body.Children.Add(StatusBar(ProjectInsightsCalc.AreaByStatus(uChecks)));
                body.Children.Add(Note($"Against: {reqSummary}.", SpecSynthTheme.TextEyebrow));
            }

            // wall types: FAIL first, each with why
            body.Children.Add(Section("WALL TYPES · WHY · FIX"));
            var rows = d.Types.Select(t => (T: t, R: CheckType(t.Facts, req)))
                .OrderBy(x => x.R == null ? 3 : x.R.Overall == QueryCheckStatus.Fail ? 0 : x.R.Overall == QueryCheckStatus.CannotVerify ? 1 : 2)
                .ThenByDescending(x => x.T.AreaM2).ToList();
            foreach (var (t, r) in rows) body.Children.Add(StageTypeRow(t, r, req != null));

            // carbon (EPD) and orientation / climate
            body.Children.Add(Section("EMBODIED CARBON · EPD A1–A3"));
            body.Children.Add(CarbonSummary(d));
            body.Children.Add(Section("EXTERIOR WALL AREA BY FACING DIRECTION"));
            body.Children.Add(CompassBars(ProjectInsightsCalc.AreaByCompass(ext)));
            body.Children.Add(EpwButton(RenderProject));
            body.Children.Add(EpwLine());
            if (_epw != null)
            {
                double loss = ext.Where(t => t.Facts.UValue != null).Sum(t => t.Facts.UValue!.Value * t.AreaM2) * _epwHdd * 24 / 1000.0;
                double sun = ext.SelectMany(t => t.Walls).Where(w => w.AzimuthDeg != null && w.AreaM2 != null)
                    .Sum(w => ClimateEstimator.FacadeIrradianceKWhM2(_epw, w.AzimuthDeg!.Value) * w.AreaM2!.Value);
                var ct = new UniformGrid2();
                ct.Add(Tile("HEAT LOSS · EXTERIOR", loss.ToString("0", CultureInfo.InvariantCulture), "kWh/yr", null, "Σ U·A × HDD"));
                ct.Add(Tile("SUN · EXTERIOR", (sun / 1000).ToString("0.#", CultureInfo.InvariantCulture), "MWh/yr", null, "each wall by the way it faces"));
                body.Children.Add(ct.Build());
                body.Children.Add(Note("Simplified estimate (steady state, HDD base 18 °C, isotropic sky), not an energy simulation.", SpecSynthTheme.Muted));
            }
            body.Children.Add(StageFooter());
        }

        private UIElement StageTypeRow(InsightType t, WallTypeCheckResult? r, bool haveRules)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            if (r != null) { var p = Status(r.Overall); DockPanel.SetDock(p, Dock.Right); head.Children.Add(p); }
            head.Children.Add(new TextBlock { Text = t.Facts.TypeName, Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = t.Facts.TypeName });
            sp.Children.Add(head);

            string u = t.Facts.UValue is double uv ? $"U {uv:0.###} W/m²K" : "U CANNOT VERIFY";
            string carbon = _typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c) && c != null
                ? c.KgCo2eM2 is double k ? $" · {k:0.#} kg CO2e/m²" : $" · EPD {c.CoveredLayers}/{c.TotalLayers} layers" : "";
            sp.Children.Add(new TextBlock
            {
                Text = $"{(t.Facts.Function == "" ? "?" : t.Facts.Function)} · {t.Walls.Count} wall(s) · {t.AreaM2:0.#} m² · " +
                       $"{(t.Facts.ThicknessMm is double mm ? mm.ToString("0", CultureInfo.InvariantCulture) + " mm · " : "")}{u}{carbon}",
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });

            if (r == null) { if (haveRules) sp.Children.Add(Note("No rule applies to this wall's Function.", SpecSynthTheme.TextEyebrow)); }
            else
                foreach (QueryCheckItem i in r.Items)
                {
                    Brush b = i.Status == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : i.Status == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.Amber;
                    var why = new TextBlock { FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), ToolTip = i.Evidence };
                    why.Inlines.Add(new Run((i.Status == QueryCheckStatus.Pass ? "✓ " : i.Status == QueryCheckStatus.Fail ? "✕ " : "? ") + i.Requirement) { Foreground = b });
                    why.Inlines.Add(new Run("  ·  model: " + i.ModelValue) { Foreground = SpecSynthTheme.Muted });
                    sp.Children.Add(why);
                }

            var links = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (!t.Facts.IsCurtainOrStacked && t.Walls.Count > 0)
            {
                var fix = new TextBlock
                {
                    Text = r?.Overall == QueryCheckStatus.Pass ? "Improve this wall ›" : "Fix this wall ›", FontSize = 11, Cursor = Cursors.Hand,
                    Foreground = r?.Overall == QueryCheckStatus.Pass ? SpecSynthTheme.Accent : SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 14, 0)
                };
                fix.MouseLeftButtonUp += (_, _) => FixType(t);
                links.Children.Add(fix);
            }
            else if (t.Facts.IsCurtainOrStacked) links.Children.Add(Note("Curtain / stacked wall: no layers to change.", SpecSynthTheme.TextEyebrow));
            var show = new TextBlock { Text = "Show in model", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand };
            show.MouseLeftButtonUp += (_, _) =>
            {
                if (_event == null) return;
                _handler.RequestShow(t.Walls.Select(w => w.Id), m => Dispatcher.BeginInvoke(new Action(() => { _projectStageMsg = m; RenderProject(); })));
                _event.Raise();
            };
            links.Children.Add(show);
            sp.Children.Add(links);

            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                BorderBrush = r?.Overall == QueryCheckStatus.Fail ? SpecSynthTheme.FailBorder : SpecSynthTheme.Line,
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5)
            };
        }

        /// <summary>Same as the classic Model step's Check + Colour: runs the check against the current rules, then colours the view.</summary>
        private void ColourWallsInView()
        {
            if (_event == null) return;
            var (limits, problem, _) = CurrentLimits();
            if (limits == null) { _projectStageMsg = problem; RenderProject(); return; }
            _projectStageMsg = "Colouring the walls…";
            RenderProject();
            _handler.RequestCheck(limits, (res, msg) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (res == null) { _projectStageMsg = msg; RenderProject(); return; }
                _handler.RequestColour(m => Dispatcher.BeginInvoke(new Action(() => { _projectStageMsg = m; RenderProject(); })));
                _event.Raise();
            })));
            _event.Raise();
        }

        // ================================================================ 2 fix a wall

        /// <summary>One option in stage 2: a new layer in the picked wall, or a whole catalogue wall.</summary>
        private sealed class FixChoice
        {
            public string Kind { get; init; } = KindComputed;
            public string Title { get; init; } = "";
            public string Evidence { get; init; } = "";
            public string Label { get; init; } = "";         // PRELIMINARY / verified / partly verified …
            public string Material { get; init; } = "";
            public double? Lambda { get; init; }
            public double LayerMm { get; set; }               // editable in Personalise (layer options)
            public AiAssemblyMatch? Wall { get; init; }        // whole catalogue wall
            public string Key { get; init; } = "";
        }

        private sealed record CreatedType(string Name, long? TypeId, string From, string Kind, double? U, double WallMm, string Evidence, string Label);

        private bool _fixReading, _fixSearching, _fixRunning, _fixApplying, _fixShowAll;
        private bool _showReal = true, _showComputed = true, _showWeb = true;
        private string _fixAsk = "", _fixSearchMsg = "", _fixRunMsg = "", _fixName = "", _fixApplyMsg = "";
        private Brush _fixApplyColour = SpecSynthTheme.Muted;
        private AiQueryResponse? _fixResponse;
        private List<Option> _fixGeneric = new(), _fixCatalogue = new();
        private FixChoice? _fixChoice;
        private int _fixToken;
        private readonly List<CreatedType> _createdTypes = new();

        private void FixType(InsightType t)
        {
            if (_event == null || t.Walls.Count == 0) return;
            _fixReading = true;
            _optWall = null; _optPick = null;
            ShowStage(Stage.Fix);
            _handler.RequestReadWall(t.Walls[0].Id, (r, fn) => Dispatcher.BeginInvoke(new Action(() => UseWall(r, fn))));
            _event.Raise();
        }

        private string DefaultAsk()
        {
            string what = _optWallFunction == "Exterior" ? "External wall" : _optWallFunction == "Interior" ? "Interior partition" : "Wall";
            string s = what;
            if (_optHandOff?.MaxUValue is double mu) s += " U-value below " + mu.ToString("0.###", CultureInfo.InvariantCulture);
            if (ParseMaxWall() is double mw) s += $" under {mw:0} mm";
            return s;
        }

        /// <summary>After a wall arrives in stage mode: ask the catalogue and run both optimiser engines (read-only).</summary>
        private void StartFixRun()
        {
            int token = ++_fixToken;
            _fixGeneric = new(); _fixCatalogue = new(); _fixResponse = null; _fixChoice = null;
            _fixSearchMsg = _fixRunMsg = _fixApplyMsg = ""; _fixShowAll = false;
            // limits for this wall's Function (RenderOptimise computes them; done here first so the question is right)
            var (reqLimits, _, _) = CurrentLimits();
            _optHandOff = reqLimits == null ? null : OptimiserHandOff.From(RequirementBuilder.ForFunction(reqLimits, _optWallFunction));
            if (!_optMaxWallEdited) _optMaxWallText = (_optHandOff?.MaxWallThicknessMm ?? 350).ToString("0.#", CultureInfo.InvariantCulture);
            _fixAsk = DefaultAsk();
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                await RunFixSearchAsync(token);
                await RunFixEnginesAsync(token);
            }));
        }

        private async Task RunFixSearchAsync(int token)
        {
            if (string.IsNullOrWhiteSpace(_fixAsk)) return;
            _fixSearching = true; _fixSearchMsg = "";
            RenderOptimise();
            try
            {
                AiQueryResponse r = await AiBackendClient.QueryAsync(_fixAsk.Trim());
                if (token != _fixToken) return;
                _fixResponse = r;
                foreach (string id in r.Assemblies.Where(a => !IsProduct(a)).Select(a => a.AssemblyId).Distinct().Take(12))
                    if (!_details.ContainsKey(id) && await AssemblyDetailClient.GetAsync(id) is AssemblyDetail d) _details[id] = d;
            }
            catch (Exception ex)
            {
                if (token != _fixToken) return;
                _fixSearchMsg = ex is System.Net.Http.HttpRequestException or TaskCanceledException
                    ? "The AI backend is not running, so the catalogue was not searched (computed options still work)."
                    : "Catalogue search failed: " + ex.Message;
            }
            finally
            {
                if (token == _fixToken) { _fixSearching = false; RenderOptimise(); }
            }
        }

        private async Task RunFixEnginesAsync(int token)
        {
            if (_optWall == null || _optLayer is not int layer) return;
            if (System.Threading.SynchronizationContext.Current is not System.Windows.Threading.DispatcherSynchronizationContext)
                System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));
            _fixRunning = true; _fixRunMsg = "";
            RenderOptimise();
            var problems = new List<string>();
            foreach (string engine in new[] { EngineGeneric, EngineCatalogue })
            {
                try
                {
                    if (ParseMaxWall() is not double maxWall) throw new InvalidOperationException("enter a max wall thickness in mm");
                    OptimisationResult res = await new OptimisationExecutionService().RunAsync(BuildRequest(_optWall, layer, maxWall, engine));
                    if (token != _fixToken) return;
                    if (engine == EngineGeneric) _fixGeneric = ToOptions(res); else _fixCatalogue = ToOptions(res);
                    if (res.Status != "success" && !string.IsNullOrWhiteSpace(res.Message) && ToOptions(res).Count == 0) problems.Add($"{engine}: {res.Message}");
                }
                catch (Exception ex)
                {
                    if (token != _fixToken) return;
                    problems.Add($"{engine}: {ex.Message}");
                }
            }
            _fixRunning = false;
            _fixRunMsg = string.Join(" · ", problems);
            RenderOptimise();
        }

        private void RenderFixStage()
        {
            StackPanel body = _stageBodies[Stage.Fix];
            body.Children.Clear();
            body.Children.Add(SpecSynthTheme.Heading("Fix a", "wall", 19));
            body.Children.Add(RulesBar());

            if (_fixReading || _optPicking)
            {
                body.Children.Add(Note(_optPicking ? "Click a wall in the model (Esc cancels)." : "Reading the wall…", SpecSynthTheme.Accent));
                body.Children.Add(StageFooter());
                return;
            }
            if (_optWall == null)
            {
                body.Children.Add(Note("Choose a wall type in 1 · Project (Fix this wall), or pick a wall in a view.", SpecSynthTheme.Muted));
                var pick = SpecSynthTheme.CreatePrimaryButton("Pick a wall in Revit  ›");
                pick.HorizontalAlignment = HorizontalAlignment.Stretch;
                pick.Margin = new Thickness(0, 6, 0, 0);
                pick.IsEnabled = _event != null;
                pick.Click += (_, _) => PickWall();
                body.Children.Add(pick);
                if (_optMessage != "") body.Children.Add(Note(_optMessage, _optMessageColour));
                if (_insightsData != null)
                {
                    var (req, _, _) = CurrentLimits();
                    var failing = _insightsData.Types.Where(t => !t.Facts.IsCurtainOrStacked && t.Walls.Count > 0 && CheckType(t.Facts, req)?.Overall == QueryCheckStatus.Fail).ToList();
                    if (failing.Count > 0)
                    {
                        body.Children.Add(Section("FAILING WALL TYPES"));
                        var wp = new WrapPanel();
                        foreach (InsightType t in failing) wp.Children.Add(Chip(t.Facts.TypeName, false, () => FixType(t)));
                        body.Children.Add(wp);
                    }
                }
                body.Children.Add(StageFooter());
                return;
            }

            // A · the wall now (section, U / thickness PASS-FAIL, where it is, layer to improve) — the classic card
            body.Children.Add(WallCard());

            // B · why it fails
            body.Children.Add(WhyCard());

            // C · the question (Ask) for this wall
            body.Children.Add(AskCard());

            // D · options, filtered
            body.Children.Add(OptionsCard());

            // E · personalise + apply
            if (_fixChoice != null) body.Children.Add(PersonaliseCard(_fixChoice));
            if (_fixApplyMsg != "") body.Children.Add(Note(_fixApplyMsg, _fixApplyColour));

            // more tools for this wall (same cards as the classic Optimise step)
            body.Children.Add(Section("MORE FOR THIS WALL"));
            body.Children.Add(ExplorerCard());
            body.Children.Add(ClimateCard());
            body.Children.Add(StageFooter());
        }

        private UIElement WhyCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("?", "Why", false));
            var (req, problem, summary) = CurrentLimits();
            WallTypeCheckResult? r = _optPick?.TypeFacts is ModelWallFacts f ? CheckType(f, req) : null;
            if (r == null) sp.Children.Add(Note(req == null ? problem : "No rule applies to this wall's Function (" + (_optWallFunction == "" ? "?" : _optWallFunction) + ").", SpecSynthTheme.Muted));
            else
            {
                var top = new DockPanel();
                var p = Status(r.Overall); DockPanel.SetDock(p, Dock.Right); top.Children.Add(p);
                top.Children.Add(Note("Against: " + summary, SpecSynthTheme.Muted));
                sp.Children.Add(top);
                foreach (QueryCheckItem i in r.Items)
                {
                    Brush b = i.Status == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : i.Status == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.Amber;
                    var t = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), ToolTip = i.Evidence };
                    t.Inlines.Add(new Run(QueryCheckRules.StatusText(i.Status) + "  ") { Foreground = b, FontFamily = SpecSynthTheme.Mono, FontSize = 10 });
                    t.Inlines.Add(new Run(i.Requirement) { Foreground = SpecSynthTheme.Ink });
                    t.Inlines.Add(new Run("  ·  model: " + i.ModelValue) { Foreground = SpecSynthTheme.Muted });
                    sp.Children.Add(t);
                }
            }

            // which layer holds the heat: share of the thermal resistance R = d / λ (layers without λ count as 0, same rule as the optimiser)
            if (_optWall != null && _optWall.Layers.Count > 0)
            {
                var label = LayerVisuals.Tiny("WHERE THE INSULATION IS · SHARE OF R = d/λ", SpecSynthTheme.Muted);
                label.Margin = new Thickness(0, 10, 0, 4);
                sp.Children.Add(label);
                var rs = _optWall.Layers.Select(l => (L: l, R: l.ThermalConductivityWmK is double lw && lw > 0 && l.ThicknessMm > 0 ? l.ThicknessMm / 1000.0 / lw : (double?)null)).ToList();
                double total = OptimiseBaseline.InternalSurfaceResistance + OptimiseBaseline.ExternalSurfaceResistance + rs.Sum(x => x.R ?? 0);
                foreach (var (l, rv) in rs)
                {
                    var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                    row.Children.Add(new TextBlock { Text = $"{l.LayerOrder}. {l.MaterialName}", FontSize = 10.5, Foreground = l.LayerOrder == _optLayer ? SpecSynthTheme.Accent : SpecSynthTheme.Ink, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = l.MaterialName });
                    double share = rv is double x && total > 0 ? x / total : 0;
                    var bar = new Grid { Margin = new Thickness(6, 0, 6, 0) };
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(share, 0.0001), GridUnitType.Star) });
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - share, 0.0001), GridUnitType.Star) });
                    bar.Children.Add(new Border { Background = rv == null ? SpecSynthTheme.Amber : SpecSynthTheme.Blue, Height = 7, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center });
                    Grid.SetColumn(bar, 1);
                    row.Children.Add(bar);
                    var v = new TextBlock { Text = rv is double rr ? $"{rr:0.00} · {share * 100:0}%" : "no λ", FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = rv == null ? SpecSynthTheme.Amber : SpecSynthTheme.Muted, HorizontalAlignment = HorizontalAlignment.Right };
                    Grid.SetColumn(v, 2);
                    row.Children.Add(v);
                    sp.Children.Add(row);
                }
                sp.Children.Add(Note("R in m²K/W. The rest of R is the surfaces (Rsi 0.13 + Rse 0.04). The highlighted layer is the one the options change (tap another layer above to change it).", SpecSynthTheme.TextEyebrow));
            }
            return Panel(sp);
        }

        private UIElement AskCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("✎", "Ask for options", _fixResponse != null));
            var box = new TextBox
            {
                Text = _fixAsk, Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong,
                CaretBrush = SpecSynthTheme.Ink, Padding = new Thickness(6, 4, 6, 4), TextWrapping = TextWrapping.Wrap, FontSize = 12,
                ToolTip = "Filled in from this wall's rules. Change it like a question to a colleague, then Search."
            };
            box.TextChanged += (_, _) => _fixAsk = box.Text;
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _fixToken++; int t = _fixToken; _ = RunFixSearchAsync(t); } };
            sp.Children.Add(box);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var go = SpecSynthTheme.CreateSecondaryButton(_fixSearching ? "Searching…" : "Search catalogue");
            go.IsEnabled = !_fixSearching;
            go.Click += async (_, _) => { int t = ++_fixToken; await RunFixSearchAsync(t); if (t == _fixToken) await RunFixEnginesAsync(t); };
            row.Children.Add(go);
            var maxLabel = new TextBlock { Text = "   max wall ", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(maxLabel);
            var max = new TextBox
            {
                Text = _optMaxWallText, Width = 52, FontFamily = SpecSynthTheme.Mono, FontSize = 11.5, Background = SpecSynthTheme.BgInput,
                Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = _optMaxWallFromQuery ? "From your rules. Type a number and press Enter to run again." : "Default 350 mm (no thickness rule). Type a number and press Enter to run again."
            };
            max.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                _optMaxWallText = max.Text; _optMaxWallEdited = true;
                StartFixRun();
                RenderOptimise();
            };
            row.Children.Add(max);
            row.Children.Add(new TextBlock { Text = " mm", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(row);
            if (_fixSearchMsg != "")
            {
                sp.Children.Add(Note(_fixSearchMsg, SpecSynthTheme.Amber));
                if (!_backendOk)
                {
                    var start = SpecSynthTheme.CreateSecondaryButton("Start AI backend");
                    start.HorizontalAlignment = HorizontalAlignment.Left;
                    start.Click += async (_, _) =>
                    {
                        start.IsEnabled = false;
                        if (!AiBackendClient.TryLaunchLocalBackend(out string msg)) { _fixSearchMsg = msg; RenderOptimise(); return; }
                        for (int i = 0; i < 15 && !_backendOk; i++) { await Task.Delay(2000); await RefreshBackendAsync(); }
                        int t = ++_fixToken; await RunFixSearchAsync(t);
                    };
                    sp.Children.Add(start);
                }
            }
            return Panel(sp);
        }

        /// <summary>Every option, one list: optimiser (computed / catalogue products), catalogue search (walls, products), web.</summary>
        private List<(FixChoice C, double? U, double? WallMm, bool? Pass, string Sub)> FixRows()
        {
            var rows = new List<(FixChoice, double?, double?, bool?, string)>();
            if (_optWall == null || _optLayer is not int order) return rows;
            double? maxU = _optHandOff?.MaxUValue, maxWall = ParseMaxWall();
            bool? Pass(double? u, double? w)
            {
                if (maxU == null && maxWall == null) return null;
                if ((maxU != null && u == null) || (maxWall != null && w == null)) return null;
                return (maxU == null || u <= maxU + 0.0005) && (maxWall == null || w <= maxWall + 0.05);
            }
            string replaced = _optWall.Layers.FirstOrDefault(l => l.LayerOrder == order)?.MaterialName ?? "the layer";

            foreach (Option o in _fixCatalogue)
                rows.Add((new FixChoice
                {
                    Kind = KindReal, Title = $"{o.LayerMm:0} mm {NoMm(o.Material)}", Material = NoMm(o.Material), Lambda = o.Lambda, LayerMm = o.LayerMm,
                    Evidence = $"Catalogue product {o.Material}" + (o.VariantId != "" ? $" (variant {o.VariantId})" : "") + $"; evidence: {o.Evidence}",
                    Label = "catalogue product", Key = "cat:" + o.Index
                }, o.U, o.WallMm, Pass(o.U, o.WallMm), $"in layer {order} instead of {replaced}" + (o.Carbon is double c ? $" · {c:0.#} kg CO2e/m²" : "")));

            foreach (Option o in _fixGeneric)
                rows.Add((new FixChoice
                {
                    Kind = KindComputed, Title = $"{o.LayerMm:0} mm {o.Material}", Material = o.Material, Lambda = o.Lambda, LayerMm = o.LayerMm,
                    Evidence = "Generic insulation archetype from the optimiser (synthetic, illustrative λ); U calculated EN ISO 6946, Rsi 0.13 / Rse 0.04. PRELIMINARY.",
                    Label = "PRELIMINARY · generic type", Key = "gen:" + o.Index
                }, o.U, o.WallMm, Pass(o.U, o.WallMm), $"in layer {order} instead of {replaced} · carbon / cost illustrative"));

            foreach (AiAssemblyMatch a in _fixResponse?.Assemblies ?? new())
            {
                var (_, ev) = Evidence(a.DataStatus);
                string kind = ev == "calculated / estimated" ? KindComputed : KindReal;
                if (IsProduct(a))
                {
                    if (a.UValue is not double lam || lam <= 0) continue;   // product without λ can't go in a layer
                    double? need = maxU is double mu ? LiveDesignExplorer.ThicknessForU(_optWall.Layers, order, lam, mu) : null;
                    double mm = need is double n ? Math.Max(10, Math.Ceiling(n / 10) * 10) : _optWall.Layers.First(l => l.LayerOrder == order).ThicknessMm;
                    double? u = LiveDesignExplorer.UValue(_optWall.Layers, order, lam, mm);
                    double w = LiveDesignExplorer.WallThickness(_optWall.Layers, order, mm);
                    rows.Add((new FixChoice
                    {
                        Kind = kind, Title = $"{mm:0} mm {Pretty(a.AssemblyName)}", Material = Pretty(a.AssemblyName) + (a.Manufacturer != "" ? $" ({a.Manufacturer})" : ""),
                        Lambda = lam, LayerMm = mm, Label = ev,
                        Evidence = $"{a.AssemblyName} ({a.Manufacturer}), catalogue {a.AssemblyId}, λ {lam.ToString("0.###", CultureInfo.InvariantCulture)} W/mK (lowest declared), status {a.DataStatus}",
                        Key = "prod:" + a.AssemblyId
                    }, u, w, Pass(u, w), $"product in layer {order} · thickness to reach your U"));
                }
                else
                {
                    AssemblyDetail? d = Cached(a.AssemblyId);
                    string src = d is { HasSource: true } ? $"; source: {(d.SourceTitle != "" ? d.SourceTitle : d.SourceName)} {d.SourceUrl}" : "; no manufacturer document";
                    rows.Add((new FixChoice
                    {
                        Kind = kind, Title = Pretty(a.AssemblyName), Wall = a, Label = ev,
                        Evidence = $"Catalogue wall {a.AssemblyId} '{a.AssemblyName}' ({a.Manufacturer}), status {a.DataStatus}{src}", Key = "wall:" + a.AssemblyId
                    }, a.UValue, a.TotalThicknessMm, Pass(a.UValue, a.TotalThicknessMm), $"whole wall · {a.Manufacturer}"));
                }
            }
            return rows;
        }

        private UIElement OptionsCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("◆", "Options", _fixGeneric.Count + _fixCatalogue.Count + (_fixResponse?.Assemblies.Count ?? 0) > 0));
            var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var rows = FixRows();
            int nReal = rows.Count(r => r.C.Kind == KindReal), nComp = rows.Count(r => r.C.Kind == KindComputed);
            filters.Children.Add(Chip($"{KindReal} · {nReal}", _showReal, () => { _showReal = !_showReal; RenderOptimise(); }));
            filters.Children.Add(Chip($"{KindComputed} · {nComp}", _showComputed, () => { _showComputed = !_showComputed; RenderOptimise(); }));
            filters.Children.Add(Chip($"{KindWeb} · search", _showWeb, () => { _showWeb = !_showWeb; RenderOptimise(); }));
            sp.Children.Add(filters);
            if (_fixRunning) sp.Children.Add(Note("Calculating options… (about 10–30 s)", SpecSynthTheme.Accent));
            if (_fixSearching) sp.Children.Add(Note("Searching the catalogue…", SpecSynthTheme.Accent));
            if (_fixRunMsg != "") sp.Children.Add(Note(_fixRunMsg, SpecSynthTheme.Amber));

            var shown = rows.Where(r => (r.C.Kind == KindReal && _showReal) || (r.C.Kind == KindComputed && _showComputed))
                .OrderBy(r => r.Pass == true ? 0 : r.Pass == null ? 1 : 2).ThenBy(r => r.WallMm ?? double.MaxValue).ThenBy(r => r.U ?? double.MaxValue).ToList();
            if (shown.Count == 0 && !_fixRunning && !_fixSearching)
                sp.Children.Add(Note(rows.Count == 0 ? "No options yet. Search, or allow a thicker wall." : "Turn a filter on to see options.", SpecSynthTheme.Muted));
            foreach (var r in _fixShowAll ? shown : shown.Take(8)) sp.Children.Add(FixRow(r.C, r.U, r.WallMm, r.Pass, r.Sub));
            if (shown.Count > 8)
            {
                var more = new TextBlock { Text = _fixShowAll ? "Show fewer" : $"Show all {shown.Count}", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(2, 4, 0, 0) };
                more.MouseLeftButtonUp += (_, _) => { _fixShowAll = !_fixShowAll; RenderOptimise(); };
                sp.Children.Add(more);
            }
            sp.Children.Add(EvidenceLegend());
            if (_showWeb)
            {
                sp.Children.Add(WebSearchCard());   // SpecSynthWorkflowPane.Web.cs: PARTIALLY VERIFIED (web) at best, "Send to review"
                sp.Children.Add(Note("Web products go to review first; they can be applied once they are approved into the catalogue.", SpecSynthTheme.TextEyebrow));
            }
            return Panel(sp);
        }

        private UIElement FixRow(FixChoice c, double? u, double? wallMm, bool? pass, string sub)
        {
            bool on = _fixChoice?.Key == c.Key;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            var title = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = c.Evidence };
            title.Inlines.Add(new Run(c.Kind == KindReal ? "REAL  " : "COMPUTED  ") { FontFamily = SpecSynthTheme.Mono, FontSize = 9.5, Foreground = c.Kind == KindReal ? SpecSynthTheme.Teal : SpecSynthTheme.Amber });
            title.Inlines.Add(new Run(c.Title) { Foreground = SpecSynthTheme.Ink, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            left.Children.Add(title);
            left.Children.Add(new TextBlock { Text = sub + " · " + c.Label, Foreground = SpecSynthTheme.Muted, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(left);
            var right = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            right.Inlines.Add(new Run(u is double uu ? $"U {uu:0.000}" : "U –") { Foreground = pass == true ? SpecSynthTheme.Teal : pass == false ? SpecSynthTheme.Red : SpecSynthTheme.Ink });
            right.Inlines.Add(new Run(wallMm is double w ? $"\n{w:0} mm" : "\n– mm") { Foreground = SpecSynthTheme.Muted });
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            var b = new Border
            {
                Child = g, Background = on ? SpecSynthTheme.Raised : Brushes.Transparent, BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 3, 0, 0), Cursor = Cursors.Hand
            };
            b.MouseLeftButtonUp += async (_, _) =>
            {
                _fixChoice = c;
                _fixApplyMsg = "";
                _fixName = DefaultTypeName(c);
                RenderOptimise();
                if (c.Wall != null && Cached(c.Wall.AssemblyId) == null && await AssemblyDetailClient.GetAsync(c.Wall.AssemblyId) is AssemblyDetail d)
                {
                    _details[c.Wall.AssemblyId] = d;
                    if (_fixChoice == c) RenderOptimise();
                }
            };
            return b;
        }

        /// <summary>"URSA PUREONE 34 glass wool – 180mm" → without the trailing thickness (the layer's own thickness is shown and can change).</summary>
        private static string NoMm(string name) =>
            System.Text.RegularExpressions.Regex.Replace(name, @"\s*[–—-]\s*\d+(?:[.,]\d+)?\s*mm\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private string DefaultTypeName(FixChoice c)
        {
            string from = _optWall?.AssemblyName ?? "Wall";
            string mat = c.Wall != null ? Pretty(c.Wall.AssemblyName) : c.Material;
            if (mat.Length > 48) { int cut = mat.LastIndexOf(' ', 48); mat = (cut > 20 ? mat[..cut] : mat[..48]).TrimEnd(' ', '(', '/', '-', '·') + "…"; }
            string what = c.Wall != null ? mat : $"{mat} {c.LayerMm:0} mm";   // whole word, thickness always kept
            return c.Wall != null ? $"SpecSynth · {what}" : $"{from} · {what}";
        }

        private UIElement PersonaliseCard(FixChoice c)
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("✓", "Your new wall", true));
            double? maxU = _optHandOff?.MaxUValue, maxWall = ParseMaxWall();
            double? u; double wallMm;
            AssemblyDetail? d = c.Wall != null ? Cached(c.Wall.AssemblyId) : null;

            if (c.Wall == null && _optWall != null && _optLayer is int order)
            {
                List<BaselineAssemblyLayer> layers = LiveDesignExplorer.WithLayer(_optWall.Layers, order, c.Lambda, c.LayerMm)
                    .Select(l => l.LayerOrder == order ? new BaselineAssemblyLayer { LayerOrder = l.LayerOrder, MaterialName = c.Material, ThicknessMm = l.ThicknessMm, ThermalConductivityWmK = l.ThermalConductivityWmK } : l).ToList();
                u = LiveDesignExplorer.UValue(_optWall.Layers, order, c.Lambda, c.LayerMm);
                wallMm = LiveDesignExplorer.WallThickness(_optWall.Layers, order, c.LayerMm);
                sp.Children.Add(LayerVisuals.Section(AsDetail(new BaselineAssemblyContext { AssemblyName = _fixName, TotalThicknessMm = wallMm, Layers = layers }, order), 58));

                // thickness of the new layer: −10 / box / +10, U updates at once (same rule as the optimiser)
                sp.Children.Add(new TextBlock { Text = $"Layer {order}: {c.Material}" + (c.Lambda is double cl ? $" · λ {cl.ToString("0.###", CultureInfo.InvariantCulture)} W/mK" : ""), Foreground = SpecSynthTheme.Ink, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) });
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = "Thickness  ", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                var minus = SpecSynthTheme.CreateSecondaryButton("−10");
                var plus = SpecSynthTheme.CreateSecondaryButton("+10");
                var mmBox = new TextBox
                {
                    Text = c.LayerMm.ToString("0", CultureInfo.InvariantCulture), Width = 44, FontFamily = SpecSynthTheme.Mono, Background = SpecSynthTheme.BgInput,
                    Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink, Margin = new Thickness(4, 0, 4, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
                };
                void SetMm(double mm) { c.LayerMm = Math.Max(10, Math.Min(400, mm)); _fixName = DefaultTypeName(c); RenderOptimise(); }
                minus.Click += (_, _) => SetMm(c.LayerMm - 10);
                plus.Click += (_, _) => SetMm(c.LayerMm + 10);
                mmBox.KeyDown += (_, e) => { if (e.Key == Key.Enter && double.TryParse(mmBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) SetMm(v); };
                row.Children.Add(minus); row.Children.Add(mmBox); row.Children.Add(plus);
                row.Children.Add(new TextBlock { Text = " mm", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(row);
                if (c.Lambda == null) sp.Children.Add(Note("CANNOT VERIFY: this option has no λ, so its U can't be calculated.", SpecSynthTheme.Amber));
            }
            else if (c.Wall != null)
            {
                u = c.Wall.UValue; wallMm = c.Wall.TotalThicknessMm ?? 0;
                if (d == null) sp.Children.Add(Note("Loading the layers…", SpecSynthTheme.Muted));
                else if (d.Layers.Count == 0) sp.Children.Add(Note("No layers recorded for this catalogue wall, so it can't become a Revit type.", SpecSynthTheme.Amber));
                else
                {
                    sp.Children.Add(LayerVisuals.Section(d));
                    foreach (AssemblyLayer l in d.Layers)
                        sp.Children.Add(new TextBlock
                        {
                            Text = $"{l.Index}. {l.Material} · {LayerVisuals.Mm(l.ThicknessMm)} · " + (l.LambdaWmK is double lw ? $"λ {lw.ToString("0.###", CultureInfo.InvariantCulture)}" : "no λ"),
                            Foreground = l.LambdaWmK == null ? SpecSynthTheme.Amber : SpecSynthTheme.Ink, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    sp.Children.Add(Note("The catalogue build-up is kept as published (no thickness change here).", SpecSynthTheme.TextEyebrow));
                }
            }
            else { u = null; wallMm = 0; }

            var tiles = new UniformGrid2();
            Brush? uCol = maxU is double mu && u is double uu ? (uu <= mu + 0.0005 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            tiles.Add(Tile("U-VALUE NEW", u is double u2 ? u2.ToString("0.000", CultureInfo.InvariantCulture) : "–", "W/m²K", uCol,
                u == null ? "CANNOT VERIFY" : maxU is double m1 ? $"{(uCol == SpecSynthTheme.Teal ? "PASS" : "FAIL")} · max {m1.ToString("0.###", CultureInfo.InvariantCulture)}" +
                    (_optWallU is double now ? $" · now {now:0.000}" : "") : "calculated (EN ISO 6946)"));
            Brush? tCol = maxWall is double mw && wallMm > 0 ? (wallMm <= mw + 0.05 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            tiles.Add(Tile("WALL", wallMm > 0 ? wallMm.ToString("0", CultureInfo.InvariantCulture) : "–", "mm", tCol,
                maxWall is double m2 ? $"{(tCol == SpecSynthTheme.Teal ? "PASS" : "FAIL")} · max {m2:0}" + (_optWall?.TotalThicknessMm is double tn ? $" · now {tn:0}" : "") : ""));
            sp.Children.Add(tiles.Build());
            sp.Children.Add(new TextBlock
            {
                Text = (c.Kind == KindReal ? "● " : "● PRELIMINARY · ") + c.Evidence, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6),
                Foreground = c.Kind == KindReal ? SpecSynthTheme.Teal : SpecSynthTheme.Amber
            });

            sp.Children.Add(LayerVisuals.Tiny("NEW WALL TYPE NAME", SpecSynthTheme.Muted));
            var name = new TextBox
            {
                Text = _fixName, Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong,
                CaretBrush = SpecSynthTheme.Ink, Padding = new Thickness(6, 4, 6, 4), FontSize = 11.5
            };
            name.TextChanged += (_, _) => _fixName = name.Text;
            sp.Children.Add(name);

            bool canApply = _event != null && !_fixApplying && long.TryParse(_optPick?.WallTypeId, out _) && (c.Wall == null || d is { Layers.Count: > 0 });
            var apply = SpecSynthTheme.CreatePrimaryButton(_fixApplying ? "Waiting for Revit…" : "Create wall type in Revit  ›");
            apply.HorizontalAlignment = HorizontalAlignment.Stretch;
            apply.Margin = new Thickness(0, 8, 0, 0);
            apply.IsEnabled = canApply;
            apply.Click += (_, _) => ApplyChoice(c, u, wallMm, d);
            sp.Children.Add(apply);
            sp.Children.Add(Note("Revit asks you to confirm. Placed walls are not changed: select walls and pick the new type in the Type Selector. Undo removes it.", SpecSynthTheme.Muted));
            var card = Panel(sp);
            card.BorderBrush = SpecSynthTheme.Blue;
            return card;
        }

        private void ApplyChoice(FixChoice c, double? u, double wallMm, AssemblyDetail? d)
        {
            if (_event == null || _optPick == null || !long.TryParse(_optPick.WallTypeId, out long typeId)) return;
            NewWallTypeSpec spec;
            if (c.Wall != null && d != null)
                spec = new NewWallTypeSpec
                {
                    SourceTypeId = typeId, Name = _fixName, Evidence = c.Evidence,
                    AllLayers = d.Layers.Select(l => new NewLayerSpec
                    {
                        ThicknessMm = l.ThicknessMm ?? 0, MaterialName = l.Product != "" ? l.Product : l.Material, LambdaWmK = l.LambdaWmK,
                        Source = $"catalogue wall {c.Wall.AssemblyId} layer {l.Index}" + (l.ValueBasis != "" ? $" ({l.ValueBasis})" : "")
                    }).ToList()
                };
            else if (_optLayer is int order)
                spec = new NewWallTypeSpec
                {
                    SourceTypeId = typeId, Name = _fixName, Evidence = c.Evidence,
                    ReplaceLayers = new() { new NewLayerSpec { Index = order - 1, ThicknessMm = c.LayerMm, MaterialName = c.Material, LambdaWmK = c.Lambda, Source = c.Evidence } }
                };
            else return;

            _fixApplying = true; _fixApplyMsg = "";
            RenderOptimise();
            _handler.RequestCreateType(spec, (ok, msg, id) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _fixApplying = false;
                _fixApplyMsg = msg;
                _fixApplyColour = ok ? SpecSynthTheme.Teal : SpecSynthTheme.Amber;
                if (ok)
                {
                    _createdTypes.Add(new CreatedType(spec.Name, id, _optWall?.AssemblyName ?? "", c.Kind, u, wallMm, c.Evidence, c.Label));
                    _insightsFirst ??= _insightsData;
                }
                RenderOptimise();
            })));
            _event.Raise();
        }

        // ================================================================ 3 results

        private void RenderResultsStage()
        {
            StackPanel body = _stageBodies[Stage.Results];
            body.Children.Clear();
            body.Children.Add(SpecSynthTheme.Heading("Your", "results", 19));
            body.Children.Add(RulesBar());

            var (req, _, reqSummary) = CurrentLimits();
            if (_insightsData == null)
                body.Children.Add(Note("Read the project in 1 · Project first.", SpecSynthTheme.Muted));
            else
            {
                ProjectInsightsData now = _insightsData, before = _insightsFirst ?? _insightsData;
                body.Children.Add(Section(ReferenceEquals(now, before) ? "PROJECT NOW" : "BEFORE  →  NOW"));
                var tiles = new UniformGrid2();
                var (pb, ub) = Snapshot(before, req);
                var (pn, un) = Snapshot(now, req);
                string Pct(double? p) => p is double x ? (x * 100).ToString("0", CultureInfo.InvariantCulture) : "–";
                string U3(double? x) => x is double v ? v.ToString("0.###", CultureInfo.InvariantCulture) : "–";
                tiles.Add(Tile("AREA THAT PASSES U", Pct(pn), "%", pn is double a && pb is double b2 && a > b2 + 1e-9 ? SpecSynthTheme.Teal : null,
                    ReferenceEquals(now, before) ? "of walls with a U rule" : $"before {Pct(pb)} %"));
                tiles.Add(Tile("MEAN U · EXTERIOR", U3(un), "W/m²K", un is double x1 && ub is double x2 && x1 < x2 - 1e-9 ? SpecSynthTheme.Teal : null,
                    ReferenceEquals(now, before) ? "area-weighted" : $"before {U3(ub)}"));
                body.Children.Add(tiles.Build());
                body.Children.Add(Note($"Against: {reqSummary}. " + (ReferenceEquals(now, before)
                    ? "After you swap walls to new types in Revit, press Read again to see the change."
                    : "Before = the first reading in this session."), SpecSynthTheme.Muted));
                var again = SpecSynthTheme.CreateSecondaryButton(_insightsRunning ? "Reading…" : "Read the project again");
                again.HorizontalAlignment = HorizontalAlignment.Left;
                again.IsEnabled = !_insightsRunning && _event != null;
                again.Click += (_, _) => ReadProject();
                body.Children.Add(again);
                body.Children.Add(Section("EMBODIED CARBON · EPD A1–A3"));
                body.Children.Add(CarbonSummary(now));
            }

            body.Children.Add(Section("NEW WALL TYPES (THIS SESSION)"));
            if (_createdTypes.Count == 0) body.Children.Add(Note("None yet. Create one in 2 · Fix a wall.", SpecSynthTheme.Muted));
            foreach (CreatedType t in _createdTypes)
            {
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = t.Name, Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                sp.Children.Add(new TextBlock
                {
                    Text = $"from {t.From} · {(t.Kind == KindReal ? "real product" : "computed, PRELIMINARY")} · U {(t.U is double u ? u.ToString("0.000", CultureInfo.InvariantCulture) : "CANNOT VERIFY")} W/m²K (predicted) · {t.WallMm:0} mm",
                    Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap
                });
                sp.Children.Add(new TextBlock { Text = t.Evidence, Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                body.Children.Add(Panel(sp));
            }
            body.Children.Add(Note("Predicted U is SpecSynth's calculation. After you swap walls, Read again: the project check then reads the new type from Revit.", SpecSynthTheme.TextEyebrow));

            body.Children.Add(Section("EXPORT"));
            body.Children.Add(Note("Ribbon › SpecSynth AI.ver2 › Export › Thermal Schedule or Project Walls.", SpecSynthTheme.Muted));

            body.Children.Add(Section("VISUALISE · COMPANION"));
            var web = SpecSynthTheme.CreatePrimaryButton("Open Companion (website)  ↗");
            web.HorizontalAlignment = HorizontalAlignment.Stretch;
            web.Click += (_, _) => _ = Task.Run(SpecSynthAI.Commands.OpenCompanionWebCommand.OpenAsync);
            body.Children.Add(web);
            var inRevit = new TextBlock { Text = "Show it inside Revit instead ›", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
            inRevit.MouseLeftButtonUp += (_, _) =>
            {
                if (_event == null) return;
                _handler.RequestOpenPane(CompanionPaneProvider.PaneId);
                _event.Raise();
            };
            body.Children.Add(inRevit);
            body.Children.Add(Note("Catalogue cluster maps (UMAP / t-SNE / PCA), Pareto and EPD carbon. View-only: it does not see or change the model.", SpecSynthTheme.TextEyebrow));
            body.Children.Add(StageFooter());
        }

        /// <summary>Share of U-checked area that passes, and the area-weighted exterior U (same calculations as the Project step).</summary>
        private static (double? PassShare, double? MeanU) Snapshot(ProjectInsightsData d, LastQuery? req)
        {
            var checks = new List<(InsightType, QueryCheckStatus)>();
            if (req != null)
                foreach (InsightType t in d.Types)
                {
                    List<QueryLimit> lim = RequirementBuilder.ForFunction(req, t.Facts.Function).Limits.Where(x => x.Field == "max_u_value").ToList();
                    if (lim.Count > 0) checks.Add((t, QueryCheckRules.Check(t.Facts, lim).Overall));
                }
            double? share = null;
            if (checks.Count > 0)
            {
                Dictionary<QueryCheckStatus, double> by = ProjectInsightsCalc.AreaByStatus(checks);
                double sum = by.Values.Sum();
                share = sum > 0 ? by[QueryCheckStatus.Pass] / sum : null;
            }
            var (u, _, _) = ProjectInsightsCalc.AreaWeightedU(d.Types.Where(t => t.Facts.Function == "Exterior"));
            return (share, u);
        }
    }
}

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
        private readonly ContentControl _stageBar = new() { Margin = new Thickness(14, 4, 14, 0) };   // 2026-12-14: was 10 / 4; 2026-12-15: joins the blue box (was bottom 2)
        /// <summary>2026-12-14: ‹ Back + the fix-step tabs of stage 2, above the scrolling page (RenderFixSteps fills it).</summary>
        private readonly ContentControl _fixSticky = new() { Margin = new Thickness(0), Visibility = Visibility.Collapsed };
        /// <summary>2026-12-15: the blue box's side lines around the fixed step tabs (shown with them).</summary>
        private Border? _fixStickyBox;
        private readonly TextBlock _classicBack = new()
        {
            Text = "‹  Back to the 3-stage view", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand,
            Margin = new Thickness(14, 8, 14, 0)
        };
        private static readonly bool ShowProjectHeading = false;   // "Your project: <name>" on 1 · Project (off, user 2026-12-12)
        private bool _rulesOpen, _autoReadDone;
        private bool _modelOpen = true;   // stage 1 "See in the model" box (2026-12-11)
        private string _projectStageMsg = "";
        private ProjectInsightsData? _insightsFirst;

        private const string KindReal = "Real products", KindComputed = "Computed", KindWeb = "Web";

        // ================================================================ chrome

        private void BuildStageChrome(DockPanel root)
        {
            DockPanel.SetDock(_classicBack, Dock.Top);
            root.Children.Add(_classicBack);
            _classicBack.MouseLeftButtonUp += (_, _) => SetClassic(false);
            // 2026-12-11 (user): the rules box comes first, above the 1 · 2 · 3 tabs, and stays for every stage
            DockPanel.SetDock(_rulesLine, Dock.Top);   // one rules box for every stage (SpecSynthWorkflowPane.OnePane.cs)
            root.Children.Add(_rulesLine);
            DockPanel.SetDock(_stageBar, Dock.Top);
            root.Children.Add(_stageBar);
            // 2026-12-15 (user sketch: the 1 · 2 · 3 tabs and the page under them in one "blue box line"): the fixed step tabs
            // sit inside the box's side lines; the stage pages are framed the same way (AddStageViews).
            _fixStickyBox = new Border
            {
                Child = _fixSticky, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1, 0, 1, 0),
                Margin = new Thickness(14, 0, 14, 0), Padding = new Thickness(10, 4, 10, 0), Background = SpecSynthTheme.Ground
            };
            _fixStickyBox.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = _fixSticky });
            DockPanel.SetDock(_fixStickyBox, Dock.Top);
            root.Children.Add(_fixStickyBox);
        }

        private void AddStageViews(Grid host)
        {
            foreach (Stage s in new[] { Stage.Project, Stage.Fix, Stage.Results })
            {
                var body = new StackPanel { Margin = new Thickness(10, 6, 10, 12) };   // 2026-12-15: inside the blue box (was 14, 6, 14, 14)
                var sv = new ScrollViewer
                {
                    Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed
                };
                _stageBodies[s] = body;
                _stageViews[s] = sv;
                // 2026-12-14: the fixed step tabs above stage 2 keep the width of the page under them (less the scroll bar)
                if (s == Stage.Fix)
                    sv.ScrollChanged += (_, _) =>
                    {
                        double bar = sv.ComputedVerticalScrollBarVisibility == Visibility.Visible ? Math.Max(0, sv.ActualWidth - sv.ViewportWidth) : 0;
                        if (Math.Abs(_fixSticky.Margin.Right - bar) > 0.5) _fixSticky.Margin = new Thickness(0, 0, bar, 0);
                    };
                // 2026-12-15 (user sketch: "blue box line"): each stage page in the box the picked 1 · 2 · 3 tab opens into
                var frame = new Border
                {
                    Child = sv, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1, s == Stage.Fix ? 0 : 0, 1, 1),
                    CornerRadius = new CornerRadius(0, 0, 10, 10), Margin = new Thickness(14, 0, 14, 10), ClipToBounds = true
                };
                frame.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = sv });
                host.Children.Add(frame);
            }
        }

        private static string StageLabel(Stage s) => s switch { Stage.Project => "1 · Project", Stage.Fix => "2 · Fix a wall", _ => "3 · Results" };

        private void PaintChrome()
        {
            _stepper.Visibility = _classicMode ? Visibility.Visible : Visibility.Collapsed;
            _classicBack.Visibility = _classicMode ? Visibility.Visible : Visibility.Collapsed;
            _stageBar.Visibility = _classicMode ? Visibility.Collapsed : Visibility.Visible;
            _stageBar.Content = StageTabs();
            _fixSticky.Visibility = !_classicMode && _stage == Stage.Fix && _fixSticky.Content != null ? Visibility.Visible : Visibility.Collapsed;
            PaintRulesLine();
        }

        /// <summary>
        /// The 1 · 2 · 3 tab strip. Looks like <see cref="Segmented"/> but switches on mouse-DOWN (tab behaviour):
        /// in Revit the mouse-up of the shared Segmented did not reach this strip after a while (2026-12-05 test),
        /// while it worked offline. Errors are written to %TEMP%\SpecSynth_ver2_pane.log instead of being lost.
        /// </summary>
        private UIElement StageTabs()
        {
            // 2026-12-12 (user, picture of folder tabs "All · Mentions · System"): a grey strip; the picked tab is a white
            // tab with rounded top corners and a dark line under its label, joined to a white base line. Other tabs sit on
            // the strip and light up on hover. Before: a blue pill on a bordered strip.
            var g = new Grid();
            // 2026-12-15 (user sketch: "blue box line, current color"): the picked tab has blue top and side lines and runs into
            // the blue box of the page; the others sit on the box's blue top line. Before: grey strip, white base line.
            var outer = new Border
            {
                Background = Brushes.Transparent, CornerRadius = new CornerRadius(8, 8, 0, 0), Padding = new Thickness(0), Child = g,
                HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 2, 0, 0)
            };
            Stage[] stages = { Stage.Project, Stage.Fix, Stage.Results };
            for (int i = 0; i < stages.Length; i++)
            {
                Stage s = stages[i];
                bool on = s == _stage;
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var label = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                label.Children.Add(new TextBlock { Text = StageLabel(s), FontSize = 11, Foreground = SpecSynthTheme.Ink, TextAlignment = TextAlignment.Center, FontWeight = FontWeights.Bold });   // all three bold (user, 2026-12-11)
                label.Children.Add(new Border
                {
                    Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 1, 0, 0),
                    Background = on ? SpecSynthTheme.Ink : Brushes.Transparent
                });
                var b = new Border
                {
                    Background = on ? SpecSynthTheme.Ground : SpecSynthTheme.Raised, CornerRadius = new CornerRadius(8, 8, 0, 0),
                    BorderBrush = SpecSynthTheme.Blue, BorderThickness = on ? new Thickness(1, 1, 1, 0) : new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(6, 3, 6, on ? 3 : 2), Cursor = Cursors.Hand, Child = label, Opacity = on ? 1 : 0.8
                };
                if (!on)
                {
                    b.MouseEnter += (_, _) => { b.Opacity = 1; b.Background = SpecSynthTheme.Ground; };
                    b.MouseLeave += (_, _) => { b.Opacity = 0.8; b.Background = SpecSynthTheme.Raised; };
                }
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
            // the added insulation layer belongs to the 3-stage flow only; the classic steps keep their old behaviour
            if (on && _addedLayer != null) RemoveAddedLayer();
            bool readd = !on && _classicMode && _optWall != null && _addedLayer == null;
            _classicMode = on;
            if (readd) { int? before = _optLayer; MaybeAddInsulationLayer(); if (_optLayer != before) StartFixRun(); }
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
            PaintRulesLine();   // the rules may have changed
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
            // 2026-12-09 (one pane): every ribbon tool, the Companion and the classic view, folded at the end of each stage
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            // 2026-12-14 (user: "Hide 'carbon facing climate' etc … keep the data"): hidden; ShowFoldedExtras = true brings
            // MORE TOOLS (and CARBON · FACING · CLIMATE in 1 · Project) back. The ribbon still has every tool.
            if (ShowFoldedExtras) Fold(sp, FoldTools, "MORE TOOLS", MoreTools, "inspect · export · importer · classic");
            return sp;
        }

        private static UIElement Status(QueryCheckStatus s)
        {
            var p = SpecSynthTheme.CreateStatusPill(QueryCheckRules.StatusText(s), s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CV");
            p.Margin = new Thickness(8, 0, 0, 0);
            return p;
        }

        // ================================================================ 1 project

        /// <summary>
        /// 2026-12-13: the box colour of 1 · Project's headline boxes, the same light #B8A898 fill and #B8A898 edge as the
        /// embodied-carbon box (Tile with SpecSynthTheme.CannotVerify), whatever each box's own status colour is.
        /// </summary>
        private static Border HeadlineBox(Border b)
        {
            // 2026-12-15: the CANNOT VERIFY badge's fill and edge (was a see-through #B8A898 fill, #B8A898 edge). A box that
            // shows a PASS or FAIL result keeps its own status colours, so text and fill always tell the same status.
            if (b.Background != SpecSynthTheme.Raised) return b;
            var (_, bg, edge) = SpecSynthTheme.StatusLook("CV");
            b.Background = bg;
            b.BorderBrush = edge;
            return b;
        }

        /// <summary>Full check of one wall type against the current rules (all limits that apply to its Function), or null when none applies.</summary>
        private WallTypeCheckResult? CheckType(ModelWallFacts facts, LastQuery? req)
        {
            if (req == null) return null;
            List<QueryLimit> lim = RequirementBuilder.ForFunction(req, facts.Function).Limits.Where(l => !QueryCheckRules.CatalogueOnly.Contains(l.Field)).ToList();
            return lim.Count == 0 ? null : QueryCheckRules.Check(facts, lim);
        }

        /// <summary>Model name for the heading: Revit's document title without a ".rvt" ending.</summary>
        private static string ProjectName(string? title)
        {
            string t = (title ?? "").Trim();
            return t.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ? t[..^4] : t;
        }

        private bool _activeModelHooked;

        /// <summary>Once per pane: repaint the Project heading when the user switches to another model in Revit.</summary>
        private void HookActiveModel()
        {
            if (_activeModelHooked) return;
            _activeModelHooked = true;
            ActiveModel.Changed += () => Dispatcher.BeginInvoke(new Action(OnActiveModelChanged));
        }

        /// <summary>
        /// Another model became active in Revit (2026-12-11, option A: there is no "Read again" link any more):
        /// read the new model's walls at once, so the numbers on screen always belong to the model in the heading.
        /// </summary>
        private void OnActiveModelChanged()
        {
            if (!_classicMode && _event != null && !_insightsRunning)
            {
                string now = ProjectName(ActiveModel.Title);
                if (_insightsData != null && now != "" && now != ProjectName(_insightsData.DocumentTitle)) { ReadProject(); return; }
                if (_insightsData == null && _stage == Stage.Project) { _autoReadDone = false; AutoReadProject(); return; }
            }
            RefreshStage(Stage.Project);
        }

        private void RenderProjectStage()
        {
            StackPanel body = _stageBodies[Stage.Project];
            body.Children.Clear();
            body.Children.Add(BackNextIcons(null, "This is the first page", () => ShowStage(Stage.Fix), "Next: 2 · Fix a wall"));   // 2026-12-15 (user sketch)
            // 2026-12-09 (look): "Your project: Villa62", the model name once the walls were read (was a grey line above WALLS)
            // 2026-12-11 (user): "Your project:" in plain ink (black in the light theme), the model name blue, bold and italic,
            // and the name follows the model that is active in Revit now (ActiveModel, from Revit's ViewActivated).
            HookActiveModel();
            NoQuestionSourceInWorkflow();
            var projHead = new TextBlock { FontSize = 19, FontFamily = SpecSynthTheme.Display, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap };
            string readName = ProjectName(_insightsData?.DocumentTitle);
            string projName = ProjectName(ActiveModel.Title) is { Length: > 0 } live ? live : readName;
            projHead.Inlines.Add(new Run(projName == "" ? "Your project" : "Your project: "));
            if (projName != "")
                projHead.Inlines.Add(new Run(projName) { Foreground = SpecSynthTheme.Blue, FontWeight = FontWeights.Bold });   // 2026-12-14: no italic
            // 2026-12-12 (user: "Remove 'Your project: Villa62'"): the heading is no longer added (ShowProjectHeading = true brings it back)
            if (ShowProjectHeading) body.Children.Add(projHead);
            if (readName != "" && projName != readName && !_insightsRunning)
                body.Children.Add(Note($"The walls below are from {readName}. Check compliance reads {projName}.", SpecSynthTheme.Amber));
            AddRulesCard(body);   // the rules line is under the tabs; this is the full card while it is open

            // 2026-12-09: links react on press (mouse-up did not always arrive in the Revit dock → "Read again" looked dead)
            // 2026-12-11 (user, option A): no "Read again" once the walls are read: Show in 3D reads the model first, the pane
            // reads on open and when another model becomes active. The link stays while nothing is read yet or the last read failed.
            // 2026-12-11 (user: "make the attached as one tab 'See in the model', similar to 'Project requirements'"):
            // last read, group switch, tiles, U-value bar and Show in 3D are one box with Close / Open in its header.
            // It opens by itself while nothing is read yet or a read failed, so those messages are never hidden.
            var model = new StackPanel();
            bool mustShow = _insightsRunning || _insightsData == null || _insightsData.Types.Count == 0 || _insightsMessage != "";
            void AddModelBox() => body.Children.Add(TitledBox("See in the model", _modelOpen || mustShow,
                () => { _modelOpen = !(_modelOpen || mustShow); RefreshStage(Stage.Project); }, model,
                "Show the walls' numbers, the U-value check and Check compliance", "Close this box"));

            var (req, _, reqSummary) = CurrentLimits();
            bool haveWalls = _insightsData != null && _insightsData.Types.Count > 0;
            // 2026-12-11 (user): Show in 3D first in the box, "last read" next to it (Show3DRow). Before the first reading,
            // or after a failed one, the read link takes its place / stands under it.
            if (haveWalls) model.Children.Add(Show3DRow(req));
            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            if (_insightsRunning && !haveWalls)
                actions.Children.Add(new TextBlock { Text = "Reading the walls…", Foreground = SpecSynthTheme.Accent, FontSize = 11.5, Margin = new Thickness(0, 0, 16, 0) });
            else if (!_insightsRunning && (!haveWalls || _insightsMessage != ""))
                actions.Children.Add(LinkText(_insightsData == null ? "Read my project  ›" : "Try reading again  ›", () => { if (!_insightsRunning) ReadProject(); }));
            if (actions.Children.Count > 0) model.Children.Add(actions);
            if (_event == null) model.Children.Add(Note("Reading the model only works inside Revit.", SpecSynthTheme.Muted));
            if (_insightsMessage != "") model.Children.Add(Note(_insightsMessage, SpecSynthTheme.Amber));
            if (_projectStageMsg != "") model.Children.Add(Note(_projectStageMsg, SpecSynthTheme.Muted));

            ProjectInsightsData? all = _insightsData;
            if (all == null || all.Types.Count == 0) { AddModelBox(); body.Children.Add(StageFooter()); return; }

            // group switch (2026-12-09): every number, list and the 3D view below follow it
            model.Children.Add(GroupSwitch());
            ProjectInsightsData d = GroupData(all);
            if (d.Types.Count == 0)
            {
                model.Children.Add(Note(_group == GroupSelected ? "No walls in this group yet: select walls in Revit, then click the line above."
                                                               : $"This model has no {GroupWord()}.", SpecSynthTheme.Muted));
                AddModelBox();
                body.Children.Add(StageFooter());
                return;
            }

            List<InsightType> ext = d.Types.Where(t => t.Facts.Function == "Exterior").ToList();

            // headline values (same calculations as the classic Project step; "All" keeps the exterior mean U as before)
            List<InsightType> uTypes = _group == GroupAll ? ext : d.Types;
            string uWho = _group == GroupAll ? "EXTERIOR" : _group == GroupSelected ? "SELECTED" : _group.ToUpperInvariant();
            var (uMean, uArea, uLeft) = ProjectInsightsCalc.AreaWeightedU(uTypes);
            var tiles = new UniformGrid2();
            // 2026-12-13 (user: "color of the box should be consistent. use embodied carbon box color"): every headline box
            // of 1 · Project gets the embodied-carbon box colour (HeadlineBox); text colours and wording are unchanged.
            tiles.Add(Tile("WALLS", d.WallCount.ToString(CultureInfo.InvariantCulture), "", null, $"{d.Types.Count} wall types · {GroupWord()}"));
            tiles.Add(Tile("WALL AREA", d.AreaM2.ToString("0", CultureInfo.InvariantCulture), "m²", null, $"exterior {ext.Sum(t => t.AreaM2):0} m²"));
            tiles.Add(Tile("MEAN U · " + uWho, uMean is double um ? um.ToString("0.###", CultureInfo.InvariantCulture) : "–", "W/m²K", null,
                uMean == null ? $"CANNOT VERIFY: no {GroupWord()} with U and area" : $"area-weighted over {uArea:0} m²" + (uLeft > 0 ? $" · {uLeft:0} m² without U left out" : "")));
            double? lam = ProjectInsightsCalc.LambdaCompleteness(d.Types);
            tiles.Add(Tile("LAYERS WITH λ", lam is double l ? (l * 100).ToString("0", CultureInfo.InvariantCulture) : "–", "%",
                lam is double l2 && l2 < 0.999 ? SpecSynthTheme.Amber : null, $"{d.Types.Sum(t => t.LayersWithLambda)} of {d.Types.Sum(t => t.LayerCount)} layers"));
            tiles.Recolour(HeadlineBox);
            model.Children.Add(tiles.Build());
            model.Children.Add(FullWidthTile(HeadlineBox(ProjectCarbonTile(d))));   // 2026-12-13 (user): embodied carbon box under the headline boxes (CarbonTiles.cs)

            // PASS / FAIL / CANNOT VERIFY by area (U limit, as in the classic step)
            // 2026-12-14 (user: "the Revit model shows FAIL walls in red but the % of FAIL says 0%"): the bar used only the
            // max-U rule, while Check compliance colours each wall type by ALL its rules (CheckType: U, thickness, fire, …).
            // A wall with no λ was CANNOT VERIFY here but FAIL in 3D (it failed another rule). The bar now uses the same
            // CheckType(...).Overall as the 3D view, so its areas and the coloured walls agree.
            var uChecks = new List<(InsightType, QueryCheckStatus)>();
            foreach (InsightType t in d.Types)
                if (ColourStatus(t.Facts, req) is QueryCheckStatus cs) uChecks.Add((t, cs));   // 2026-12-16: same status as the 3D colours (U-value rule)
            model.Children.Add(Section("CHECK BY AREA · U-VALUE RULE"));
            if (uChecks.Count == 0) model.Children.Add(Note(req == null ? "Choose the rules above to check the walls." : "No rule applies to these walls' Function.", SpecSynthTheme.Muted));
            else
            {
                // 2026-12-11 (user): filled boxes with white bold text are the only PASS / FAIL / CANNOT VERIFY row; they also
                // choose Show in 3D's walls (the separate ✓ ticks and the dot legend were redundant)
                model.Children.Add(StageStatusBar(ProjectInsightsCalc.AreaByStatus(uChecks)));
            }
            // 2026-12-11 (user: "omit this comments"): the long "Check compliance opens the view…" note is gone; only the
            // short "Choose the rules above first" hint stays (when no rules are chosen, it says why the button is grey).
            if (req == null) model.Children.Add(Show3DNote(req));
            // 2026-12-11 (user: "remove the attached"): the link "Or colour the walls in the active view instead" is gone from
            // this box. Its action (ColourWallsInView) stays: the group All now uses it, in Revit's own {3D} view.
            AddModelBox();

            // 2026-12-09 (one pane): the rest is folded into sections that open and close
            // 2026-12-11 (user: "move attached items to 2. Fix a wall"): "Fix first" and "Wall types · why · fix" are now
            // in stage 2 (FixWallLists, below); they still follow the group chosen here.

            // carbon (EPD) and orientation / climate: closed until opened
            if (ShowFoldedExtras) Fold(body, FoldClimate, "CARBON · FACING · CLIMATE", () => ClimateSection(d, ext), "EPD · compass · weather");
            body.Children.Add(StageFooter());
        }

        private UIElement ClimateSection(ProjectInsightsData d, List<InsightType> ext)
        {
            var body = new StackPanel();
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
            return body;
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
            // 2026-12-14 (user: "pick up the basic wall as well"): core + finish walls checked as one wall
            if (t.Facts.CombinedWith != "")
                sp.Children.Add(new TextBlock
                {
                    Text = $"+ finish walls: {t.Facts.CombinedWith} · whole wall {t.Facts.ThicknessMm:0} mm (this type {t.Facts.CoreThicknessMm:0} mm)",
                    Foreground = SpecSynthTheme.Accent, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                });

            if (r == null) { if (haveRules) sp.Children.Add(Note("No rule applies to this wall's Function.", SpecSynthTheme.TextEyebrow)); }
            else
                foreach (QueryCheckItem i in r.Items)
                {
                    Brush b = i.Status == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : i.Status == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.CannotVerify;
                    var why = new TextBlock { FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), ToolTip = i.Evidence };
                    why.Inlines.Add(new Run((i.Status == QueryCheckStatus.Pass ? "✓ " : i.Status == QueryCheckStatus.Fail ? "✕ " : "? ") + i.Requirement) { Foreground = b });
                    why.Inlines.Add(new Run("  ·  model: " + i.ModelValue) { Foreground = SpecSynthTheme.Muted });
                    sp.Children.Add(why);
                }

            if (CarbonCheckLine(t) is UIElement carbonLine) sp.Children.Add(carbonLine);   // 2026-12-13: project carbon limit

            // 2026-12-12 (user): filled "Show in model" first, then "Fix this wall" in the same design (RowButton)
            var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            links.Children.Add(RowButton("Show in model", () => ShowRowWalls(t.Walls.Select(w => w.Id), ColourStatus(t.Facts, CurrentLimits().Limits) ?? r?.Overall, $"type:{t.Facts.TypeId}"), r?.Overall));
            if (!t.Facts.IsCurtainOrStacked && t.Walls.Count > 0)
                links.Children.Add(RowButton(r?.Overall == QueryCheckStatus.Pass ? "Improve this wall" : "Fix this wall", () => FixType(t), r?.Overall));
            sp.Children.Add(links);
            if (t.Facts.IsCurtainOrStacked) sp.Children.Add(Note("Curtain / stacked wall: no layers to change.", SpecSynthTheme.TextEyebrow));

            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                BorderBrush = r?.Overall == QueryCheckStatus.Fail ? SpecSynthTheme.FailBorder : SpecSynthTheme.Line,
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5)
            };
        }

        /// <summary>Same as the classic Model step's Check + Colour: runs the check against the current rules, then colours the view.</summary>
        private void ColourWallsInView() => ColourWallsInView(inDefault3D: false);

        /// <param name="inDefault3D">2026-12-11 (group All): open Revit's own {3D} view first and colour there.</param>
        private void ColourWallsInView(bool inDefault3D)
        {
            if (_event == null) return;
            var (limits, problem, _) = CurrentLimits();
            if (limits == null) { _projectStageMsg = problem; RenderProject(); return; }
            _projectStageMsg = "Colouring the walls…";
            RenderProject();
            _handler.RequestCheck(limits, (res, msg) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (res == null) { _projectStageMsg = msg; RenderProject(); return; }
                Action<string> done = m => Dispatcher.BeginInvoke(new Action(() => { _projectStageMsg = QuietIfDone(m); RenderProject(); }));
                if (inDefault3D) _handler.RequestColourInDefault3D(done); else _handler.RequestColour(done);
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
            public double? SourceMm { get; set; }             // the catalogue's thickness, kept once the user changes LayerMm
            /// <summary>Evidence as it stands: says so when the user changed the thickness (λ stays the product's).</summary>
            public string EvidenceNow => SourceMm is double s && Math.Abs(s - LayerMm) > 0.5
                ? Evidence + $"; thickness changed by the user from {s.ToString("0", CultureInfo.InvariantCulture)} mm to {LayerMm.ToString("0", CultureInfo.InvariantCulture)} mm (λ of the same material, U recalculated EN ISO 6946)"
                : Evidence;
            public AiAssemblyMatch? Wall { get; init; }        // whole catalogue wall
            public string ProductId { get; init; } = "";      // catalogue product of a "cat:" option (its manufacturer document, 2026-12-13)
            public string Key { get; init; } = "";
            /// <summary>2026-12-14: what a whole catalogue wall is for (WallUseRule: interior / exterior / both / ""); "" for layer options.</summary>
            public string Use { get; init; } = "";
        }

        /// <summary>
        /// 2026-12-14 (user: an exterior wall got an interior partition system as ★ RECOMMENDED): the use of the wall being
        /// fixed, from its type's Function or its name (WS_Ext_ / WF_Ext_ / CW_ = exterior). "" = not known (no filter).
        /// </summary>
        private string WallUseNow => WallUseRule.OfWall(_optWallFunction, _optPick?.WallTypeName ?? _optWall?.AssemblyName);

        /// <summary>Whole catalogue walls of the catalogue answers that are left out because they are made for the other use.</summary>
        private int HiddenByUseCount() =>
            (_fixResponse?.Assemblies ?? new()).Where(a => !IsProduct(a)).Select(a => (a.AssemblyId, a.AssemblyName)).Distinct()
                .Count(a => !WallUseRule.Fits(WallUseRule.OfCatalogueWall(a.AssemblyId, a.AssemblyName, ""), WallUseNow));

        private UIElement? HiddenByUseNote()
        {
            int n = HiddenByUseCount();
            if (n == 0) return null;
            string other = WallUseNow == WallUseRule.Exterior ? "interior" : "exterior";
            return Note($"{n} catalogue wall{(n == 1 ? "" : "s")} for {other} use left out: this is {(WallUseNow == WallUseRule.Exterior ? "an exterior" : "an interior")} wall (Revit Function / type name).",
                SpecSynthTheme.TextEyebrow);
        }

        /// <param name="Detail">2026-12-15: the new type's layers (exterior first, numbered 1..n), drawn in 3 · Results.</param>
        private sealed record CreatedType(string Name, long? TypeId, string From, string Kind, double? U, double WallMm, string Evidence, string Label, long? SourceTypeId = null, AssemblyDetail? Detail = null);

        private bool _fixReading, _fixSearching, _fixRunning, _fixApplying, _fixShowAll;
        private bool _showReal = true, _showComputed = true, _showWeb = true;
        private string _fixAsk = "", _fixSearchMsg = "", _fixRunMsg = "", _fixName = "", _fixApplyMsg = "";
        private Brush _fixApplyColour = SpecSynthTheme.Muted;
        private AiQueryResponse? _fixResponse;
        private List<Option> _fixGeneric = new(), _fixCatalogue = new();
        private FixChoice? _fixChoice;
        private int _fixToken;
        private readonly List<CreatedType> _createdTypes = new();

        /// <param name="ids">2026-12-16: the walls of the row chosen (e.g. this type's walls facing W); Change the wall changes
        /// only these. Null or every wall of the type = all walls of the type, as before.</param>
        private void FixType(InsightType t, List<long>? ids = null, string label = "")
        {
            if (_event == null || t.Walls.Count == 0) return;
            _pendingFixIds = ids != null && ids.Count > 0 && ids.Count < t.Walls.Count ? ids.ToList() : null;
            _pendingFixLabel = _pendingFixIds != null ? label : "";
            _fixReading = true;
            _optWall = null; _optPick = null;
            _fixStep = 1;
            _pickPassOpen = false;   // 2026-12-12: the "Pick another" list closes when a new wall opens
            // 2026-12-09 (one pane): the four fix steps open in the pane's stage 2. If the user opened the separate
            // Fix window earlier, it is used instead (FixDialog.cs).
            if (_fixWin != null) { _fixWin.Activate(); RenderFixWindow(); }
            else ShowStage(Stage.Fix);
            // 2026-12-14: a wall with finish walls on it, when the type has one (its layers are the whole wall's)
            // (later the same day: the wall the type's U was read from, so ① shows the same build-up as the check)
            long readId = (t.Walls.FirstOrDefault(w => w.Representative) ?? t.Walls[0]).Id;
            _handler.RequestReadWall(readId, (r, fn) => Dispatcher.BeginInvoke(new Action(() => UseWall(r, fn))));
            _event.Raise();
        }

        private string DefaultAsk()
        {
            // 2026-12-14: the same wall use as the filters (Function, or the WS_Ext_ / WF_Ext_ / CW_ name)
            string what = WallUseNow == WallUseRule.Exterior ? "External wall" : WallUseNow == WallUseRule.Interior ? "Interior partition" : "Wall";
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
            DropOptimiserItems();   // 2026-12-13: their keys point at the old run's options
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
            _fixSticky.Content = null;   // RenderFixSteps fills it again when a wall is open
            _fixSticky.Visibility = Visibility.Collapsed;
            if (RenderFixStagePointer(body)) return;   // the Fix window is open (FixDialog.cs)
            // 2026-12-12 (user: "remove this"): no "Fix a wall" heading; the tab "2 · Fix a wall" already says it
            AddRulesCard(body);

            if (_fixReading || _optPicking)
            {
                body.Children.Add(Note(_optPicking ? "Click a wall in the model (Esc cancels)." : "Reading the wall…", SpecSynthTheme.Accent));
                if (_optPicking) body.Children.Add(BackFromPickButton());
                FixWallLists(body);   // 2026-12-11 (user: "i do not see them"): also while picking / reading a wall
                body.Children.Add(StageFooter());
                return;
            }
            if (_optWall == null)
            {
                // 2026-12-12 (user): no "Choose a wall type below (Fix this wall)." line
                // 2026-12-12 (user: "Remove 'Pick a wall in Revit' … it is redundant"): no big pick button here;
                // the classic Optimise step and the Fix window keep theirs
                body.Children.Insert(0, BackNextIcons(() => ShowStage(Stage.Project), "Back: 1 · Project", () => ShowStage(Stage.Results), "Next: 3 · Results"));   // 2026-12-15 (user sketch)
                if (_optMessage != "") body.Children.Add(Note(_optMessage, _optMessageColour));
                // 2026-12-12 (user: "for the failing wall types, it is already shown in 'Fix interior walls' and it is
                // redundant"): the FAILING WALL TYPES chips are removed; the Fix exterior / interior walls box lists them.
                FixWallLists(body);
                body.Children.Add(StageFooter());
                return;
            }

            // 2026-12-09 (one pane): four steps in the pane; the earlier one-page layout stays one click away
            if (!_fixOnePage)
            {
                RenderFixSteps(body);
                // 2026-12-12 (user: "remove 'Fix exterior walls' under 'your wall' because it is redundant"): the wall
                // lists show only while no wall is open; ‹ Back returns to them
                body.Children.Add(StageFooter());
                return;
            }
            var back = new WrapPanel();
            back.Children.Add(LinkText("‹  Back to the four steps", () => { _fixOnePage = false; RefreshStage(Stage.Fix); }));
            back.Children.Add(LinkText("Open in a separate window  ↗", OpenFixWindow, SpecSynthTheme.Muted));
            body.Children.Add(back);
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
            if (ShowWhatIfCards)   // hidden 2026-12-14 (FixDialog.cs)
            {
                body.Children.Add(Section("MORE FOR THIS WALL"));
                body.Children.Add(ExplorerCard());
                body.Children.Add(ClimateCard());
            }
            body.Children.Add(StageFooter());   // 2026-12-12: no wall lists while a wall is open (as the four steps)
        }

        private string _fixListMsg = "";

        /// <summary>A "Show in model" of the wall lists below answered: say it in stage 2 (and stage 1, as before).</summary>
        private void FixListSaid(string m)
        {
            _fixListMsg = m;
            _projectStageMsg = m;
            RenderProject();
            RefreshStage(Stage.Fix);
        }

        /// <summary>
        /// 2026-12-11 (user: "move attached items to 2. Fix a wall"): the two wall lists that were in stage 1,
        /// "Fix first · facing direction and heat loss" and "Wall types · why · fix", now at the end of stage 2,
        /// so the walls to fix are chosen where they are fixed. Same cards, same ranking, same rules and group as before.
        /// </summary>
        private void FixWallLists(StackPanel body)
        {
            ProjectInsightsData? all = _insightsData;
            if (all == null || all.Types.Count == 0)
            {
                BoxFold(body, FoldFixFirst, FixFirstTitle(), () =>
                {
                    var sp = new StackPanel();
                    if (_insightsRunning) sp.Children.Add(Note("Reading the walls…", SpecSynthTheme.Accent));
                    else
                    {
                        sp.Children.Add(Note("The walls of the model are not read yet.", SpecSynthTheme.Muted));
                        if (_event != null) sp.Children.Add(LinkText("Read my project  ›", () => { if (!_insightsRunning) ReadProject(); }));
                    }
                    return sp;
                });
                return;
            }
            var (req, _, _) = CurrentLimits();
            ProjectInsightsData d = GroupData(all);

            BoxFold(body, FoldFixFirst, FixFirstTitle(), () => FixFirstCard(d, req), FixFirstWord());

            // 2026-12-12 (user: "it is confusing … for now, lets remove 'Wall types, why fix'"): the box is not shown.
            // StageTypeRow and FoldTypes stay in the code so it can come back later: re-add
            //   BoxFold(body, FoldTypes, $"Wall types · why · fix ({rows.Count})", …StageTypeRow(t, r, req != null)…)
            // with rows = d.Types ordered FAIL, CANNOT VERIFY, PASS, no rule, then by area.
            // 2026-12-12 (user: "remove the attached"): no "Showing … walls (the group chosen in 1 · Project)." / "Selected n
            // wall(s) …" line; only a problem from "Show in model" is still shown (ShowRowWalls passes "" when it worked)
            if (_fixListMsg != "") body.Children.Add(Note(_fixListMsg, SpecSynthTheme.Muted));
        }

        /// <summary>
        /// 2026-12-12 (user): the "Fix first" list title follows the group chosen in 1 · Project:
        /// "Fix exterior walls" / "Fix interior walls"; All and Selected keep the earlier title.
        /// Later the same day: sentence case, drawn as a box like "See in the model" (BoxFold).
        /// </summary>
        private string FixFirstTitle() => _group switch
        {
            GroupExterior => "Fix exterior walls",
            GroupInterior => "Fix interior walls",
            _ => "Fix first · facing direction and heat loss"
        };

        /// <summary>2026-12-12 (user): the word of the title shown in blue: exterior / interior (none for All / Selected).</summary>
        private string? FixFirstWord() => _group == GroupExterior ? "exterior" : _group == GroupInterior ? "interior" : null;

        private bool _pickPassOpen;

        /// <summary>
        /// 2026-12-12 (user: "hatch 'Show in model' button and make the text bold white"; "Fix this wall" after it, same design):
        /// a small filled pill (CreatePillButton, filled) with bold white text, for the wall rows in stage 2.
        /// Later the same day (user: "match hatch color … with the colors of pass, fail or cannot verify"): the fill is the
        /// row's status colour (teal PASS, red FAIL, #B8A898 CANNOT VERIFY); blue when the row has no status (no rule).
        /// </summary>
        private static Button RowButton(string text, Action act, QueryCheckStatus? status = null, string? tip = null)
        {
            var b = SpecSynthTheme.CreatePillButton(text, filled: true);
            Brush? fill = status switch
            {
                QueryCheckStatus.Pass => SpecSynthTheme.Teal,
                QueryCheckStatus.Fail => SpecSynthTheme.Red,
                QueryCheckStatus.CannotVerify => SpecSynthTheme.CannotVerify,
                _ => null
            };
            if (fill != null) { b.Background = fill; b.BorderBrush = fill; }
            b.FontWeight = FontWeights.Bold;
            b.FontSize = 11.5;
            b.Padding = new Thickness(12, 4, 12, 4);
            b.Margin = new Thickness(0, 2, 8, 0);
            if (tip != null) b.ToolTip = tip;
            b.Click += (_, _) => act();
            return b;
        }

        /// <summary>
        /// 2026-12-12 (user: after "Fix this wall" opens ① Your wall, "place 'Back' button"): back to the wall lists of
        /// stage 2 (the page before a wall was chosen). Nothing in the model changes.
        /// </summary>
        private UIElement BackToWallListButton()
        {
            var b = SmallBackButton("Back to the wall lists (Fix exterior walls, Wall types · why · fix).", BackToWallLists);
            b.Margin = new Thickness(0, 0, 0, 4);
            return b;
        }

        /// <summary>Back to the wall lists of stage 2 (shared by the "‹ Back" pill and the ‹ icon, 2026-12-15).</summary>
        private void BackToWallLists()
        {
            _optWall = null; _optPick = null;
            _fixStep = 1;
            _fixOnePage = false;
            _pickPassOpen = false;
            RefreshStage(Stage.Fix);
        }

        /// <summary>
        /// 2026-12-14 (user: "make the back button as the same size as the Light/Dark button"): "‹ Back" drawn like one
        /// half of the Background Light / Dark switch (10 pt, padding 10 × 3, min width 52, blue outline); fills blue
        /// with white text under the mouse. Acts on press, like the pane's other links.
        /// </summary>
        private static Border SmallBackButton(string tip, Action act)
        {
            var text = new TextBlock { Text = "‹  Back", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = SpecSynthTheme.Blue, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            var b = new Border
            {
                Child = text, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 3, 10, 3), MinWidth = 52, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left, ToolTip = tip
            };
            b.MouseEnter += (_, _) => { b.Background = SpecSynthTheme.Blue; text.Foreground = Brushes.White; };
            b.MouseLeave += (_, _) => { b.Background = Brushes.Transparent; text.Foreground = SpecSynthTheme.Blue; };
            OnPress(b, act);
            return b;
        }

        /// <summary>
        /// 2026-12-12 (user: "to go back to the previous page, i have to press close 'X' … back button should be inside the
        /// same pane"): "‹ Back" on the "Click a wall in the model" screen. It ends Revit's wall pick the way Esc does
        /// (posts Esc to Revit's main window); the pick then reports "cancelled" and the page that was open comes back
        /// (the wall that was open stays open). If Revit does not end the pick, the pane goes back anyway and says to press Esc.
        /// </summary>
        private UIElement BackFromPickButton()
        {
            var b = SmallBackButton("Stop picking and go back to the page you were on (same as Esc in Revit).", CancelPick);   // 2026-12-14: small
            b.Margin = new Thickness(0, 8, 0, 0);
            return b;
        }

        private void CancelPick()
        {
            if (!_optPicking) { RenderFix(); return; }
            try
            {
                IntPtr main = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                if (main != IntPtr.Zero)
                {
                    NativePick.SetForegroundWindow(main);
                    NativePick.PostMessage(main, 0x0100 /*WM_KEYDOWN*/, (IntPtr)0x1B /*VK_ESCAPE*/, IntPtr.Zero);
                    NativePick.PostMessage(main, 0x0101 /*WM_KEYUP*/, (IntPtr)0x1B, IntPtr.Zero);
                }
            }
            catch (Exception ex) { PaneLog("CancelPick: " + ex.Message); }
            // Revit answers through UseWall (WasCancelled). If it has not after a moment, go back in the pane anyway.
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (!_optPicking) return;
                _optPicking = false;
                SetOptMessage("If Revit still asks for a wall, press Esc in the view.", SpecSynthTheme.Amber);
                RenderOptimise();
            };
            timer.Start();
        }

        private static class NativePick
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            internal static extern bool SetForegroundWindow(IntPtr hWnd);
        }

        /// <summary>
        /// 2026-12-12 (user: "'pick another' should show walls that have 'pass' values"): the model's wall types that PASS
        /// every rule for their Function (same CheckType as the lists above), same Function as this wall first, then by area.
        /// Each opens in the four steps (FixType) or shows in the model. Clicking a wall in Revit stays as a link.
        /// </summary>
        private UIElement PassWallsList()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            sp.Children.Add(LayerVisuals.Tiny("WALL TYPES THAT PASS", SpecSynthTheme.Muted));
            var (req, problem, _) = CurrentLimits();
            ProjectInsightsData? all = _insightsData;
            if (req == null) sp.Children.Add(Note(problem, SpecSynthTheme.Muted));
            else if (all == null || all.Types.Count == 0)
            {
                sp.Children.Add(Note(_insightsRunning ? "Reading the walls…" : "The walls of the model are not read yet.", SpecSynthTheme.Muted));
                if (!_insightsRunning && _event != null) sp.Children.Add(LinkText("Read my project  ›", () => { if (!_insightsRunning) ReadProject(); }));
            }
            else
            {
                long? now = _optPick?.TypeFacts?.TypeId;
                var pass = all.Types
                    .Where(t => t.Walls.Count > 0 && t.Facts.TypeId != now && CheckType(t.Facts, req)?.Overall == QueryCheckStatus.Pass)
                    .OrderBy(t => t.Facts.Function == _optWallFunction ? 0 : 1).ThenByDescending(t => t.AreaM2).ToList();
                if (pass.Count == 0) sp.Children.Add(Note("No wall type in this model passes the rules above.", SpecSynthTheme.Muted));
                foreach (InsightType t in pass)
                {
                    var row = new StackPanel();
                    var head = new DockPanel();
                    var p = Status(QueryCheckStatus.Pass); DockPanel.SetDock(p, Dock.Right); head.Children.Add(p);
                    head.Children.Add(new TextBlock { Text = t.Facts.TypeName, Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = t.Facts.TypeName });
                    row.Children.Add(head);
                    string u = t.Facts.UValue is double uv ? $"U {uv.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K" : "U –";
                    row.Children.Add(new TextBlock
                    {
                        Text = $"{(t.Facts.Function == "" ? "?" : t.Facts.Function)} · {t.Walls.Count} wall(s) · {t.AreaM2:0.#} m² · " +
                               $"{(t.Facts.ThicknessMm is double mm ? mm.ToString("0", CultureInfo.InvariantCulture) + " mm · " : "")}{u}",
                        Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                    });
                    var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };   // 2026-12-12: same buttons as the lists
                    string key = $"pass:{t.Facts.TypeId}";
                    links.Children.Add(RowButton("Show in model", () => ShowRowWalls(t.Walls.Select(w => w.Id), QueryCheckStatus.Pass, key), QueryCheckStatus.Pass));
                    if (!t.Facts.IsCurtainOrStacked)
                        links.Children.Add(RowButton("Open this wall", () => FixType(t), QueryCheckStatus.Pass));
                    row.Children.Add(links);
                    if (key == _shownRow) row.Children.Add(Note("● Shown in colour in the model", SpecSynthTheme.Blue));
                    var box = new Border
                    {
                        Child = row, Background = SpecSynthTheme.PanelFlat, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                        BorderBrush = SpecSynthTheme.Line, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 4, 0, 1)
                    };
                    MarkShownRow(box, key);   // 2026-12-12: the row shown in the model is highlighted
                    sp.Children.Add(box);
                }
            }
            var other = LinkText("Or click a wall in Revit  ›", () => { _pickPassOpen = false; PickWall(); }, SpecSynthTheme.Muted, "Pick any wall in a plan, section or 3D view (Esc cancels).");
            other.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(other);
            if (_fixListMsg != "") sp.Children.Add(Note(_fixListMsg, SpecSynthTheme.Muted));
            return sp;
        }

        private UIElement WhyCard() => Panel(WhyBody(inWallCard: false));

        /// <param name="inWallCard">
        /// 2026-12-12 (user, ① Your wall): "Why" sits right under the U-value tile inside the wall card. Then the "?" circle is
        /// blue with a white "?", the "Against: …" rules line is highlighted, and the max-U line is left out (the U-VALUE NOW
        /// tile already says PASS / FAIL against your max). false = the earlier separate card, unchanged.
        /// </param>
        private StackPanel WhyBody(bool inWallCard)
        {
            if (inWallCard) return WhyInCard();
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
                    Brush b = i.Status == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : i.Status == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.CannotVerify;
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
            return sp;
        }

        /// <summary>The current wall's check against the rules (null: no rules, or none for its Function).</summary>
        private WallTypeCheckResult? CurrentWallCheck()
        {
            var (req, _, _) = CurrentLimits();
            return _optPick?.TypeFacts is ModelWallFacts f ? CheckType(f, req) : null;
        }

        private static Brush StatusBrush(QueryCheckStatus s) =>
            s == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : s == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.CannotVerify;

        /// <summary>
        /// 2026-12-12 (user: "place 'against project requirement' under wall name, and match the color with 'cannot verify'
        /// grey"): the rules line under the wall name in ① Your wall, framed in the wall's status colour (grey #B8A898 for
        /// CANNOT VERIFY, red FAIL, teal PASS).
        /// </summary>
        private UIElement AgainstLine(QueryCheckStatus? overall)
        {
            var (req, problem, summary) = CurrentLimits();
            // 2026-12-14 (user: "Use 'CANNOT VERIFY' color pallet for 'Against Project requirements'"): always the CANNOT
            // VERIFY beige box (same fill and edge as a CANNOT VERIFY tile), whatever the wall's result; the result is the
            // pill next to "Your wall". Before: the wall's status colour.
            // Later the same day (user: "match the hatch and text color … with 'CANNOT VERIFY'. Change 'Against' to match with
            // 'Project requirements'"): filled like the CANNOT VERIFY box of the status bar (solid #B8A898, white bold text),
            // and "Against" in the same style as the rules after it.
            // 2026-12-15 (user: "should match with the color pallet of 'CANNOT VERIFY' on the top right"): the CANNOT VERIFY
            // badge's own colours (beige text, light fill, beige edge), SpecSynthTheme.StatusLook. Before: solid #B8A898, white text.
            var (fg, bg, edge) = SpecSynthTheme.StatusLook("CV");
            var t = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = fg, FontWeight = FontWeights.Bold };
            t.Inlines.Add(new Run("Against "));
            t.Inlines.Add(new Run(req == null ? problem : summary));
            return new Border
            {
                Child = t, Background = bg, BorderBrush = edge, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 0, 8)
            };
        }

        /// <summary>
        /// 2026-12-12 (user): "Why" inside ① Your wall: only the checks that are not already on the page. The status is next to
        /// "Your wall", the rules under the wall name, the U result in the U-VALUE NOW tile, and the "where the insulation is"
        /// bars are gone (user: redundant). When nothing is left (e.g. only a max-U rule), Why is not shown.
        /// </summary>
        private StackPanel WhyInCard()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            WallTypeCheckResult? r = CurrentWallCheck();
            List<QueryCheckItem> rest = r?.Items.Where(i => !IsUItem(i)).ToList() ?? new List<QueryCheckItem>();
            // 2026-12-13: the project's embodied-carbon limit, when one is set (same line as in stage 1)
            InsightType? pickedType = _optPick?.TypeFacts is ModelWallFacts pf ? _insightsData?.Types.FirstOrDefault(x => x.Facts.TypeId == pf.TypeId) : null;
            UIElement? carbonLine = pickedType != null ? CarbonCheckLine(pickedType) : null;
            if (rest.Count == 0 && carbonLine == null) return sp;
            if (!ShowWhyInWallCard) return new StackPanel();   // 2026-12-14 (user: "Hide 'Why'"); code kept
            sp.Children.Add(StepTitle("?", "Why", false, filled: true));
            foreach (QueryCheckItem i in rest)
            {
                var t = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), ToolTip = i.Evidence };
                t.Inlines.Add(new Run(QueryCheckRules.StatusText(i.Status) + "  ") { Foreground = StatusBrush(i.Status), FontFamily = SpecSynthTheme.Mono, FontSize = 10 });
                t.Inlines.Add(new Run(i.Requirement) { Foreground = SpecSynthTheme.Ink });
                t.Inlines.Add(new Run("  ·  model: " + i.ModelValue) { Foreground = SpecSynthTheme.Muted });
                sp.Children.Add(t);
            }
            if (carbonLine != null) sp.Children.Add(carbonLine);
            return sp;
        }

        /// <summary>The max-U line of a check (its model value is a U in W/m²K, or "no U-value").</summary>
        private static bool IsUItem(QueryCheckItem i) =>
            i.ModelValue.Contains("W/m²K", StringComparison.Ordinal) || i.ModelValue == "no U-value";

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

            foreach (Option o in _fixCatalogue)
                rows.Add((new FixChoice
                {
                    Kind = KindReal, Title = $"{o.LayerMm:0} mm {NoMm(o.Material)}", Material = NoMm(o.Material), Lambda = o.Lambda, LayerMm = o.LayerMm,
                    Evidence = $"Catalogue product {o.Material}" + (o.VariantId != "" ? $" (variant {o.VariantId})" : "") + $"; evidence: {o.Evidence}",
                    Label = "catalogue product", Key = "cat:" + o.Index, ProductId = o.ProductId
                }, o.U, o.WallMm, Pass(o.U, o.WallMm), LayerChangeText(order) + (o.Carbon is double c ? $" · {c:0.#} kg CO2e/m²" : "")));

            foreach (Option o in _fixGeneric)
                rows.Add((new FixChoice
                {
                    Kind = KindComputed, Title = $"{o.LayerMm:0} mm {o.Material}", Material = o.Material, Lambda = o.Lambda, LayerMm = o.LayerMm,
                    Evidence = "Generic insulation archetype from the optimiser (synthetic, illustrative λ); U calculated EN ISO 6946, Rsi 0.13 / Rse 0.04. PRELIMINARY.",
                    Label = "PRELIMINARY · generic type", Key = "gen:" + o.Index
                }, o.U, o.WallMm, Pass(o.U, o.WallMm), LayerChangeText(order) + " · carbon / cost illustrative"));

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
                    }, u, w, Pass(u, w), (IsAddedLayer(order) ? "product " + LayerChangeText(order) : $"product in layer {order}") + " · thickness to reach your U"));
                }
                else
                {
                    // 2026-12-14: a whole wall made for the other use (e.g. an interior partition for an exterior wall) is not offered
                    string use = WallUseRule.OfCatalogueWall(a.AssemblyId, a.AssemblyName, "");
                    if (!WallUseRule.Fits(use, WallUseNow)) continue;
                    AssemblyDetail? d = Cached(a.AssemblyId);
                    string src = d is { HasSource: true } ? $"; source: {(d.SourceTitle != "" ? d.SourceTitle : d.SourceName)} {d.SourceUrl}" : "; no manufacturer document";
                    rows.Add((new FixChoice
                    {
                        Kind = kind, Title = Pretty(a.AssemblyName), Wall = a, Label = ev, Use = use,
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
            if (HiddenByUseNote() is UIElement hidden) sp.Children.Add(hidden);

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

        /// <param name="tuneOnly">Fix dialog step ③: without the name box and the create button (those are step ④).</param>
        /// <param name="finalCheck">2026-12-15 (user: "Omit the bar for 'Thickness of layer 6' because you have already tuned the
        /// thickness under 'Fine-tune', so Create tab should only show the final wall for the final check only" + "omit 'Create
        /// wall type in Revit'"): ④ Create shows the wall, its checks and the name only; no slider, no Create button.</param>
        private UIElement PersonaliseCard(FixChoice c, bool tuneOnly = false, bool finalCheck = false)
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("✓", tuneOnly ? "Fine-tune your choice" : "Your new wall", true));
            double? maxU = _optHandOff?.MaxUValue, maxWall = ParseMaxWall();
            double? u; double wallMm;
            AssemblyDetail? d = c.Wall != null ? Cached(c.Wall.AssemblyId) : null;

            if (c.Wall == null && _optWall != null && _optLayer is int order)
            {
                List<BaselineAssemblyLayer> layers = LiveDesignExplorer.WithLayer(_optWall.Layers, order, c.Lambda, c.LayerMm)
                    .Select(l => l.LayerOrder == order ? new BaselineAssemblyLayer { LayerOrder = l.LayerOrder, MaterialName = c.Material, ThicknessMm = l.ThicknessMm, ThermalConductivityWmK = l.ThermalConductivityWmK } : l).ToList();
                u = LiveDesignExplorer.UValue(_optWall.Layers, order, c.Lambda, c.LayerMm);
                wallMm = LiveDesignExplorer.WallThickness(_optWall.Layers, order, c.LayerMm);
                sp.Children.Add(LayerVisuals.Section(AsDetail(new BaselineAssemblyContext { AssemblyName = _fixName, TotalThicknessMm = wallMm, Layers = layers }, order), 58, readable: true));

                // 2026-12-14 (user: "list the spec of each items marked with numbers in the drawing … only layer 6 is listed"):
                // every numbered layer of the drawing, same line format as the catalogue walls below; the changed layer in
                // bold blue. Thickness and λ are the ones the U-value above is calculated with.
                sp.Children.Add(new Border { Height = 6 });
                foreach (BaselineAssemblyLayer l in layers)
                    sp.Children.Add(NumberedLayerRow(l.LayerOrder, l.MaterialName, l.ThicknessMm, l.ThermalConductivityWmK, l.LayerOrder == order));

                // thickness of the new layer: slider (2026-12-14, user: "make a slider … instead of −10, +10") + box,
                // U updates when the slider is let go (same rule as the optimiser). 10–400 mm in 5 mm steps, as before.
                if (!finalCheck) {
                sp.Children.Add(new TextBlock { Text = $"Thickness of layer {order}", Foreground = SpecSynthTheme.Muted, FontSize = 11, Margin = new Thickness(0, 10, 0, 2) });
                var row = new DockPanel { LastChildFill = true };
                var mmBox = new TextBox
                {
                    Text = c.LayerMm.ToString("0", CultureInfo.InvariantCulture), Width = 44, FontFamily = SpecSynthTheme.Mono, Background = SpecSynthTheme.BgInput,
                    Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink, Margin = new Thickness(4, 0, 4, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
                };
                void SetMm(double mm) { c.SourceMm ??= c.LayerMm; c.LayerMm = Math.Max(10, Math.Min(400, mm)); _fixName = DefaultTypeName(c); RenderOptimise(); }
                mmBox.KeyDown += (_, e) => { if (e.Key == Key.Enter && double.TryParse(mmBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) SetMm(v); };
                var slider = new Slider
                {
                    Minimum = 10, Maximum = 400, Value = Math.Max(10, Math.Min(400, c.LayerMm)), SmallChange = 5, LargeChange = 10, TickFrequency = 5,
                    IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
                    ToolTip = "Drag to change the thickness (10–400 mm). The U-value updates when you let go."
                };
                bool dragging = false;
                slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new System.Windows.Controls.Primitives.DragStartedEventHandler((_, _) => dragging = true));
                slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new System.Windows.Controls.Primitives.DragCompletedEventHandler((_, _) =>
                {
                    dragging = false;
                    if (Math.Abs(slider.Value - c.LayerMm) > 0.01) Dispatcher.BeginInvoke(new Action(() => SetMm(slider.Value)));
                }));
                slider.ValueChanged += (_, e) =>
                {
                    mmBox.Text = e.NewValue.ToString("0", CultureInfo.InvariantCulture);
                    if (!dragging && Math.Abs(e.NewValue - c.LayerMm) > 0.01) Dispatcher.BeginInvoke(new Action(() => SetMm(e.NewValue)));   // click on the track / arrow keys
                };
                var unit = new TextBlock { Text = " mm", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(unit, Dock.Right); DockPanel.SetDock(mmBox, Dock.Right);
                row.Children.Add(unit); row.Children.Add(mmBox); row.Children.Add(slider);
                sp.Children.Add(row);
                }
                if (c.Lambda == null) sp.Children.Add(Note("CANNOT VERIFY: this option has no λ, so its U can't be calculated.", SpecSynthTheme.Amber));
            }
            else if (c.Wall != null)
            {
                u = c.Wall.UValue; wallMm = c.Wall.TotalThicknessMm ?? 0;
                if (d == null) sp.Children.Add(Note("Loading the layers…", SpecSynthTheme.Muted));
                else if (d.Layers.Count == 0) sp.Children.Add(Note("No layers recorded for this catalogue wall, so it can't become a Revit type.", SpecSynthTheme.Amber));
                else
                {
                    sp.Children.Add(LayerVisuals.Section(d, readable: true));
                    foreach (AssemblyLayer l in d.Layers)   // 2026-12-14: numbered rows, as in ① Your wall
                        sp.Children.Add(NumberedLayerRow(l.Index, l.Material, l.ThicknessMm, l.LambdaWmK, false));
                    sp.Children.Add(Note("The catalogue build-up is kept as published (no thickness change here).", SpecSynthTheme.TextEyebrow));
                }
            }
            else { u = null; wallMm = 0; }

            var tiles = new UniformGrid2();
            Brush? uCol = maxU is double mu && u is double uu ? (uu <= mu + 0.0005 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            tiles.Add(Tile("U-VALUE NEW", u is double u2 ? u2.ToString("0.000", CultureInfo.InvariantCulture) : "–", "W/m²K", uCol,
                u == null ? "CANNOT VERIFY" : maxU is double m1 && u is double u3 ? $"{VsLimit(u3, m1, "0.000")} W/m²K" +   // 2026-12-16: "0.247 < 0.3", was "PASS · max 0.3"
                    (_optWallU is double now ? $" · now {now:0.000}" : "") : "calculated (EN ISO 6946)"));
            Brush? tCol = maxWall is double mw && wallMm > 0 ? (wallMm <= mw + 0.05 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            tiles.Add(Tile("WALL", wallMm > 0 ? wallMm.ToString("0", CultureInfo.InvariantCulture) : "–", "mm", tCol,
                maxWall is double m2 && wallMm > 0 ? $"{VsLimit(wallMm, m2, "0")} mm" + (_optWall?.TotalThicknessMm is double tn ? $" · now {tn:0}" : "") : ""));   // 2026-12-16: "340 < 350 mm"
            sp.Children.Add(tiles.Build());
            if (!_classicMode) sp.Children.Add(FullWidthTile(NewWallCarbonTile(c)));   // 2026-12-13 (user): embodied carbon box in Fine-tune and Create (CarbonTiles.cs)
            sp.Children.Add(new TextBlock
            {
                Text = (c.Kind == KindReal ? "● " : "● PRELIMINARY · ") + c.EvidenceNow, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6),
                Foreground = c.Kind == KindReal ? SpecSynthTheme.Teal : SpecSynthTheme.Amber
            });

            if (tuneOnly)
            {
                var tune = Panel(sp);
                tune.BorderBrush = SpecSynthTheme.Blue;
                return tune;
            }
            sp.Children.Add(LayerVisuals.Tiny("NEW WALL TYPE NAME", SpecSynthTheme.Muted));
            var name = new TextBox
            {
                Text = _fixName, Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong,
                CaretBrush = SpecSynthTheme.Ink, Padding = new Thickness(6, 4, 6, 4), FontSize = 11.5
            };
            name.TextChanged += (_, _) => _fixName = name.Text;
            sp.Children.Add(name);
            if (finalCheck)
            {
                var fin = Panel(sp);
                fin.BorderBrush = SpecSynthTheme.Blue;
                return fin;
            }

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
            if (BuildSpec(c, d, typeId) is not NewWallTypeSpec spec) return;

            _fixApplying = true; _fixApplyMsg = "";
            RenderOptimise();
            _handler.RequestCreateType(spec, (ok, msg, id) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _fixApplying = false;
                _fixApplyMsg = msg;
                _fixApplyColour = ok ? SpecSynthTheme.Teal : SpecSynthTheme.Amber;
                if (ok)
                {
                    _createdTypes.Add(new CreatedType(spec.Name, id, _optWall?.AssemblyName ?? "", c.Kind, u, wallMm, c.EvidenceNow, c.Label, typeId, NewTypeDetail(c, d)));
                    _insightsFirst ??= _insightsData;
                }
                RenderOptimise();
                RefreshStage(Stage.Results);   // the pane may show 3 · Results while the Fix window creates the type
            })));
            _event.Raise();
        }

        /// <summary>The new wall type for a choice (2026-12-15: out of ApplyChoice, shared with "Change the wall"; same spec).</summary>
        private NewWallTypeSpec? BuildSpec(FixChoice c, AssemblyDetail? d, long typeId)
        {
            NewWallTypeSpec spec;
            if (c.Wall != null && d != null)
                spec = new NewWallTypeSpec
                {
                    SourceTypeId = typeId, Name = _fixName, Evidence = c.EvidenceNow,
                    AllLayers = d.Layers.Select(l => new NewLayerSpec
                    {
                        ThicknessMm = l.ThicknessMm ?? 0, MaterialName = l.Product != "" ? l.Product : l.Material, LambdaWmK = l.LambdaWmK,
                        Source = $"catalogue wall {c.Wall.AssemblyId} layer {l.Index}" + (l.ValueBasis != "" ? $" ({l.ValueBasis})" : "")
                    }).ToList()
                };
            else if (_optLayer is int added && IsAddedLayer(added))   // 2026-12-09: insert a new layer, keep every existing one
                spec = new NewWallTypeSpec
                {
                    SourceTypeId = typeId, Name = _fixName, Evidence = c.EvidenceNow, InsertOnExterior = _addedOnExterior,
                    InsertLayers = new() { new NewLayerSpec { ThicknessMm = c.LayerMm, MaterialName = c.Material, LambdaWmK = c.Lambda, Source = c.EvidenceNow } }
                };
            else if (_optLayer is int order)
                spec = new NewWallTypeSpec
                {
                    SourceTypeId = typeId, Name = _fixName, Evidence = c.EvidenceNow,
                    ReplaceLayers = new() { new NewLayerSpec { Index = RevitLayerIndex(order), ThicknessMm = c.LayerMm, MaterialName = c.Material, LambdaWmK = c.Lambda, Source = c.EvidenceNow } }
                };
            else return null;
            return spec;
        }

        // ================================================================ 3 results

        private void RenderResultsStage()
        {
            StackPanel body = _stageBodies[Stage.Results];
            body.Children.Clear();
            body.Children.Add(BackNextIcons(() => ShowStage(Stage.Fix), "Back: 2 · Fix a wall", null, "This is the last page"));   // 2026-12-15 (user sketch)
            body.Children.Add(SpecSynthTheme.Heading("Your", "results", 19));
            AddRulesCard(body);

            var (req, _, reqSummary) = CurrentLimits();
            if (_insightsData == null)
                body.Children.Add(Note("Read the project in 1 · Project first.", SpecSynthTheme.Muted));
            else
            {
                ProjectInsightsData now = _insightsData, before = _insightsFirst ?? _insightsData;
                // 2026-12-15 (user: "List Before on the left, and Now on the right, vertically instead of horizontally. omit the
                // explanation of 'Now=…' and 'Before=…'. omit 'Read the project again'"): two columns, BEFORE | NOW, each a
                // stack of boxes. Before: one row per measure (now, before in the foot) and the "If you swap" predictions.
                // 2026-12-16 (user: "it is difficult to compare Before and Now. enlarge the text, and divide each one so that
                // visually it is more clear which row is before and which row is for now"; "omit BEFORE->NOW"; "Remove 'IF YOU SWAP
                // PASSES U' and 'IF YOU SWAP MEAN U'"; "write U-value, not only 'U'"): one card per measure, BEFORE box on the left,
                // NOW box on the right, larger text. Walls whose exact U-value can't be calculated (a layer has no λ) count with
                // their safe-side U-value, as in ② Fix a wall; the mean then shows "≤".
                bool extOnly = before.Types.Concat(now.Types).Any(t => t.Facts.Function == "Exterior" && (t.Facts.UValue ?? t.Facts.UValueUpperBound) != null && t.AreaM2 > 0);
                var (pb, ub, sb) = Snapshot(before, req, extOnly);
                var (pn, un, sn) = Snapshot(now, req, extOnly);
                string Pct(double? p) => p is double x ? (x * 100).ToString("0", CultureInfo.InvariantCulture) : "–";
                string U3(double? x, bool safe = false) => x is double v ? (safe ? "≤ " : "") + v.ToString("0.###", CultureInfo.InvariantCulture) : "–";
                // 2026-12-16 (user: "for the result for the u-value, can you show less than the requirement of 0.3?"): the mean is
                // compared with the U-value requirement of these walls (exterior: the exterior limit), in the title and in each box.
                double? limU = req == null ? null : MaxU(req, extOnly ? "Exterior" : "Interior") is double lu && (extOnly || MaxU(req, "Exterior") == lu) ? lu : null;
                string LimText(double l) => l.ToString("0.###", CultureInfo.InvariantCulture);
                string UVsLimit(double? x, bool safe) => x is not double v || limU is not double l ? ""
                    : $"{VsLimit(v, l, "0.###")} W/m²K" + (safe && v > l ? " (safe side; the real value may be lower)" : "") + " · ";
                string UFoot(double? x, bool safe) => x == null ? "CANNOT VERIFY: no wall has a U-value (no layer with λ)"
                    : UVsLimit(x, safe) + (safe ? "area-weighted · safe side (layers without λ counted as 0)" : "area-weighted");
                string PFoot(double? p) => p == null ? "CANNOT VERIFY: no wall has a U-value rule" : "of the wall area with a U-value rule";
                body.Children.Add(CompareCard("AREA THAT PASSES THE U-VALUE RULE",
                    Pct(pb), "%", PFoot(pb), null,
                    Pct(pn), "%", PFoot(pn), pn is double a && pb is double b2 && a > b2 + 1e-9 || pn is double a1 && pb == null && a1 > 0 ? SpecSynthTheme.Teal : null));
                string uTitle = (extOnly ? "MEAN U-VALUE · EXTERIOR WALLS" : "MEAN U-VALUE · ALL WALLS") + (limU is double lt ? $"  ·  REQUIREMENT ≤ {LimText(lt)} W/m²K" : "");
                body.Children.Add(CompareCard(uTitle,
                    U3(ub, sb), "W/m²K", UFoot(ub, sb), null,
                    U3(un, sn), "W/m²K", UFoot(un, sn), un is double x1 && (limU is double l1 ? x1 <= l1 : ub == null || ub is double x2 && x1 < x2 - 1e-9) ? SpecSynthTheme.Teal
                        : un is double x3 && limU is double l3 && x3 > l3 ? SpecSynthTheme.Red : null));   // 2026-12-16: above the requirement = FAIL look
                body.Children.Add(Section("EMBODIED CARBON · EPD A1–A3"));
                body.Children.Add(CarbonSummary(now));
            }

            // 2026-12-15 (user: "organize the 'New Wall types' description by using wall section drawings … easier for user to read
            // in drawings than a lot of small texts. omit 'Predicted U is …'"): each new type as its drawing + numbered layers.
            body.Children.Add(Section("NEW WALL TYPES (THIS SESSION)"));
            if (_createdTypes.Count == 0) body.Children.Add(Note("None yet. Make one in 2 · Fix a wall.", SpecSynthTheme.Muted));
            foreach (CreatedType t in _createdTypes)
            {
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = t.Name, Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                sp.Children.Add(new TextBlock
                {
                    Text = $"from {t.From} · {(t.Kind == KindReal ? "real product" : "generic, PRELIMINARY")} · wall {t.WallMm:0} mm · U {(t.U is double u ? u.ToString("0.000", CultureInfo.InvariantCulture) + " W/m²K" : "CANNOT VERIFY")}",
                    Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
                });
                if (t.Detail is AssemblyDetail det && det.Layers.Count > 0)
                {
                    sp.Children.Add(LayerVisuals.Section(det, 46, readable: true));
                    sp.Children.Add(new Border { Height = 4 });
                    foreach (AssemblyLayer l in det.Layers)
                        sp.Children.Add(NumberedLayerRow(l.Index, l.Product != "" && l.Product != l.Material ? l.Product : l.Material, l.ThicknessMm, l.LambdaWmK, false));
                }
                else sp.Children.Add(new TextBlock { Text = t.Evidence, Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10, TextWrapping = TextWrapping.Wrap });
                body.Children.Add(Panel(sp));
            }

            // 2026-12-15 (user: "Change 'Thermal schedule, excel' to 'Schedule'. omit Project walls, JSON. After clicking 'Schedule',
            // create a wall schedule in excel and open it"): one button (Schedule.cs). The thermal schedule and the JSON export
            // stay on the ribbon (Export panel).
            body.Children.Add(Section("EXPORT"));
            var xls = SpecSynthTheme.CreatePrimaryButton(_scheduleBusy ? "Making the schedule…" : "Schedule");
            xls.HorizontalAlignment = HorizontalAlignment.Stretch;
            xls.IsEnabled = _event != null && !_scheduleBusy;
            xls.ToolTip = "Wall schedule of every wall type in the model (layers exterior to interior, section, U, check, fire rating, depth, comments). Opens in Excel.";
            xls.Click += (_, _) => MakeWallSchedule();
            body.Children.Add(xls);
            if (_scheduleMsg != "") body.Children.Add(Note(_scheduleMsg, _scheduleColour));
            if (_toolMsg != "") body.Children.Add(Note(_toolMsg, SpecSynthTheme.Amber));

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

        /// <summary>
        /// 2026-12-16: one measure of 3 · Results as a card: its name, then a BEFORE box (left) and a NOW box (right), each with a
        /// large value. A box whose value is missing reads CANNOT VERIFY in the CANNOT VERIFY badge look (Tile's rule);
        /// nowColour = Teal gives the NOW box the PASS look (better than before).
        /// </summary>
        private static Border CompareCard(string title, string bVal, string bUnit, string bFoot, Brush? bColour,
                                          string nVal, string nUnit, string nFoot, Brush? nColour)
        {
            UIElement Half(string head, string value, string unit, string foot, Brush? colour)
            {
                bool unknown = (value == "–" || value == "") && foot.StartsWith("CANNOT VERIFY", StringComparison.Ordinal);
                if (unknown)
                {
                    value = "CANNOT VERIFY"; unit = "";
                    foot = System.Text.RegularExpressions.Regex.Replace(foot, @"^\s*CANNOT VERIFY\s*[:·]?\s*", "");
                    if (foot.Length > 0) foot = char.ToUpperInvariant(foot[0]) + foot[1..];
                }
                var look = SpecSynthTheme.StatusLookFor(colour) ?? (unknown ? SpecSynthTheme.StatusLook("CANNOT VERIFY") : null);
                var sp = new StackPanel();
                // 2026-12-16 (user: "Text is bit too large. keep the same text size as shown in Fine-tune, create tab"): Tile's sizes
                sp.Children.Add(LayerVisuals.Tiny(head, look?.Text ?? SpecSynthTheme.Muted));
                var v = new TextBlock { Margin = new Thickness(0, 3, 0, 2), TextWrapping = TextWrapping.Wrap };
                v.Inlines.Add(new Run(value) { FontFamily = SpecSynthTheme.Display, FontSize = unknown ? 15 : 20, FontWeight = FontWeights.SemiBold, Foreground = look?.Text ?? SpecSynthTheme.Ink });
                if (unit != "") v.Inlines.Add(new Run(" " + unit) { FontSize = 11, Foreground = look?.Text ?? SpecSynthTheme.Muted });
                sp.Children.Add(v);
                sp.Children.Add(new TextBlock { Text = foot, FontSize = 9.5, Foreground = look?.Text ?? SpecSynthTheme.Muted, TextWrapping = TextWrapping.Wrap });
                return new Border
                {
                    Child = sp, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8),
                    Background = look?.Fill ?? SpecSynthTheme.Raised, BorderBrush = look?.Edge ?? SpecSynthTheme.Line, BorderThickness = new Thickness(1)
                };
            }

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement left = Half("BEFORE", bVal, bUnit, bFoot, bColour), right = Half("NOW", nVal, nUnit, nFoot, nColour);
            var arrow = new TextBlock { Text = "→", FontSize = 14, Foreground = SpecSynthTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            Grid.SetColumn(arrow, 1); Grid.SetColumn(right, 2);
            g.Children.Add(left); g.Children.Add(arrow); g.Children.Add(right);

            var sp2 = new StackPanel();
            sp2.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
            sp2.Children.Add(g);
            var card = Panel(sp2);
            card.Margin = new Thickness(0, 0, 0, 10);
            return card;
        }

        /// <summary>Share of U-checked area that passes, and the area-weighted exterior U (same calculations as the Project step).</summary>
        /// <summary>
        /// The reading as it would be if every placed wall of a source type used the newest type created from it this
        /// session (predicted U and thickness). Null when no created type has a source type in this reading.
        /// </summary>
        private ProjectInsightsData? Projected(ProjectInsightsData now)
        {
            var bySource = _createdTypes.Where(c => c.SourceTypeId != null && c.U != null).GroupBy(c => c.SourceTypeId!.Value).ToDictionary(g => g.Key, g => g.Last());
            if (!now.Types.Any(t => bySource.ContainsKey(t.Facts.TypeId))) return null;
            return new ProjectInsightsData
            {
                DocumentTitle = now.DocumentTitle,
                Types = now.Types.Select(t => !bySource.TryGetValue(t.Facts.TypeId, out CreatedType? c) ? t : new InsightType
                {
                    Facts = new ModelWallFacts
                    {
                        TypeName = c.Name, TypeId = t.Facts.TypeId, Function = t.Facts.Function, IsCurtainOrStacked = false, InstanceIds = t.Facts.InstanceIds,
                        ThicknessMm = c.WallMm, UValue = c.U, TldDb = t.Facts.TldDb, TldParameter = t.Facts.TldParameter, FireRating = t.Facts.FireRating
                    },
                    Walls = t.Walls, LayerCount = t.LayerCount, LayersWithLambda = t.LayersWithLambda, LayerProducts = t.LayerProducts
                }).ToList()
            };
        }

        private static (double? PassShare, double? MeanU, bool SafeSide) Snapshot(ProjectInsightsData d, LastQuery? req, bool exteriorOnly = true)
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
            var (u, _, _, safe) = ProjectInsightsCalc.AreaWeightedUSafeSide(exteriorOnly ? d.Types.Where(t => t.Facts.Function == "Exterior") : d.Types);
            return (share, u, safe);
        }
    }
}

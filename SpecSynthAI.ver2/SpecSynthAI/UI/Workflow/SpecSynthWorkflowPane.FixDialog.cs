using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// The Fix dialog (2026-12-09, user: "openable dialogue box … give all important things in pane"). The pane keeps
    /// the overview (1 · Project); fixing one wall opens this window, one step at a time, in the order the methods are used:
    ///   ① Why        the wall, its layers, which rule fails and which layer holds the insulation
    ///   ② Options    Similar walls (the wall placed among the v3.1 catalogue groups / clusters),
    ///                Optimised (both optimiser engines on a Pareto chart), Catalogue search (question, products, web)
    ///   ③ Fine-tune  the chosen option's thickness + Explore live (what-if) + climate
    ///   ④ Create     name + "Create wall type in Revit", then how to use it (select walls, Type Selector)
    /// Modeless: Revit stays usable (pick, orbit the 3D view). Every card is the same code as the in-pane stage 2,
    /// which stays available ("Show it in the pane instead"), so both routes give the same numbers.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private const string TabSimilar = "Similar walls", TabOptimised = "Optimised", TabSearch = "Catalogue search";
        // 2026-12-13 (user: "Remove 'Catalogue search' from '2. Fix a wall', because we want to integrate this feature in
        // the 'Material Importer'" + "add a button 'Compare' and show the information of the selected wall in another pane
        // next to 'optimised' tab"): the tabs are Similar walls · Optimised · Compare. SearchTab() is kept, unused here,
        // for the Material Importer; the catalogue search still runs in the background (the one-page view uses it).
        private const string TabCompare = "Compare";

        private Window? _fixWin;
        private StackPanel? _fixWinBody;
        private ScrollViewer? _fixWinScroll;
        private ContentControl? _fixWinSteps, _fixWinNav;
        private int _fixStep = 1, _fixWinShownStep;
        private string _optTab = TabSimilar;

        private SimilarWallsResult? _similar;
        private string _similarKey = "", _similarMsg = "";
        private bool _similarLoading;

        // ---------------------------------------------------------------- window

        private void OpenFixWindow()
        {
            if (_fixWin != null) { _fixWin.Activate(); return; }
            _fixWinBody = new StackPanel { Margin = new Thickness(16, 6, 16, 16) };
            _fixWinScroll = new ScrollViewer { Content = _fixWinBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _fixWinSteps = new ContentControl { Margin = new Thickness(16, 12, 16, 4) };
            _fixWinNav = new ContentControl { Margin = new Thickness(16, 8, 16, 12) };
            var root = new DockPanel();
            DockPanel.SetDock(_fixWinSteps, Dock.Top); root.Children.Add(_fixWinSteps);
            DockPanel.SetDock(_fixWinNav, Dock.Bottom); root.Children.Add(_fixWinNav);
            root.Children.Add(_fixWinScroll);
            root.LayoutTransform = new ScaleTransform(UiScale, UiScale);   // 2026-12-09: same 10 % as the pane

            var w = new Window
            {
                Title = "SpecSynth.AI · Fix a wall", Width = 590, Height = 860, MinWidth = 460, MinHeight = 500,
                Content = root, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false
            };
            SpecSynthTheme.Apply(w);
            try { new WindowInteropHelper(w).Owner = Process.GetCurrentProcess().MainWindowHandle; } catch { /* stays a normal window */ }
            w.Closed += (_, _) => { _fixWin = null; RefreshStage(Stage.Fix); };
            _fixWin = w;
            _fixStep = 1;
            RenderFixWindow();
            w.Show();
            RefreshStage(Stage.Fix);
        }

        private void GoStep(int step)
        {
            _fixStep = Math.Max(1, Math.Min(4, step));
            if (_fixStep == 3) _expOpen = true;   // the what-if is the point of step 3
            RenderFix();
            if (!_classicMode && _stage == Stage.Fix && _stageViews.TryGetValue(Stage.Fix, out ScrollViewer? sv)) sv.ScrollToTop();
        }

        private void RenderFixWindow()
        {
            if (_fixWin == null || _fixWinBody == null) return;
            try
            {
                double keep = _fixWinShownStep == _fixStep ? _fixWinScroll?.VerticalOffset ?? 0 : 0;
                _fixWinSteps!.Content = FixStepBar();
                _fixWinNav!.Content = FixNav();
                StackPanel body = _fixWinBody;
                body.Children.Clear();

                if (_fixReading || _optPicking)
                {
                    body.Children.Add(Note(_optPicking ? "Click a wall in the model (Esc cancels)." : "Reading the wall from Revit…", SpecSynthTheme.Accent));
                    if (_optPicking) body.Children.Add(BackFromPickButton());   // 2026-12-12 (Stages.cs)
                    return;
                }
                if (_optWall == null)
                {
                    body.Children.Add(SpecSynthTheme.Heading("Fix a", "wall", 19));
                    body.Children.Add(Note("Choose a wall in the pane (1 · Project › Fix this wall), or pick one in a view.", SpecSynthTheme.Muted));
                    var pick = SpecSynthTheme.CreatePrimaryButton("Pick a wall in Revit  ›");
                    pick.HorizontalAlignment = HorizontalAlignment.Stretch;
                    pick.IsEnabled = _event != null;
                    pick.Click += (_, _) => PickWall();
                    body.Children.Add(pick);
                    if (_optMessage != "") body.Children.Add(Note(_optMessage, _optMessageColour));
                    return;
                }

                body.Children.Add(FixHeader());
                AddFixStepCards(body, withRules: true);
                _fixWinShownStep = _fixStep;
                if (keep > 0) _fixWinScroll!.Dispatcher.BeginInvoke(new Action(() => _fixWinScroll.ScrollToVerticalOffset(keep)), System.Windows.Threading.DispatcherPriority.Loaded);
                else _fixWinScroll!.ScrollToTop();
            }
            catch (Exception ex) { PaneLog("RenderFixWindow failed: " + ex); }
        }

        /// <summary>The cards of the current fix step (shared by the pane's stage 2 and the Fix window, so both give the same numbers).</summary>
        private void AddFixStepCards(StackPanel body, bool withRules)
        {
                switch (_fixStep)
                {
                    case 1:
                        if (withRules) body.Children.Add(RulesBar());   // the pane shows the rules once, under its tabs
                        // 2026-12-12 (user): "Why" now sits inside the wall card, under the U-value tile (WallCard(withWhy))
                        body.Children.Add(WallCard(withWhy: true));
                        break;
                    case 2:
                        body.Children.Add(OptionsStep());
                        break;
                    case 3:
                        if (_fixChoice != null) body.Children.Add(PersonaliseCard(_fixChoice, tuneOnly: true));
                        else body.Children.Add(Note("No option chosen yet. Explore below and press “Use this as my option”, or go back to ② Options.", SpecSynthTheme.Muted));
                        body.Children.Add(Section("WHAT-IF · EXPLORE LIVE"));
                        body.Children.Add(ExplorerCard());
                        body.Children.Add(ClimateCard());
                        break;
                    default:
                        body.Children.Add(CreateStep());
                        break;
                }
        }

        /// <param name="inPane">2026-12-12 (user: "actually remove these"): the pane's stage 2 shows no wall-name row
        /// (and no heading); only the "Chosen: …" line. The separate Fix window keeps the row.</param>
        private UIElement FixHeader(bool inPane = false)
        {
            if (inPane)
            {
                var only = new StackPanel();
                if (_fixChoice != null && _fixStep != 4) only.Children.Add(Note("Chosen: " + _fixChoice.Title, SpecSynthTheme.Accent));
                return only;
            }
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var (req, _, _) = CurrentLimits();
            if (_optPick?.TypeFacts is ModelWallFacts f && CheckType(f, req) is WallTypeCheckResult r)
            {
                var p = Status(r.Overall); DockPanel.SetDock(p, Dock.Right); head.Children.Add(p);
            }
            head.Children.Add(new TextBlock { Text = _optWall?.AssemblyName ?? "", Foreground = SpecSynthTheme.Ink, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var sp = new StackPanel();
            sp.Children.Add(head);
            if (_fixChoice != null && _fixStep != 4)
                sp.Children.Add(Note("Chosen: " + _fixChoice.Title, SpecSynthTheme.Accent));
            return sp;
        }

        private UIElement FixStepBar()
        {
            // 2026-12-12 (user: "change 'why' tab to 'your wall'")
            // 2026-12-12 (user: "remove 1, 2, 3, 4 … just keep your wall, options, fine-tune, and create")
            string[] labels = { "Your wall", "Options", "Fine-tune", "Create" };
            return PressTabs(labels, labels[_fixStep - 1], v => GoStep(Array.IndexOf(labels, v) + 1));
        }

        private UIElement FixNav(bool inPane = false)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            var back = SpecSynthTheme.CreateSecondaryButton(_fixStep == 1 ? (inPane ? "‹  Project" : "Close") : "‹  Back");
            back.Click += (_, _) => { if (_fixStep > 1) GoStep(_fixStep - 1); else if (inPane) ShowStage(Stage.Project); else _fixWin?.Close(); };
            g.Children.Add(back);
            string nextText = _fixStep switch
            {
                1 => "Next: see the options  ›",
                2 => _fixChoice == null ? "Next: explore  ›" : "Next: fine-tune  ›",
                3 => "Next: create the wall type  ›",
                _ => inPane ? "See the results  ›" : "See the results in the pane  ›"
            };
            var next = SpecSynthTheme.CreatePrimaryButton(nextText);
            next.Click += (_, _) =>
            {
                if (_fixStep < 4) GoStep(_fixStep + 1);
                else ShowStage(Stage.Results);
            };
            Grid.SetColumn(next, 2);
            g.Children.Add(next);
            return g;
        }

        // ---------------------------------------------------------------- ② options

        /// <summary>Catalogue → Cluster → Optimise → Revit type, the active method lit (so the method is visible).</summary>
        private UIElement MethodStrip(string active)
        {
            var t = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
            string[] steps = { "CATALOGUE", "CLUSTER", "OPTIMISE", "REVIT TYPE" };
            for (int i = 0; i < steps.Length; i++)
            {
                if (i > 0) t.Inlines.Add(new Run("  →  ") { Foreground = SpecSynthTheme.TextEyebrow });
                bool on = steps[i] == active;
                t.Inlines.Add(new Run(steps[i]) { Foreground = on ? SpecSynthTheme.Accent : SpecSynthTheme.Muted, FontWeight = on ? FontWeights.Bold : FontWeights.Normal });
            }
            return t;
        }

        private UIElement OptionsStep()
        {
            var sp = new StackPanel();
            if (_optTab == TabSearch) _optTab = TabSimilar;
            sp.Children.Add(MethodStrip(_optTab == TabSimilar ? "CLUSTER" : _optTab == TabOptimised ? "OPTIMISE" : "COMPARE"));
            sp.Children.Add(PressTabs(new[] { TabSimilar, TabOptimised, TabCompare }, _optTab, v =>
            {
                if (v == TabSimilar && _similar == null && !_similarLoading) { _similarKey = ""; _similarMsg = ""; }   // opening the tab asks again after a failure
                _optTab = v; RenderFix();
            }));
            if (_optTab == TabSimilar) sp.Children.Add(SimilarTab());
            else if (_optTab == TabOptimised) sp.Children.Add(OptimisedTab());
            else sp.Children.Add(CompareTab());
            return sp;
        }

        private (double? MaxU, double? MaxWall) Limits() => (_optHandOff?.MaxUValue, ParseMaxWall());

        private UIElement SimilarTab()
        {
            var sp = new StackPanel();
            // 2026-12-13 (user: "make it to be able to open/close … make the pane look simple and clean"): the explanation
            // folds; closed by default, opens on click.
            sp.Children.Add(LinkText((_similarAboutOpen ? "▾" : "▸") + "  About this graph", () => { _similarAboutOpen = !_similarAboutOpen; RenderOptimise(); },
                SpecSynthTheme.Muted, _similarAboutOpen ? "Hide the explanation" : "Show what the graph shows"));
            if (_similarAboutOpen)
            {
                sp.Children.Add(Note("Where your wall sits among the catalogue walls, and the nearest ones that pass. Uses the v3.1 clustering: real walls in library groups (R), computed walls in clusters (W, PRELIMINARY). " +
                                     "Real walls drawn solid, computed walls faint (every 8th shown). Click a dot to select that wall.", SpecSynthTheme.Muted));
                if (ParseMaxWall() is double mwAbout) sp.Children.Add(Note(MaxWallWhy(mwAbout), SpecSynthTheme.Muted));
                // 2026-12-13 (user: "include the attached under 'about this graph' so that it will not show permanently"):
                // which group the wall sits in, and the no-U note
                if (_similar is SimilarWallsResult ra)
                {
                    sp.Children.Add(GroupLine("Real walls", ra.Real, SpecSynthTheme.Teal));
                    sp.Children.Add(GroupLine("Computed", ra.Computed, SpecSynthTheme.Amber));
                    if (!ra.UsedU) sp.Children.Add(Note("Your wall has no U-value (a layer without λ), so it was compared by thickness only.", SpecSynthTheme.Amber));
                }
            }
            if (_optWall?.TotalThicknessMm is not double t || t <= 0) { sp.Children.Add(Note("CANNOT VERIFY: this wall has no thickness.", SpecSynthTheme.Amber)); return Panel(sp); }
            var (maxU, maxWall) = Limits();
            string key = string.Join("|", t.ToString(CultureInfo.InvariantCulture), _optWallU?.ToString(CultureInfo.InvariantCulture), maxU?.ToString(CultureInfo.InvariantCulture), maxWall?.ToString(CultureInfo.InvariantCulture));
            if (key != _similarKey && !_similarLoading) _ = LoadSimilarAsync(key, t, _optWallU, maxU, maxWall);
            if (_similarLoading) sp.Children.Add(Note("Placing your wall among the catalogue walls…", SpecSynthTheme.Accent));
            if (_similarMsg != "")
            {
                sp.Children.Add(Note(_similarMsg, SpecSynthTheme.Amber));
                sp.Children.Add(LinkText("Try again  ›", RetrySimilar, null, "Ask the AI backend again (e.g. after it was started or restarted)."));
                if (!_backendOk) sp.Children.Add(OfflineCard());   // 2026-12-13: was under Catalogue search
            }
            if (_similar is not SimilarWallsResult r) return Panel(sp);

            // which group the wall sits in: now inside "About this graph" (2026-12-13)

            // the map: catalogue walls by thickness × U, coloured by group; red ◆ = your wall
            bool canPick = r.PointWalls.Any(w => w != null);
            var mapHead = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 2) };
            var enlarge = LinkText("⤢  Enlarge graph", () => OpenSimilarMap(r, t, maxU, maxWall), SpecSynthTheme.Accent,
                canPick ? "Open the graph in a big window; click a dot there to select that wall." : "Open the graph in a big window.");
            DockPanel.SetDock(enlarge, Dock.Right);
            mapHead.Children.Add(enlarge);
            sp.Children.Add(mapHead);
            sp.Children.Add(SimilarChart(r, t, maxU, maxWall, 220, null));
            sp.Children.Add(SimilarLegend(r, _optWallU is double));
            // 2026-12-13 (user: "omit the explanation … there is a legend below the graph already"): the legend says it;
            // only the restart hint stays, as it asks the user to do something
            if (!canPick) sp.Children.Add(Note("Restart the AI backend to make the dots clickable.", SpecSynthTheme.TextEyebrow));

            // 2026-12-13 (user: "let users select a couple of them in the graph and list them up … then click 'Compare'"):
            // the dots clicked on either graph are listed here (the shortlist), with tick boxes and one Compare button
            sp.Children.Add(ShortlistPanel());

            sp.Children.Add(BigSection("SIMILAR REAL WALLS THAT PASS"));
            if (r.Real.Passing.Count == 0) sp.Children.Add(Note("None of the real catalogue walls pass your limits.", SpecSynthTheme.Muted));
            foreach (SimilarWall w in r.Real.Passing.Take(4)) AddSimilar(sp, w, real: true);
            sp.Children.Add(BigSection("SIMILAR COMPUTED WALLS THAT PASS · PRELIMINARY"));
            if (r.Computed.Passing.Count == 0) sp.Children.Add(Note("None of the computed walls pass your limits.", SpecSynthTheme.Muted));
            foreach (SimilarWall w in r.Computed.Passing.Take(3)) AddSimilar(sp, w, real: false);
            sp.Children.Add(Note("A similar wall replaces your whole build-up with that catalogue wall. To keep your wall and add insulation, see Optimised.", SpecSynthTheme.TextEyebrow));
            sp.Children.Add(Note(r.Method, SpecSynthTheme.TextEyebrow));
            return Panel(sp);
        }

        /// <summary>
        /// 2026-12-13 (user: "Create a button to enlarge the graph, so user can select a wall inside the graph as well"):
        /// the similar-walls map, shared by the tab and the enlarged window. A click selects the wall behind the dot,
        /// the same as clicking its row (needs the newer backend, which sends the walls with the points).
        /// </summary>
        private OptimiseChart SimilarChart(SimilarWallsResult r, double t, double? maxU, double? maxWall, double height, Action? afterPick)
        {
            int? sel = null;
            for (int i = 0; i < r.PointWalls.Count; i++)
                if (r.PointWalls[i] is SimilarWall pw && _fixChoice?.Key == "sim:" + pw.Id) { sel = i; break; }
            var chart = new OptimiseChart(height) { XLimitLabel = maxWall is double mw ? MaxWallLabel(mw) : null };
            chart.SetData(r.Points.Select((p, i) => new ChartPoint(i, p.T, p.U, GroupBrush(p.Group), PointTip(r, i))),
                _optWallU is double u ? (t, u) : null, maxWall, maxU, "wall thickness, mm", "U-value, W/m²K", sel, t);
            chart.IsMarked = i => i >= 0 && i < r.PointWalls.Count && r.PointWalls[i] is SimilarWall mk && InShort("sim:" + mk.Id);
            chart.PointClicked += i =>
            {
                if (i < 0 || i >= r.PointWalls.Count || r.PointWalls[i] is not SimilarWall w) return;
                FixChoice c = SimilarChoice(w, w.Group.StartsWith("R", StringComparison.Ordinal));
                _similarPicked = w;
                AddToShort(c, w, w.U, w.ThicknessMm, w.Passes, $"{w.Group} · whole wall" + (w.Manufacturer != "" ? " · " + w.Manufacturer : ""));
                chart.Select(i);
                afterPick?.Invoke();
                RenderOptimise();
            };
            return chart;
        }

        private SimilarWall? _similarPicked;
        private bool _similarAboutOpen;

        private static string PointTip(SimilarWallsResult r, int i)
        {
            var p = r.Points[i];
            string head = i < r.PointWalls.Count && r.PointWalls[i] is SimilarWall w
                ? Pretty(w.Name) + (w.Manufacturer != "" ? " · " + w.Manufacturer : "") + "\n"
                  + (w.Passes == true ? "PASS your limits\n" : w.Passes == false ? "FAIL your limits\n" : "")
                : "";
            return head + $"{p.Group} · {r.Groups.GetValueOrDefault(p.Group, "")}\n{p.T:0} mm · U {p.U:0.###}";
        }

        private static WrapPanel SimilarLegend(SimilarWallsResult r, bool wallHasU)
        {
            var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var g in r.Groups.OrderBy(x => x.Key))
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2), ToolTip = g.Value };
                item.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = GroupBrush(g.Key), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
                item.Children.Add(new TextBlock { Text = g.Key, FontSize = 10, Foreground = SpecSynthTheme.Muted });
                legend.Children.Add(item);
            }
            var zoneItem = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2) };
            zoneItem.Children.Add(OptimiseChart.PassZoneSwatch());
            zoneItem.Children.Add(new TextBlock { Text = " pass zone", FontSize = 10, Foreground = SpecSynthTheme.Muted });
            legend.Children.Add(zoneItem);
            var you = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2) };
            you.Children.Add(new TextBlock { Text = wallHasU ? "◆" : "┆", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = SpecSynthTheme.Red, Margin = new Thickness(0, 0, 4, 0) });
            you.Children.Add(new TextBlock { Text = wallHasU ? "your wall" : "your wall (U unknown: line at its thickness)", FontSize = 10, Foreground = SpecSynthTheme.Red });
            legend.Children.Add(you);
            return legend;
        }

        /// <summary>Label of the dashed max-thickness line. 2026-12-13 (user: "remove 'your rule', and keep max 350mm only"):
        /// the number only; where it comes from (rule / default / typed) stays in the note under the graph (MaxWallWhy).</summary>
        private static string MaxWallLabel(double mw) => $"max {mw:0} mm";

        private string MaxWallSource() =>
            _optMaxWallEdited ? "typed by you" : _optHandOff?.MaxWallThicknessMm is double ? "your rule" : "default";

        private string MaxWallWhy(double mw) => MaxWallSource() switch
        {
            "typed by you" => $"Dashed vertical line: the max wall thickness you typed ({mw:0} mm).",
            "your rule" => $"Dashed vertical line: max wall thickness {mw:0} mm, from your project's rules.",
            _ => $"Dashed vertical line: {mw:0} mm is SpecSynth's default max wall thickness, used because none of your rules sets one. Type another number in the \"max wall\" box above the Optimised graph to change it."
        };

        /// <summary>The similar-walls graph in its own big window; clicking a dot selects that wall and closes the window.</summary>
        private void OpenSimilarMap(SimilarWallsResult r, double t, double? maxU, double? maxWall) =>
            OpenBigChart("Where your wall", "sits", r.PointWalls.Any(w => w != null)
                    ? "Each dot is a catalogue wall (thickness × U-value). Click dots to add them to your shortlist on the right; tick the ones to compare, then press Compare."
                    : "Each dot is a catalogue wall (thickness × U-value). Restart the AI backend to make the dots clickable.",
                () => SimilarChart(r, t, maxU, maxWall, 480, null), SimilarLegend(r, _optWallU is double),
                maxWall is double mw ? MaxWallWhy(mw) : null, "SpecSynth.AI · Similar walls graph", SimilarPickedPanel);

        /// <summary>
        /// 2026-12-13: a graph in its own big window (Similar walls and Optimised). 2026-12-13 (user: "when we select, let
        /// us be able to select 'Click to open' because the information box disappear"): a click no longer closes the
        /// window; the picked item (its row, manufacturer document and Compare button) stays in a panel on the right.
        /// The panel is redrawn whenever the pane is (RenderOptimise → _bigChartRefresh), e.g. when the document arrives.
        /// </summary>
        private void OpenBigChart(string title, string accent, string intro, Func<OptimiseChart> makeChart, UIElement legend, string? footNote, string windowTitle, Func<UIElement> pickedPanel)
        {
            _bigChartWin?.Close();
            var chart = makeChart();
            chart.Height = double.NaN;   // fills the window
            var root = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
            var head = new StackPanel();
            head.Children.Add(SpecSynthTheme.Heading(title, accent, 17));
            head.Children.Add(Note(intro, SpecSynthTheme.Muted));
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);
            var foot = new StackPanel();
            foot.Children.Add(legend);
            if (footNote != null) foot.Children.Add(Note(footNote, SpecSynthTheme.TextEyebrow));
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);
            var side = new ContentControl();
            var sideScroll = new ScrollViewer { Content = side, Width = 330, Margin = new Thickness(12, 0, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(sideScroll, Dock.Right);
            root.Children.Add(sideScroll);
            root.Children.Add(chart);
            root.LayoutTransform = new ScaleTransform(UiScale, UiScale);
            var win = new Window
            {
                Title = windowTitle, Width = 1240, Height = 760, MinWidth = 700, MinHeight = 420,
                Content = root, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false
            };
            SpecSynthTheme.Apply(win);
            try { new WindowInteropHelper(win).Owner = Process.GetCurrentProcess().MainWindowHandle; } catch { /* stays a normal window */ }
            void Refresh() { side.Content = pickedPanel(); chart.InvalidateVisual(); }   // rings follow the shortlist
            _bigChartRefresh = Refresh;
            _bigChartWin = win;
            win.Closed += (_, _) => { if (_bigChartWin == win) { _bigChartWin = null; _bigChartRefresh = null; } };
            Refresh();
            win.Show();
        }

        private Window? _bigChartWin;
        private Action? _bigChartRefresh;

        private UIElement SimilarPickedPanel() => ShortlistPanel(inWindow: true);

        private UIElement OptimisedPickedPanel() => ShortlistPanel(inWindow: true);

        /// <summary>2026-12-13: the "max wall" box, moved here from Catalogue search (Enter runs the optimisers again).</summary>
        private UIElement MaxWallRow()
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(new TextBlock { Text = "max wall ", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            var max = new TextBox
            {
                Text = _optMaxWallText, Width = 52, FontFamily = SpecSynthTheme.Mono, FontSize = 11.5, Background = SpecSynthTheme.BgInput,
                Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Type a number and press Enter to run the optimisers again."
            };
            max.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                _optMaxWallText = max.Text; _optMaxWallEdited = true;
                StartFixRun();
                RenderOptimise();
            };
            row.Children.Add(max);
            row.Children.Add(new TextBlock { Text = " mm  · Enter to run again", Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private static UIElement GroupLine(string track, SimilarTrack t, Brush colour)
        {
            var tb = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            tb.Inlines.Add(new Run(track + ": ") { Foreground = SpecSynthTheme.Muted });
            if (t.Group == "") { tb.Inlines.Add(new Run("CANNOT VERIFY (nothing to compare)") { Foreground = SpecSynthTheme.Amber }); return tb; }
            tb.Inlines.Add(new Run("closest to " + t.Group) { Foreground = colour, FontWeight = FontWeights.SemiBold });
            string label = t.GroupLabel.StartsWith(track + ": ", StringComparison.OrdinalIgnoreCase) ? t.GroupLabel[(track.Length + 2)..] : t.GroupLabel;
            tb.Inlines.Add(new Run($" · {label}") { Foreground = SpecSynthTheme.Ink });
            tb.Inlines.Add(new Run($"  ({t.GroupVotes} of its 15 nearest)") { Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10.5 });
            return tb;
        }

        private static Brush GroupBrush(string code)
        {
            bool computed = code.StartsWith("W", StringComparison.Ordinal);
            int n = int.TryParse(code.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) ? k : 0;
            Color c = ClusterScatter.ColourOf(computed ? 3 + n : n);
            var b = new SolidColorBrush(Color.FromArgb(computed ? (byte)90 : (byte)235, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private UIElement SimilarRow(SimilarWall w, bool real)
        {
            FixChoice c = SimilarChoice(w, real);
            string sub = $"{w.Group} · whole wall" + (w.Manufacturer != "" ? " · " + w.Manufacturer : "");
            return FixRow(c, w.U, w.ThicknessMm, w.Passes, sub);
        }

        /// <summary>The choice behind a similar wall (its row, or its dot on the graph: same key, same result).</summary>
        private static FixChoice SimilarChoice(SimilarWall w, bool real)
        {
            return new FixChoice
            {
                Kind = real ? KindReal : KindComputed, Title = Pretty(w.Name),
                Wall = new AiAssemblyMatch { AssemblyId = w.Id, AssemblyName = w.Name, Manufacturer = w.Manufacturer, UValue = w.U, TotalThicknessMm = w.ThicknessMm, DataStatus = w.Status, AssemblyClass = w.Kind },
                Label = real ? "real catalogue wall · " + w.Status.Replace('_', ' ').ToLowerInvariant() : "computed wall · PRELIMINARY",
                Evidence = $"Catalogue wall {w.Id} '{w.Name}'" + (w.Manufacturer != "" ? $" ({w.Manufacturer})" : "") + $", status {w.Status}; similar to your wall by thickness and U (group {w.Group}).",
                Key = "sim:" + w.Id
            };
        }

        /// <summary>2026-12-12 (user: "enlarge the texts and make it bold … easier to read"): the two list headings of
        /// Similar walls only; the shared Section() style used elsewhere is unchanged.</summary>
        private static TextBlock BigSection(string text) => new()
        {
            Text = text, FontFamily = SpecSynthTheme.Mono, FontSize = 12.5, FontWeight = FontWeights.Bold,
            Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 5)
        };

        /// <summary>A similar-wall row; the selected one gets its manufacturer document box right under it (2026-12-12).</summary>
        private void AddSimilar(StackPanel sp, SimilarWall w, bool real)
        {
            sp.Children.Add(SimilarRow(w, real));
            // the document box shows once: in the shortlist when the wall is there, otherwise under the clicked row
            if (_fixChoice?.Key == "sim:" + w.Id && !InShort("sim:" + w.Id))
            {
                sp.Children.Add(ManufacturerDocBox(w, real));
                sp.Children.Add(AddShortButton(SimilarChoice(w, real), w, w.U, w.ThicknessMm, w.Passes, $"{w.Group} · whole wall" + (w.Manufacturer != "" ? " · " + w.Manufacturer : "")));
            }
        }


        private readonly HashSet<string> _docLookedUp = new();

        /// <summary>
        /// 2026-12-12 (user: "when we click the list, can you provide product information? … information should be pdf or
        /// similar from manufactures"): the manufacturer's own document for the clicked catalogue wall (source_url of
        /// /api/assemblies/{id}), opened in the browser. Computed and rule-template walls have none: CANNOT VERIFY.
        /// </summary>
        private UIElement ManufacturerDocBox(SimilarWall w, bool real)
        {
            var sp = new StackPanel();
            sp.Children.Add(LayerVisuals.Tiny("MANUFACTURER DOCUMENT", SpecSynthTheme.Muted));
            if (!real)
            {
                sp.Children.Add(Note("CANNOT VERIFY: no manufacturer document. This is a computed wall (PRELIMINARY), built by SpecSynth from a wall recipe, not a catalogue product.", SpecSynthTheme.CannotVerify));
                return DocBorder(sp);
            }
            AssemblyDetail? d = Cached(w.Id);
            if (d == null)
            {
                if (_docLookedUp.Add(w.Id))
                {
                    _ = LoadDocAsync(w.Id);
                    sp.Children.Add(Note("Looking up the manufacturer document…", SpecSynthTheme.Accent));
                }
                else
                {
                    sp.Children.Add(Note("CANNOT VERIFY: the document could not be loaded (is the AI backend running?).", SpecSynthTheme.CannotVerify));
                    sp.Children.Add(LinkText("Try again  ›", () => { _docLookedUp.Remove(w.Id); RenderOptimise(); }, null, "Ask the AI backend again."));
                }
                return DocBorder(sp);
            }
            if (!d.HasSource)
            {
                sp.Children.Add(Note("CANNOT VERIFY: no manufacturer document. This wall comes from SpecSynth's own rule templates.", SpecSynthTheme.CannotVerify));
                return DocBorder(sp);
            }
            sp.Children.Add(new TextBlock
            {
                Text = d.SourceTitle != "" ? d.SourceTitle : d.SourceName, Foreground = SpecSynthTheme.Ink, FontSize = 11.5,
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
            });
            sp.Children.Add(new TextBlock
            {
                Text = (d.SourceName != "" ? "Issued by " + d.SourceName + " · " : "") + "catalogue status " + d.DataStatus.Replace('_', ' ').ToLowerInvariant(),
                Foreground = SpecSynthTheme.Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap
            });
            string url = d.SourceUrl;
            bool pdf = url.Split('?', '#')[0].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
            var open = SpecSynthTheme.CreateSecondaryButton(pdf ? "Open manufacturer PDF ↗" : "Open manufacturer document ↗");
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Margin = new Thickness(0, 6, 0, 0);
            open.ToolTip = url;
            open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
            sp.Children.Add(open);
            sp.Children.Add(Note("Opens in your web browser. " + url, SpecSynthTheme.TextEyebrow));
            return DocBorder(sp);
        }

        private static Border DocBorder(UIElement child) => new()
        {
            Child = child, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 8), Margin = new Thickness(12, 2, 0, 4)
        };

        private async Task LoadDocAsync(string id)
        {
            if (await AssemblyDetailClient.GetAsync(id) is AssemblyDetail d) _details[id] = d;
            RenderOptimise();
        }

        private void RetrySimilar()
        {
            if (_similarLoading) return;
            _similar = null; _similarKey = ""; _similarMsg = "";
            RenderFix();
        }

        private async Task LoadSimilarAsync(string key, double t, double? u, double? maxU, double? maxWall)
        {
            _similarLoading = true; _similarMsg = ""; _similarKey = key;
            try { _similar = await SimilarWallsClient.GetAsync(t, u, maxU, maxWall); }
            catch (Exception ex)
            {
                _similar = null;
                _similarMsg = ex is System.Net.Http.HttpRequestException or TaskCanceledException
                    ? "The AI backend is not running, so the catalogue groups can't be shown. Start it with the button below, then press Try again."
                    : "Similar walls not available: " + ex.Message;
                // 2026-12-09: the key is kept (no automatic retry: that re-rendered and asked again in a loop while the
                // backend was off). Opening the tab again, or "Try again", asks the backend again (RetrySimilar).
            }
            finally { _similarLoading = false; RenderFix(); }
        }

        private UIElement OptimisedTab()
        {
            var sp = new StackPanel();
            string goals = string.Join(", ", new[] { _goalU ? "U-value" : null, _goalCarbon ? "carbon" : null, _goalCost ? "cost" : null }.Where(x => x != null));
            // 2026-12-13 (user: "similarly, give this explanation close/open option"): folds like Similar walls
            sp.Children.Add(LinkText((_optAboutOpen ? "▾" : "▸") + "  About these options", () => { _optAboutOpen = !_optAboutOpen; RenderOptimise(); },
                SpecSynthTheme.Muted, _optAboutOpen ? "Hide the explanation" : "Show how these options were found"));
            if (_optAboutOpen)
            {
                sp.Children.Add(Note($"Two optimisers ran on your wall ({(IsAddedLayer(_optLayer) ? "a new insulation layer added, your layers kept" : "one layer changed")}), aiming for: {goals}. " +
                                     "Catalogue engine: real products from the SpecSynth catalogue. Generic engine: NSGA-II multi-objective search over generic materials (PRELIMINARY).", SpecSynthTheme.Muted));
                sp.Children.Add(Note($"Pareto chart: lower-left is better. {_fixCatalogue.Count} real catalogue products, {_fixGeneric.Count} generic options. Click a dot or a row to choose it; a real product shows its manufacturer document.", SpecSynthTheme.Muted));
                if (ParseMaxWall() is double mwAbout) sp.Children.Add(Note(MaxWallWhy(mwAbout), SpecSynthTheme.Muted));
            }
            if (_fixRunning) sp.Children.Add(Note("Optimising… (about 10–30 s)", SpecSynthTheme.Accent));
            if (_fixRunMsg != "") sp.Children.Add(Note(_fixRunMsg, SpecSynthTheme.Amber));

            sp.Children.Add(MaxWallRow());
            var all = OptimisedPoints();
            if (all.Count == 0) { if (!_fixRunning) sp.Children.Add(Note("No optimiser options yet. Check the max wall thickness above, or allow a thicker wall.", SpecSynthTheme.Muted)); return Panel(sp); }

            // 2026-12-13 (user: "give the graph to be enlarge option, as the same as the other graph in the similar walls")
            var mapHead = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 2) };
            var enlarge = LinkText("⤢  Enlarge graph", () => OpenBigChart("Your options", "compared", "Each dot is an option for your wall (wall thickness × U-value). Click dots to add them to your shortlist on the right; tick the ones to compare, then press Compare.",
                () => OptimisedChart(OptimisedPoints(), 480, null), OptimisedLegend(), ParseMaxWall() is double mwb ? MaxWallWhy(mwb) : null, "SpecSynth.AI · Optimised options graph", OptimisedPickedPanel),
                SpecSynthTheme.Accent, "Open the graph in a big window; click a dot there to choose that option.");
            DockPanel.SetDock(enlarge, Dock.Right);
            mapHead.Children.Add(enlarge);
            sp.Children.Add(mapHead);
            sp.Children.Add(OptimisedChart(all, 220, null));
            sp.Children.Add(OptimisedLegend());
            sp.Children.Add(ShortlistPanel());   // 2026-12-13: dots clicked on the graphs, tick + Compare

            // 2026-12-13 (user: "for the list of Best options, make the UI similar to similar walls … when clicking, show the
            // pdf catalogue information"): two lists with the bold headings, the clicked row gets its document box under it
            var rows = FixRows().Where(r => r.C.Key.StartsWith("cat:", StringComparison.Ordinal) || r.C.Key.StartsWith("gen:", StringComparison.Ordinal))
                .OrderBy(r => r.Pass == true ? 0 : r.Pass == null ? 1 : 2).ThenBy(r => r.WallMm ?? double.MaxValue).ToList();
            var real = rows.Where(r => r.C.Key.StartsWith("cat:", StringComparison.Ordinal)).ToList();
            var gen = rows.Where(r => r.C.Key.StartsWith("gen:", StringComparison.Ordinal)).ToList();
            sp.Children.Add(BigSection("REAL CATALOGUE PRODUCTS · PASSING FIRST"));
            if (real.Count == 0) sp.Children.Add(Note("No catalogue product fits your wall.", SpecSynthTheme.Muted));
            foreach (var r in _fixShowAll ? real : real.Take(4)) AddOptimised(sp, r);
            sp.Children.Add(BigSection("GENERIC MATERIALS · PRELIMINARY"));
            if (gen.Count == 0) sp.Children.Add(Note("No generic option fits your wall.", SpecSynthTheme.Muted));
            foreach (var r in _fixShowAll ? gen : gen.Take(3)) AddOptimised(sp, r);
            if (real.Count > 4 || gen.Count > 3)
                sp.Children.Add(LinkText(_fixShowAll ? "Show fewer" : $"Show all {rows.Count}", () => { _fixShowAll = !_fixShowAll; RenderOptimise(); }, SpecSynthTheme.Muted));
            return Panel(sp);
        }

        private bool _optAboutOpen;

        private List<(Option O, bool Cat)> OptimisedPoints() =>
            _fixCatalogue.Select(o => (O: o, Cat: true)).Concat(_fixGeneric.Select(o => (O: o, Cat: false))).ToList();

        /// <summary>The optimised-options chart, shared by the tab and the enlarged window (same keys, same choice).</summary>
        private OptimiseChart OptimisedChart(List<(Option O, bool Cat)> all, double height, Action? afterPick)
        {
            var (maxU, maxWall) = Limits();
            string Key(int i) => all[i].Cat ? "cat:" + all[i].O.Index : "gen:" + all[i].O.Index;
            int? sel = null;
            for (int i = 0; i < all.Count; i++) if (_fixChoice?.Key == Key(i)) sel = i;
            var chart = new OptimiseChart(height) { XLimitLabel = maxWall is double mwl ? MaxWallLabel(mwl) : null };
            chart.SetData(all.Select((x, i) => new ChartPoint(i, x.O.WallMm, x.O.U, x.Cat ? SpecSynthTheme.Teal : SpecSynthTheme.Amber,
                    $"{(x.Cat ? "REAL" : "GENERIC")} · {x.O.Material} {x.O.LayerMm:0} mm\nwall {x.O.WallMm:0} mm · U {x.O.U:0.000}")),
                _optWall?.TotalThicknessMm is double t && _optWallU is double u ? (t, u) : null, maxWall, maxU, "wall thickness, mm", "U-value, W/m²K", sel,
                _optWall?.TotalThicknessMm);
            chart.IsMarked = i => i >= 0 && i < all.Count && InShort(Key(i));
            chart.PointClicked += i =>
            {
                if (i < 0 || i >= all.Count) return;
                var row = FixRows().FirstOrDefault(r => r.C.Key == Key(i));
                if (row.C == null) return;
                AddToShort(row.C, null, row.U, row.WallMm, row.Pass, row.Sub);
                chart.Select(i);
                afterPick?.Invoke();
                RenderOptimise();
            };
            return chart;
        }

        private WrapPanel OptimisedLegend()
        {
            var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            void Item(string mark, string text, Brush b)
            {
                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2) };
                item.Children.Add(new TextBlock { Text = mark, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = b, Margin = new Thickness(0, 0, 4, 0) });
                item.Children.Add(new TextBlock { Text = text, FontSize = 10, Foreground = b == SpecSynthTheme.Red ? b : SpecSynthTheme.Muted });
                legend.Children.Add(item);
            }
            Item("●", "real catalogue product", SpecSynthTheme.Teal);
            Item("●", "generic · PRELIMINARY", SpecSynthTheme.Amber);
            var zoneItem = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 2) };
            zoneItem.Children.Add(OptimiseChart.PassZoneSwatch());
            zoneItem.Children.Add(new TextBlock { Text = " pass zone", FontSize = 10, Foreground = SpecSynthTheme.Muted });
            legend.Children.Add(zoneItem);
            if (_optWallU is double) Item("◆", "your wall", SpecSynthTheme.Red);
            else Item("┆", "your wall (U unknown: line at its thickness)", SpecSynthTheme.Red);
            return legend;
        }

        /// <summary>An optimised-option row; the selected one gets its document box right under it (like Similar walls).</summary>
        private void AddOptimised(StackPanel sp, (FixChoice C, double? U, double? WallMm, bool? Pass, string Sub) r)
        {
            sp.Children.Add(FixRow(r.C, r.U, r.WallMm, r.Pass, r.Sub));
            if (_fixChoice?.Key == r.C.Key && !InShort(r.C.Key))
            {
                sp.Children.Add(ProductDocBox(r.C));
                sp.Children.Add(AddShortButton(r.C, null, r.U, r.WallMm, r.Pass, r.Sub));
            }
        }

        private readonly HashSet<string> _prodLookedUp = new();

        /// <summary>
        /// 2026-12-13: the manufacturer document of the clicked catalogue product (backend /api/product-source/{id}).
        /// Generic options have none: CANNOT VERIFY.
        /// </summary>
        private UIElement ProductDocBox(FixChoice c)
        {
            var sp = new StackPanel();
            sp.Children.Add(LayerVisuals.Tiny("MANUFACTURER DOCUMENT", SpecSynthTheme.Muted));
            if (c.Kind != KindReal || c.ProductId == "")
            {
                sp.Children.Add(Note(c.Kind != KindReal
                    ? "CANNOT VERIFY: no manufacturer document. This is a generic material (PRELIMINARY, illustrative λ), not a catalogue product."
                    : "CANNOT VERIFY: the optimiser did not say which catalogue product this is.", SpecSynthTheme.CannotVerify));
                return DocBorder(sp);
            }
            ProductSource? p = ProductSourceClient.Cached(c.ProductId);
            if (p == null)
            {
                if (_prodLookedUp.Add(c.ProductId))
                {
                    _ = LoadProductDocAsync(c.ProductId);
                    sp.Children.Add(Note("Looking up the manufacturer document…", SpecSynthTheme.Accent));
                }
                else
                {
                    sp.Children.Add(Note("CANNOT VERIFY: the document could not be loaded. The AI backend is off, or is older than this add-in: close its console window (or restart Revit) so it starts again, then Try again.", SpecSynthTheme.CannotVerify));
                    sp.Children.Add(LinkText("Try again  ›", () => { _prodLookedUp.Remove(c.ProductId); RenderOptimise(); }, null, "Ask the AI backend again."));
                }
                return DocBorder(sp);
            }
            var docs = p.Sources.Where(d => !string.IsNullOrWhiteSpace(d.Url)).ToList();
            if (docs.Count == 0)
            {
                sp.Children.Add(Note("CANNOT VERIFY: the catalogue has no document link for this product.", SpecSynthTheme.CannotVerify));
                return DocBorder(sp);
            }
            sp.Children.Add(new TextBlock
            {
                Text = p.ProductName + (p.Manufacturer != "" ? " · " + p.Manufacturer : ""), Foreground = SpecSynthTheme.Muted, FontSize = 10,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });
            foreach (ProductSourceDoc d in docs.Take(3))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = d.Title != "" ? d.Title : d.Id, Foreground = SpecSynthTheme.Ink, FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0)
                });
                sp.Children.Add(new TextBlock
                {
                    Text = (d.IssuedBy != "" ? "Issued by " + d.IssuedBy + " · " : "") + d.Type.Replace('_', ' ') + $" · source of {d.PropertiesCited} catalogue values",
                    Foreground = SpecSynthTheme.Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap
                });
                string url = d.Url;
                bool pdf = url.Split('?', '#')[0].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
                var open = SpecSynthTheme.CreateSecondaryButton(pdf ? "Open manufacturer PDF ↗" : "Open manufacturer document ↗");
                open.HorizontalAlignment = HorizontalAlignment.Left;
                open.Margin = new Thickness(0, 5, 0, 0);
                open.ToolTip = url;
                open.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
                sp.Children.Add(open);
            }
            sp.Children.Add(Note("Opens in your web browser.", SpecSynthTheme.TextEyebrow));
            return DocBorder(sp);
        }

        private async Task LoadProductDocAsync(string productId)
        {
            await ProductSourceClient.GetAsync(productId);
            RenderOptimise();
        }

        // ---------------------------------------------------------------- shortlist + compare (2026-12-13)
        // User: "let users select a couple of them in the graph and list them up on the right side. let users select ones
        // that are listed, and then, click a button 'Compare', instead of immediately sending the information to compare
        // tab" + "under the compare tab, allow to list couple of them, also give enlarge option, so that it could be
        // compared horizontally as well."

        private sealed class ShortItem
        {
            public FixChoice C { get; init; } = null!;
            public SimilarWall? W { get; init; }          // a Similar wall (whole catalogue wall); null = optimiser option
            public double? U { get; init; }
            public double? WallMm { get; init; }
            public bool? Pass { get; init; }
            public string Sub { get; init; } = "";
            public bool Checked { get; set; } = true;
        }

        private readonly List<ShortItem> _shortlist = new();
        private List<ShortItem> _compareList = new();
        private Window? _cmpWin;
        private Action? _cmpWinRefresh;

        private bool InShort(string key) => _shortlist.Any(x => x.C.Key == key);

        /// <summary>Adds (or focuses) an item; it becomes the current choice, so Fine-tune / Create use it as before.</summary>
        private void AddToShort(FixChoice c, SimilarWall? w, double? u, double? wallMm, bool? pass, string sub)
        {
            if (!InShort(c.Key)) _shortlist.Add(new ShortItem { C = c, W = w, U = u, WallMm = wallMm, Pass = pass, Sub = sub });
            _fixChoice = _shortlist.First(x => x.C.Key == c.Key).C;
            _fixApplyMsg = ""; _fixName = DefaultTypeName(_fixChoice);
        }

        /// <summary>A new optimiser run renumbers its options: drop those from the shortlist and the comparison.</summary>
        private void DropOptimiserItems()
        {
            _shortlist.RemoveAll(x => x.W == null);
            _compareList.RemoveAll(x => x.W == null);
        }

        private UIElement AddShortButton(FixChoice c, SimilarWall? w, double? u, double? wallMm, bool? pass, string sub)
        {
            var b = SpecSynthTheme.CreateSecondaryButton("+ Add to compare list");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(12, 4, 0, 8);
            b.Click += (_, _) => { AddToShort(c, w, u, wallMm, pass, sub); RenderOptimise(); };
            return b;
        }

        private UIElement ShortDoc(ShortItem it) =>
            it.W != null ? ManufacturerDocBox(it.W, it.W.Group.StartsWith("R", StringComparison.Ordinal)) : ProductDocBox(it.C);

        /// <summary>
        /// The shortlist: every dot clicked on the graphs (Similar walls and Optimised together), each with a tick box
        /// and ×; the focused one shows its manufacturer document. "Compare (n)" sends the ticked ones to the Compare tab.
        /// </summary>
        private UIElement ShortlistPanel(bool inWindow = false)
        {
            var sp = new StackPanel();
            if (_shortlist.Count == 0)
            {
                // 2026-12-13 (user: "enlarge 'Click dots on the graph to add them here'"): bigger, easier to read
                sp.Children.Add(new TextBlock
                {
                    Text = inWindow
                        ? "Click dots on the graph to add them here. Tick the ones to compare, then press Compare."
                        : "Click dots on the graph (or \"+ Add to compare list\" under a row) to build a shortlist, then compare them.",
                    FontSize = 14, LineHeight = 20, Foreground = SpecSynthTheme.Muted, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 4)
                });
                return sp;
            }
            var head = new DockPanel { LastChildFill = true };
            var clear = LinkText("Clear", () => { _shortlist.Clear(); RenderOptimise(); }, SpecSynthTheme.Muted, "Empty the shortlist");
            clear.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(clear, Dock.Right);
            head.Children.Add(clear);
            head.Children.Add(BigSection($"YOUR SHORTLIST ({_shortlist.Count})"));
            sp.Children.Add(head);

            foreach (ShortItem it in _shortlist.ToList())
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var tick = new CheckBox { IsChecked = it.Checked, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 6, 0), ToolTip = "Tick to include in the comparison" };
                tick.Click += (_, _) => { it.Checked = tick.IsChecked == true; RenderOptimise(); };
                g.Children.Add(tick);
                var row = FixRow(it.C, it.U, it.WallMm, it.Pass, it.Sub);
                Grid.SetColumn(row, 1);
                g.Children.Add(row);
                var x = new TextBlock { Text = "×", FontSize = 15, Foreground = SpecSynthTheme.Muted, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(6, 4, 0, 0), ToolTip = "Remove from the shortlist" };
                x.MouseLeftButtonUp += (_, _) => { _shortlist.Remove(it); RenderOptimise(); };
                Grid.SetColumn(x, 2);
                g.Children.Add(x);
                sp.Children.Add(g);
                if (_fixChoice?.Key == it.C.Key) sp.Children.Add(ShortDoc(it));
            }

            int n = _shortlist.Count(x => x.Checked);
            var cmp = SpecSynthTheme.CreatePrimaryButton(n == 0 ? "Tick at least one to compare" : $"Compare ({n})  ›");
            cmp.IsEnabled = n > 0;
            cmp.HorizontalAlignment = HorizontalAlignment.Left;
            cmp.Margin = new Thickness(0, 8, 0, 4);
            cmp.ToolTip = "Your wall and the ticked options side by side (Compare tab).";
            cmp.Click += (_, _) =>
            {
                _compareList = _shortlist.Where(x => x.Checked).ToList();
                _optTab = TabCompare;
                _bigChartWin?.Close();
                RenderFix();
            };
            sp.Children.Add(cmp);
            return sp;
        }

        /// <summary>One column of the comparison: your wall, or a compared option.</summary>
        private sealed record CmpCol(string Tag, Brush TagBrush, string Title, AssemblyDetail? Section, double? T, double? U,
            QueryCheckStatus? TStatus, QueryCheckStatus? UStatus, string TSource, string USource, string Change, ShortItem? Item);

        private List<CmpCol> CompareColumns()
        {
            var cols = new List<CmpCol>();
            if (_optWall == null) return cols;
            ModelWallFacts mine = _optPick?.TypeFacts ?? new ModelWallFacts
            {
                TypeName = _optWall.AssemblyName, Function = _optWallFunction, ThicknessMm = NowThicknessMm(), UValue = _optWallU
            };
            var (req, _, _) = CurrentLimits();
            List<QueryLimit> limits = req == null ? new() : RequirementBuilder.ForFunction(req, mine.Function).Limits;
            var tLim = limits.Where(l => l.Field is "max_thickness_mm" or "min_thickness_mm").ToList();
            var uLim = limits.Where(l => l.Field == "max_u_value").ToList();
            QueryCheckStatus? St(ModelWallFacts f, List<QueryLimit> l) => l.Count == 0 ? null : QueryCheckRules.Check(f, l).Overall;

            cols.Add(new CmpCol("YOUR WALL", SpecSynthTheme.Red, mine.TypeName, NowDetail(), mine.ThicknessMm ?? NowThicknessMm(), mine.UValue,
                St(mine, tLim), St(mine, uLim), "wall type Width in Revit",
                mine.UValue.HasValue ? "calculated from the Revit layers (EN ISO 6946)" : "no λ for every layer: CANNOT VERIFY", "as it is now", null));

            foreach (ShortItem it in _compareList)
            {
                var f = new ModelWallFacts { TypeName = it.C.Title, Function = mine.Function, ThicknessMm = it.WallMm, UValue = it.U };
                AssemblyDetail? sec;
                string uSrc;
                if (it.C.Wall != null)
                {
                    sec = Cached(it.C.Wall.AssemblyId);
                    if (sec == null && _docLookedUp.Add(it.C.Wall.AssemblyId)) _ = LoadDocAsync(it.C.Wall.AssemblyId);
                    uSrc = "catalogue wall · " + it.C.Label;
                }
                else
                {
                    sec = AfterDetail(it.C);
                    uSrc = (it.C.Kind == KindReal ? "catalogue λ" : "generic λ, PRELIMINARY") + " · calculated EN ISO 6946";
                }
                cols.Add(new CmpCol(it.C.Kind == KindReal ? "REAL" : "COMPUTED", it.C.Kind == KindReal ? SpecSynthTheme.Teal : SpecSynthTheme.Amber,
                    it.C.Title, sec, it.WallMm, it.U, St(f, tLim), St(f, uLim),
                    it.C.Wall != null ? "catalogue total thickness" : "your layers + this layer", uSrc,
                    it.W != null ? "replaces your whole build-up" : it.Sub, it));
            }
            return cols;
        }

        /// <summary>Value + PASS / FAIL / CANNOT VERIFY pill (or "no limit set") + source, like the Assembly compare.</summary>
        private static UIElement ValueCell(string label, double? v, string unit, string fmt, QueryCheckStatus? status, string source)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            sp.Children.Add(LayerVisuals.Tiny(label, SpecSynthTheme.Muted));
            sp.Children.Add(new TextBlock
            {
                Text = v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) + " " + unit : "–", Foreground = SpecSynthTheme.Ink,
                FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = SpecSynthTheme.Mono
            });
            QueryCheckStatus? s = v.HasValue ? status : QueryCheckStatus.CannotVerify;
            if (s is QueryCheckStatus st)
            {
                var pill = SpecSynthTheme.CreateStatusPill(QueryCheckRules.StatusText(st), st == QueryCheckStatus.Pass ? "PASS" : st == QueryCheckStatus.Fail ? "FAIL" : "CV");
                pill.HorizontalAlignment = HorizontalAlignment.Left;
                pill.Margin = new Thickness(0, 3, 0, 0);
                sp.Children.Add(pill);
            }
            else sp.Children.Add(LayerVisuals.Tiny("no limit set", SpecSynthTheme.TextEyebrow));
            sp.Children.Add(new TextBlock { Text = source, Foreground = SpecSynthTheme.Muted, FontSize = 9.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return sp;
        }

        private UIElement ColHeader(CmpCol c)
        {
            var d = new DockPanel { LastChildFill = true };
            if (c.Item is ShortItem it)
            {
                var x = new TextBlock { Text = "×", FontSize = 15, Foreground = SpecSynthTheme.Muted, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Remove from the comparison", Margin = new Thickness(6, 0, 0, 0) };
                x.MouseLeftButtonUp += (_, _) => { _compareList.Remove(it); RenderOptimise(); };
                DockPanel.SetDock(x, Dock.Right);
                d.Children.Add(x);
            }
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            t.Inlines.Add(new Run(c.Tag + "  ") { FontFamily = SpecSynthTheme.Mono, FontSize = 9.5, Foreground = c.TagBrush });
            t.Inlines.Add(new Run(c.Title) { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            d.Children.Add(t);
            return d;
        }

        // 2026-12-13 (user: "highlight recommendation of material, include why its recommend and other important
        // information in short" + "under each box, add 'Fine-tune' button"). The recommendation is a ranking of the
        // compared options, not a check: the checks stay PASS / FAIL / CANNOT VERIFY in the cells.

        private static readonly Brush RecFill = Freeze(new SolidColorBrush(Color.FromArgb(30, 0x2E, 0xC4, 0xB6)));
        private static Brush Freeze(Brush b) { b.Freeze(); return b; }

        private static double? CarbonOf(string sub)
        {
            var m = System.Text.RegularExpressions.Regex.Match(sub ?? "", @"([0-9]+(?:\.[0-9]+)?)\s*kg CO2e/m²");
            return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
        }

        /// <summary>
        /// The option to recommend among the compared ones: it must not FAIL a limit and must have a U-value. Then: both
        /// checks PASS (not CANNOT VERIFY) first, a real catalogue product before a generic one, the thinner wall, the lower U.
        /// Null when no option qualifies (nothing is recommended then).
        /// </summary>
        private static CmpCol? Recommended(List<CmpCol> cols) =>
            cols.Where(c => c.Item != null && c.U.HasValue && c.TStatus != QueryCheckStatus.Fail && c.UStatus != QueryCheckStatus.Fail)
                .OrderBy(c => c.TStatus == QueryCheckStatus.Pass && c.UStatus == QueryCheckStatus.Pass ? 0 : 1)
                .ThenBy(c => c.Item!.C.Kind == KindReal ? 0 : 1)
                .ThenBy(c => c.T ?? double.MaxValue)
                .ThenBy(c => c.U ?? double.MaxValue)
                .FirstOrDefault();

        /// <summary>Short reasons for the recommended option (each one line): limits, evidence, thickness, U, carbon.</summary>
        private List<string> RecommendWhy(CmpCol rec, List<CmpCol> cols)
        {
            var why = new List<string>();
            string F(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
            var (maxU, maxWall) = Limits();
            if (rec.TStatus == QueryCheckStatus.Pass && rec.UStatus == QueryCheckStatus.Pass)
                why.Add("Passes your limits" + (maxU is double mu && rec.U is double u1 ? $": U {F(u1, "0.###")} ≤ {F(mu, "0.###")}" : "")
                        + (maxWall is double mw && rec.T is double t1 ? $", wall {F(t1, "0")} ≤ {F(mw, "0")} mm" : "") + ".");
            else
                why.Add("No limit fails, but one check is CANNOT VERIFY or has no limit set.");
            why.Add(rec.Item!.C.Kind == KindReal
                ? "Real catalogue product: λ from the manufacturer's document" + (rec.Item.C.ProductId != "" || rec.Item.W != null ? " (see below)." : ".")
                : "Generic material (PRELIMINARY): pick a real product before you specify it.");
            var others = cols.Where(c => c.Item != null && c != rec && c.TStatus != QueryCheckStatus.Fail && c.UStatus != QueryCheckStatus.Fail && c.T.HasValue).ToList();
            CmpCol mine = cols[0];
            if (rec.T is double t)
            {
                if (others.Count > 0 && others.Min(c => c.T!.Value) - t >= 1)
                    why.Add($"Thinnest passing option: {F(others.Min(c => c.T!.Value) - t, "0")} mm thinner than the next.");
                else if (mine.T is double tm && t - tm >= 1)
                    why.Add($"Wall grows {F(t - tm, "0")} mm (from {F(tm, "0")} to {F(t, "0")} mm).");
            }
            if (rec.U is double u)
                why.Add(mine.U is double um && um > 0
                    ? $"Heat loss {F((um - u) / um * 100, "0")} % lower than your wall (U {F(um, "0.###")} → {F(u, "0.###")})."
                    : $"U {F(u, "0.###")} W/m²K (your wall's U is not known, so no saving shown).");
            if (CarbonOf(rec.Item.Sub) is double co2) why.Add($"Embodied carbon of the layer about {F(co2, "0.#")} kg CO2e/m² (EPD, A1–A3).");
            return why;
        }

        private static UIElement RecBadge() => new TextBlock
        {
            Text = "★  RECOMMENDED", FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, FontWeight = FontWeights.Bold,
            Foreground = SpecSynthTheme.Teal, Margin = new Thickness(0, 0, 0, 3)
        };

        /// <summary>The "why" box under the recommended option's title.</summary>
        private UIElement RecWhyBox(CmpCol rec, List<CmpCol> cols)
        {
            var sp = new StackPanel();
            sp.Children.Add(LayerVisuals.Tiny("WHY WE RECOMMEND IT", SpecSynthTheme.Teal));
            foreach (string line in RecommendWhy(rec, cols))
                sp.Children.Add(new TextBlock { Text = "• " + line, Foreground = SpecSynthTheme.Ink, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return new Border
            {
                Child = sp, Background = RecFill, BorderBrush = SpecSynthTheme.Teal, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 4, 0, 4)
            };
        }

        /// <summary>"Fine-tune ›" under a compared option: makes it the chosen option and opens ③ Fine-tune.</summary>
        private UIElement FineTuneButton(ShortItem it)
        {
            var b = SpecSynthTheme.CreatePrimaryButton("Fine-tune  ›");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0, 8, 0, 2);
            b.ToolTip = "Use this option and open ③ Fine-tune (thickness, what-if, climate).";
            b.Click += (_, _) =>
            {
                _fixChoice = it.C; _fixApplyMsg = ""; _fixName = DefaultTypeName(it.C);
                if (it.W != null) _similarPicked = it.W;
                _cmpWin?.Close();
                GoStep(3);
                _fixWin?.Activate();
            };
            return b;
        }

        /// <summary>The Compare tab: your wall and the compared options, one card each (stacked); Enlarge shows them side by side.</summary>
        private UIElement CompareTab()
        {
            var sp = new StackPanel();
            var cols = CompareColumns();
            if (_optWall == null || cols.Count < 2)
            {
                sp.Children.Add(Note("Nothing to compare yet. Click dots on the Similar walls or Optimised graph to build a shortlist, tick the ones you want, then press Compare.", SpecSynthTheme.Muted));
                return Panel(sp);
            }
            var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 4) };
            var enlarge = LinkText("⤢  Enlarge: side by side", OpenCompareWindow, SpecSynthTheme.Accent, "Open the comparison in a big window, one column per wall.");
            DockPanel.SetDock(enlarge, Dock.Right);
            head.Children.Add(enlarge);
            head.Children.Add(LayerVisuals.Tiny($"YOUR WALL  vs  {cols.Count - 1} OPTION{(cols.Count > 2 ? "S" : "")}", SpecSynthTheme.Muted));
            sp.Children.Add(head);

            double maxT = cols.Max(c => c.T ?? 0);
            CmpCol? rec = Recommended(cols);
            foreach (CmpCol c in cols)
            {
                var card = new StackPanel();
                if (c == rec) card.Children.Add(RecBadge());
                card.Children.Add(ColHeader(c));
                if (c == rec) card.Children.Add(RecWhyBox(c, cols));
                card.Children.Add(ScaledSection("SECTION", c.Section, c.T ?? 0, maxT));
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var tc = ValueCell("THICKNESS", c.T, "mm", "0.#", c.TStatus, c.TSource);
                var uc = ValueCell("U-VALUE", c.U, "W/m²K", "0.###", c.UStatus, c.USource);
                Grid.SetColumn(uc, 1);
                g.Children.Add(tc); g.Children.Add(uc);
                card.Children.Add(g);
                if (c.Change != "") card.Children.Add(Note("Change: " + c.Change, SpecSynthTheme.Muted));
                if (c.Item is ShortItem it) { card.Children.Add(ShortDoc(it)); card.Children.Add(FineTuneButton(it)); }
                sp.Children.Add(new Border
                {
                    Child = card, BorderBrush = c.Item == null ? SpecSynthTheme.Red : c == rec ? SpecSynthTheme.Teal : SpecSynthTheme.Line,
                    BorderThickness = new Thickness(c == rec ? 2 : 1), Background = c == rec ? RecFill : null,
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 4, 0, 4)
                });
            }
            if (rec == null) sp.Children.Add(Note("No recommendation: every compared option fails a limit or has no U-value.", SpecSynthTheme.Muted));
            sp.Children.Add(Note("Sections drawn to the same scale. Nothing in the model changes here. Press Fine-tune under an option to use it.", SpecSynthTheme.TextEyebrow));
            return Panel(sp);
        }

        /// <summary>The comparison in a big window: one column per wall, the same rows lined up across.</summary>
        private void OpenCompareWindow()
        {
            _cmpWin?.Close();
            var side = new ContentControl();
            var scroll = new ScrollViewer { Content = side, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
            var head = new StackPanel();
            head.Children.Add(SpecSynthTheme.Heading("Side by", "side", 17));
            head.Children.Add(Note("Your wall and the compared options, one column each. Sections to the same scale; values checked against your limits.", SpecSynthTheme.Muted));
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);
            root.Children.Add(scroll);
            root.LayoutTransform = new ScaleTransform(UiScale, UiScale);
            int n = Math.Max(2, CompareColumns().Count);
            var win = new Window
            {
                Title = "SpecSynth.AI · Compare side by side", Width = Math.Min(1500, 80 + n * 300), Height = 820, MinWidth = 600, MinHeight = 420,
                Content = root, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false
            };
            SpecSynthTheme.Apply(win);
            try { new WindowInteropHelper(win).Owner = Process.GetCurrentProcess().MainWindowHandle; } catch { /* stays a normal window */ }
            void Refresh()
            {
                var cols = CompareColumns();
                if (cols.Count < 2) { side.Content = Note("Nothing left to compare.", SpecSynthTheme.Muted); return; }
                var g = new Grid();
                double maxT = cols.Max(c => c.T ?? 0);
                CmpCol? rec = Recommended(cols);
                for (int r = 0; r < 8; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < cols.Count; i++)
                {
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
                    CmpCol c = cols[i];
                    UIElement header = ColHeader(c);
                    if (c == rec) { var hs = new StackPanel(); hs.Children.Add(RecBadge()); hs.Children.Add(header); header = hs; }
                    UIElement[] cells =
                    {
                        header,
                        c == rec ? RecWhyBox(c, cols) : new TextBlock(),
                        ScaledSection("SECTION", c.Section, c.T ?? 0, maxT),
                        ValueCell("THICKNESS", c.T, "mm", "0.#", c.TStatus, c.TSource),
                        ValueCell("U-VALUE", c.U, "W/m²K", "0.###", c.UStatus, c.USource),
                        Note("Change: " + c.Change, SpecSynthTheme.Muted),
                        c.Item is ShortItem it ? ShortDoc(it) : new TextBlock(),
                        c.Item is ShortItem it2 ? FineTuneButton(it2) : new TextBlock()
                    };
                    for (int r = 0; r < cells.Length; r++)
                    {
                        var b = new Border
                        {
                            Child = cells[r], Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(4, 0, 4, 0),
                            Background = c.Item == null ? SpecSynthTheme.PanelFlat : c == rec ? RecFill : Brushes.Transparent,
                            BorderBrush = c.Item == null ? SpecSynthTheme.Red : c == rec ? SpecSynthTheme.Teal : SpecSynthTheme.Line,
                            BorderThickness = c == rec ? new Thickness(2, r == 0 ? 2 : 0, 2, r == cells.Length - 1 ? 2 : 0)
                                                       : new Thickness(1, r == 0 ? 1 : 0, 1, r == cells.Length - 1 ? 1 : 0)
                        };
                        Grid.SetRow(b, r); Grid.SetColumn(b, i);
                        g.Children.Add(b);
                    }
                }
                side.Content = g;
            }
            _cmpWinRefresh = Refresh;
            _cmpWin = win;
            win.Closed += (_, _) => { if (_cmpWin == win) { _cmpWin = null; _cmpWinRefresh = null; } };
            Refresh();
            win.Show();
        }

        /// <summary>Your wall as it is in Revit (without the layer SpecSynth may have added for the optimiser).</summary>
        private AssemblyDetail NowDetail()
        {
            var d = new AssemblyDetail { Name = _optWall?.AssemblyName ?? "", TotalThicknessMm = NowThicknessMm() };
            foreach (BaselineAssemblyLayer l in _optWall?.Layers.Where(l => !IsAddedLayer(l.LayerOrder)) ?? Enumerable.Empty<BaselineAssemblyLayer>())
                d.Layers.Add(new AssemblyLayer { Index = l.LayerOrder, Material = l.MaterialName, ThicknessMm = l.ThicknessMm, LambdaWmK = l.ThermalConductivityWmK });
            return d;
        }

        private double? NowThicknessMm() =>
            _optWall == null ? null : _optWall.Layers.Where(l => !IsAddedLayer(l.LayerOrder)).Sum(l => l.ThicknessMm);

        /// <summary>Your wall with the option's layer in place of (or added as) the layer being improved.</summary>
        private AssemblyDetail AfterDetail(FixChoice c)
        {
            var layers = _optWall?.Layers ?? new List<BaselineAssemblyLayer>();
            var d = new AssemblyDetail { Name = c.Title, TotalThicknessMm = layers.Sum(l => l.LayerOrder == _optLayer ? c.LayerMm : l.ThicknessMm) };
            foreach (BaselineAssemblyLayer l in layers)
            {
                bool swap = l.LayerOrder == _optLayer;
                double t = swap ? c.LayerMm : l.ThicknessMm;
                d.Layers.Add(new AssemblyLayer
                {
                    Index = l.LayerOrder, Material = swap ? c.Material : l.MaterialName, ThicknessMm = t,
                    LambdaWmK = swap ? c.Lambda : l.ThermalConductivityWmK
                });
            }
            return d;
        }

        private UIElement SearchTab()
        {
            var sp = new StackPanel();
            sp.Children.Add(AskCard());
            var rows = FixRows().Where(r => r.C.Key.StartsWith("prod:", StringComparison.Ordinal) || r.C.Key.StartsWith("wall:", StringComparison.Ordinal))
                .OrderBy(r => r.Pass == true ? 0 : r.Pass == null ? 1 : 2).ThenBy(r => r.WallMm ?? double.MaxValue).ToList();
            var list = new StackPanel();
            list.Children.Add(StepTitle("◆", "Catalogue answers", rows.Count > 0));
            if (_fixSearching) list.Children.Add(Note("Searching the catalogue…", SpecSynthTheme.Accent));
            if (rows.Count == 0 && !_fixSearching) list.Children.Add(Note("No catalogue answers yet. Edit the question and Search.", SpecSynthTheme.Muted));
            foreach (var r in rows.Take(10)) list.Children.Add(FixRow(r.C, r.U, r.WallMm, r.Pass, r.Sub));
            list.Children.Add(EvidenceLegend());
            sp.Children.Add(Panel(list));
            sp.Children.Add(WebSearchCard());
            sp.Children.Add(Note("Web products go to review first; they can be applied once they are approved into the catalogue.", SpecSynthTheme.TextEyebrow));
            return sp;
        }

        // ---------------------------------------------------------------- ④ create

        private UIElement CreateStep()
        {
            var sp = new StackPanel();
            if (_fixChoice == null)
            {
                sp.Children.Add(Note("Choose an option in ② Options first (or “Use this as my option” in ③).", SpecSynthTheme.Muted));
                return sp;
            }
            sp.Children.Add(MethodStrip("REVIT TYPE"));
            sp.Children.Add(PersonaliseCard(_fixChoice));
            if (_fixApplyMsg != "") sp.Children.Add(Note(_fixApplyMsg, _fixApplyColour));

            CreatedType? made = _createdTypes.LastOrDefault();
            if (made != null && long.TryParse(_optPick?.WallTypeId, out long src) && made.SourceTypeId == src)
            {
                var use = new StackPanel();
                use.Children.Add(StepTitle("→", "Use it in the model", false));
                List<long> ids = _insightsData?.Types.FirstOrDefault(x => x.Facts.TypeId == src)?.Walls.Select(x => x.Id).ToList()
                                 ?? (long.TryParse(_optPick?.WallId, out long one) ? new List<long> { one } : new List<long>());
                use.Children.Add(LinkText($"1 · Select the {ids.Count} wall(s) of “{_optWall?.AssemblyName}” in Revit", () =>
                {
                    if (_event == null || ids.Count == 0) return;
                    _handler.RequestShow(ids, m => Dispatcher.BeginInvoke(new Action(() => { _fixApplyMsg = m; _fixApplyColour = SpecSynthTheme.Muted; RenderOptimise(); })));
                    _event.Raise();
                }));
                use.Children.Add(Note($"2 · In Properties, open the Type Selector and choose “{made.Name}”.", SpecSynthTheme.Ink));
                use.Children.Add(Note("3 · In the pane, 1 · Project › Check compliance (or 3 · Results › Read the project again): the walls are checked again from Revit.", SpecSynthTheme.Ink));
                use.Children.Add(Note("SpecSynth never swaps walls in this model itself; you decide which walls get the new type.", SpecSynthTheme.TextEyebrow));
                sp.Children.Add(Panel(use));
                if (made.TypeId is long newId) sp.Children.Add(ChangeWallCard(src, newId, made.Name, ids.Count));
            }
            return sp;
        }

        private bool _swapBusy;
        private string _swapMsg = "", _swapOriginal = "";
        private Brush _swapColour = SpecSynthTheme.Muted;

        /// <summary>
        /// 2026-12-12 (user: "add a button 'Change the wall' … keep the original one but create model that has updated
        /// walls so that we can compare the original and updated model"): an updated COPY of the model in which the walls
        /// of this type use the new type (QueryModelCheckEventHandler.RunUpdatedCopy). The original file is not changed.
        /// </summary>
        private UIElement ChangeWallCard(long fromTypeId, long toTypeId, string newName, int wallCount)
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("⇄", "Or: change the walls in an updated copy", false));
            sp.Children.Add(Note($"SpecSynth saves a copy of this model (name + “_SpecSynth_updated”) and, in the copy only, gives the {wallCount} wall(s) of “{_optWall?.AssemblyName}” the type “{newName}”. " +
                                 "The original model file stays as it is, so you can compare both. Revit asks you to confirm first.", SpecSynthTheme.Muted));
            var btn = SpecSynthTheme.CreatePrimaryButton(_swapBusy ? "Waiting for Revit…" : "Change the wall  ›");
            btn.HorizontalAlignment = HorizontalAlignment.Left;
            btn.Margin = new Thickness(0, 6, 0, 0);
            btn.IsEnabled = _event != null && !_swapBusy && wallCount > 0;
            btn.Click += (_, _) =>
            {
                if (_event == null || _swapBusy) return;
                _swapBusy = true; _swapMsg = ""; _swapOriginal = "";
                RenderOptimise();
                _handler.RequestUpdatedCopy(fromTypeId, toTypeId, (ok, msg, original) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    _swapBusy = false; _swapMsg = msg; _swapOriginal = ok ? original : "";
                    _swapColour = ok ? SpecSynthTheme.Teal : msg.StartsWith("Cancelled", StringComparison.Ordinal) ? SpecSynthTheme.Muted : SpecSynthTheme.CannotVerify;
                    RenderOptimise();
                })));
                _event.Raise();
            };
            sp.Children.Add(btn);
            if (_swapMsg != "") sp.Children.Add(Note(_swapMsg, _swapColour));
            if (_swapOriginal != "")
            {
                sp.Children.Add(Note("The updated copy is open in Revit (title ends “_SpecSynth_updated”). With it active, check it again: 1 · Project › Check compliance (or 3 · Results › Read the project again).", SpecSynthTheme.Ink));
                string path = _swapOriginal;
                sp.Children.Add(LinkText("Open the original model too, to compare  ›", () =>
                {
                    if (_event == null) return;
                    _handler.RequestOpenModel(path, m => Dispatcher.BeginInvoke(new Action(() => { _swapMsg = m; _swapColour = SpecSynthTheme.Muted; RenderOptimise(); })));
                    _event.Raise();
                }, null, path));
            }
            return Panel(sp);
        }

        // ---------------------------------------------------------------- pane side

        /// <summary>The pane's stage 2 while the Fix window is open: a pointer, not a second copy of the cards.</summary>
        private bool RenderFixStagePointer(StackPanel body)
        {
            if (_fixWin == null) return false;
            // 2026-12-12 (user: "remove this"): no "Fix a wall" heading in the pane's stage 2 (the separate window keeps its own)
            body.Children.Add(Note(_optWall == null ? "The Fix window is open." : $"“{_optWall.AssemblyName}” is open in the Fix window.", SpecSynthTheme.Ink));
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var front = SpecSynthTheme.CreatePrimaryButton("Bring the Fix window to the front");
            front.Margin = new Thickness(0, 0, 10, 6);
            front.Click += (_, _) => _fixWin?.Activate();
            row.Children.Add(front);
            row.Children.Add(LinkText("Show it in the pane instead", () => _fixWin?.Close(), SpecSynthTheme.Muted));
            body.Children.Add(row);
            FixWallLists(body);   // 2026-12-11: the wall lists moved from stage 1 (Stages.cs)
            body.Children.Add(StageFooter());
            return true;
        }

        /// <summary>Explore live → an option (③): the material and thickness on the slider become the chosen option.</summary>
        private UIElement UseExplorerChoiceButton(ExplorerMaterial mat, EpdInsulation? epd, int order)
        {
            var b = SpecSynthTheme.CreateSecondaryButton("Use this as my option  ›");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0, 8, 0, 0);
            b.Click += (_, _) =>
            {
                bool real = epd != null;
                string name = real ? $"{epd!.ProductName}" + (epd.Manufacturer != "" ? $" ({epd.Manufacturer})" : "") : ShortArchetype(mat.Label);
                var c = new FixChoice
                {
                    Kind = real ? KindReal : KindComputed, Title = $"{_expMm:0} mm {name}", Material = name, Lambda = mat.LambdaWmK, LayerMm = _expMm,
                    Label = real ? "catalogue product with EPD" : "PRELIMINARY · generic type",
                    Evidence = real ? $"Catalogue product {epd!.ProductName} ({epd.ProductId}), λ {mat.LambdaWmK?.ToString("0.###", CultureInfo.InvariantCulture)} W/mK ({epd.LambdaEvidence}); EPD {epd.EpdReference}"
                                    : $"Generic material '{mat.Label}' (illustrative λ {mat.LambdaWmK?.ToString("0.###", CultureInfo.InvariantCulture)} W/mK), U calculated EN ISO 6946. PRELIMINARY.",
                    Key = "exp:" + mat.Id + ":" + order
                };
                _fixChoice = c; _fixApplyMsg = ""; _fixName = DefaultTypeName(c);
                if (_fixWin != null || !_fixOnePage) _fixStep = 3;   // stepped view (pane or window): go to ③
                RenderOptimise();
            };
            return b;
        }
    }
}

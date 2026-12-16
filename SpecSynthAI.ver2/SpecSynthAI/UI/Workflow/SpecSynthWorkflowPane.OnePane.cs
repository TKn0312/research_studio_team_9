using SpecSynthAI.Events;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// One pane, organised (2026-12-09, user: "we need only 1 final pane which has all the features in an organised and
    /// clean manner" / "try to organise the layout and ui"):
    /// - the rules are ONE line under the 1 · 2 · 3 tabs, shared by every stage (was a card repeated on every page);
    ///   "change" opens the full Requirements card at the top of the page on screen;
    /// - one status legend (teal PASS, red FAIL, amber CANNOT VERIFY, grey no rule), the same colours as Show in 3D and
    ///   Colour walls in view;
    /// - long pages are folded into sections the user opens and closes;
    /// - fixing a wall happens inside the pane in four steps (① Why ② Options ③ Fine-tune ④ Create); the separate
    ///   Fix window and the "all on one page" view stay available as links;
    /// - "More tools" starts every ribbon tool from the pane (same commands; the ribbon buttons are unchanged).
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private readonly ContentControl _rulesLine = new() { Margin = new Thickness(14, 2, 14, 2) };
        private readonly HashSet<string> _closedFolds = new() { FoldClimate, FoldTools };
        private bool _fixOnePage;          // the earlier stage 2: every card on one long page
        private string _toolMsg = "";

        private const string FoldModel = "model", FoldFixFirst = "fixfirst", FoldTypes = "types", FoldClimate = "climate", FoldTools = "tools";

        // ---------------------------------------------------------------- rules: one line for all stages

        /// <summary>
        /// 2026-12-11 (user: "move [Building code CTE · zone C2 · Change] to above 1 · Project, 2 · Fix a wall, 3 · Results,
        /// so it will appear always; we do not need it under every tab"): true = the rules box sits once above the tab strip
        /// and the pages no longer add their own copy. false = the earlier layout (a rules box at the top of each page).
        /// </summary>
        private static readonly bool RulesAboveTabs = true;

        /// <summary>false (user, 2026-12-12): no small line under "Project requirement/Building code". true brings it back.</summary>
        private static readonly bool ShowRulesSubLine = false;

        private void PaintRulesLine()
        {
            if (RulesAboveTabs)
            {
                _rulesLine.Visibility = _classicMode ? Visibility.Collapsed : Visibility.Visible;
                _rulesLine.Margin = new Thickness(14, 10, 14, 0);
                if (_classicMode) return;
                Border box = RulesBox();
                box.Margin = new Thickness(0);
                // Open, the full card can be tall: it scrolls inside the box so the tabs and the page stay on screen.
                _rulesLine.Content = !_rulesOpen ? box : new ScrollViewer
                {
                    Content = box, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                };
                return;
            }
            // 2026-12-11 (user): the RULES line under the tabs is removed; the rules box in each page (AddRulesCard)
            // has the summary and the Change / Close toggle. The line is kept here but stays hidden.
            _rulesLine.Visibility = Visibility.Collapsed;
            if (_classicMode || _rulesLine.Visibility == Visibility.Collapsed) return;
            var (limits, problem, summary) = CurrentLimits();
            var t = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            t.Inlines.Add(new Run("RULES  ") { FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = SpecSynthTheme.Muted });
            t.Inlines.Add(new Run(limits == null ? problem : summary) { Foreground = limits == null ? SpecSynthTheme.Amber : SpecSynthTheme.Ink });
            var toggle = LinkText(_rulesOpen ? "close ▴" : "change ▾", ToggleRules, null, "Choose the code or the project rules every stage checks against.");
            toggle.Margin = new Thickness(10, 0, 0, 0);
            toggle.VerticalAlignment = VerticalAlignment.Center;
            var dp = new DockPanel();
            DockPanel.SetDock(toggle, Dock.Right);
            dp.Children.Add(toggle);
            dp.Children.Add(t);
            _rulesLine.Content = new Border
            {
                Child = dp, Background = SpecSynthTheme.PanelFlat, BorderBrush = limits == null ? SpecSynthTheme.Amber : SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 5, 9, 5)
            };
        }

        private void ToggleRules()
        {
            _rulesOpen = !_rulesOpen;
            PaintRulesLine();
            RefreshStage(_stage);
            if (_rulesOpen && _stageViews.TryGetValue(_stage, out ScrollViewer? v)) v.ScrollToTop();
        }

        /// <summary>
        /// The rules box at the top of the page (2026-12-11, user: "Integrate Close in this box, and remove the RULES tab"):
        /// closed, it is one line "Rules: Project requirements · Change ▾"; open, the full Requirements card with "Close ▴"
        /// in the box's own header. The separate RULES line under the 1 · 2 · 3 tabs is hidden (see PaintRulesLine).
        /// </summary>
        private void AddRulesCard(StackPanel body)
        {
            if (RulesAboveTabs && !_classicMode) return;   // shown once above the tabs (PaintRulesLine)
            body.Children.Add(RulesBox());
        }

        private Border RulesBox()
        {
            var (limits, problem, summary) = CurrentLimits();
            var title = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            // 2026-12-11 (user): no "Rules: " in front, the title is just "Project requirements" (or the building code line)
            // 2026-12-11 later (user: "Change the title to be 'Project requirement/Building code'"): fixed title; the rules
            // in use (e.g. "Building code CTE · zone C2", or what is missing) are a small second line under it.
            title.Inlines.Add(new Run("Project requirement/Building code") { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            // 2026-12-11 (user: "Project requirement is repeated twice. remove the smaller one"): the small line is left out
            // when it only says "Project requirements"; it stays for a building code line or a missing-rules warning.
            // 2026-12-12 (user: "just keep 'Project requirement/Building code' only. no other text underneath it"): the small
            // line is off. Missing rules still show as the box's amber border; the full text is in the box's tooltip.
            string sub = limits == null ? problem : summary;
            title.ToolTip = sub;
            if (ShowRulesSubLine && (limits == null || !sub.StartsWith("Project requirement", StringComparison.OrdinalIgnoreCase)))
            {
                title.Inlines.Add(new LineBreak());
                title.Inlines.Add(new Run(sub)
                {
                    FontSize = 10.5, Foreground = limits == null ? SpecSynthTheme.Amber : SpecSynthTheme.Muted
                });
            }
            var toggle = LinkText(_rulesOpen ? "Close  ▴" : "Change  ▾", ToggleRules, null,
                _rulesOpen ? "Close the rules" : "Choose the code or the project rules every stage checks against.");
            toggle.FontSize = 12;
            toggle.FontWeight = FontWeights.SemiBold;
            toggle.Margin = new Thickness(10, 0, 0, 0);
            toggle.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel();
            DockPanel.SetDock(toggle, Dock.Right);
            head.Children.Add(toggle);
            head.Children.Add(title);

            var sp = new StackPanel();
            sp.Children.Add(head);
            if (_rulesOpen)
            {
                var card = RequirementsCard(compact: false, bare: true);
                if (card is FrameworkElement fe) fe.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(card);
            }
            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat,
                BorderBrush = limits == null ? SpecSynthTheme.Amber : SpecSynthTheme.Blue, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, _rulesOpen ? 10 : 7), Margin = new Thickness(0, 4, 0, 10)
            };
        }

        /// <summary>
        /// A box with the same look as the rules box (blue border, title on the left, "Close ▴" / "Open ▾" on the right),
        /// 2026-12-11 for stage 1's "See in the model". The content is shown only while open.
        /// </summary>
        private static Border TitledBox(string title, bool open, Action toggle, UIElement content, string openTip, string closeTip)
        {
            var t = new TextBlock
            {
                Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            };
            var link = LinkText(open ? "Close  ▴" : "Open  ▾", toggle, null, open ? closeTip : openTip);
            link.FontSize = 12;
            link.FontWeight = FontWeights.SemiBold;
            link.Margin = new Thickness(10, 0, 0, 0);
            link.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel();
            DockPanel.SetDock(link, Dock.Right);
            head.Children.Add(link);
            head.Children.Add(t);

            var sp = new StackPanel();
            sp.Children.Add(head);
            if (open)
            {
                if (content is FrameworkElement fe) fe.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(content);
            }
            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, open ? 10 : 7), Margin = new Thickness(0, 4, 0, 10)
            };
        }

        // ---------------------------------------------------------------- one legend

        private static UIElement StatusLegend()
        {
            var wp = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            foreach (var (text, colour) in new[]
                     {
                         ("PASS", SpecSynthTheme.Teal), ("FAIL", SpecSynthTheme.Red), ("CANNOT VERIFY", SpecSynthTheme.CannotVerify),
                         ("no rule", (Brush)new SolidColorBrush(Color.FromRgb(0x9A, 0x9F, 0xAE)))
                     })
            {
                var t = new TextBlock { FontSize = 10, Margin = new Thickness(0, 0, 12, 0) };
                t.Inlines.Add(new Run("●  ") { Foreground = colour });
                t.Inlines.Add(new Run(text) { Foreground = SpecSynthTheme.Muted, FontFamily = SpecSynthTheme.Mono });
                wp.Children.Add(t);
            }
            return wp;
        }

        // ---------------------------------------------------------------- folding sections

        /// <summary>A section title that opens / closes its content (on press, see OnPress). The content is only built when open.</summary>
        private void Fold(StackPanel body, string key, string title, Func<UIElement> content, string? closedHint = null)
        {
            bool open = !_closedFolds.Contains(key);
            var head = new DockPanel { Margin = new Thickness(0, 14, 0, 4), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var arrow = new TextBlock { Text = open ? "▾" : "▸", Foreground = SpecSynthTheme.Muted, FontSize = 11, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(arrow, Dock.Left);
            head.Children.Add(arrow);
            if (!open && closedHint != null)
            {
                var hint = new TextBlock { Text = closedHint, Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(hint, Dock.Right);
                head.Children.Add(hint);
            }
            TextBlock label = Section(title);
            label.Margin = new Thickness(0);
            label.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(label);
            OnPress(head, () =>
            {
                if (!_closedFolds.Remove(key)) _closedFolds.Add(key);
                RefreshStage(_stage);
            });
            body.Children.Add(head);
            if (open) body.Children.Add(content());
        }

        /// <summary>
        /// 2026-12-12 (user: make "Fix exterior walls" / "Wall types · why · fix" look like "See in the model"): the same
        /// open / closed memory as Fold (same key in _closedFolds), drawn as a TitledBox (blue border, "Close ▴" / "Open ▾").
        /// </summary>
        /// <param name="highlight">2026-12-12 (user: "highlight 'exterior' or 'interior' in blue"): this word of the title in blue.</param>
        private void BoxFold(StackPanel body, string key, string title, Func<UIElement> content, string? highlight = null)
        {
            bool open = !_closedFolds.Contains(key);
            Border box = TitledBox(title, open, () =>
            {
                if (!_closedFolds.Remove(key)) _closedFolds.Add(key);
                RefreshStage(_stage);
            }, open ? content() : new StackPanel(), "Open this box", "Close this box");
            if (highlight != null && title.IndexOf(highlight, StringComparison.Ordinal) is int at && at >= 0
                && box.Child is StackPanel sp && sp.Children[0] is DockPanel head)
            {
                TextBlock? t = head.Children.OfType<TextBlock>().FirstOrDefault(x => x.Text == title);
                if (t != null)
                {
                    t.Text = "";
                    t.Inlines.Clear();
                    t.Inlines.Add(new Run(title.Substring(0, at)));
                    t.Inlines.Add(new Run(highlight) { Foreground = SpecSynthTheme.Blue, FontWeight = FontWeights.Bold });
                    t.Inlines.Add(new Run(title.Substring(at + highlight.Length)));
                }
            }
            body.Children.Add(box);
        }

        // ---------------------------------------------------------------- more tools (every ribbon tool, from the pane)

        /// <summary>Start a ribbon button of the SpecSynth.AI tab (same command, same code as clicking it).</summary>
        private void RunRibbonTool(string panel, string button)
        {
            if (_event == null) { _toolMsg = "The ribbon tools only work inside Revit."; RefreshStage(_stage); return; }
            _toolMsg = "";
            _handler.RequestPostCommand(QueryModelCheckEventHandler.RibbonCommandId(panel, button),
                m => Dispatcher.BeginInvoke(new Action(() => { _toolMsg = m; RefreshStage(_stage); })));
            _event.Raise();
        }

        private UIElement ToolLink(string text, string tip, Action act)
        {
            var t = LinkText(text, act, SpecSynthTheme.Accent, tip);
            t.Margin = new Thickness(0, 3, 0, 3);
            t.TextWrapping = TextWrapping.Wrap;
            return t;
        }

        private static TextBlock ToolGroup(string text)
        {
            var t = LayerVisuals.Tiny(text, SpecSynthTheme.Muted);
            t.Margin = new Thickness(0, 8, 0, 2);
            return t;
        }

        private UIElement MoreTools()
        {
            var sp = new StackPanel();
            sp.Children.Add(ToolGroup("CHECK ONE WALL"));
            sp.Children.Add(ToolLink("Inspect element  ›", "Ribbon › Check › Inspect Element: pick a wall, check its insulation product.", () => RunRibbonTool("Check", "InspectElement")));
            sp.Children.Add(ToolLink("Wall performance (U layer by layer)  ›", "Ribbon › Check › Wall Performance: pick a wall.", () => RunRibbonTool("Check", "CalculateWallPerformance")));
            sp.Children.Add(ToolGroup("WHOLE PROJECT"));
            sp.Children.Add(ToolLink("Compliance mode (colour the view, on / off)  ›", "Ribbon › Developer Tools › Compliance Mode.", () => RunRibbonTool("Developer%DeveloperTools", "ToggleComplianceMode")));
            sp.Children.Add(ToolLink("Performance dashboard  ›", "Ribbon › Developer Tools › Performance Dashboard.", () => RunRibbonTool("Developer%DeveloperTools", "PerformanceDashboard")));
            sp.Children.Add(ToolLink("Project requirements form  ›", "Ribbon › Project › Project Requirements (the project's own limits).", () => RunRibbonTool("Project", "ProjectRequirements")));
            sp.Children.Add(ToolLink("Material importer (product library)  ›", "Ribbon › Project › Material Importer.", () => RunRibbonTool("Project", "MaterialImporter")));
            sp.Children.Add(ToolGroup("EXPORT"));
            sp.Children.Add(ToolLink("Thermal schedule (Excel)  ›", "Ribbon › Export › Thermal Schedule.", () => RunRibbonTool("Export", "ExportThermalSchedule")));
            sp.Children.Add(ToolLink("Project walls (JSON)  ›", "Ribbon › Export › Project Walls.", () => RunRibbonTool("Export", "ExportProjectWallAssemblies")));
            sp.Children.Add(ToolGroup("VISUALISE"));
            sp.Children.Add(ToolLink("Companion website  ↗", "The team's Technical Companion in your web browser (view-only).", () => _ = Task.Run(SpecSynthAI.Commands.OpenCompanionWebCommand.OpenAsync)));
            sp.Children.Add(ToolLink("Companion inside Revit  ›", "The same Companion in a Revit panel.", () =>
            {
                if (_event == null) return;
                _handler.RequestOpenPane(CompanionPaneProvider.PaneId);
                _event.Raise();
            }));
            sp.Children.Add(ToolGroup("ADVANCED"));
            sp.Children.Add(ToolLink("Classic 6-step view (ask a question, cluster map, PDF cutsheet, model check)  ›", "The earlier Assistant pages, unchanged.", () => SetClassic(true)));
            sp.Children.Add(AdvancedLink());
            if (_toolMsg != "") sp.Children.Add(Note(_toolMsg, SpecSynthTheme.Amber));
            return Panel(sp);
        }

        // ---------------------------------------------------------------- 2 · fix a wall, step by step in the pane

        /// <summary>Refresh wherever the fix steps are shown: the pane's stage 2 and, if open, the separate Fix window.</summary>
        private void RenderFix()
        {
            RefreshStage(Stage.Fix);
            RenderFixWindow();
        }

        private void RenderFixSteps(StackPanel body)
        {
            // 2026-12-14 (user: "it is difficult to see which tab you are on when scrolling down"): ‹ Back and the
            // Your wall · Options · Fine-tune · Create tabs stay above the scrolling page (_fixSticky, Stages.cs);
            // the cards sit in the box the picked tab runs into.
            // Later the same day (user: "move the back button inside each box of each tab. back button brings back to the
            // previous pane"): ‹ Back is the first thing in the tab's box; from ① it returns to the wall lists, from ② ③ ④ to
            // the step before. Only the tabs stay fixed above the page.
            // 2026-12-15: on ② Options the Similar walls · Optimised · Compare tabs stay fixed too, under the step tabs
            if (_fixStep == 2)
            {
                var top = new StackPanel();
                top.Children.Add(FixStepBar());
                top.Children.Add(new Border { Child = OptionTabs(), Background = SpecSynthTheme.PanelFlat, Padding = new Thickness(8, 6, 8, 4) });
                _fixSticky.Content = top;
            }
            else _fixSticky.Content = FixStepBar();
            _fixSticky.Visibility = Visibility.Visible;
            body.Children.Add(FixHeader(inPane: true));   // empty since 2026-12-14 (no "Chosen: …")
            var cards = new StackPanel();
            // 2026-12-15 (user sketch: "Next button, Back button, make them simple icons, add them in every tab"): ‹ › round
            // icons. ‹ from ① returns to the wall lists (as "‹ Back" did), from ② ③ ④ to the step before; › opens the next
            // step, from ④ the 3 · Results stage. Before: a "‹ Back" pill only.
            cards.Children.Add(BackNextIcons(
                _fixStep <= 1 ? BackToWallLists : () => GoStep(_fixStep - 1),
                _fixStep <= 1 ? "Back to the wall lists" : "Back to the step before",
                _fixStep < 4 ? () => GoStep(_fixStep + 1) : () => ShowStage(Stage.Results),
                _fixStep < 4 ? "Next step" : "See the results (3 · Results)"));
            _optTabsSticky = true;
            try { AddFixStepCards(cards, withRules: false); }
            finally { _optTabsSticky = false; }
            body.Children.Add(FixTabBox(cards));
            // 2026-12-12 (user: "remove the attached" = "‹ Project" / "Next: …" buttons): no Back / Next pair in the pane; the
            // ① ② ③ ④ step tabs and the 1 · 2 · 3 stage tabs move between pages. The separate Fix window keeps FixNav.
            // 2026-12-12 (user: "remove attached"): no "Open in a separate window ↗" / "Show all on one page" links under the
            // steps. OpenFixWindow and the one-page layout (_fixOnePage) stay in the code, unused from here.
        }
    }
}

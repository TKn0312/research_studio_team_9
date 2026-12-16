using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Stage 1 additions (2026-12-09, user requests "see exterior, interior or any specific walls as a group", "highlight
    /// walls which are pass, fail and cannot verify, isolate other elements", "how is the orientation connected"):
    /// - one group switch (All / Exterior / Interior / Selected in Revit) that every number, list and the 3D view follow;
    /// - "Show in 3D": SpecSynth's own 3D view, walls of the group coloured by status, everything else isolated away;
    /// - "Fix first": walls that miss the U limit, split by the way they face, ranked by the heat they lose above the limit.
    /// Read-only for the model (the 3D view's graphics are the only thing changed). Uses the same CheckType / limits
    /// as the wall list, so the numbers agree with it.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private const string GroupAll = "All", GroupExterior = "Exterior", GroupInterior = "Interior", GroupSelected = "Selected in Revit";

        private string _group = GroupAll;
        private HashSet<long> _selectedWalls = new();
        private bool _show3dPass = true, _show3dFail = true, _show3dCv = true, _fixFirstAll;
        private DateTime? _insightsReadAt;
        private int _readToken;
        private DispatcherTimer? _readTimer;

        // ---------------------------------------------------------------- clicks that work in Revit

        /// <summary>
        /// Click on press, not on release: in the Revit dock the mouse-up of text links stopped arriving after a while
        /// (same finding as the 1·2·3 tabs on 2026-12-05). This is why "Read again" looked dead.
        /// </summary>
        private static void OnPress(UIElement el, Action act)
        {
            el.PreviewMouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                el.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { act(); }
                    catch (Exception ex) { PaneLog("click failed: " + ex); }
                }));
            };
        }

        private static TextBlock LinkText(string text, Action act, Brush? colour = null, string? tip = null)
        {
            var t = new TextBlock
            {
                Text = text, Foreground = colour ?? SpecSynthTheme.Accent, FontSize = 11.5, Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 16, 0), ToolTip = tip
            };
            OnPress(t, act);
            return t;
        }

        /// <summary>Same look as <see cref="Segmented"/>, but switches on press (see <see cref="OnPress"/>).</summary>
        /// strong (2026-12-12, user: "hierarchy is high for this tabs"): slightly larger, bold text on every tab. Only the
        /// group switch uses it; the Fix dialog tabs keep the old look.
        private static UIElement PressTabs(string[] options, string current, Action<string> pick, bool strong = false)
        {
            var g = new Grid();
            var outer = new Border
            {
                Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = g, Margin = new Thickness(0, 6, 0, 8)
            };
            for (int i = 0; i < options.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string o = options[i];
                bool on = o == current;
                // 2026-12-15 (user: "make those text bold … minimize the height of the tabs … text size for all the tabs … should be
                // consistent. Use the text size of 'Similar walls', but in bold"): 11 pt bold on every tab ("strong" no longer
                // changes the size), lower padding. Was 11 pt (12.5 strong), bold only when picked or strong, padding 3 / 4.
                var b = new Border
                {
                    Background = on ? SpecSynthTheme.Blue : Brushes.Transparent, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 3), Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = o, FontSize = 11, Foreground = on ? Brushes.White : SpecSynthTheme.Muted, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false }
                };
                if (!on) OnPress(b, () => pick(o));
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            return outer;
        }

        // ---------------------------------------------------------------- read with a time-out

        /// <summary>Called by ReadProject: if Revit has not answered after 30 s, unlock the button and say so.</summary>
        private void StartReadTimeout()
        {
            int token = ++_readToken;
            _readTimer?.Stop();
            _readTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _readTimer.Tick += (_, _) =>
            {
                _readTimer?.Stop();
                if (token != _readToken || !_insightsRunning) return;
                _insightsRunning = false;
                _insightsMessage = "Revit did not answer within 30 s (it may be busy, or a dialog is open). Try again.";
                RenderProject();
            };
            _readTimer.Start();
        }

        private void ReadFinished()
        {
            _readTimer?.Stop();
            _insightsReadAt = DateTime.Now;
        }

        /// <summary>
        /// 2026-12-16 (user, Villa62 copy after "Change the wall": walls with U 0.248 &lt; 0.3 stayed beige; asked "Should the 3D
        /// colours follow the U-value rule only, like 3 · Results?" → "Yes, U-value only"): the colour of a wall type in the 3D
        /// view. Where a max-U rule applies to the type's Function: the status of that rule alone (same check as 3 · Results and
        /// the 1 · Project U bar; safe-side U above the limit stays CANNOT VERIFY). Where none applies (e.g. interior walls): all
        /// rules, as before (CheckType). Other rules (fire, sound, mass, thickness) are still listed per wall type.
        /// </summary>
        private QueryCheckStatus? ColourStatus(ModelWallFacts f, LastQuery? req)
        {
            if (req == null) return null;
            List<QueryLimit> u = RequirementBuilder.ForFunction(req, f.Function).Limits.Where(l => l.Field == "max_u_value").ToList();
            return u.Count > 0 ? QueryCheckRules.Check(f, u).Overall : CheckType(f, req)?.Overall;
        }

        // ---------------------------------------------------------------- groups

        /// <summary>The project reading cut down to the current group (types keep only their walls in the group).</summary>
        private ProjectInsightsData GroupData(ProjectInsightsData d)
        {
            if (_group == GroupAll) return d;
            var types = new List<InsightType>();
            foreach (InsightType t in d.Types)
            {
                List<InsightWall> walls = _group switch
                {
                    GroupExterior => t.Facts.Function == "Exterior" ? t.Walls : new List<InsightWall>(),
                    GroupInterior => t.Facts.Function == "Interior" ? t.Walls : new List<InsightWall>(),
                    _ => t.Walls.Where(w => _selectedWalls.Contains(w.Id) || w.AttachedIds.Any(_selectedWalls.Contains)).ToList()   // a selected finish wall picks its core wall
                };
                if (walls.Count == 0) continue;
                types.Add(new InsightType { Facts = t.Facts, Walls = walls, LayerCount = t.LayerCount, LayersWithLambda = t.LayersWithLambda, LayerProducts = t.LayerProducts });
            }
            return new ProjectInsightsData { DocumentTitle = d.DocumentTitle, Types = types };
        }

        private UIElement GroupSwitch()
        {
            var sp = new StackPanel();
            sp.Children.Add(PressTabs(new[] { GroupAll, GroupExterior, GroupInterior, GroupSelected }, _group, PickGroup, strong: true));
            if (_group == GroupSelected)
                sp.Children.Add(LinkText($"Use the walls selected in Revit now ({_selectedWalls.Count} in the group)", ReadSelectionIntoGroup));
            return sp;
        }

        private void PickGroup(string g)
        {
            _group = g;
            _projectStageMsg = "";   // an older line must not stay and then vanish (box moves) (2026-12-12)
            if (g == GroupSelected) { ReadSelectionIntoGroup(showAfter: true); return; }
            RenderProject();
            ShowGroupIn3D();
        }

        /// <summary>
        /// 2026-12-11, user: "we do not want to click Show in 3D each time". Picking All / Exterior / Interior / Selected
        /// updates the 3D view at once. It uses the last reading (fast); with no reading yet it reads first.
        /// The Show in 3D button stays: it reads the model again, then shows.
        /// </summary>
        private void ShowGroupIn3D()
        {
            if (_event == null || _insightsRunning) return;
            var (req, _, _) = CurrentLimits();
            if (req == null) return;
            // 2026-12-11 (user: "this model should be shown in the 'SpecSynth - Compliance 3D', under All"): All now goes
            // through Show3D like the other groups, but with the whole model visible. ColourAllInActiveView ({3D} view) is kept, unused.
            if (_insightsData == null) { ReadThenShow3D(); return; }
            Show3D(GroupData(_insightsData), req);
        }

        /// <summary>
        /// 2026-12-11, user: "when All is selected, show the model in active view, the same as 'Or colour the walls in the
        /// active view instead'". All therefore no longer opens the isolated compliance 3D view: it first ends that view's
        /// isolate and colours (the same as Show all, so it never stays half-isolated if it is the active view), then runs
        /// ColourWallsInView on whatever view is active. Exterior / Interior / Selected still use the compliance 3D view.
        /// </summary>
        private void ColourAllInActiveView()
        {
            if (_event == null) return;
            // 2026-12-11 (user, screenshot of the {3D} view): All opens Revit's own {3D} view and colours the walls there
            _handler.RequestClear3D(_ => Dispatcher.BeginInvoke(new Action(() => ColourWallsInView(inDefault3D: true))));
            _event.Raise();
        }

        private void ReadSelectionIntoGroup() => ReadSelectionIntoGroup(false);

        private void ReadSelectionIntoGroup(bool showAfter)
        {
            if (_event == null) { RenderProject(); return; }
            // 2026-12-12: from the group tab (showAfter) it stays quiet — no "Reading…" / "N selected wall(s)…" line that
            // makes the box jump; only a problem (e.g. nothing selected) is shown. The other route keeps its messages.
            _projectStageMsg = showAfter ? "" : "Reading the walls selected in Revit…";
            RenderProject();
            _handler.RequestReadSelection((ids, msg) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ids.Count > 0) _selectedWalls = ids.ToHashSet();
                _projectStageMsg = msg != "" ? msg : showAfter ? "" : $"{ids.Count} selected wall(s) are now the group.";
                RenderProject();
                if (showAfter && _selectedWalls.Count > 0 && _group == GroupSelected) ShowGroupIn3D();
            })));
            _event.Raise();
        }

        /// <summary>Text for "WALLS" etc.: which group the numbers below are for.</summary>
        private string GroupWord() => _group == GroupAll ? "all walls" : _group == GroupSelected ? "selected walls" : _group.ToLowerInvariant() + " walls";

        // ---------------------------------------------------------------- show in 3D

        /// <summary>
        /// First line of the "See in the model" box (2026-12-11, user: Show in 3D first, "last read" next to it):
        /// [Show in 3D ›]  last read 18:59  ·  Show everything again.
        /// Option A: Show in 3D reads the model first, so the colours always match the model as it is now.
        /// </summary>
        /// 2026-12-11 (user): button renamed "Check compliance", "last read" moved under it, the link renamed "Show all".
        /// Grid: row 0 = [Check compliance ›]  Show all, row 1 = last read 18:59 (under the button).
        private UIElement Show3DRow(LastQuery? req)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // 2026-12-11 (user): Apple-style pills: filled blue "Check compliance", outline "Show all"
            var show = SpecSynthTheme.CreatePillButton(_insightsRunning ? "Reading the walls…" : "Check compliance", filled: true);
            show.Margin = new Thickness(0, 0, 10, 0);
            show.IsEnabled = _event != null && req != null && !_insightsRunning;
            show.ToolTip = req == null ? "Choose the rules first: the colours come from the check."
                                       : "Reads the walls again, then opens the coloured 3D view";
            show.Click += (_, _) => ReadThenShow3D();
            row.Children.Add(show);
            if (_insightsReadAt is DateTime at && !_insightsRunning)
            {
                var read = new TextBlock
                {
                    Text = $"last read {at:HH:mm}", Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10.5,
                    Margin = new Thickness(2, 3, 0, 0)
                };
                Grid.SetRow(read, 1);
                row.Children.Add(read);
            }
            var clear = SpecSynthTheme.CreatePillButton("Show all", filled: false);
            clear.ToolTip = "Ends the 3D view's isolate and colours";
            clear.Click += (_, _) => Clear3D();
            clear.HorizontalAlignment = HorizontalAlignment.Left;
            clear.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(clear, 1);
            row.Children.Add(clear);
            return row;
        }

        /// <summary>What Show in 3D does (under the PASS / FAIL / CANNOT VERIFY boxes, which choose its walls).</summary>
        private UIElement Show3DNote(LastQuery? req) => Note(req == null
            ? "Choose the rules above first: the colours come from the check."
            : $"Check compliance opens the view '{SpecSynthAI.Events.QueryModelCheckEventHandler.Compliance3DViewName}'. The {(_group == GroupAll ? "walls" : GroupWord())} " +
              "of the coloured boxes above (click a box to leave it out) are in colour: teal PASS, red FAIL, amber CANNOT VERIFY, grey no rule (only when all three are in). " +
              (SpecSynthAI.Events.QueryModelCheckEventHandler.ShowOtherWallsGrey
                  ? "All other walls stay as light see-through grey; everything that is not a wall is hidden. "
                  : "Everything else is hidden, so you see only these walls. ") +
              (_group is GroupExterior or GroupInterior ? "Exterior / Interior come from each wall type's Function in Revit (Type Properties). " : "") +
              "Picking All / Exterior / Interior / Selected updates the 3D view at once. Check compliance reads the walls again first, so the colours and the numbers in this pane match the model as it is now. Only that view changes; the model does not.",
            SpecSynthTheme.Muted);

        /// <summary>
        /// Stage 1's U-value bar (2026-12-11, user: the PASS / FAIL / CANNOT VERIFY ticks and legend were redundant): the bar and
        /// one row of filled boxes, white bold text. The boxes are also the choice for Show in 3D: click one to leave it out
        /// (it fades) or bring it back. The classic Project step keeps <see cref="StatusBar"/>.
        /// </summary>
        private UIElement StageStatusBar(Dictionary<QueryCheckStatus, double> by)
        {
            double sum = by.Values.Sum();
            var sp = new StackPanel();
            var parts = new (QueryCheckStatus S, Brush B, string L, bool On, Action<bool> Set)[]
            {
                (QueryCheckStatus.Pass, SpecSynthTheme.Teal, "PASS", _show3dPass, v => _show3dPass = v),
                (QueryCheckStatus.Fail, SpecSynthTheme.Red, "FAIL", _show3dFail, v => _show3dFail = v),
                (QueryCheckStatus.CannotVerify, SpecSynthTheme.CannotVerify, "CANNOT VERIFY", _show3dCv, v => _show3dCv = v)
            };
            var g = new Grid { Height = 12, Margin = new Thickness(0, 2, 0, 6) };
            int col = 0;
            foreach (var p in parts)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, by[p.S]), GridUnitType.Star) });
                var b = new Border { Background = p.B, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 1, 0) };
                Grid.SetColumn(b, col++);
                g.Children.Add(b);
            }
            sp.Children.Add(g);

            var boxes = new WrapPanel();
            foreach (var p in parts)
            {
                bool on = p.On;
                Action<bool> set = p.Set;
                var box = new Border
                {
                    // in Show in 3D: filled, white bold text; left out: outline only, text in the colour
                    Background = on ? p.B : Brushes.Transparent, BorderBrush = p.B, BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(5), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 6, 4), Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = $"{p.L} {by[p.S]:0} m² · {(sum > 0 ? by[p.S] / sum * 100 : 0):0}%", FontSize = 11, FontWeight = FontWeights.Normal,   // 2026-12-12 (user): regular, lower hierarchy than the group tabs
                        Foreground = on ? Brushes.White : p.B, IsHitTestVisible = false
                    },
                    ToolTip = on ? "In the 3D view. Click to leave these walls out." : "Left out of the 3D view. Click to bring these walls back."
                };
                OnPress(box, () => { set(!on); RenderProject(); });
                boxes.Children.Add(box);
            }
            sp.Children.Add(boxes);
            return sp;
        }

        private UIElement Toggle(string text, Brush colour, bool on, Action<bool> set)
        {
            var b = new Border
            {
                BorderBrush = colour, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Background = on ? colour : Brushes.Transparent, Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                Child = new TextBlock { Text = (on ? "✓ " : "") + text, FontSize = 10.5, Foreground = on ? Brushes.White : colour, FontWeight = FontWeights.SemiBold, IsHitTestVisible = false },
                ToolTip = on ? "Shown in 3D. Click to leave out." : "Left out of the 3D view. Click to show."
            };
            OnPress(b, () => { set(!on); RenderProject(); });
            return b;
        }

        /// <summary>Read the model again, then open the 3D view from that fresh reading (group and ticks as on screen).</summary>
        private void ReadThenShow3D()
        {
            if (_event == null || _insightsRunning) return;
            ReadProject(() =>
            {
                var (req, _, _) = CurrentLimits();
                if (_insightsData != null) Show3D(GroupData(_insightsData), req);
            });
        }

        private void Show3D(ProjectInsightsData g, LastQuery? req)
        {
            if (_event == null || req == null) return;
            _shownRow = "";   // 2026-12-12: the whole group is shown again, no single row
            var map = new Dictionary<long, QueryCheckStatus?>();
            foreach (InsightType t in g.Types)
            {
                QueryCheckStatus? s = ColourStatus(t.Facts, req);   // 2026-12-16: by the U-value rule, as 3 · Results
                bool keep = s switch
                {
                    QueryCheckStatus.Pass => _show3dPass,
                    QueryCheckStatus.Fail => _show3dFail,
                    QueryCheckStatus.CannotVerify => _show3dCv,
                    _ => _show3dPass && _show3dFail && _show3dCv   // no rule: only when everything is shown
                };
                if (!keep) continue;
                foreach (InsightWall w in t.Walls)
                {
                    map[w.Id] = s;
                    foreach (long a in w.AttachedIds) map[a] = s;   // 2026-12-14: its finish walls in the same colour
                }
            }
            if (map.Count == 0) { _projectStageMsg = "No walls match these ticks in this group."; RenderProject(); return; }
            // 2026-12-12 (user, screen recording: "do not show 'opening 3D view' and stabilise it"): no "Opening the 3D view…"
            // line and no extra redraw before / after, so the box does not jump. Only a problem message is shown.
            _handler.RequestShow3D(map, m => Dispatcher.BeginInvoke(new Action(() =>
            {
                string shown = QuietIfDone(m);
                if (shown == _projectStageMsg) return;
                _projectStageMsg = shown;
                RenderProject();
            })), wholeModel: _group == GroupAll);
            _event.Raise();
        }

        /// <summary>
        /// 2026-12-11 (user: "remove this" for "263 wall(s) in colour: 0 PASS · 12 FAIL · … Only this view's graphics changed."):
        /// the success line after showing / colouring is not shown (the boxes above already give the numbers). Problems
        /// (no project, no walls in view, "failed", heatmap already shown) still are.
        /// </summary>
        private static string QuietIfDone(string m) =>
            m.Contains("Only this view's graphics changed.", StringComparison.Ordinal) || m.StartsWith("Coloured ", StringComparison.Ordinal)
                ? "" : m;

        /// <summary>
        /// 2026-12-12 (user: "can you just show red walls? … if i click 'show in model' for 3, I cannot tell which wall is
        /// shown"): a wall row's "Show in model" in stage 2 now opens 'SpecSynth - Compliance 3D' with ONLY that row's walls,
        /// in the row's status colour (red FAIL, teal PASS, beige CANNOT VERIFY), isolated and zoomed to. Same Show3D as
        /// Check compliance (only that view's graphics change; Show all / the sunglasses icon end it). Was: select + zoom
        /// (RequestShow) in the active view, where the selected walls were hard to tell apart.
        /// </summary>
        /// Later the same day (user: "it extracts the wall and i cannot see the whole building … show exterior walls and
        /// highlight the wall instead"): the whole group chosen in 1 · Project stays in the view (All = whole model), the
        /// row's walls in their status colour, the other walls of the group light see-through grey (RequestShow3DFocus).
        /// The row is remembered (_shownRow) and drawn highlighted in the list (user: "highlight the box on the right").
        private void ShowRowWalls(IEnumerable<long> wallIds, QueryCheckStatus? status, string rowKey = "")
        {
            if (_event == null) return;
            var focus = wallIds.ToList();
            if (focus.Count == 0) return;
            var map = new Dictionary<long, QueryCheckStatus?>();
            if (_insightsData != null)
            {
                // 2026-12-14: finish walls go with their core wall (grey context, or in colour when the core is shown)
                var core = focus.ToHashSet();
                foreach (InsightType t in GroupData(_insightsData).Types)
                    foreach (InsightWall w in t.Walls)
                    {
                        map[w.Id] = null;
                        foreach (long a in w.AttachedIds) { map[a] = null; if (core.Contains(w.Id)) focus.Add(a); }
                    }
            }
            foreach (long id in focus) map[id] = status;
            _shownRow = rowKey;
            RefreshStage(_stage);
            _handler.RequestShow3DFocus(map, focus, m => Dispatcher.BeginInvoke(new Action(() =>
                FixListSaid(QuietIfDone(m)))),   // 2026-12-12 (user): no success line, only problems
                wholeModel: _group == GroupAll);
            _event.Raise();
        }

        /// <summary>The wall row whose walls "Show in model" showed last (drawn with a blue edge); "" = none.</summary>
        private string _shownRow = "";

        /// <summary>Border for a wall row: blue and thicker while it is the row shown in the model.</summary>
        private void MarkShownRow(Border row, string rowKey)
        {
            if (rowKey == "" || rowKey != _shownRow) return;
            row.BorderBrush = SpecSynthTheme.Blue;
            row.BorderThickness = new Thickness(2.5);
            row.Background = new SolidColorBrush(Color.FromArgb(0x26, 0x43, 0x61, 0xEE));   // brand blue, light
        }

        private void Clear3D()
        {
            if (_event == null) return;
            _shownRow = "";   // 2026-12-12: Show all ends the row highlight too
            _handler.RequestClear3D(m => Dispatcher.BeginInvoke(new Action(() => { _projectStageMsg = m; RenderProject(); })));
            _event.Raise();
        }

        // ---------------------------------------------------------------- fix first (orientation + heat loss)

        private sealed record FixFirstRow(InsightType Type, string Compass, double? AzimuthDeg, List<long> WallIds, double AreaM2,
                                          QueryCheckStatus Status, double? U, double? MaxU, double? ExcessWK);

        /// <summary>The lowest U limit that applies to this wall's Function, or null.</summary>
        private static double? MaxU(LastQuery req, string function) =>
            RequirementBuilder.ForFunction(req, function).Limits
                .Where(l => l.Field == "max_u_value" && l.Number != null).Select(l => l.Number).Min();

        /// <summary>
        /// FAIL and CANNOT VERIFY wall types, split by the direction their outside face looks, ranked by
        /// (U − limit) × area = the extra heat (W/K) these walls lose compared with walls that just meet the limit.
        /// CANNOT VERIFY rows (no U) come after, largest area first.
        /// </summary>
        private List<FixFirstRow> FixFirstRows(ProjectInsightsData g, LastQuery req)
        {
            var rows = new List<FixFirstRow>();
            foreach (InsightType t in g.Types)
            {
                if (t.Facts.IsCurtainOrStacked) continue;
                QueryCheckStatus? s = CheckType(t.Facts, req)?.Overall;
                if (s is not (QueryCheckStatus.Fail or QueryCheckStatus.CannotVerify)) continue;
                double? max = MaxU(req, t.Facts.Function);
                foreach (var face in t.Walls.GroupBy(w => w.AzimuthDeg == null ? "" : w.Compass))
                {
                    double area = face.Sum(w => w.AreaM2 ?? 0);
                    double? excess = t.Facts.UValue is double u && max is double m && u > m ? (u - m) * area : null;
                    double? az = face.Select(w => w.AzimuthDeg).FirstOrDefault(a => a != null);
                    rows.Add(new FixFirstRow(t, face.Key, az, face.Select(w => w.Id).ToList(), area, s.Value, t.Facts.UValue, max, excess));
                }
            }
            return rows.OrderBy(r => r.ExcessWK == null ? 1 : 0).ThenByDescending(r => r.ExcessWK ?? 0).ThenByDescending(r => r.AreaM2).ToList();
        }

        private UIElement FixFirstCard(ProjectInsightsData g, LastQuery? req)
        {
            var sp = new StackPanel();
            if (req == null) { sp.Children.Add(Note("Choose the rules above to rank the walls.", SpecSynthTheme.Muted)); return sp; }
            List<FixFirstRow> rows = FixFirstRows(g, req);
            if (rows.Count == 0) { sp.Children.Add(Note($"Nothing to fix: no FAIL or CANNOT VERIFY in {GroupWord()}.", SpecSynthTheme.Teal)); return sp; }

            int shown = _fixFirstAll ? rows.Count : Math.Min(5, rows.Count);
            for (int i = 0; i < shown; i++) sp.Children.Add(FixFirstRowView(i + 1, rows[i]));
            if (rows.Count > 5)
            {
                // 2026-12-12 (user: make "Show the top 5" "more visible … that it is a button"): outline pill button, was a grey link
                var more = SpecSynthTheme.CreatePillButton(_fixFirstAll ? "Show the top 5 only  ▴" : $"Show all {rows.Count}  ▾", filled: false);
                more.FontSize = 11.5;
                more.FontWeight = FontWeights.SemiBold;
                more.Padding = new Thickness(14, 4, 14, 4);
                more.Margin = new Thickness(0, 4, 0, 4);
                more.HorizontalAlignment = HorizontalAlignment.Left;
                more.Click += (_, _) => { _fixFirstAll = !_fixFirstAll; RefreshStage(_stage); };
                sp.Children.Add(more);
            }
            // 2026-12-12 (user: "omit the attached text"): only the ranking rule stays; the lines about the split by facing,
            // the weather file / kWh formula and "Simplified estimate, not an energy simulation" are no longer shown here
            sp.Children.Add(Note("Ranked by the extra heat lost above the limit: (U − limit) × area, in W/K.", SpecSynthTheme.Muted));
            return sp;
        }

        private UIElement FixFirstRowView(int n, FixFirstRow r)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            var pill = Status(r.Status); DockPanel.SetDock(pill, Dock.Right); head.Children.Add(pill);
            string face = r.Compass == "" ? "facing ?" : $"faces {r.Compass}";
            head.Children.Add(new TextBlock
            {
                Text = $"{n}  {r.Type.Facts.TypeName}", Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = r.Type.Facts.TypeName
            });
            sp.Children.Add(head);

            string what;
            if (r.ExcessWK is double ex && r.U is double u && r.MaxU is double m)
            {
                what = $"U {u.ToString("0.###", CultureInfo.InvariantCulture)} > {m.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K  →  +{ex:0} W/K above the limit";
                if (_epw != null) what += $" (≈ {ex * _epwHdd * 24 / 1000:0} kWh/yr)";
            }
            else if (r.Status == QueryCheckStatus.Fail && r.U == null && r.Type.Facts.UValueUpperBound is double ubf && r.MaxU is double mf && ubf > mf)
                what = $"U ≤ {ubf.ToString("0.###", CultureInfo.InvariantCulture)} > {mf.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K (safe side: layers without λ counted as 0; the real value may be lower)";   // 2026-12-16
            else if (r.Status == QueryCheckStatus.CannotVerify) what = "CANNOT VERIFY: " + (r.U == null ? "no U-value (layers without λ)" : "a rule cannot be checked");
            else what = "FAIL on a rule other than U (see the wall list below)";
            string sun = _epw != null && r.AzimuthDeg is double az ? $" · sun {ClimateEstimator.FacadeIrradianceKWhM2(_epw, az):0} kWh/m²·yr" : "";
            sp.Children.Add(new TextBlock
            {
                Text = $"{face} · {r.WallIds.Count} wall(s) · {r.AreaM2:0.#} m²{sun}\n{what}",
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });

            // 2026-12-12 (user): filled "Show in model" first, then "Fix this wall" in the same design (RowButton, Stages.cs)
            var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            string key = $"ff:{r.Type.Facts.TypeId}:{r.Compass}";
            links.Children.Add(RowButton("Show in model", () => ShowRowWalls(r.WallIds, ColourStatus(r.Type.Facts, CurrentLimits().Limits) ?? r.Status, key), r.Status));
            links.Children.Add(RowButton("Fix this wall", () => FixType(r.Type, r.WallIds, face), r.Status));   // 2026-12-16: only this row's walls change
            sp.Children.Add(links);
            if (key == _shownRow) sp.Children.Add(Note("● Shown in colour in the model", SpecSynthTheme.Blue));

            var box = new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                BorderBrush = r.Status == QueryCheckStatus.Fail ? SpecSynthTheme.FailBorder : SpecSynthTheme.Line,
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5)
            };
            MarkShownRow(box, key);
            return box;
        }
    }
}

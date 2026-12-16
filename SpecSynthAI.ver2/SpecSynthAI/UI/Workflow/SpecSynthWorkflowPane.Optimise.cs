using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Events;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Step 5 inside the Assistant (no second pane): pick a wall in Revit → choose the layer and what matters →
    /// run the same optimiser as the Performance pane's OPTIMISE tab → read the trade-off chart and 3–4 picked options
    /// checked against the question's limits. Nothing in the Revit model is changed.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        /// <summary>One optimiser option, the same for both engines.</summary>
        private sealed record Option(
            int Index, string Material, double LayerMm, double WallMm, double U, double? Carbon, double? Cost,
            string Currency, int? Rank, string Evidence, bool Feasible, double? Lambda = null, string VariantId = "", string ProductId = "");

        private PerformanceWallSelectionResult? _optPick;
        private string _optWallFunction = "";
        private string _optLimitSource = "";
        private BaselineAssemblyContext? _optWall;
        private double? _optWallU;
        private int? _optLayer;
        private string? _optLayerReason;
        private bool _goalU = true, _goalCarbon = true, _goalCost;
        private string _optEngine = "Generic insulation";
        private string _optMaxWallText = "";
        private bool _optMaxWallFromQuery, _optMaxWallEdited;
        private OptimisationResult? _optResult;
        private List<Option> _options = new();
        private int? _optSelected;
        private bool _optRunning, _optPicking, _optShowAll;
        private string _optMessage = "";
        private Brush _optMessageColour = SpecSynthTheme.Muted;
        private OptimiserHandOff? _optHandOff;

        private const string EngineGeneric = "Generic insulation", EngineCatalogue = "Catalogue products";

        /// <summary>Use a picked wall (from Revit, or from the design preview).</summary>
        public void UseWall(PerformanceWallSelectionResult result, string function = "")
        {
            _optWallFunction = function;
            _optPicking = false;
            _fixReading = false;
            if (result.WasCancelled) { SetOptMessage("Wall pick cancelled.", SpecSynthTheme.Muted); RenderOptimise(); return; }
            if (!result.Success || result.Assembly == null)
            {
                SetOptMessage("Couldn't read that wall: " + result.Message, SpecSynthTheme.Amber);
                RenderOptimise();
                return;
            }
            _optPick = result;
            // 2026-12-16: the walls chosen with "Fix this wall" on a row (FixType); a wall picked another way = all walls of its type
            _fixWallIds = _pendingFixIds; _fixWallsLabel = _pendingFixLabel;
            _pendingFixIds = null; _pendingFixLabel = "";
            _optWall = OptimiseBaseline.FromSelection(result, out _optWallU);
            _addedLayer = null;
            (_optLayer, _optLayerReason) = OptimiseBaseline.RecommendLayer(OwnLayers().Layers);   // 2026-12-14: never a finish wall's layer
            MaybeAddInsulationLayer();   // stage mode only: solid / one-layer walls get insulation ADDED, not replaced (AddLayer.cs)
            _optResult = null; _options.Clear(); _optSelected = null;
            SetOptMessage("", SpecSynthTheme.Muted);
            if (!_classicMode) StartFixRun();   // stage 2: options run by themselves (read-only)
            RenderOptimise();
        }

        private void SetOptMessage(string text, Brush colour) { _optMessage = text; _optMessageColour = colour; }

        private void RenderOptimise()
        {
            RenderOptimiseClassic();
            RefreshStage(Stage.Fix);
            RenderFixWindow();   // the Fix window shows the same cards (FixDialog.cs)
            _bigChartRefresh?.Invoke();   // 2026-12-13: the enlarged graph's shortlist panel (FixDialog.cs)
            _cmpWinRefresh?.Invoke();     // 2026-12-13: the side-by-side compare window (FixDialog.cs)
        }

        private void RenderOptimiseClassic()
        {
            var (reqLimits, _, reqSummary) = CurrentLimits();
            _optHandOff = reqLimits == null ? null
                : OptimiserHandOff.From(_optWall == null ? reqLimits : RequirementBuilder.ForFunction(reqLimits, _optWallFunction));
            QueryLimit? uLimit = reqLimits == null ? null
                : RequirementBuilder.ForFunction(reqLimits, _optWallFunction).Limits.FirstOrDefault(l => l.Field == "max_u_value");
            _optLimitSource = uLimit == null ? "" : reqSummary + (uLimit.AppliesTo != "" ? $" · {uLimit.AppliesTo.ToLowerInvariant()} walls" : "");
            if (!_optMaxWallEdited)   // follows the question until the user types a number
            {
                double? q = _optHandOff?.MaxWallThicknessMm;
                _optMaxWallFromQuery = q.HasValue;
                _optMaxWallText = (q ?? 350).ToString("0.#", CultureInfo.InvariantCulture);
            }

            _optimiseBody.Children.Clear();
            _optimiseBody.Children.Add(SpecSynthTheme.Heading("Improve a", "wall", 19));
            _optimiseBody.Children.Add(new TextBlock
            {
                Text = "Pick a wall in your model. SpecSynth tries other insulation in one layer and shows the best trade-offs. Your model is not changed.",
                Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8)
            });

            _optimiseBody.Children.Add(RequirementsCard(compact: true));
            _optimiseBody.Children.Add(WallCard());
            if (_optWall != null && ShowWhatIfCards) _optimiseBody.Children.Add(ExplorerCard());   // SpecSynthWorkflowPane.Explorer.cs (hidden 2026-12-14)
            if (_optWall != null && ShowWhatIfCards) _optimiseBody.Children.Add(ClimateCard());    // SpecSynthWorkflowPane.Climate.cs (hidden 2026-12-14)
            if (_optWall != null) _optimiseBody.Children.Add(GoalCard());
            _optimiseBody.Children.Add(RunRow());
            if (_optResult != null) foreach (UIElement e in ResultBlocks()) _optimiseBody.Children.Add(e);
            _optimiseBody.Children.Add(AdvancedLink());
        }

        // ---------------------------------------------------------------- ① wall

        /// <param name="filled">2026-12-12 (user: "make question mark circle blue and question mark text white"): blue circle
        /// with the white number / sign even when the step is not done.</param>
        private static UIElement StepTitle(string number, string text, bool done, bool filled = false)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 7, 0),
                Background = done || filled ? SpecSynthTheme.Blue : SpecSynthTheme.Ground, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = done ? "✓" : number, FontSize = 10, FontWeight = filled ? FontWeights.Bold : FontWeights.Normal, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            row.Children.Add(new TextBlock { Text = text, Foreground = SpecSynthTheme.Ink, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private bool _whereOpen;   // 2026-12-12: "Where this wall is" box in ① Your wall, closed at first

        /// <param name="withWhy">2026-12-12: ① Your wall of stage 2 shows "Why" inside this card (under the tiles) and the
        /// "Where this wall is" facts as a box that opens / closes. false = as before (classic step, one-page layout).</param>
        private UIElement WallCard(bool withWhy = false)
        {
            var sp = new StackPanel();
            WallTypeCheckResult? check = withWhy ? CurrentWallCheck() : null;
            if (withWhy && _optWall != null)
            {
                // 2026-12-12 (user: "next to 'Your wall' on the top, place 'CANNOT VERIFY', and remove check mark")
                var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                if (check != null) { var pill = Status(check.Overall); DockPanel.SetDock(pill, Dock.Right); title.Children.Add(pill); }
                title.Children.Add(new TextBlock { Text = "Your wall", Foreground = SpecSynthTheme.Ink, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(title);
            }
            else sp.Children.Add(StepTitle("1", "Your wall", _optWall != null));

            if (_optWall == null)
            {
                var pick = SpecSynthTheme.CreatePrimaryButton(_optPicking ? "Click a wall in the model…" : "Pick a wall in Revit  ›");
                pick.HorizontalAlignment = HorizontalAlignment.Stretch;
                pick.IsEnabled = !_optPicking;
                pick.Click += (_, _) => PickWall();
                sp.Children.Add(pick);
                sp.Children.Add(Note(_event == null
                    ? "Only works inside Revit."
                    : "Press the button, then click one wall in a plan, section or 3D view. Esc cancels.", SpecSynthTheme.Muted));
                return Panel(sp);
            }

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            // 2026-12-12 (user: "'pick another' should show walls that have 'pass' values"): in the 3-stage view it opens the
            // list of PASS wall types (PassWallsList, Stages.cs; picking in Revit stays as a link there). Classic view: unchanged.
            // Later 2026-12-12 (user: "omit 'pick another'" and the "WALL TYPES THAT PASS … Or click a wall in Revit" list):
            // in the 3-stage view there is no "Pick another" and no PASS list (‹ Back returns to the wall lists).
            // PassWallsList stays in the code, unused. Classic view: "Pick another" → PickWall, unchanged.
            if (_classicMode)
            {
                var again = new TextBlock { Text = "Pick another", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
                again.MouseLeftButtonUp += (_, _) => PickWall();
                DockPanel.SetDock(again, Dock.Right);
                head.Children.Add(again);
            }
            head.Children.Add(new TextBlock { Text = _optWall.AssemblyName, Foreground = SpecSynthTheme.Ink, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(head);
            if (withWhy) sp.Children.Add(AgainstLine(check?.Overall));   // 2026-12-12: the rules, under the wall name

            // 2026-12-12 (user: "under 'your wall', the layers do not need to be updated. this tab only show current wall
            // composition"): ① shows the wall as it is in Revit: without SpecSynth's "+ New insulation layer", rows not
            // selectable, no add / remove link. The layer the options change is still chosen automatically (and the
            // one-page layout / classic step keep the old list).
            BaselineAssemblyContext drawn = withWhy
                ? new BaselineAssemblyContext { AssemblyName = _optWall.AssemblyName, TotalThicknessMm = _optWall.TotalThicknessMm, Layers = _optWall.Layers.Where(l => !IsAddedLayer(l.LayerOrder)).ToList() }
                : _optWall;
            sp.Children.Add(LayerVisuals.Section(AsDetail(drawn, withWhy ? null : _optLayer), 58, readable: !_classicMode));

            void AddLayerList()
            {
                if (withWhy)
                {
                    var head2 = LayerVisuals.Tiny("YOUR WALL COMPOSITION", SpecSynthTheme.Muted);
                    head2.Margin = new Thickness(0, 8, 0, 0);
                    sp.Children.Add(head2);
                    foreach (BaselineAssemblyLayer l in drawn.Layers) sp.Children.Add(LayerRow(l, selectable: false));
                    return;
                }
                var lbl = LayerVisuals.Tiny("LAYER TO IMPROVE · TAP TO CHANGE", SpecSynthTheme.Muted);
                if (!_classicMode) lbl.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(lbl);
                foreach (BaselineAssemblyLayer l in _optWall.Layers)
                    sp.Children.Add(LayerRow(l));

                if (!_classicMode)   // 2026-12-09: add / remove the new insulation layer (AddLayer.cs)
                    sp.Children.Add(_addedLayer == null
                        ? LinkText("+ Add a new insulation layer instead (keep all layers)", () => { AddInsulationLayer(); StartFixRun(); RenderOptimise(); })
                        : LinkText("Remove the new layer (change an existing layer instead)", () => { RemoveAddedLayer(); StartFixRun(); RenderOptimise(); }, SpecSynthTheme.Muted));
            }
            // 2026-12-12 (user: "move these below the wall image"): in the 3-stage view the layer list sits right under the
            // drawing, so each numbered band and its row are read together. Classic view: same order as before.
            if (!_classicMode) AddLayerList();
            // 2026-12-14 (user: "pick up the basic wall as well"): the finish walls on this wall's faces are part of it
            // 2026-12-14 (user: "omit paragraph in blue text 'Checked as one wall..'"): the note is hidden in the 3-stage view
            // (the finish walls still count; their layers are in the list above). Classic view keeps it.
            if (_optPick is { AttachedNote: not "" } ap && _classicMode)
                sp.Children.Add(Note($"Checked as one wall with the finish walls on its faces: {ap.AttachedNote}. Their layers count in the U-value and thickness; " +
                                     $"the options change only “{ap.WallTypeName}”'s own layers.", SpecSynthTheme.Accent));

            var tiles = new UniformGrid2();
            double? maxU = _optHandOff?.MaxUValue;
            Brush? uCol = maxU is double mu && _optWallU is double u ? (u <= mu + 0.0005 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            if (withWhy && !_optWallU.HasValue) uCol = SpecSynthTheme.CannotVerify;   // 2026-12-12 (user): grey CANNOT VERIFY box
            tiles.Add(Tile("U-VALUE NOW", _optWallU is double uu ? uu.ToString("0.000", CultureInfo.InvariantCulture) : "?", _optWallU.HasValue ? "W/m²K" : "",
                uCol, _optWallU.HasValue
                    ? (maxU is double m && _optWallU is double u4 ? $"{VsLimit(u4, m, "0.000")} W/m²K" : "calculated (EN ISO 6946)")   // 2026-12-16: "0.5 > 0.3", was "FAIL · your max 0.3"
                    : "CANNOT VERIFY: a layer has no λ in Revit"));
            double total = _optWall.TotalThicknessMm ?? 0;
            double? maxWall = _optHandOff?.MaxWallThicknessMm;
            Brush? tCol = maxWall is double mw ? (total <= mw + 0.05 ? SpecSynthTheme.Teal : SpecSynthTheme.Red) : null;
            tiles.Add(Tile("THICKNESS", total.ToString("0", CultureInfo.InvariantCulture), "mm", tCol,
                maxWall is double mw2 ? $"{VsLimit(total, mw2, "0")} mm" : $"{drawn.Layers.Count} layers"));
            sp.Children.Add(tiles.Build());
            if (withWhy) sp.Children.Add(FullWidthTile(CurrentWallCarbonTile()));   // 2026-12-13 (user): embodied carbon box (CarbonTiles.cs)
            if (withWhy)
            {
                // 2026-12-12 (user: "place 'why' under U-value"; "move [where this wall is] below 'why' and make it to be
                // able to open and close"): Why, then the Revit facts box, closed at first
                sp.Children.Add(WhyBody(inWallCard: true));
                if (_optPick?.Geometry is { } g2 && ShowWhereBox)   // 2026-12-14 (user: "Hide 'Where this wall is'"); code kept
                    sp.Children.Add(TitledBox("Where this wall is · read from Revit", _whereOpen,
                        () => { _whereOpen = !_whereOpen; RenderOptimise(); }, WhereCard(g2, inBox: true),
                        "Net area, which way the outside face looks, level", "Close this box"));
            }
            else if (_optPick?.Geometry is { } geo) sp.Children.Add(WhereCard(geo));

            if (_classicMode) AddLayerList();
            if (_optLayer is int ord && OptimiseBaseline.IsOnlyLayer(_optWall, ord))
                sp.Children.Add(Note("This wall has only one layer in Revit, so the whole wall gets replaced: each option is the insulation on its own. " +
                                     "For a real comparison, give the wall type its layers (Edit Type › Structure) and pick it again.", SpecSynthTheme.Amber));
            if (_optWall.Layers.Any(l => l.ThicknessMm > 0 && l.ThermalConductivityWmK is not > 0 && l.LayerOrder != _optLayer))
                sp.Children.Add(Note("Layers marked “no λ” count as zero insulation, so U-values are on the safe side (the real wall is the same or better).", SpecSynthTheme.Muted));
            return Panel(sp);
        }

        /// <param name="selectable">2026-12-12 (user: "it is not necessary to be able to select layers"): false = a plain row of the
        /// wall composition (no highlight, no click), used in ① Your wall.</param>
        /// <summary>
        /// 2026-12-14 (user: "list the spec of each item … same number style, number in circle"): a read-only layer row in the
        /// look of <see cref="LayerRow"/>: number circle, material, thickness · λ on the right. highlight = the changed layer
        /// (blue edge, bold). A layer without λ shows "no λ" in amber.
        /// </summary>
        private static UIElement NumberedLayerRow(int index, string material, double? mm, double? lambda, bool highlight)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var badge = LayerVisuals.NumberBadge(index, inList: true);
            badge.Margin = new Thickness(0, 0, 8, 0);
            g.Children.Add(badge);
            var name = new TextBlock { Text = material, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = SpecSynthTheme.Ink, FontWeight = highlight ? FontWeights.SemiBold : FontWeights.Normal };
            Grid.SetColumn(name, 1);
            g.Children.Add(name);
            var right = new TextBlock
            {
                FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Foreground = lambda == null ? SpecSynthTheme.Amber : SpecSynthTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                Text = LayerVisuals.Mm(mm) + " · " + (lambda is double lam ? $"λ {lam.ToString("0.###", CultureInfo.InvariantCulture)}" : "no λ")
            };
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
            return new Border
            {
                Child = g, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 0),
                Background = highlight ? SpecSynthTheme.Raised : Brushes.Transparent, BorderBrush = highlight ? SpecSynthTheme.Blue : SpecSynthTheme.Line, BorderThickness = new Thickness(1)
            };
        }

        private UIElement LayerRow(BaselineAssemblyLayer l, bool selectable = true)
        {
            bool on = selectable && l.LayerOrder == _optLayer, usable = selectable && l.ThicknessMm > 0 && !IsAttachedLayer(l.LayerOrder);
            var layer = new AssemblyLayer { Index = l.LayerOrder, Material = l.MaterialName, ThicknessMm = l.ThicknessMm, LambdaWmK = l.ThermalConductivityWmK };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sw = LayerVisuals.Swatch(layer);   // 2026-12-14: the layer number in a circle (as in the drawing)
            sw.Margin = new Thickness(0, 0, 8, 0);
            g.Children.Add(sw);
            var name = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = usable || (!selectable && l.ThicknessMm > 0) ? SpecSynthTheme.Ink : SpecSynthTheme.TextEyebrow };
            name.Inlines.Add(new Run(l.MaterialName));   // 2026-12-14: the number is in the circle on the left
            // 2026-12-12 (user: "remove 'improve this', let it be able to select the box"): 3-stage view shows the chosen row by
            // its blue box only; classic view keeps the "← improve this" text
            if (on && _classicMode) name.Inlines.Add(new Run("  ← improve this") { Foreground = SpecSynthTheme.Accent, FontSize = 10.5 });
            if (on && !_classicMode) name.FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(name, 1);
            g.Children.Add(name);
            var right = new TextBlock
            {
                FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Foreground = SpecSynthTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                Text = IsAddedLayer(l.LayerOrder) ? $"new · {AddedSide()} side"
                     : $"{l.ThicknessMm:0.#} mm · " + (l.ThermalConductivityWmK is double lam ? $"λ {lam.ToString("0.###", CultureInfo.InvariantCulture)}" : "no λ")
            };
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
            var row = new Border
            {
                Child = g, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 0),
                Background = on ? SpecSynthTheme.Raised : Brushes.Transparent, BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), Cursor = usable ? Cursors.Hand : Cursors.Arrow,
                ToolTip = !selectable ? null : usable ? (on && _optLayerReason != null ? "Suggested: " + _optLayerReason : "Improve this layer")
                        : IsAttachedLayer(l.LayerOrder) ? "Part of a finish wall on this wall's face: counted in the U-value, not changed"
                        : "0 mm layer (membrane): can't be improved"
            };
            void Choose()
            {
                if (_optLayer == l.LayerOrder) return;
                _optLayer = l.LayerOrder; _optLayerReason = null;
                _optResult = null; _options.Clear(); _optSelected = null;
                if (!_classicMode) StartFixRun();   // stage options were for the old layer: run them again
                RenderOptimise();
            }
            if (usable)
            {
                if (_classicMode) row.MouseLeftButtonUp += (_, _) => Choose();
                else
                {
                    // 2026-12-12 (user: "let it be able to select the box"): react on press, as the other stage buttons do
                    // (mouse-up did not always arrive in the Revit dock), and show the chosen box clearly
                    OnPress(row, Choose);
                    if (on)
                    {
                        row.BorderThickness = new Thickness(2);
                        row.Background = new SolidColorBrush(Color.FromArgb(0x26, 0x43, 0x61, 0xEE));
                    }
                }
            }
            return row;
        }

        private static AssemblyDetail AsDetail(BaselineAssemblyContext wall, int? highlight)
        {
            var d = new AssemblyDetail { Name = wall.AssemblyName, TotalThicknessMm = wall.TotalThicknessMm };
            foreach (BaselineAssemblyLayer l in wall.Layers)
                d.Layers.Add(new AssemblyLayer
                {
                    Index = l.LayerOrder, Material = l.MaterialName, ThicknessMm = l.ThicknessMm, LambdaWmK = l.ThermalConductivityWmK
                });
            return d;
        }

        private void PickWall()
        {
            if (_event == null) { SetOptMessage("Picking a wall only works inside Revit.", SpecSynthTheme.Amber); RenderOptimise(); return; }
            _optPicking = true;
            SetOptMessage("Click a wall in the model (Esc cancels).", SpecSynthTheme.Accent);
            RenderOptimise();
            _handler.RequestPickWall((r, fn) => Dispatcher.BeginInvoke(new Action(() => UseWall(r, fn))));
            _event.Raise();
        }

        // ---------------------------------------------------------------- ② goals

        private UIElement GoalCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("2", "What matters?", _goalU || _goalCarbon || _goalCost));

            var goals = new WrapPanel();
            goals.Children.Add(Chip("Warmer (lower U)", _goalU, () => { _goalU = !_goalU; GoalsChanged(); }));
            goals.Children.Add(Chip("Less carbon", _goalCarbon, () => { _goalCarbon = !_goalCarbon; if (_goalCarbon && _optEngine == EngineCatalogue) _goalCost = false; GoalsChanged(); }));
            goals.Children.Add(Chip("Lower cost", _goalCost, () => { _goalCost = !_goalCost; if (_goalCost && _optEngine == EngineCatalogue) _goalCarbon = false; GoalsChanged(); }));
            sp.Children.Add(goals);

            var label = LayerVisuals.Tiny("TRY", SpecSynthTheme.Muted);
            label.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(label);
            sp.Children.Add(Segmented(new[] { EngineGeneric, EngineCatalogue }, _optEngine, e =>
            {
                _optEngine = e;
                if (e == EngineCatalogue && _goalCarbon && _goalCost) _goalCost = false;
                GoalsChanged();
            }, stretch: true));
            sp.Children.Add(Note(_optEngine == EngineGeneric
                ? "4 generic insulation types (PIR, mineral wool, wood fibre, phenolic) in 10 mm steps. U-values are exact; carbon and cost are illustrative, not product data."
                : "Real product variants from the SpecSynth catalogue at their declared thickness, each with its source. Carbon or cost, not both (no product has evidence for both).",
                SpecSynthTheme.Muted));

            // max wall thickness (constraint)
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var unit = new TextBlock { Text = " mm", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(unit, Dock.Right);
            var box = new TextBox
            {
                Text = _optMaxWallText, Width = 62, FontFamily = SpecSynthTheme.Mono, FontSize = 12, Padding = new Thickness(4, 2, 4, 2),
                Background = SpecSynthTheme.Raised, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, CaretBrush = SpecSynthTheme.Ink,
                HorizontalContentAlignment = HorizontalAlignment.Right
            };
            box.TextChanged += (_, _) => { if (box.Text == _optMaxWallText) return; _optMaxWallText = box.Text; _optMaxWallFromQuery = false; _optMaxWallEdited = true; };
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(unit);
            row.Children.Add(box);
            var maxLabel = new TextBlock { Foreground = SpecSynthTheme.Ink, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            maxLabel.Inlines.Add(new Run("Max wall thickness"));
            if (_optMaxWallFromQuery) maxLabel.Inlines.Add(new Run("\nfrom your question") { Foreground = SpecSynthTheme.Muted, FontSize = 10 });
            row.Children.Add(maxLabel);
            sp.Children.Add(row);

            if (_optWall != null && _optHandOff?.MaxUValue == null && _req.Source != RequirementSource.Question)
                sp.Children.Add(Note(_optWallFunction == ""
                    ? "The wall's Function (Exterior / Interior) is unknown, so no project or code U-limit is applied."
                    : $"No U-limit for {_optWallFunction.ToLowerInvariant()} walls in the chosen requirements.", SpecSynthTheme.Amber));
            if (_optHandOff is { } h)
            {
                if (h.MaxUValue is double mu)
                    sp.Children.Add(Note($"Max U {mu.ToString("0.###", CultureInfo.InvariantCulture)} W/m²K ({_optLimitSource}) is checked on every option (green dot = PASS).", SpecSynthTheme.Muted));
                if (h.NotOptimised.Count > 0)
                    sp.Children.Add(Note("Not looked at by the optimiser: " + string.Join(" · ", h.NotOptimised) + ". Check them again in step 4 after you change the wall.", SpecSynthTheme.Muted));
            }
            return Panel(sp);
        }

        private void GoalsChanged()
        {
            RenderOptimise();
        }

        // ---------------------------------------------------------------- ③ run

        private UIElement RunRow()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            if (_optWall != null)
            {
                var run = SpecSynthTheme.CreatePrimaryButton(_optRunning ? "Searching… (about 10–30 s)" : _optResult == null ? "Find better options  ›" : "Search again  ›");
                run.HorizontalAlignment = HorizontalAlignment.Stretch;
                run.IsEnabled = !_optRunning && (_goalU || _goalCarbon || _goalCost);
                run.Click += async (_, _) => await RunOptimiserAsync();
                sp.Children.Add(run);
            }
            if (_optMessage != "") sp.Children.Add(Note(_optMessage, _optMessageColour));
            return sp;
        }

        private async System.Threading.Tasks.Task RunOptimiserAsync()
        {
            if (_optWall == null || _optLayer is not int layer) return;
            // Inside Revit a click can arrive without a WPF synchronisation context; make 'await' come back here.
            if (System.Threading.SynchronizationContext.Current is not System.Windows.Threading.DispatcherSynchronizationContext)
                System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));

            OptimisationRequest request;
            try
            {
                if (!double.TryParse(_optMaxWallText.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double maxWall) || maxWall <= 0)
                    throw new InvalidOperationException($"Max wall thickness: enter a number in mm (got '{_optMaxWallText}').");
                request = BuildRequest(_optWall, layer, maxWall);
            }
            catch (Exception ex)
            {
                SetOptMessage("Not started: " + ex.Message, SpecSynthTheme.Amber);
                RenderOptimise();
                return;
            }

            _optRunning = true;
            SetOptMessage("", SpecSynthTheme.Muted);
            RenderOptimise();
            try
            {
                OptimisationResult result = await new OptimisationExecutionService().RunAsync(request);
                _optResult = result;
                _options = ToOptions(result);
                _optSelected = null;
                _optShowAll = false;
                SetOptMessage("", SpecSynthTheme.Muted);
                SetBadge(Step.Optimise, SpecSynthTheme.Accent);
            }
            catch (Exception ex)
            {
                SetOptMessage("The optimiser stopped: " + ex.Message, SpecSynthTheme.Red);
            }
            finally
            {
                _optRunning = false;
                RenderOptimise();
            }
        }

        private OptimisationRequest BuildRequest(BaselineAssemblyContext wall, int layer, double maxWall, string? engine = null)
        {
            bool catalogue = (engine ?? _optEngine) == EngineCatalogue;
            var weights = new Dictionary<string, double>();
            if (_goalU) weights["minimise_u_value"] = 5;
            if (_goalCarbon) weights["minimise_carbon"] = 3;
            if (_goalCost) weights["minimise_cost"] = 2;
            if (weights.Count == 0) throw new InvalidOperationException("Choose at least one thing that matters.");
            double sum = weights.Values.Sum();

            return new OptimisationRequest
            {
                Project = new ProjectContext { ProjectId = $"REVIT-WALL-{wall.AssemblyId}", ProjectName = "Revit Assembly Optimisation (Assistant)" },
                BaselineAssembly = OptimiseBaseline.BuildThermalBaseline(wall, layer, keepUnknown: true),
                Optimisation = new OptimisationSettings
                {
                    Objectives = weights.Keys.ToList(),
                    PriorityWeights = weights.ToDictionary(p => p.Key, p => p.Value / sum),
                    // Same defaults as the OPTIMISE tab.
                    Constraints = new OptimisationConstraints
                    {
                        MaximumWallThicknessMm = maxWall, MinimumInsulationThicknessMm = 40, MaximumInsulationThicknessMm = 200, ThicknessStepMm = 10
                    },
                    Algorithm = new AlgorithmSettings { PopulationSize = 40, Generations = 60 }
                },
                Execution = new ExecutionSettings { Mode = catalogue ? OptimisationEngineModes.Catalogue : OptimisationEngineModes.Stage910 }
            };
        }

        private static List<Option> ToOptions(OptimisationResult r)
        {
            if (r.IsCatalogue)
                return r.ParetoSolutions.Select((s, i) => new Option(i, s.VariantName, s.ThicknessMm, s.WallThicknessMm, s.UValueWm2K,
                    s.GwpPerM2, s.PricePerM2, s.PriceCurrency ?? "", s.ParetoRank, s.Evidence, true, s.ThermalConductivityWmK, s.VariantId, s.ProductId)).ToList();
            return r.Solutions.Select((s, i) => new Option(i, Pretty(s.MaterialLabel), s.ThicknessMm, s.WallThicknessMm, s.UValueWm2K,
                s.CarbonKgCo2eM2, s.CostEurM2, "EUR", s.PriorityRank, "synthetic, illustrative", s.Feasible, s.InsulationLambdaWmK)).ToList();
        }

        // ---------------------------------------------------------------- results

        private bool PassU(Option o) => _optHandOff?.MaxUValue is not double m || o.U <= m + 0.0005;

        private IEnumerable<UIElement> ResultBlocks()
        {
            if (_optResult == null) yield break;
            var sp = new StackPanel();
            sp.Children.Add(StepTitle("3", "Options", true));
            if (_options.Count == 0)
            {
                sp.Children.Add(Note((_optResult.Message ?? "") + " No option fits the limits: allow a thicker wall or pick another layer.", SpecSynthTheme.Amber));
                yield return Panel(sp);
                yield break;
            }

            // summary line
            double? maxU = _optHandOff?.MaxUValue;
            int pass = _options.Count(PassU);
            var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 8), Foreground = SpecSynthTheme.Ink };
            summary.Inlines.Add(new Run($"{_options.Count} best trade-offs") { FontWeight = FontWeights.SemiBold });
            summary.Inlines.Add(new Run($" · walls {_options.Min(o => o.WallMm):0}–{_options.Max(o => o.WallMm):0} mm · U {F3(_options.Min(o => o.U))}–{F3(_options.Max(o => o.U))} W/m²K") { Foreground = SpecSynthTheme.Muted });
            if (maxU is double mu)
                summary.Inlines.Add(new Run($"\n{pass} of {_options.Count} PASS your max U {mu.ToString("0.###", CultureInfo.InvariantCulture)}")
                    { Foreground = pass > 0 ? SpecSynthTheme.Teal : SpecSynthTheme.Red, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(summary);

            // chart
            var chart = new OptimiseChart(200) { XLimitLabel = ParseMaxWall() is double mwl ? MaxWallLabel(mwl) : null };
            chart.SetData(
                _options.Select(o => new ChartPoint(o.Index, o.WallMm, o.U,
                    maxU == null ? SpecSynthTheme.Blue : PassU(o) ? SpecSynthTheme.Teal : SpecSynthTheme.Red,
                    $"{o.Material} {o.LayerMm:0} mm\nwall {o.WallMm:0} mm · U {F3(o.U)} W/m²K")),
                _optWall?.TotalThicknessMm is double t && _optWallU is double u ? (t, u) : null,
                ParseMaxWall(), maxU, "wall thickness, mm", "U-value, W/m²K", _optSelected);
            chart.PointClicked += i => { _optSelected = i; RenderOptimise(); };
            sp.Children.Add(chart);
            sp.Children.Add(Note("Lower-left is better. Red ◆ = your wall now. Each dot is an option no other option beats on everything you chose.", SpecSynthTheme.TextEyebrow));
            yield return Panel(sp);

            // the picks
            var picks = new List<(string Tag, Option O)>();
            if (_optSelected is int sel && _options.FirstOrDefault(o => o.Index == sel) is Option chosen) picks.Add(("YOUR CHOICE", chosen));
            void Add(string tag, Option? o) { if (o != null && picks.All(p => p.O.Index != o.Index)) picks.Add((tag, o)); }
            if (maxU != null)
                Add("THINNEST THAT PASSES", _options.Where(PassU).OrderBy(o => o.WallMm).ThenBy(o => o.U).FirstOrDefault());
            Add("WARMEST", _options.OrderBy(o => o.U).First());
            if (_goalCarbon) Add("LEAST CARBON", _options.Where(o => o.Carbon.HasValue).OrderBy(o => o.Carbon).FirstOrDefault());
            if (_goalCost) Add("CHEAPEST", _options.Where(o => o.Cost.HasValue).OrderBy(o => o.Cost).FirstOrDefault());
            Add("BEST BALANCE", Balanced());
            foreach (var (tag, o) in picks.Take(4)) yield return OptionCard(tag, o);

            // the rest
            var more = new TextBlock
            {
                Text = _optShowAll ? "Hide the list" : $"Show all {_options.Count} options", Foreground = SpecSynthTheme.Accent, FontSize = 11.5,
                Cursor = Cursors.Hand, Margin = new Thickness(2, 6, 0, 4)
            };
            more.MouseLeftButtonUp += (_, _) => { _optShowAll = !_optShowAll; RenderOptimise(); };
            yield return more;
            if (_optShowAll)
            {
                var list = new StackPanel();
                var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var cols = LayerVisuals.Tiny("U W/m²K · WALL", SpecSynthTheme.Muted);
                DockPanel.SetDock(cols, Dock.Right);
                hdr.Children.Add(cols);
                hdr.Children.Add(LayerVisuals.Tiny("OPTION · WARMEST FIRST", SpecSynthTheme.Muted));
                list.Children.Add(hdr);
                foreach (Option o in _options.OrderBy(o => o.U)) list.Children.Add(CompactRow(o));
                yield return Panel(list);
            }

            yield return Note(
                (_optResult.IsCatalogue
                    ? "Product values come from the catalogue (sources on each option). "
                    : "Generic insulation types, not specific products: carbon and cost are illustrative only. U-values and thicknesses are calculated (EN ISO 6946, Rsi 0.13 / Rse 0.04). ") +
                "To use an option, edit the wall type in Revit yourself. SpecSynth doesn't change the model." +
                (_optHandOff is { NotOptimised.Count: > 0 } h ? $" Then check {string.Join(" · ", h.NotOptimised)} again in step 4." : ""),
                SpecSynthTheme.Muted);
        }

        /// <summary>Closest to "best on every chosen goal" after scaling each goal 0–1 (prefers options that pass max U).</summary>
        private Option? Balanced()
        {
            var pool = _options.Where(PassU).ToList();
            if (pool.Count == 0) pool = _options;
            if (_optResult is { IsCatalogue: false } && pool.Any(o => o.Rank == 1)) return pool.Where(o => o.Rank.HasValue).OrderBy(o => o.Rank).First();
            var axes = new List<Func<Option, double?>>();
            if (_goalU) axes.Add(o => o.U);
            if (_goalCarbon) axes.Add(o => o.Carbon);
            if (_goalCost) axes.Add(o => o.Cost);
            double Score(Option o)
            {
                double s = 0;
                foreach (var f in axes)
                {
                    var vals = pool.Select(f).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                    if (vals.Count == 0 || f(o) is not double v) { s += 1; continue; }
                    double lo = vals.Min(), hi = vals.Max();
                    s += hi - lo < 1e-12 ? 0 : Math.Pow((v - lo) / (hi - lo), 2);
                }
                return s;
            }
            return pool.OrderBy(Score).FirstOrDefault();
        }

        private UIElement OptionCard(string tag, Option o)
        {
            var sp = new StackPanel();
            var top = new DockPanel();
            bool pass = PassU(o);
            if (_optHandOff?.MaxUValue != null)
            {
                var p = Pill(pass ? "PASS max U" : "FAIL max U", pass ? SpecSynthTheme.Teal : SpecSynthTheme.Red);
                p.Margin = new Thickness(0);
                DockPanel.SetDock(p, Dock.Right);
                top.Children.Add(p);
            }
            top.Children.Add(LayerVisuals.Tiny(tag, tag == "YOUR CHOICE" ? SpecSynthTheme.Ink : SpecSynthTheme.Accent));
            sp.Children.Add(top);

            string replaced = _optWall?.Layers.FirstOrDefault(l => l.LayerOrder == _optLayer)?.MaterialName ?? "the layer";
            var swap = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 5, 0, 6), Foreground = SpecSynthTheme.Muted };
            swap.Inlines.Add(new Run("Replace "));
            swap.Inlines.Add(new Run(replaced) { Foreground = SpecSynthTheme.Ink });
            swap.Inlines.Add(new Run(" with "));
            swap.Inlines.Add(new Run($"{o.LayerMm:0} mm {o.Material}") { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(swap);

            var metrics = new WrapPanel();
            string delta = _optWallU is double now && now > 0 ? $" ({(o.U - now) / now * 100:+0;-0}%)" : "";
            metrics.Children.Add(Metric("U", F3(o.U), "W/m²K" + delta, _optHandOff?.MaxUValue == null ? null : pass ? SpecSynthTheme.Teal : SpecSynthTheme.Red));
            bool wallOk = ParseMaxWall() is not double mw || o.WallMm <= mw + 0.05;
            metrics.Children.Add(Metric("wall", o.WallMm.ToString("0", CultureInfo.InvariantCulture), "mm", wallOk ? null : SpecSynthTheme.Red));
            if (o.Carbon is double c) metrics.Children.Add(Metric("carbon", c.ToString("0.#", CultureInfo.InvariantCulture), "kgCO₂e/m²", null));
            if (o.Cost is double co) metrics.Children.Add(Metric("cost", co.ToString("0.#", CultureInfo.InvariantCulture), (o.Currency == "" ? "" : o.Currency + "/") + "m²", null));
            sp.Children.Add(metrics);

            bool synthetic = !(_optResult?.IsCatalogue ?? false);
            sp.Children.Add(new TextBlock
            {
                Text = synthetic ? "● generic type · carbon / cost illustrative" : "● evidence: " + o.Evidence,
                Foreground = synthetic ? SpecSynthTheme.Amber : SpecSynthTheme.Teal, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });

            var card = Panel(sp);
            card.Cursor = Cursors.Hand;
            if (tag == "YOUR CHOICE") card.BorderBrush = SpecSynthTheme.Blue;
            card.MouseLeftButtonUp += (_, _) => { _optSelected = o.Index; RenderOptimise(); };
            return card;
        }

        private UIElement CompactRow(Option o)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = $"{o.LayerMm:0} mm {o.Material}", Foreground = o.Index == _optSelected ? SpecSynthTheme.Accent : SpecSynthTheme.Ink, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            var r = new TextBlock { FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Margin = new Thickness(8, 0, 0, 0) };
            r.Inlines.Add(new Run(F3(o.U)) { Foreground = _optHandOff?.MaxUValue == null ? SpecSynthTheme.Ink : PassU(o) ? SpecSynthTheme.Teal : SpecSynthTheme.Red });
            r.Inlines.Add(new Run($"  {o.WallMm:0} mm") { Foreground = SpecSynthTheme.Muted });
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            g.MouseLeftButtonUp += (_, _) => { _optSelected = o.Index; RenderOptimise(); };
            return g;
        }

        private double? ParseMaxWall() =>
            double.TryParse(_optMaxWallText.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : null;

        private static string F3(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- advanced

        private UIElement AdvancedLink()
        {
            var t = new TextBlock
            {
                Text = "Advanced settings, run history and run comparison ›", Foreground = SpecSynthTheme.TextEyebrow, FontSize = 10.5,
                Cursor = Cursors.Hand, Margin = new Thickness(2, 10, 0, 0), ToolTip = "Opens the OPTIMISE tab of the Performance pane"
            };
            t.MouseLeftButtonUp += (_, _) =>
            {
                if (_event == null) return;
                _handler.RequestOpenPane(ComplianceModePaneProvider.PaneId, problem => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (problem != "") { SetOptMessage(problem, SpecSynthTheme.Amber); RenderOptimise(); return; }
                    ComplianceModePaneProvider.OpenOptimiseWithQueryLimits();
                })));
                _event.Raise();
            };
            return t;
        }
    }
}

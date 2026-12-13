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
    /// Assembly step, "Compare" tab: a wall picked in Revit next to the opened catalogue wall, row by row
    /// (thickness, U, TLD, fire, carbon). Both sides go through the same PASS / FAIL / CANNOT VERIFY rules as the
    /// Model step (QueryCheckRules.Check). Read-only: nothing in the model is changed, there is no "apply" button.
    /// The picked wall is shared with the Optimise step (one pick serves both).
    /// Also holds the "where this wall is" card (audit F10) used by the Optimise step.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private bool _cmpPicking;

        private UIElement CompareBody(AiAssemblyMatch a, AssemblyDetail? d)
        {
            var sp = new StackPanel();
            if (IsProduct(a))
            {
                sp.Children.Add(Note("This result is a single product, not a wall build-up, so it can't be compared with a wall. Open a wall result to compare.", SpecSynthTheme.Amber));
                return sp;
            }

            ModelWallFacts? mine = _optPick?.TypeFacts;
            if (_optPick == null || mine == null)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "Compare this catalogue wall with a wall in your model, value by value. Nothing in the model is changed.",
                    Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
                });
                var pick = SpecSynthTheme.CreatePrimaryButton(_cmpPicking ? "Click a wall in the model…" : "Pick a wall in Revit  ›");
                pick.HorizontalAlignment = HorizontalAlignment.Stretch;
                pick.IsEnabled = !_cmpPicking;
                pick.Click += (_, _) => ComparePick();
                sp.Children.Add(pick);
                sp.Children.Add(Note(_event == null ? "Only works inside Revit." : "Click one wall in a plan, section or 3D view. Esc cancels.", SpecSynthTheme.Muted));
                if (_optPick != null && mine == null)
                    sp.Children.Add(Note("Couldn't read that wall type's values. Pick it again.", SpecSynthTheme.Amber));
                return sp;
            }

            // ---- names
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var again = new TextBlock { Text = "Pick another", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top };
            again.MouseLeftButtonUp += (_, _) => ComparePick();
            DockPanel.SetDock(again, Dock.Right);
            head.Children.Add(again);
            head.Children.Add(LayerVisuals.Tiny("YOUR WALL  vs  CATALOGUE", SpecSynthTheme.Muted));
            sp.Children.Add(head);

            // ---- sections, same scale (the wider wall fills the width)
            double myT = mine.ThicknessMm ?? _optWall?.TotalThicknessMm ?? 0;
            double catT = a.TotalThicknessMm ?? d?.TotalThicknessMm ?? 0;
            double maxT = Math.Max(myT, catT);
            sp.Children.Add(ScaledSection("YOURS · " + mine.TypeName, _optWall == null ? null : AsDetail(_optWall, null), myT, maxT));
            sp.Children.Add(ScaledSection("CATALOGUE · " + Pretty(a.AssemblyName), d, catT, maxT));
            if (maxT > 0) sp.Children.Add(Note("Both sections drawn to the same scale.", SpecSynthTheme.Muted));

            // ---- limits (question or project requirements), for this wall's Function
            var (req, _, reqSummary) = CurrentLimits();
            List<QueryLimit> limits = req == null ? new() : RequirementBuilder.ForFunction(req, mine.Function).Limits;
            var catFacts = new ModelWallFacts
            {
                TypeName = Pretty(a.AssemblyName), Function = mine.Function, ThicknessMm = a.TotalThicknessMm, UValue = a.UValue,
                TldDb = a.SoundTldDb, TldParameter = "catalogue", FireRating = a.FireResistance ?? ""
            };
            var (catDot, catEvidence) = Evidence(a.DataStatus);

            var rows = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            rows.Children.Add(CompareRow("THICKNESS", "mm", "0.#", mine.ThicknessMm, catFacts.ThicknessMm,
                limits.Where(l => l.Field is "max_thickness_mm" or "min_thickness_mm").ToList(), mine, catFacts,
                "wall type Width in Revit", "catalogue total thickness · " + catEvidence, lowerIsBetter: null));
            rows.Children.Add(CompareRow("U-VALUE", "W/m²K", "0.###", mine.UValue, catFacts.UValue,
                limits.Where(l => l.Field == "max_u_value").ToList(), mine, catFacts,
                mine.UValue.HasValue ? "calculated from the Revit layers (EN ISO 6946)" : "no λ for every layer: " + mine.UProblem,
                UTypeLong(a.DataStatus) + " · " + catEvidence, lowerIsBetter: true));
            rows.Children.Add(CompareRow("SOUND TLD", "dB", "0", mine.TldDb, catFacts.TldDb,
                limits.Where(l => l.Field == "min_tld").ToList(), mine, catFacts,
                mine.TldDb.HasValue ? $"type parameter '{mine.TldParameter}'" : "Revit has no sound value; add a type parameter with 'TLD' in its name",
                catFacts.TldDb.HasValue ? "catalogue · " + catEvidence : "not in the catalogue for this wall", lowerIsBetter: false));
            rows.Children.Add(FireRow(mine, catFacts, limits.Where(l => l.Field == "fire_resistance_contains").ToList(), a));
            rows.Children.Add(CarbonRow(a));
            sp.Children.Add(rows);

            sp.Children.Add(Note(limits.Count == 0
                ? "No limits from a question or project requirements yet, so values are shown without PASS / FAIL."
                : "Checked against: " + reqSummary + (mine.Function != "" ? $" ({mine.Function.ToLowerInvariant()} wall)" : ""), SpecSynthTheme.Muted));

            if (_optPick.Geometry is { } geo) sp.Children.Add(WhereCard(geo));

            sp.Children.Add(Note("SpecSynth does not swap wall types. To record this choice, use the BIM tab: it writes the catalogue ID and evidence link into text type parameters only.", SpecSynthTheme.Muted));
            return sp;
        }

        private void ComparePick()
        {
            if (_event == null) { _cmpPicking = false; RenderAssembly(); return; }
            _cmpPicking = true;
            RenderAssembly();
            _handler.RequestPickWall((r, fn) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _cmpPicking = false;
                UseWall(r, fn);          // shared with the Optimise step
                if (_current == Step.Assembly) RenderAssembly();
            })));
            _event.Raise();
        }

        private static UIElement ScaledSection(string title, AssemblyDetail? d, double thickness, double maxThickness)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            var t = LayerVisuals.Tiny(title + "  ·  " + LayerVisuals.Mm(thickness > 0 ? thickness : null), SpecSynthTheme.Muted);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(t);
            if (d == null || d.Layers.Count == 0 || thickness <= 0 || maxThickness <= 0)
            {
                sp.Children.Add(Note("no layers to draw", SpecSynthTheme.Muted));
                return sp;
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(thickness, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, maxThickness - thickness), GridUnitType.Star) });
            g.Children.Add(LayerVisuals.Section(d, 46));
            sp.Children.Add(g);
            return sp;
        }

        /// <summary>One numeric row: both values, each with PASS / FAIL / CANNOT VERIFY (or "no limit"), its source, and the difference.</summary>
        private UIElement CompareRow(string label, string unit, string fmt, double? mineV, double? catV, List<QueryLimit> limits,
            ModelWallFacts mine, ModelWallFacts cat, string mineSource, string catSource, bool? lowerIsBetter, string otherWord = "catalogue")
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(LayerVisuals.Tiny(label, SpecSynthTheme.Muted));
            var g = TwoColumns();
            AddCell(g, 0, mineV, unit, fmt, limits.Count == 0 ? null : QueryCheckRules.Check(mine, limits).Overall, mineSource);
            AddCell(g, 1, catV, unit, fmt, limits.Count == 0 ? null : QueryCheckRules.Check(cat, limits).Overall, catSource);
            sp.Children.Add(g);

            if (mineV.HasValue && catV.HasValue)
            {
                double diff = catV.Value - mineV.Value;
                string word = Math.Abs(diff) < 1e-9 ? "same" : lowerIsBetter switch
                {
                    true => diff < 0 ? "better" : "worse",
                    false => diff > 0 ? "better" : "worse",
                    _ => diff < 0 ? "thinner" : "thicker"
                };
                Brush c = word == "better" ? SpecSynthTheme.Teal : word == "worse" ? SpecSynthTheme.Red : SpecSynthTheme.Muted;
                sp.Children.Add(new TextBlock
                {
                    Text = $"{otherWord} {(diff >= 0 ? "+" : "−")}{Math.Abs(diff).ToString(fmt, CultureInfo.InvariantCulture)} {unit} · {word}",
                    FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = c, Margin = new Thickness(0, 2, 0, 0)
                });
            }
            return sp;
        }

        private UIElement FireRow(ModelWallFacts mine, ModelWallFacts cat, List<QueryLimit> limits, AiAssemblyMatch a)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(LayerVisuals.Tiny("FIRE", SpecSynthTheme.Muted));
            var g = TwoColumns();
            AddTextCell(g, 0, mine.FireRating, limits.Count == 0 ? null : QueryCheckRules.Check(mine, limits).Overall,
                mine.FireRating == "" ? "'Fire Rating' type parameter is empty" : "typed in Revit's 'Fire Rating', not a test certificate");
            AddTextCell(g, 1, ShortFire(cat.FireRating), limits.Count == 0 ? null : QueryCheckRules.Check(cat, limits).Overall,
                cat.FireRating == "" ? "not in the catalogue for this wall"
                : a.DataStatus.Contains("national", StringComparison.OrdinalIgnoreCase) ? "national rating, not EN 13501-2" : cat.FireRating);
            sp.Children.Add(g);
            return sp;
        }

        /// <summary>
        /// Embodied carbon, EPD GWP-total A1-A3 per m² (backend carbon_ver2.py). Your wall: only layers whose Revit
        /// material was imported by SpecSynth carry a catalogue id. A total is shown only when every layer has an EPD
        /// value; otherwise CANNOT VERIFY with "X of Y layers". PASS / FAIL only when the project requirements set a carbon
        /// limit for this wall's Function (2026-12-13); otherwise there is no carbon limit, so no PASS / FAIL.
        /// </summary>
        private UIElement CarbonRow(AiAssemblyMatch a)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(LayerVisuals.Tiny("EMBODIED CARBON · EPD A1–A3", SpecSynthTheme.Muted));
            var g = TwoColumns();
            AddTextCell(g, 0, "…", null, "reading EPD values…");
            AddTextCell(g, 1, "…", null, "reading EPD values…");
            sp.Children.Add(g);
            var extra = new StackPanel();
            sp.Children.Add(extra);
            _ = FillCarbonAsync(a, g, extra);
            return sp;
        }

        private async System.Threading.Tasks.Task FillCarbonAsync(AiAssemblyMatch a, Grid g, StackPanel extra)
        {
            CarbonResult? mine = null, cat = null;
            string mineErr = "", catErr = "";
            List<WallLayerProduct>? layers = _optPick?.LayerProducts;
            if (layers == null || layers.Count == 0) mineErr = "the wall's layers could not be read";
            else if (layers.All(l => l.VariantId == null)) mineErr = "no layer uses a material imported by SpecSynth, so no EPD is linked";
            else
            {
                try { mine = await Ver2BackendClient.GetLayersCarbonAsync(layers); }
                catch (Exception ex) { mineErr = ex.Message; }
            }
            try { cat = await Ver2BackendClient.GetAssemblyCarbonAsync(a.AssemblyId); }
            catch (Exception ex) { catErr = ex.Message; }

            g.Children.Clear();
            string fn = _optPick?.TypeFacts?.Function ?? "";
            QueryCheckStatus? Limit(CarbonResult? r) => r?.KgCo2eM2 is double && CarbonCheck(fn, r, "") is var (s, _, _) ? s : null;
            CarbonCell(g, 0, mine, mineErr, Limit(mine));
            CarbonCell(g, 1, cat, catErr, Limit(cat));
            if (CarbonCheck(fn, null, "") is var (_, limReq, _))
                extra.Children.Add(new TextBlock
                {
                    Text = "Project requirement: " + limReq, FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = SpecSynthTheme.Muted,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                });
            if (mine?.KgCo2eM2 is double m && cat?.KgCo2eM2 is double c)
            {
                double diff = c - m;
                extra.Children.Add(new TextBlock
                {
                    Text = $"catalogue {(diff >= 0 ? "+" : "−")}{Math.Abs(diff).ToString("0.#", CultureInfo.InvariantCulture)} kg CO2e/m² · {(Math.Abs(diff) < 0.05 ? "same" : diff < 0 ? "lower" : "higher")}",
                    FontFamily = SpecSynthTheme.Mono, FontSize = 10, Foreground = SpecSynthTheme.Muted, Margin = new Thickness(0, 2, 0, 0)
                });
            }
            if (mine != null || cat != null)
            {
                var detail = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                if (mine != null) AddCarbonLayers(detail, "YOUR WALL", mine);
                if (cat != null) AddCarbonLayers(detail, "CATALOGUE WALL", cat);
                detail.Children.Add(Note("GWP-total counts carbon stored in timber, cork or wood fibre as negative in A1–A3. It is released again at end of life (C3/C4), so don't rank bio-based and mineral walls on A1–A3 alone.", SpecSynthTheme.Muted));
                extra.Children.Add(new Expander
                {
                    Header = new TextBlock { Text = "Carbon layer by layer", Foreground = SpecSynthTheme.Muted, FontSize = 11 },
                    Content = detail, Margin = new Thickness(0, 4, 0, 0), Foreground = SpecSynthTheme.Muted
                });
            }
        }

        private static void CarbonCell(Grid g, int side, CarbonResult? r, string error, QueryCheckStatus? limitStatus = null)
        {
            if (r == null) { AddTextCell(g, side, "", QueryCheckStatus.CannotVerify, error); return; }
            if (r.KgCo2eM2 is double v)
                AddTextCell(g, side, v.ToString("0.#", CultureInfo.InvariantCulture) + " kg CO2e/m²", limitStatus,
                    $"all {r.TotalLayers} layers have an EPD · {r.Status.Replace('_', ' ')}");
            else
                AddTextCell(g, side, "", QueryCheckStatus.CannotVerify,
                    $"{r.CoveredLayers} of {r.TotalLayers} layers have an EPD" +
                    (r.CoveredSum is double s ? $" (those layers: {s.ToString("0.#", CultureInfo.InvariantCulture)} kg CO2e/m², not a wall total)" : ""));
        }

        private static void AddCarbonLayers(StackPanel sp, string title, CarbonResult r)
        {
            sp.Children.Add(LayerVisuals.Tiny(title, SpecSynthTheme.Muted));
            foreach (CarbonLayer l in r.Layers)
            {
                string val = l.KgCo2eM2 is double k ? k.ToString("0.##", CultureInfo.InvariantCulture) + " kg CO2e/m²" : "CANNOT VERIFY";
                string how = l.KgCo2eM2 is null ? l.Notes : $"{l.Method} · {l.Status.Replace('_', ' ')}" + (l.EpdReference == "" ? "" : " · EPD " + l.EpdReference) + (l.Notes == "" ? "" : " · " + l.Notes);
                sp.Children.Add(new TextBlock
                {
                    Text = $"{l.Label}: {val}", Foreground = SpecSynthTheme.Ink, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
                    ToolTip = l.SourceUrl == "" ? null : l.SourceUrl
                });
                sp.Children.Add(new TextBlock { Text = how, Foreground = SpecSynthTheme.Muted, FontSize = 9.5, TextWrapping = TextWrapping.Wrap });
            }
        }

        private static Grid TwoColumns()
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return g;
        }

        private static void AddCell(Grid g, int side, double? v, string unit, string fmt, QueryCheckStatus? status, string source) =>
            AddTextCell(g, side, v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) + " " + unit : "",
                v.HasValue ? status : QueryCheckStatus.CannotVerify, source);

        /// <summary>One side of a row. Empty value → CANNOT VERIFY. status null = no limit to check against.</summary>
        private static void AddTextCell(Grid g, int side, string value, QueryCheckStatus? status, string source)
        {
            if (string.IsNullOrWhiteSpace(value)) status = QueryCheckStatus.CannotVerify;
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "–" : value, Foreground = SpecSynthTheme.Ink, FontSize = 13, FontWeight = FontWeights.SemiBold,
                FontFamily = SpecSynthTheme.Mono, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value
            });
            if (status is QueryCheckStatus s)
            {
                string text = QueryCheckRules.StatusText(s);
                var pill = SpecSynthTheme.CreateStatusPill(text, s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CV");
                pill.HorizontalAlignment = HorizontalAlignment.Left;
                pill.Margin = new Thickness(0, 3, 0, 0);
                sp.Children.Add(pill);
            }
            else sp.Children.Add(LayerVisuals.Tiny("no limit set", SpecSynthTheme.TextEyebrow));
            sp.Children.Add(new TextBlock { Text = source, Foreground = SpecSynthTheme.Muted, FontSize = 9.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var b = new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6)
            };
            Grid.SetColumn(b, side == 0 ? 0 : 2);
            g.Children.Add(b);
        }

        // ---------------------------------------------------------------- audit F10: where the wall is

        /// <param name="inBox">2026-12-12: inside the open / close box of ① Your wall (the box has the title): no own title or frame.</param>
        private static UIElement WhereCard(WallGeometryFacts geo, bool inBox = false)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            if (!inBox) sp.Children.Add(LayerVisuals.Tiny("WHERE THIS WALL IS · READ FROM REVIT", SpecSynthTheme.Muted));
            sp.Children.Add(WhereLine("Net area", geo.NetAreaM2 is double a ? a.ToString("0.0#", CultureInfo.InvariantCulture) + " m²" : "", geo.AreaNote));
            sp.Children.Add(WhereLine("Exterior face looks",
                geo.AzimuthDeg is double az ? $"{geo.Compass} · {az.ToString("0", CultureInfo.InvariantCulture)}° from true north" : "", geo.AzimuthNote));
            sp.Children.Add(WhereLine("Level",
                geo.LevelName == "" ? "" : geo.LevelName + (geo.LevelElevationM is double e ? $" ({(e >= 0 ? "+" : "")}{e.ToString("0.00", CultureInfo.InvariantCulture)} m)" : ""),
                geo.LevelNote));
            if (inBox) { sp.Margin = new Thickness(0); return sp; }
            return new Border
            {
                Child = sp, Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 8, 0, 8)
            };
        }

        private static UIElement WhereLine(string key, string value, string note)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0), ToolTip = note == "" ? null : note };
            var k = new TextBlock { Text = key, Foreground = SpecSynthTheme.Muted, FontSize = 11, Width = 112 };
            DockPanel.SetDock(k, Dock.Left);
            row.Children.Add(k);
            if (value == "")
            {
                var pill = SpecSynthTheme.CreateStatusPill("CANNOT VERIFY", "CV");
                pill.HorizontalAlignment = HorizontalAlignment.Left;
                var inner = new StackPanel();
                inner.Children.Add(pill);
                inner.Children.Add(new TextBlock { Text = note.Replace("CANNOT VERIFY: ", ""), Foreground = SpecSynthTheme.Muted, FontSize = 9.5, TextWrapping = TextWrapping.Wrap });
                row.Children.Add(inner);
            }
            else
            {
                var v = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
                v.Inlines.Add(new Run(value) { Foreground = SpecSynthTheme.Ink });
                if (note != "") v.Inlines.Add(new Run("\n" + note) { Foreground = SpecSynthTheme.Muted, FontSize = 9.5 });
                row.Children.Add(v);
            }
            return row;
        }
    }
}

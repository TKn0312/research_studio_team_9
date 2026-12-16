using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.Requirements;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// 2026-12-13 (user: "Show embodied carbon box under your wall, fine-tune, create tabs and under project as well"):
    /// an EMBODIED CARBON · A1–A3 box (kg CO2e per m² of wall, EPD GWP-total) in ① Your wall, ③ Fine-tune / ④ Create
    /// (Your new wall) and in 1 · Project's headline boxes. Same rule as everywhere else in ver2: a whole-wall value only
    /// when every layer has an EPD (backend carbon_ver2.py), otherwise CANNOT VERIFY with how many layers have one.
    /// PASS / FAIL only when the project has a carbon limit (CarbonCheck, Requirements.cs). Nothing is estimated.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        /// <summary>Catalogue wall id → EPD carbon (null = backend not reachable). Filled once per wall.</summary>
        private readonly Dictionary<string, CarbonResult?> _asmCarbon = new();
        private readonly HashSet<string> _asmCarbonLoading = new();

        private static string Kg(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        /// <summary>One box across the full width (under a row of two boxes).</summary>
        private static UIElement FullWidthTile(Border tile)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 1, Margin = new Thickness(0, 0, -6, 4) };
            g.Children.Add(tile);
            return g;
        }

        /// <summary>Box colour and the first part of its foot from the project carbon limit (none → no colour).</summary>
        private (Brush? Colour, string Head) CarbonLimitLook(string function, CarbonResult? c, double? value)
        {
            if (RequirementBuilder.ProjectCarbonLimit(_req, function) is not ProjectRequirement lim)
                return (value == null ? SpecSynthTheme.CannotVerify : null, value == null ? "CANNOT VERIFY" : "");
            string max = "max " + lim.MaximumAllowedValue.ToString("0.#", CultureInfo.InvariantCulture);
            if (value is not double v) return (SpecSynthTheme.CannotVerify, "CANNOT VERIFY · " + max);
            bool pass = v <= lim.MaximumAllowedValue + 0.05;
            return (pass ? SpecSynthTheme.Teal : SpecSynthTheme.Red, VsLimit(v, lim.MaximumAllowedValue, "0.#"));   // 2026-12-16: "420 < 510", was "PASS · max 510"
        }

        private static string DotJoin(params string[] parts) => string.Join(" · ", parts.Where(p => p != ""));

        private InsightType? PickedInsightType() =>
            long.TryParse(_optPick?.WallTypeId, out long id) ? _insightsData?.Types.FirstOrDefault(t => t.Facts.TypeId == id) : null;

        /// <summary>The picked wall's EPD carbon, read once (same values as stage 1's carbon section).</summary>
        private CarbonResult? PickedWallCarbon(out string missing)
        {
            InsightType? t = PickedInsightType();
            if (t == null) { missing = "read the project first (1 · Project › Check compliance)"; return null; }
            if (!t.LayerProducts.Any(p => p.VariantId != null)) { missing = "no layer uses a material imported by SpecSynth, so no EPD is linked"; return null; }
            if (_typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c))
            {
                missing = c == null ? "EPD values not read (is the AI backend running?)" : "";
                return c;
            }
            missing = "reading EPD values…";
            if (!_typeCarbonLoading)
            {
                List<InsightType> linked = _insightsData!.Types.Where(x => x.LayerProducts.Any(p => p.VariantId != null)).ToList();
                Dispatcher.BeginInvoke(new Action(() => { if (!_typeCarbonLoading) { LoadTypeCarbon(linked); RenderOptimise(); } }));
            }
            return null;
        }

        /// <summary>① Your wall: the wall as it is in Revit.</summary>
        private Border CurrentWallCarbonTile()
        {
            CarbonResult? c = PickedWallCarbon(out string missing);
            double? v = c?.KgCo2eM2;
            var (col, head) = CarbonLimitLook(_optWallFunction, c, v);
            string foot = v != null ? DotJoin(head, "EPD A1–A3, every layer")
                : c != null ? DotJoin(head, $"{c.CoveredLayers} of {c.TotalLayers} layers have an EPD" + (c.CoveredSum is double s ? $" ({Kg(s)} kg so far)" : ""))
                : DotJoin(head, missing);
            return Tile("EMBODIED CARBON · A1–A3", v is double x ? Kg(x) : "?", v != null ? "kg CO2e/m²" : "", col, foot);
        }

        /// <summary>③ Fine-tune / ④ Create: the new wall (a catalogue wall, or your wall with one layer changed or added).</summary>
        private Border NewWallCarbonTile(FixChoice ch)
        {
            double? v = null;
            string why;
            CarbonResult? c = null;
            if (ch.Wall != null)
            {
                string id = ch.Wall.AssemblyId;
                if (_asmCarbon.TryGetValue(id, out c))
                {
                    v = c?.KgCo2eM2;
                    why = c == null ? "EPD values not read (is the AI backend running?)"
                        : v != null ? "EPD A1–A3, every layer (catalogue wall)" : $"{c.CoveredLayers} of {c.TotalLayers} layers have an EPD";
                }
                else { why = "reading EPD values…"; LoadAsmCarbon(id); }
            }
            else
            {
                // your wall with one layer changed (or a new one added): the other layers' EPD + the new layer's EPD × thickness
                EpdInsulation? epd = ChoiceEpd(ch);
                double? layerKg = epd != null ? epd.GwpPerM3 * ch.LayerMm / 1000.0 : null;
                if (_expEpd == null && !_expEpdLoading) Dispatcher.BeginInvoke(new Action(LoadEpdInsulations));
                string layerText = layerKg is double lk ? $"new layer {Kg(lk)} kg" : _expEpd == null && _expEpdLoading ? "reading EPD values…" : "new layer: no EPD";
                CarbonResult? wallC = PickedWallCarbon(out string missing);
                InsightType? t = PickedInsightType();
                List<BaselineAssemblyLayer> kept = _optWall?.Layers.Where(l => !IsAddedLayer(l.LayerOrder)).ToList() ?? new();
                int? changed = IsAddedLayer(_optLayer) ? null : _optLayer;
                if (wallC == null || t == null) why = DotJoin(layerText, "other layers: " + missing);
                else if (wallC.Layers.Count != kept.Count || (changed is int co && (co < 1 || co > wallC.Layers.Count)))
                    why = DotJoin(layerText, "the other layers can't be matched to their EPD");
                else
                {
                    var others = wallC.Layers.Where((_, i) => changed != i + 1).ToList();
                    int withEpd = others.Count(l => l.KgCo2eM2 != null);
                    if (withEpd == others.Count && layerKg is double k)
                    {
                        v = others.Sum(l => l.KgCo2eM2!.Value) + k;
                        why = DotJoin(layerText, $"other layers {Kg(others.Sum(l => l.KgCo2eM2!.Value))} kg");
                    }
                    else why = DotJoin(layerText, $"{withEpd} of {others.Count} other layers have an EPD");
                }
            }
            var (col, head) = CarbonLimitLook(_optWallFunction, c, v);
            string now = _optWall != null && PickedInsightType() is { } pt && _typeCarbon.TryGetValue(pt.Facts.TypeId, out CarbonResult? cn) && cn?.KgCo2eM2 is double nk
                ? $"now {Kg(nk)}" : "";
            return Tile("EMBODIED CARBON · A1–A3", v is double x ? Kg(x) : "?", v != null ? "kg CO2e/m²" : "", col, DotJoin(head, why, now));
        }

        /// <summary>The catalogue insulation (with EPD) this option came from, or null (generic material: no EPD).</summary>
        private EpdInsulation? ChoiceEpd(FixChoice ch)
        {
            if (_expEpd == null || ch.Kind != KindReal) return null;
            return _expEpd.FirstOrDefault(e => e.ProductId != "" && ch.Evidence.Contains("(" + e.ProductId + ")", StringComparison.Ordinal))
                ?? _expEpd.Where(e => e.ProductName != "" && ch.Material.StartsWith(e.ProductName, StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(e => e.ProductName.Length).FirstOrDefault();
        }

        private async void LoadAsmCarbon(string assemblyId)
        {
            if (!_asmCarbonLoading.Add(assemblyId)) return;
            CarbonResult? r;
            try { r = await Ver2BackendClient.GetAssemblyCarbonAsync(assemblyId); }
            catch { r = null; }
            _asmCarbon[assemblyId] = r;
            _asmCarbonLoading.Remove(assemblyId);
            RenderOptimise();
        }

        /// <summary>1 · Project: total embodied carbon of the walls in the chosen group (only wall types with an EPD for every layer).</summary>
        private Border ProjectCarbonTile(ProjectInsightsData d)
        {
            const string label = "EMBODIED CARBON · A1–A3";
            List<InsightType> linked = d.Types.Where(t => t.LayerProducts.Any(p => p.VariantId != null)).ToList();
            if (linked.Count == 0)
                return Tile(label, "?", "", SpecSynthTheme.CannotVerify, "CANNOT VERIFY: no layer uses a material imported by SpecSynth, so no EPD is linked");
            if (linked.Any(t => !_typeCarbon.ContainsKey(t.Facts.TypeId)))
            {
                if (!_typeCarbonLoading && _insightsData != null)
                {
                    List<InsightType> all = _insightsData.Types.Where(t => t.LayerProducts.Any(p => p.VariantId != null)).ToList();
                    Dispatcher.BeginInvoke(new Action(() => { if (!_typeCarbonLoading) LoadTypeCarbon(all); }));
                }
                return Tile(label, "…", "", null, "reading EPD values…");
            }
            if (linked.Any(t => _typeCarbon[t.Facts.TypeId] == null))
                return Tile(label, "?", "", SpecSynthTheme.CannotVerify, "CANNOT VERIFY: EPD values not read (is the AI backend running?)");
            var full = d.Types.Where(t => _typeCarbon.TryGetValue(t.Facts.TypeId, out CarbonResult? c) && c?.KgCo2eM2 != null).ToList();
            if (full.Count == 0)
                return Tile(label, "?", "", SpecSynthTheme.CannotVerify, $"CANNOT VERIFY: none of the {d.Types.Count} wall types has an EPD for every layer");
            double total = full.Sum(t => _typeCarbon[t.Facts.TypeId]!.KgCo2eM2!.Value * t.AreaM2);
            double area = full.Sum(t => t.AreaM2);
            string foot = $"{full.Count} of {d.Types.Count} wall types · {area:0} m² of {d.AreaM2:0} m²" +
                          (area < d.AreaM2 - 0.5 ? " · the rest: CANNOT VERIFY (no EPD for every layer)" : "");
            return Tile(label, (total / 1000).ToString("0.0", CultureInfo.InvariantCulture), "t CO2e",
                area < d.AreaM2 - 0.5 ? SpecSynthTheme.Amber : null, foot);
        }
    }
}

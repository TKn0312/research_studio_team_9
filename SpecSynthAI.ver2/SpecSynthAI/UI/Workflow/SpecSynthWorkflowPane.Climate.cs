using Microsoft.Win32;

using SpecSynthAI.Services;

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Climate Analysis (2026-12-05), Optimise step card "Climate: heat loss and sun on this wall".
    /// The user chooses an EPW weather file (nothing is downloaded). For the picked wall: H = U·A, yearly fabric heat
    /// loss from heating degree-days (base 18 °C) and yearly sun on the facade for the direction it faces
    /// (Services/ClimateEstimator.cs). Shown as a simplified estimate; the CTE climate zone is shown for context.
    /// The same weather file feeds the Project step's summary. Nothing in the model is changed.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        // kept for the Revit session (static: survives closing and reopening the pane)
        private static EpwClimate? _epw;
        private static double _epwHdd;
        private bool _climateOpen;

        private Button EpwButton(Action after)
        {
            var b = SpecSynthTheme.CreateSecondaryButton(_epw == null ? "Choose weather file (.epw)…" : "Change weather file…");
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(0, 6, 0, 0);
            b.Click += (_, _) =>
            {
                var dlg = new OpenFileDialog { Filter = "EnergyPlus weather (*.epw)|*.epw", Title = "Weather file for the project site" };
                if (dlg.ShowDialog() != true) return;
                try
                {
                    _epw = ClimateEstimator.Load(dlg.FileName);
                    _epwHdd = ClimateEstimator.HeatingDegreeDays(_epw);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Couldn't read that weather file: " + ex.Message, "SpecSynth AI.ver2", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                after();
            };
            return b;
        }

        private UIElement EpwLine()
        {
            if (_epw == null)
                return Note("No weather file chosen. Download the EPW for your site (for example from climate.onebuilding.org) and choose it here.", SpecSynthTheme.Muted);
            var tb = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Muted, Margin = new Thickness(0, 6, 0, 0) };
            tb.Inlines.Add(new System.Windows.Documents.Run(_epw.Label) { Foreground = SpecSynthTheme.Ink });
            tb.Inlines.Add(new System.Windows.Documents.Run($" · {System.IO.Path.GetFileName(_epw.Path)} · heating degree-days {_epwHdd.ToString("0", CultureInfo.InvariantCulture)} K·d (base {ClimateEstimator.HddBaseC:0} °C)"));
            return tb;
        }

        private UIElement ClimateCard()
        {
            var body = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var exp = new Expander
            {
                Header = new TextBlock { Text = "Climate: heat loss and sun (estimate)", Foreground = SpecSynthTheme.Ink, FontSize = 12, FontWeight = FontWeights.SemiBold },
                Content = body, IsExpanded = _climateOpen, Foreground = SpecSynthTheme.Muted
            };
            exp.Expanded += (_, _) => _climateOpen = true;
            exp.Collapsed += (_, _) => _climateOpen = false;

            body.Children.Add(EpwButton(() => { _climateOpen = true; RenderOptimise(); }));
            body.Children.Add(EpwLine());
            if (_epw == null) return Panel(exp);

            WallGeometryFacts? geo = _optPick?.Geometry;
            double? u = _optPick?.TypeFacts?.UValue ?? _optWallU;
            WallClimateEstimate e = ClimateEstimator.ForWall(_epw, u, geo?.NetAreaM2, geo?.AzimuthDeg, _epwHdd);

            var tiles = new UniformGrid2();
            tiles.Add(Tile("H = U·A", e.HeatLossCoefficientWK is double h ? h.ToString("0.0", CultureInfo.InvariantCulture) : "–", "W/K", null,
                u is double uu && geo?.NetAreaM2 is double a ? $"{uu:0.###} W/m²K × {a:0.#} m²" : "needs U and area"));
            tiles.Add(Tile("HEAT LOSS / YEAR", e.HeatLossKWhYear is double q ? q.ToString("0", CultureInfo.InvariantCulture) : "–", "kWh", null,
                e.HeatLossKWhM2Year is double qm ? $"{qm:0.#} kWh per m² of wall" : "needs a U-value"));
            tiles.Add(Tile("SUN ON FACADE", e.IrradianceKWhM2Year is double s ? s.ToString("0", CultureInfo.InvariantCulture) : "–", "kWh/m²·yr", null,
                geo?.AzimuthDeg is double az ? $"faces {geo.Compass} · {az:0}°" + (e.IrradianceKWhYear is double st ? $" · {st:0} kWh on the whole wall" : "") : "needs the facing direction"));
            body.Children.Add(tiles.Build());
            if (e.Missing.Count > 0)
                body.Children.Add(Note("CANNOT VERIFY: " + string.Join(", ", e.Missing) + " missing.", SpecSynthTheme.Amber));
            if (geo != null && geo.AzimuthNote.Contains("not Exterior", StringComparison.OrdinalIgnoreCase))
                body.Children.Add(Note(geo.AzimuthNote, SpecSynthTheme.Amber));

            if (_req.Province != "")
            {
                CteData? cte = CteData.Load(out _);
                if (cte?.ZoneFor(_req.Province, _req.AltitudeM) is CteClimateZone z)
                    body.Children.Add(Note($"CTE climate zone {z.Zone} for {_req.Province} at {_req.AltitudeM:0} m ({z.Source}). The weather file is your choice; check it is for this site.", SpecSynthTheme.Muted));
            }
            body.Children.Add(Note("Simplified estimate, not an energy simulation: steady-state heat loss Q = U·A·HDD·24/1000 (no thermal bridges, solar or internal gains); " +
                                   "sun on the facade = direct sun on the plane + half the sky diffuse + 20 % ground reflection, from the EPW hourly values.", SpecSynthTheme.Muted));
            return Panel(exp);
        }
    }
}

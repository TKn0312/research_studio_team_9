using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SpecSynthAI.Services
{
    /// <summary>An EnergyPlus weather file (EPW) read into memory: location + 8760 hourly values.</summary>
    public sealed class EpwClimate
    {
        public string Path { get; init; } = "";
        public string City { get; init; } = "";
        public string Country { get; init; } = "";
        public string Source { get; init; } = "";
        public double LatitudeDeg { get; init; }
        public double LongitudeDeg { get; init; }   // east positive (EPW convention)
        public double TimeZoneH { get; init; }
        public double ElevationM { get; init; }
        public double[] DryBulbC { get; init; } = Array.Empty<double>();
        public double[] GhiWhM2 { get; init; } = Array.Empty<double>();
        public double[] DniWhM2 { get; init; } = Array.Empty<double>();
        public double[] DhiWhM2 { get; init; } = Array.Empty<double>();
        public int[] Month { get; init; } = Array.Empty<int>();
        public int[] Day { get; init; } = Array.Empty<int>();
        public int[] Hour { get; init; } = Array.Empty<int>();
        public string Label => $"{City}{(Country == "" ? "" : ", " + Country)} · {LatitudeDeg.ToString("0.00", CultureInfo.InvariantCulture)}°, {LongitudeDeg.ToString("0.00", CultureInfo.InvariantCulture)}° · {ElevationM.ToString("0", CultureInfo.InvariantCulture)} m";
    }

    /// <summary>Simplified yearly estimate for one wall. Every number states its rule in the UI.</summary>
    public sealed class WallClimateEstimate
    {
        public double? HeatLossCoefficientWK { get; init; }   // H = U·A
        public double? HeatLossKWhYear { get; init; }          // H · HDD · 24 / 1000
        public double? HeatLossKWhM2Year { get; init; }        // U · HDD · 24 / 1000
        public double? IrradianceKWhM2Year { get; init; }      // on the facade plane
        public double? IrradianceKWhYear { get; init; }        // × area
        public List<string> Missing { get; } = new();
    }

    /// <summary>
    /// Climate Analysis (ver2 Assistant, 2026-12-05). Simplified, labelled as an estimate:
    ///  * heating degree-days, base 18 °C, from the EPW hourly dry-bulb temperature: HDD = Σ max(0, 18 − T) / 24;
    ///  * steady-state fabric heat loss of the wall: Q = U · A · HDD · 24 / 1000 kWh/year (no solar gains on the wall,
    ///    no thermal bridges, no internal gains, constant 18 °C base);
    ///  * yearly solar irradiation on the vertical facade from the EPW's DNI / DHI / GHI: beam on the plane +
    ///    isotropic sky diffuse (DHI/2) + ground reflection (GHI · 0.2 / 2). Sun position: NOAA approximation.
    /// The user picks the EPW file; nothing is downloaded. Nothing in the model is changed.
    /// </summary>
    public static class ClimateEstimator
    {
        public const double HddBaseC = 18.0;
        public const double GroundAlbedo = 0.2;

        public static EpwClimate Load(string path)
        {
            if (!File.Exists(path)) throw new InvalidDataException("File not found: " + path);
            string[] lines = File.ReadAllLines(path);
            if (lines.Length < 8 + 8760 || !lines[0].StartsWith("LOCATION", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This is not a full-year EPW weather file (needs a LOCATION line and 8760 hourly rows).");
            string[] loc = lines[0].Split(',');
            double D(string s) => double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
            int n = 8760;
            var t = new double[n]; var ghi = new double[n]; var dni = new double[n]; var dhi = new double[n];
            var mo = new int[n]; var dy = new int[n]; var hr = new int[n];
            int row = 0;
            for (int i = 8; i < lines.Length && row < n; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] f = lines[i].Split(',');
                if (f.Length < 16) throw new InvalidDataException($"Row {i + 1} has too few columns for an EPW file.");
                mo[row] = (int)D(f[1]); dy[row] = (int)D(f[2]); hr[row] = (int)D(f[3]);
                t[row] = D(f[6]); ghi[row] = Clean(D(f[13])); dni[row] = Clean(D(f[14])); dhi[row] = Clean(D(f[15]));
                if (t[row] >= 99.9) throw new InvalidDataException($"Row {i + 1} has a missing temperature (99.9).");
                row++;
            }
            if (row < n) throw new InvalidDataException($"Only {row} hourly rows found; an EPW year has 8760.");
            return new EpwClimate
            {
                Path = path, City = loc.Length > 1 ? loc[1].Trim() : "", Country = loc.Length > 3 ? loc[3].Trim() : "",
                Source = loc.Length > 4 ? loc[4].Trim() : "",
                LatitudeDeg = D(loc[6]), LongitudeDeg = D(loc[7]), TimeZoneH = D(loc[8]), ElevationM = D(loc[9]),
                DryBulbC = t, GhiWhM2 = ghi, DniWhM2 = dni, DhiWhM2 = dhi, Month = mo, Day = dy, Hour = hr
            };
        }

        // EPW marks missing radiation as 9999.
        private static double Clean(double v) => v >= 9998 || v < 0 ? 0 : v;

        public static double HeatingDegreeDays(EpwClimate c, double baseC = HddBaseC) =>
            c.DryBulbC.Sum(t => Math.Max(0, baseC - t)) / 24.0;

        private static readonly int[] CumDays = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 };

        /// <summary>Sun altitude and azimuth (degrees; azimuth from north, clockwise) at local standard time.</summary>
        public static (double AltitudeDeg, double AzimuthDeg) SunPosition(double latDeg, double lonDeg, double tzH, int dayOfYear, double hourLocal)
        {
            double g = 2 * Math.PI / 365.0 * (dayOfYear - 1 + (hourLocal - 12) / 24.0);
            double eqt = 229.18 * (0.000075 + 0.001868 * Math.Cos(g) - 0.032077 * Math.Sin(g) - 0.014615 * Math.Cos(2 * g) - 0.040849 * Math.Sin(2 * g));
            double decl = 0.006918 - 0.399912 * Math.Cos(g) + 0.070257 * Math.Sin(g) - 0.006758 * Math.Cos(2 * g)
                          + 0.000907 * Math.Sin(2 * g) - 0.002697 * Math.Cos(3 * g) + 0.00148 * Math.Sin(3 * g);
            double tst = hourLocal * 60 + eqt + 4 * lonDeg - 60 * tzH;
            double ha = (tst / 4.0 - 180.0) * Math.PI / 180.0;
            double lat = latDeg * Math.PI / 180.0;
            double cosZ = Math.Clamp(Math.Sin(lat) * Math.Sin(decl) + Math.Cos(lat) * Math.Cos(decl) * Math.Cos(ha), -1, 1);
            double alt = 90 - Math.Acos(cosZ) * 180 / Math.PI;
            double az = Math.Atan2(Math.Sin(ha), Math.Cos(ha) * Math.Sin(lat) - Math.Tan(decl) * Math.Cos(lat)) * 180 / Math.PI + 180;
            return (alt, (az % 360 + 360) % 360);
        }

        /// <summary>Yearly irradiation on a vertical surface whose outward normal points to <paramref name="facadeAzimuthDeg"/>, kWh/m².</summary>
        public static double FacadeIrradianceKWhM2(EpwClimate c, double facadeAzimuthDeg)
        {
            double sum = 0, w = facadeAzimuthDeg * Math.PI / 180;
            for (int i = 0; i < c.DryBulbC.Length; i++)
            {
                int doy = CumDays[Math.Clamp(c.Month[i], 1, 12) - 1] + c.Day[i];
                var (alt, az) = SunPosition(c.LatitudeDeg, c.LongitudeDeg, c.TimeZoneH, doy, c.Hour[i] - 0.5);
                double beam = 0;
                if (alt > 0)
                {
                    double cosTheta = Math.Cos(alt * Math.PI / 180) * Math.Cos(az * Math.PI / 180 - w);
                    beam = c.DniWhM2[i] * Math.Max(0, cosTheta);
                }
                sum += beam + c.DhiWhM2[i] * 0.5 + c.GhiWhM2[i] * GroundAlbedo * 0.5;
            }
            return sum / 1000.0;
        }

        public static WallClimateEstimate ForWall(EpwClimate c, double? u, double? areaM2, double? azimuthDeg, double? hdd = null)
        {
            double h = hdd ?? HeatingDegreeDays(c);
            double? irr = azimuthDeg is double az ? FacadeIrradianceKWhM2(c, az) : null;
            var e = new WallClimateEstimate
            {
                HeatLossCoefficientWK = u is double uu && areaM2 is double a ? uu * a : null,
                HeatLossKWhYear = u is double u1 && areaM2 is double a1 ? u1 * a1 * h * 24 / 1000.0 : null,
                HeatLossKWhM2Year = u is double u2 ? u2 * h * 24 / 1000.0 : null,
                IrradianceKWhM2Year = irr,
                IrradianceKWhYear = irr is double i && areaM2 is double a2 ? i * a2 : null
            };
            if (u == null) e.Missing.Add("U-value (a layer has no λ)");
            if (areaM2 == null) e.Missing.Add("wall area");
            if (azimuthDeg == null) e.Missing.Add("facing direction");
            return e;
        }
    }
}

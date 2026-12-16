using System;
using System.Collections.Generic;
using System.Linq;

namespace SpecSynthAI.Services
{
    /// <summary>One placed wall for Project Insights: area and facing direction read from Revit (WallGeometryReader).</summary>
    public sealed class InsightWall
    {
        public long Id { get; init; }
        public double? AreaM2 { get; init; }
        public double? AzimuthDeg { get; init; }
        public string Compass { get; init; } = "";
        /// <summary>2026-12-14: finish walls on this wall's faces (part of this wall: coloured and shown with it).</summary>
        public List<long> AttachedIds { get; init; } = new();
        /// <summary>The finish wall types layered on this wall, "exterior|interior" ("" = none).</summary>
        public string BuildUp { get; init; } = "";
        /// <summary>True for the wall whose build-up the type's U-value and thickness were read from.</summary>
        public bool Representative { get; init; }
    }

    /// <summary>One wall type with its placed walls, the model-check facts and layer data completeness.</summary>
    public sealed class InsightType
    {
        public ModelWallFacts Facts { get; init; } = new();
        public List<InsightWall> Walls { get; init; } = new();
        public int LayerCount { get; init; }
        public int LayersWithLambda { get; init; }
        public List<WallLayerProduct> LayerProducts { get; init; } = new();
        public double AreaM2 => Walls.Sum(w => w.AreaM2 ?? 0);
        public int WallsWithoutArea => Walls.Count(w => w.AreaM2 == null);
    }

    public sealed class ProjectInsightsData
    {
        public string DocumentTitle { get; init; } = "";
        public List<InsightType> Types { get; init; } = new();
        public int WallCount => Types.Sum(t => t.Walls.Count);
        public double AreaM2 => Types.Sum(t => t.AreaM2);
    }

    /// <summary>
    /// Project Insights (ver2 Assistant step 6, 2026-12-05): read-only summaries of all walls in the model.
    /// Pure arithmetic on facts read by the model check, so it can be tested without Revit.
    /// </summary>
    public static class ProjectInsightsCalc
    {
        /// <summary>Area-weighted mean U over types that have a U and an area; also the area that was left out.</summary>
        public static (double? U, double CountedM2, double LeftOutM2) AreaWeightedU(IEnumerable<InsightType> types)
        {
            double sum = 0, area = 0, left = 0;
            foreach (InsightType t in types)
            {
                if (t.Facts.UValue is double u && t.AreaM2 > 0) { sum += u * t.AreaM2; area += t.AreaM2; }
                else left += t.AreaM2;
            }
            return (area > 0 ? sum / area : null, area, left);
        }

        /// <summary>
        /// 2026-12-16 (3 · Results, user: "it should show values for before and now"): as <see cref="AreaWeightedU"/>, but a
        /// type without an exact U uses its safe-side U (<see cref="ModelWallFacts.UValueUpperBound"/>), so the mean is an upper
        /// bound when <c>SafeSideUsed</c>. <see cref="AreaWeightedU"/> itself is unchanged for its other callers.
        /// </summary>
        public static (double? U, double CountedM2, double LeftOutM2, bool SafeSideUsed) AreaWeightedUSafeSide(IEnumerable<InsightType> types)
        {
            double sum = 0, area = 0, left = 0; bool safe = false;
            foreach (InsightType t in types)
            {
                double? u = t.Facts.UValue ?? t.Facts.UValueUpperBound;
                if (u is double v && t.AreaM2 > 0) { sum += v * t.AreaM2; area += t.AreaM2; safe |= t.Facts.UValue == null; }
                else left += t.AreaM2;
            }
            return (area > 0 ? sum / area : null, area, left, safe);
        }

        /// <summary>Wall area per check status (PASS / FAIL / CANNOT VERIFY) for the given per-type statuses.</summary>
        public static Dictionary<QueryCheckStatus, double> AreaByStatus(IEnumerable<(InsightType Type, QueryCheckStatus Status)> checks)
        {
            var d = new Dictionary<QueryCheckStatus, double> { [QueryCheckStatus.Pass] = 0, [QueryCheckStatus.Fail] = 0, [QueryCheckStatus.CannotVerify] = 0 };
            foreach (var (t, s) in checks) d[s] += t.AreaM2;
            return d;
        }

        public static readonly string[] Compass8 = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>Area per 8-point direction the exterior face looks to; walls without a direction go under "?".</summary>
        public static Dictionary<string, double> AreaByCompass(IEnumerable<InsightType> types)
        {
            var d = Compass8.ToDictionary(c => c, _ => 0.0);
            d["?"] = 0;
            foreach (InsightWall w in types.SelectMany(t => t.Walls))
            {
                string k = w.AzimuthDeg is null || !d.ContainsKey(w.Compass) ? "?" : w.Compass;
                d[k] += w.AreaM2 ?? 0;
            }
            return d;
        }

        /// <summary>Share of layers (over all basic wall types) that have a λ, 0..1, or null when there are no layers.</summary>
        public static double? LambdaCompleteness(IEnumerable<InsightType> types)
        {
            int n = 0, k = 0;
            foreach (InsightType t in types) { n += t.LayerCount; k += t.LayersWithLambda; }
            return n == 0 ? null : (double)k / n;
        }
    }
}

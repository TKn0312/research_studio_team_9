using Autodesk.Revit.DB;

using System;
using System.Globalization;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Audit F10: where a picked wall is. Read-only facts for later climate work (Q = U·A·ΔT, orientation):
    /// net area, compass direction of the exterior face (true north) and host level.
    /// Every value carries a short note saying where it came from or why it can't be given.
    /// Nothing is calculated here that needs climate data, and nothing in the model is changed.
    /// </summary>
    public sealed class WallGeometryFacts
    {
        /// <summary>Net wall area in m² as Revit computes it (openings such as windows and doors removed).</summary>
        public double? NetAreaM2 { get; set; }
        public string AreaNote { get; set; } = "";

        /// <summary>Direction the exterior face looks at, degrees clockwise from true north (0 = N, 90 = E).</summary>
        public double? AzimuthDeg { get; set; }
        public string Compass { get; set; } = "";
        public string AzimuthNote { get; set; } = "";

        /// <summary>Angle between project north and true north read from the active site location, degrees.</summary>
        public double? TrueNorthAngleDeg { get; set; }

        public string LevelName { get; set; } = "";
        public double? LevelElevationM { get; set; }
        public string LevelNote { get; set; } = "";

        /// <summary>One line for the UI, e.g. "12.4 m² · faces SW (225°) · Level 1 (+0.00 m)".</summary>
        public string Summary()
        {
            string area = NetAreaM2 is double a ? a.ToString("0.0#", CultureInfo.InvariantCulture) + " m²" : "area ?";
            string dir = AzimuthDeg is double az ? $"faces {Compass} ({az.ToString("0", CultureInfo.InvariantCulture)}°)" : "direction ?";
            string lvl = LevelName != ""
                ? LevelName + (LevelElevationM is double e ? $" ({(e >= 0 ? "+" : "")}{e.ToString("0.00", CultureInfo.InvariantCulture)} m)" : "")
                : "level ?";
            return $"{area} · {dir} · {lvl}";
        }

        // ------------------------------------------------------------------ pure maths (tested outside Revit)

        /// <summary>Compass bearing of a plan vector whose Y axis is north and X axis is east: 0..360, clockwise.</summary>
        public static double AzimuthFromVector(double east, double north)
        {
            double deg = Math.Atan2(east, north) * 180.0 / Math.PI;
            deg %= 360.0;
            if (deg < 0) deg += 360.0;
            if (deg >= 359.95) deg = 0;   // avoid "360°" after rounding
            return deg;
        }

        private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>8-point compass label (each sector 45° wide, centred on its direction).</summary>
        public static string CompassLabel(double azimuthDeg)
        {
            double a = ((azimuthDeg % 360.0) + 360.0) % 360.0;
            return Points[(int)Math.Floor((a + 22.5) / 45.0) % 8];
        }
    }

    public static class WallGeometryReader
    {
        /// <summary>Reads area, exterior-face direction and level of one wall instance. Never throws; problems go into the notes.</summary>
        public static WallGeometryFacts Read(Document doc, Wall wall)
        {
            var f = new WallGeometryFacts();

            // ---- area: Revit's computed area (openings removed)
            try
            {
                Parameter? p = wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
                if (p != null && p.HasValue && p.AsDouble() > 0)
                {
                    f.NetAreaM2 = Math.Round(UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.SquareMeters), 2);
                    f.AreaNote = "Revit computed area of this wall (openings removed)";
                }
                else f.AreaNote = "CANNOT VERIFY: Revit reports no area for this wall";
            }
            catch (Exception ex) { f.AreaNote = "CANNOT VERIFY: " + ex.Message; }

            // ---- direction of the exterior face, relative to true north
            try
            {
                ProjectPosition pos = doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
                f.TrueNorthAngleDeg = Math.Round(pos.Angle * 180.0 / Math.PI, 2);

                if (wall.WallType.Kind != WallKind.Basic)
                    f.AzimuthNote = "CANNOT VERIFY: curtain and stacked walls have no single exterior face in Revit";
                else if (wall.Location is LocationCurve lc && lc.Curve is not Line)
                    f.AzimuthNote = "CANNOT VERIFY: curved wall, the exterior face has no single direction";
                else
                {
                    // Wall.Orientation = outward normal of the exterior face (follows a flipped wall), in project coordinates.
                    // The inverse of the active location's total transform takes project coordinates to shared
                    // coordinates, whose north is true north.
                    XYZ o = wall.Orientation;
                    XYZ t = doc.ActiveProjectLocation.GetTotalTransform().Inverse.OfVector(o);
                    double az = Math.Round(WallGeometryFacts.AzimuthFromVector(t.X, t.Y), 1);
                    f.AzimuthDeg = az;
                    f.Compass = WallGeometryFacts.CompassLabel(az);
                    bool exterior = wall.WallType.Function == WallFunction.Exterior;
                    f.AzimuthNote = (Math.Abs(pos.Angle) < 1e-9
                                        ? "true north equals project north in this file (site angle 0°; set it under Manage › Location if needed)"
                                        : $"true north from the site location (angle {f.TrueNorthAngleDeg:0.##}°)")
                                    + (exterior ? "" : "; wall type Function is not Exterior, so this direction may not face outside");
                }
            }
            catch (Exception ex) { f.AzimuthNote = "CANNOT VERIFY: " + ex.Message; }

            // ---- host level
            try
            {
                if (doc.GetElement(wall.LevelId) is Level lvl)
                {
                    f.LevelName = lvl.Name;
                    f.LevelElevationM = Math.Round(UnitUtils.ConvertFromInternalUnits(lvl.Elevation, UnitTypeId.Meters), 3);
                    f.LevelNote = "base level of the wall (elevation from the project base point)";
                }
                else f.LevelNote = "CANNOT VERIFY: wall has no base level";
            }
            catch (Exception ex) { f.LevelNote = "CANNOT VERIFY: " + ex.Message; }

            return f;
        }
    }
    /// <summary>
    /// Embodied carbon (2026-12-05): for each layer of a picked wall, the catalogue variant id that the Material
    /// Importer stored on its Revit material (extensible storage "SpecSynthProductMetadata", field ProductId).
    /// Layers with other materials get null, so their carbon is CANNOT VERIFY. Read-only.
    /// </summary>
    public static class WallLayerProductReader
    {
        public static System.Collections.Generic.List<WallLayerProduct> Read(Document doc, Wall wall)
        {
            var list = new System.Collections.Generic.List<WallLayerProduct>();
            CompoundStructure? cs = wall.WallType?.GetCompoundStructure();
            if (cs == null) return list;
            var layers = cs.GetLayers();
            for (int i = 0; i < layers.Count; i++)
            {
                CompoundStructureLayer l = layers[i];
                Material? m = doc.GetElement(l.MaterialId) as Material;
                string? id = null;
                try
                {
                    var e = m == null ? null : RevitMaterialCreationService.GetManufacturerMetadata(m);
                    if (e != null)
                    {
                        string v = e.Get<string>(e.Schema.GetField("ProductId"));
                        if (!string.IsNullOrWhiteSpace(v)) id = v.Trim();
                    }
                }
                catch { id = null; }
                list.Add(new WallLayerProduct(i + 1, m?.Name ?? $"Layer {i + 1} (no material)",
                    Math.Round(UnitUtils.ConvertFromInternalUnits(l.Width, UnitTypeId.Millimeters), 2), id));
            }
            return list;
        }
    }
}

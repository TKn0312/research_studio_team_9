using Autodesk.Revit.DB;

using System;
using System.Collections.Generic;
using System.Linq;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// 2026-12-14 (user: "When you run the 'check compliance', pick up the basic wall as well. 'Basic Wall,
    /// WS_Ext_con_150' is a major wall … Right now only finish materials are picked up"; answer: combine core +
    /// finishes). Many models build one real wall from several Revit walls placed face to face: a core
    /// (e.g. WS_Ext_Con_150) with thin finish walls (e.g. WF_Int_IPPL-001_30) on its faces. This finds them, read-only:
    /// two basic walls "touch" when a side face of one lies on a side face of the other (same plane, opposite
    /// normals, or the same cylinder for curved walls) and they overlap along their length and in height. Each thinner
    /// wall is attached to the thickest wall it touches (a finish on a finish follows it to the same core). Nothing in
    /// the model is changed.
    /// </summary>
    public sealed class LayeredWallIndex
    {
        private const double Tol = 15.0 / 304.8;          // 15 mm, in feet
        private const double MinOverlap = 300.0 / 304.8;  // 300 mm along the wall and in height

        private sealed class SideFace
        {
            public bool Planar;
            public XYZ N = XYZ.BasisX, P = XYZ.Zero;      // plane: normal (horizontal) + point
            public XYZ Axis = XYZ.Zero;                   // cylinder: axis point
            public double R;                              // cylinder: radius

            public double DistanceTo(XYZ q) => Planar
                ? Math.Abs((q - P).DotProduct(N))
                : Math.Abs(Math.Sqrt((q.X - Axis.X) * (q.X - Axis.X) + (q.Y - Axis.Y) * (q.Y - Axis.Y)) - R);
        }

        private sealed class Info
        {
            public Wall W = null!;
            public double Width;
            public SideFace? Ext, Int;
            public BoundingBoxXYZ? Box;
            public XYZ Mid = XYZ.Zero, A = XYZ.Zero, B = XYZ.Zero;
        }

        /// <summary>Core wall id → its finish walls, exterior side (core outward) and interior side (core inward).</summary>
        private readonly Dictionary<long, (List<Wall> Ext, List<Wall> Int)> _byCore = new();
        private readonly Dictionary<long, long> _coreOf = new();

        /// <summary>Ids of the finish walls attached to a core.</summary>
        public IReadOnlyCollection<long> Attached => _coreOf.Keys;

        public bool IsAttached(long wallId) => _coreOf.ContainsKey(wallId);

        public long? CoreOf(long wallId) => _coreOf.TryGetValue(wallId, out long c) ? c : null;

        public (List<Wall> Ext, List<Wall> Int)? ForCore(long coreId) =>
            _byCore.TryGetValue(coreId, out var v) ? v : null;

        /// <summary>"WF_Ext_x | WF_Int_y": which finish wall types sit on this core wall ("" = none).</summary>
        public string Signature(long coreId) =>
            ForCore(coreId) is { } a ? string.Join("+", a.Ext.Select(w => w.WallType.Name)) + "|" + string.Join("+", a.Int.Select(w => w.WallType.Name)) : "";

        public static LayeredWallIndex Build(Document doc, IEnumerable<Wall> walls)
        {
            var idx = new LayeredWallIndex();
            var infos = new List<Info>();
            foreach (Wall w in walls)
            {
                try
                {
                    if (w.WallType == null || w.WallType.Kind != WallKind.Basic) continue;
                    if (w.Location is not LocationCurve lc || lc.Curve is not (Line or Arc)) continue;
                    var inf = new Info
                    {
                        W = w, Width = w.Width, Box = w.get_BoundingBox(null),
                        A = lc.Curve.GetEndPoint(0), B = lc.Curve.GetEndPoint(1), Mid = lc.Curve.Evaluate(0.5, true),
                        Ext = Side(w, ShellLayerType.Exterior), Int = Side(w, ShellLayerType.Interior)
                    };
                    if (inf.Ext == null || inf.Int == null || inf.Box == null || inf.Width <= 0) continue;
                    infos.Add(inf);
                }
                catch { /* a wall Revit can't describe is simply not combined */ }
            }

            // neighbours: walls whose side faces touch, with how far they overlap along the wall
            var nb = infos.ToDictionary(i => i, _ => new Dictionary<Info, double>());
            for (int i = 0; i < infos.Count; i++)
                for (int j = i + 1; j < infos.Count; j++)
                    if (Touch(infos[i], infos[j]) is double ov) { nb[infos[i]][infos[j]] = ov; nb[infos[j]][infos[i]] = ov; }

            const double Thinner = 1.0 / 304.8;
            // 2026-12-15 (user, Villa62: "Highlighted red wall does not have layer 6"; a 150 mm concrete wall WS_Ext_Con_150
            // touching the 260 mm wall was taken as its finish wall): a finish wall is at most 100 mm thick and at most half
            // as thick as the wall it sits on. Thicker walls that touch are walls of their own.
            const double MaxFinish = 100.0 / 304.8;
            static bool FinishOf(Info f, Info core) => f.Width <= MaxFinish + Thinner && f.Width <= core.Width * 0.5 + Thinner;
            // a finish wall touches a thicker wall; it belongs to the thickest one it touches (for a pick on it)
            foreach (Info x in infos)
                if (nb[x].Keys.Where(n => n.Width > x.Width + Thinner && FinishOf(x, n)).OrderByDescending(n => n.Width).FirstOrDefault() is Info core)
                    idx._coreOf[x.W.Id.Value] = core.W.Id.Value;

            // 2026-12-14 later (user, Villa62: "your shows so many layers"; the red wall is WF_Int_IPPL_001_30 +
            // WS_Ext_Con_260 + WF_Int_IPPL_001_30): finish walls placed end to end along a core (one per room) are NOT
            // layers on top of each other. Each side is built band by band: band 1 = finish walls touching the core,
            // band 2 = finish walls touching band 1 on the far side, … In each band only the wall that overlaps the one
            // below it the most becomes a layer; every wall of every band is still part of the core wall (colour, pick).
            foreach (Info core in infos.Where(c => !idx._coreOf.ContainsKey(c.W.Id.Value)))
            {
                var all = new List<long>();
                List<Wall> Bands(bool exterior)
                {
                    var chosen = new List<Wall>();
                    var used = new HashSet<Info> { core };
                    Info below = core;
                    List<Info> band = nb[core].Keys.Where(n => n.Width < core.Width - Thinner && FinishOf(n, core) && OnSide(core, n, exterior)).ToList();
                    for (int k = 0; k < 4 && band.Count > 0; k++)
                    {
                        foreach (Info f in band) { used.Add(f); all.Add(f.W.Id.Value); }
                        Info pick = band.OrderByDescending(f => nb[f].TryGetValue(below, out double o) ? o : 0).ThenByDescending(f => f.Width).First();
                        chosen.Add(pick.W);
                        double reach = band.Max(f => Dist(core, f, exterior));
                        band = band.SelectMany(f => nb[f].Keys)
                                   .Where(n => !used.Contains(n) && n.Width < core.Width - Thinner && FinishOf(n, core) && OnSide(core, n, exterior) && Dist(core, n, exterior) > reach)
                                   .Distinct().ToList();
                        below = pick;
                    }
                    return chosen;
                }
                List<Wall> ext = Bands(true), inn = Bands(false);
                if (ext.Count + inn.Count == 0) continue;
                idx._byCore[core.W.Id.Value] = (ext, inn);
                idx._allByCore[core.W.Id.Value] = all.Distinct().ToList();
            }
            return idx;
        }

        /// <summary>Every finish wall on this core wall (all bands, also the ones placed end to end), for colour and picks.</summary>
        public List<long> AllAttached(long coreId) => _allByCore.TryGetValue(coreId, out var l) ? l : new List<long>();

        private readonly Dictionary<long, List<long>> _allByCore = new();

        private static double Dist(Info core, Info f, bool exterior) => (exterior ? core.Ext! : core.Int!).DistanceTo(f.Mid);

        private static bool OnSide(Info core, Info f, bool exterior)
        {
            double de = core.Ext!.DistanceTo(f.Mid), di = core.Int!.DistanceTo(f.Mid);
            return exterior ? de <= di : di < de;
        }

        private static SideFace? Side(Wall w, ShellLayerType side)
        {
            SideFace? best = null;
            double area = 0;
            foreach (Reference r in HostObjectUtils.GetSideFaces(w, side))
            {
                Face? f = w.GetGeometryObjectFromReference(r) as Face;
                if (f == null || f.Area <= area) continue;
                if (f is PlanarFace pf && Math.Abs(pf.FaceNormal.Z) < 0.01)
                    best = new SideFace { Planar = true, N = new XYZ(pf.FaceNormal.X, pf.FaceNormal.Y, 0).Normalize(), P = pf.Origin };
                else if (f is CylindricalFace cf && Math.Abs(Math.Abs(cf.Axis.Z) - 1) < 0.01)
                    best = new SideFace { Planar = false, Axis = cf.Origin, R = cf.get_Radius(0).GetLength() };
                else continue;
                area = f.Area;
            }
            return best;
        }

        /// <summary>How far two walls overlap along their length when their side faces touch (feet); null = they don't touch.</summary>
        private static double? Touch(Info a, Info b)
        {
            // boxes must meet (plus tolerance) and overlap in height
            BoundingBoxXYZ ba = a.Box!, bb = b.Box!;
            if (ba.Min.X > bb.Max.X + Tol || bb.Min.X > ba.Max.X + Tol || ba.Min.Y > bb.Max.Y + Tol || bb.Min.Y > ba.Max.Y + Tol) return null;
            if (Math.Min(ba.Max.Z, bb.Max.Z) - Math.Max(ba.Min.Z, bb.Min.Z) < MinOverlap) return null;

            foreach (SideFace fa in new[] { a.Ext!, a.Int! })
                foreach (SideFace fb in new[] { b.Ext!, b.Int! })
                {
                    if (fa.Planar != fb.Planar) continue;
                    if (fa.Planar)
                    {
                        if (fa.N.DotProduct(fb.N) > -0.995) continue;              // faces looking at each other
                        if (Math.Abs((fb.P - fa.P).DotProduct(fa.N)) > Tol) continue;  // on the same plane
                        XYZ d = new XYZ(-fa.N.Y, fa.N.X, 0);                       // along the wall
                        double a0 = Math.Min(a.A.DotProduct(d), a.B.DotProduct(d)), a1 = Math.Max(a.A.DotProduct(d), a.B.DotProduct(d));
                        double b0 = Math.Min(b.A.DotProduct(d), b.B.DotProduct(d)), b1 = Math.Max(b.A.DotProduct(d), b.B.DotProduct(d));
                        double ov = Math.Min(a1, b1) - Math.Max(a0, b0);
                        if (ov >= Math.Min(MinOverlap, 0.5 * Math.Min(a1 - a0, b1 - b0))) return ov;
                    }
                    else
                    {
                        double dx = fa.Axis.X - fb.Axis.X, dy = fa.Axis.Y - fb.Axis.Y;
                        if (Math.Sqrt(dx * dx + dy * dy) <= Tol && Math.Abs(fa.R - fb.R) <= Tol)   // same cylinder
                            return Math.Min(a.A.DistanceTo(a.B), b.A.DistanceTo(b.B));             // chord: a stand-in for the overlap
                    }
                }
            return Overlapping(a, b);
        }

        /// <summary>
        /// 2026-12-16 (user, Villa62 after "Change the wall": "revit model still have issue of the color. change the whole
        /// composition of walls shown in 'your new wall'"): when a core wall gets a thicker type it grows into the finish walls
        /// on its faces, so their faces no longer lie on its faces and they were read as walls of their own (CANNOT VERIFY,
        /// beige). Two parallel walls (or two walls on the same circle) whose thicknesses overlap by more than the tolerance,
        /// and that overlap along the wall as in <see cref="Touch"/>, count as touching too. Read-only; walls that only touch
        /// are found by <see cref="Touch"/> as before.
        /// </summary>
        private static double? Overlapping(Info a, Info b)
        {
            SideFace ae = a.Ext!, ai = a.Int!, be = b.Ext!, bi = b.Int!;
            if (ae.Planar && ai.Planar && be.Planar && bi.Planar)
            {
                XYZ n = ae.N;
                if (Math.Abs(n.DotProduct(be.N)) < 0.995) return null;                    // not parallel
                double a0 = Math.Min(ae.P.DotProduct(n), ai.P.DotProduct(n)), a1 = Math.Max(ae.P.DotProduct(n), ai.P.DotProduct(n));
                double b0 = Math.Min(be.P.DotProduct(n), bi.P.DotProduct(n)), b1 = Math.Max(be.P.DotProduct(n), bi.P.DotProduct(n));
                if (Math.Min(a1, b1) - Math.Max(a0, b0) <= Tol) return null;              // not inside each other
                XYZ d = new XYZ(-n.Y, n.X, 0);                                            // along the wall
                double s0 = Math.Min(a.A.DotProduct(d), a.B.DotProduct(d)), s1 = Math.Max(a.A.DotProduct(d), a.B.DotProduct(d));
                double t0 = Math.Min(b.A.DotProduct(d), b.B.DotProduct(d)), t1 = Math.Max(b.A.DotProduct(d), b.B.DotProduct(d));
                double ov = Math.Min(s1, t1) - Math.Max(s0, t0);
                return ov >= Math.Min(MinOverlap, 0.5 * Math.Min(s1 - s0, t1 - t0)) ? ov : null;
            }
            if (!ae.Planar && !ai.Planar && !be.Planar && !bi.Planar)
            {
                double dx = ae.Axis.X - be.Axis.X, dy = ae.Axis.Y - be.Axis.Y;
                if (Math.Sqrt(dx * dx + dy * dy) > Tol) return null;                       // not the same circle
                double r0 = Math.Min(ae.R, ai.R), r1 = Math.Max(ae.R, ai.R), q0 = Math.Min(be.R, bi.R), q1 = Math.Max(be.R, bi.R);
                if (Math.Min(r1, q1) - Math.Max(r0, q0) <= Tol) return null;
                return Math.Min(a.A.DistanceTo(a.B), b.A.DistanceTo(b.B));
            }
            return null;
        }
    }
}

using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Linq;

namespace SpecSynthAI.Events
{
    /// <summary>
    /// Assistant stage 1 (2026-12-09, user request "highlight walls which are pass, fail and cannot verify, isolate other elements"):
    /// Show3D        = open SpecSynth's own 3D view "SpecSynth - Compliance 3D" (made once, isometric), colour the chosen walls
    ///                 PASS teal / FAIL red / CANNOT VERIFY amber / no rule grey (same colours as the pane), and isolate them
    ///                 (Revit's temporary isolate: the sunglasses icon in the view bar resets it too);
    /// Clear3D       = end the isolate and remove the colours in that view;
    /// ReadSelection = the walls the user has selected in Revit, for the "Selected in Revit" group.
    /// Only that one view's graphics are changed. No model element is created, changed or deleted, so the existing
    /// Compliance Mode heatmap (active view) is not involved and its reset is not needed here.
    /// </summary>
    public partial class QueryModelCheckEventHandler
    {
        public const string Compliance3DViewName = "SpecSynth - Compliance 3D";

        /// <summary>false: Show in 3D shows only the chosen walls (user, 2026-12-11). true: the other walls stay as light see-through grey.</summary>
        public static bool ShowOtherWallsGrey = false;

        private Dictionary<long, QueryCheckStatus?> _show3d = new();
        private Action<string>? _shown3d;
        private Action<List<long>, string>? _selectionRead;

        /// <param name="statusByWall">Placed wall id → its type's status; null = no rule applies (shown grey).</param>
        public void RequestShow3D(Dictionary<long, QueryCheckStatus?> statusByWall, Action<string> done)
        {
            RequestShow3D(statusByWall, done, wholeModel: false);
        }

        /// <param name="wholeModel">
        /// 2026-12-11 (user: group "All" should show the whole model in 'SpecSynth - Compliance 3D'): true = nothing is
        /// isolated, so floors, roofs, windows etc. stay visible and only the walls get colours. false = only the walls
        /// in <paramref name="statusByWall"/> are shown (Exterior / Interior / Selected).
        /// </param>
        public void RequestShow3D(Dictionary<long, QueryCheckStatus?> statusByWall, Action<string> done, bool wholeModel)
        {
            Enqueue(Mode.Show3D); _show3d = new Dictionary<long, QueryCheckStatus?>(statusByWall); _shown3d = done;
            _show3dWholeModel = wholeModel;
            _show3dFocus = null;
        }

        /// <summary>
        /// 2026-12-12 (user: "show exterior walls and highlight the wall instead of extracting it"): every wall in
        /// <paramref name="groupWalls"/> stays in the view (isolated as before), but only the walls in
        /// <paramref name="focus"/> get their status colour; the rest of the group is light see-through grey context.
        /// </summary>
        public void RequestShow3DFocus(Dictionary<long, QueryCheckStatus?> groupWalls, IEnumerable<long> focus, Action<string> done, bool wholeModel)
        {
            RequestShow3D(groupWalls, done, wholeModel);
            _show3dFocus = new HashSet<long>(focus);
        }

        private bool _show3dWholeModel;
        private HashSet<long>? _show3dFocus;

        public void RequestClear3D(Action<string> done)
        {
            Enqueue(Mode.Clear3D); _shown3d = done;
        }

        public void RequestReadSelection(Action<List<long>, string> done)
        {
            Enqueue(Mode.ReadSelection); _selectionRead = done;
        }

        private static View3D? FindCompliance3D(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
                .FirstOrDefault(v => !v.IsTemplate && v.Name == Compliance3DViewName);

        private static Color Colour(QueryCheckStatus? s) => s switch
        {
            QueryCheckStatus.Pass => new Color(0x2E, 0xC4, 0xB6),          // teal #2EC4B6
            QueryCheckStatus.Fail => new Color(0xFF, 0x5A, 0x6E),          // red #FF5A6E
            QueryCheckStatus.CannotVerify => new Color(0xB8, 0xA8, 0x98),  // beige #B8A898 (JPMA J19-70C) (2026-12-11, was amber #FFB547)
            _ => new Color(0x9A, 0x9F, 0xAE)                               // no rule: grey
        };

        private void RunShow3D(UIApplication app)
        {
            try
            {
                UIDocument? uiDoc = app.ActiveUIDocument;
                Document? doc = uiDoc?.Document;
                if (uiDoc == null || doc == null) { _shown3d?.Invoke("Open a Revit project first."); return; }
                if (doc.IsFamilyDocument) { _shown3d?.Invoke("Open a project, not a family."); return; }

                List<ElementId> ids = _show3d.Keys.Select(i => new ElementId(i)).Where(id => doc.GetElement(id) is Wall).ToList();
                if (ids.Count == 0) { _shown3d?.Invoke("No walls to show. Read the project again."); return; }

                FillPatternElement? solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>().FirstOrDefault(x => x.GetFillPattern().IsSolidFill);

                int pass = 0, fail = 0, cv = 0, none = 0, otherWalls = 0;
                View3D? view = FindCompliance3D(doc);
                bool made = view == null;
                using (var tx = new Transaction(doc, "SpecSynth.AI - Show compliance in 3D"))
                {
                    tx.Start();
                    if (view == null)
                    {
                        ViewFamilyType? vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                            .FirstOrDefault(v => v.ViewFamily == ViewFamily.ThreeDimensional);
                        if (vft == null) { tx.RollBack(); _shown3d?.Invoke("This project has no 3D view type."); return; }
                        view = View3D.CreateIsometric(doc, vft.Id);
                        view.Name = Compliance3DViewName;
                        try { view.ViewTemplateId = ElementId.InvalidElementId; } catch { }
                        try { view.DisplayStyle = DisplayStyle.ShadingWithEdges; } catch { }
                        try { view.DetailLevel = ViewDetailLevel.Medium; } catch { }
                    }

                    if (view.IsTemporaryHideIsolateActive()) view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                    ClearWallOverrides(doc, view);

                    HashSet<long>? focus = _show3dFocus;
                    OverrideGraphicSettings? dim = null;
                    if (focus != null)
                    {
                        // same light see-through grey as the ShowOtherWallsGrey context below
                        var light = new Color(0xD5, 0xD8, 0xDF);
                        dim = new OverrideGraphicSettings();
                        dim.SetHalftone(true);
                        dim.SetSurfaceTransparency(70);
                        dim.SetProjectionLineColor(light); dim.SetCutLineColor(light);
                        if (solid != null)
                        {
                            dim.SetSurfaceForegroundPatternId(solid.Id); dim.SetSurfaceForegroundPatternColor(light);
                            dim.SetSurfaceForegroundPatternVisible(true);
                        }
                    }
                    foreach (ElementId id in ids)
                    {
                        if (dim != null && !focus!.Contains(id.Value)) { view.SetElementOverrides(id, dim); continue; }
                        QueryCheckStatus? s = _show3d[id.Value];
                        Color c = Colour(s);
                        var ogs = new OverrideGraphicSettings();
                        ogs.SetProjectionLineColor(c); ogs.SetCutLineColor(c);
                        if (solid != null)
                        {
                            ogs.SetSurfaceForegroundPatternId(solid.Id); ogs.SetSurfaceForegroundPatternColor(c);
                            ogs.SetSurfaceForegroundPatternVisible(true);
                            ogs.SetCutForegroundPatternId(solid.Id); ogs.SetCutForegroundPatternColor(c);
                            ogs.SetCutForegroundPatternVisible(true);
                        }
                        view.SetElementOverrides(id, ogs);
                        if (s == QueryCheckStatus.Pass) pass++; else if (s == QueryCheckStatus.Fail) fail++;
                        else if (s == QueryCheckStatus.CannotVerify) cv++; else none++;
                    }

                    // 2026-12-11 (user: "All" = all walls in colour, "Exterior" = only exterior walls in colour, …):
                    // the other walls stay in the view as light, see-through grey context, so the chosen group stands out
                    // (before, they were hidden and Exterior / Interior / All all looked like the whole building).
                    var hashed = new HashSet<long>(ids.Select(i => i.Value));
                    // 2026-12-11 later (user: "when i click exterior, i only want to see exterior walls"): the grey context is
                    // off, so only the chosen walls stay in the view. Set ShowOtherWallsGrey = true to bring it back.
                    List<ElementId> context = !ShowOtherWallsGrey || _show3dWholeModel ? new List<ElementId>()
                        : new FilteredElementCollector(doc).OfClass(typeof(Wall)).WhereElementIsNotElementType()
                        .ToElementIds().Where(i => !hashed.Contains(i.Value)).ToList();
                    if (context.Count > 0)
                    {
                        var light = new Color(0xD5, 0xD8, 0xDF);
                        var faint = new OverrideGraphicSettings();
                        faint.SetHalftone(true);
                        faint.SetSurfaceTransparency(75);
                        faint.SetProjectionLineColor(light); faint.SetCutLineColor(light);
                        if (solid != null)
                        {
                            faint.SetSurfaceForegroundPatternId(solid.Id); faint.SetSurfaceForegroundPatternColor(light);
                            faint.SetSurfaceForegroundPatternVisible(true);
                        }
                        foreach (ElementId id in context) view.SetElementOverrides(id, faint);
                    }
                    if (!_show3dWholeModel) view.IsolateElementsTemporary(ids.Concat(context).ToList());
                    tx.Commit();
                    otherWalls = context.Count;
                }

                uiDoc.ActiveView = view;
                try { uiDoc.GetOpenUIViews().FirstOrDefault(v => v.ViewId == view.Id)?.ZoomToFit(); } catch { }

                string counts = $"{pass} PASS · {fail} FAIL · {cv} CANNOT VERIFY" + (none > 0 ? $" · {none} no rule (grey)" : "");
                _shown3d?.Invoke((made ? $"Made the view '{Compliance3DViewName}'. " : "") +
                                 $"{ids.Count} wall(s) in colour: {counts}." +
                                 (_show3dWholeModel ? " The rest of the model is shown as it is." :
                                  otherWalls > 0 ? $" The other {otherWalls} wall(s) in light grey. Everything that is not a wall is hidden."
                                                 : " Everything else is hidden.") +
                                 " Only this view's graphics changed.");
            }
            catch (Exception ex)
            {
                _shown3d?.Invoke("Showing in 3D failed: " + ex.Message);
            }
        }

        private void RunClear3D(UIApplication app)
        {
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null) { _shown3d?.Invoke("Open a Revit project first."); return; }
                View3D? view = FindCompliance3D(doc);
                if (view == null) { _shown3d?.Invoke("Nothing to clear."); return; }
                using (var tx = new Transaction(doc, "SpecSynth.AI - Clear compliance 3D"))
                {
                    tx.Start();
                    if (view.IsTemporaryHideIsolateActive()) view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                    ClearWallOverrides(doc, view);
                    tx.Commit();
                }
                _shown3d?.Invoke($"'{Compliance3DViewName}' shows everything again, without colours.");
            }
            catch (Exception ex)
            {
                _shown3d?.Invoke("Clearing failed: " + ex.Message);
            }
        }

        /// <summary>Removes element overrides from every wall in SpecSynth's own 3D view (that view is only used by SpecSynth).</summary>
        private static void ClearWallOverrides(Document doc, View view)
        {
            var blank = new OverrideGraphicSettings();
            foreach (ElementId id in new FilteredElementCollector(doc).OfClass(typeof(Wall)).WhereElementIsNotElementType().ToElementIds())
                view.SetElementOverrides(id, blank);
        }

        private void RunReadSelection(UIApplication app)
        {
            try
            {
                UIDocument? uiDoc = app.ActiveUIDocument;
                if (uiDoc == null) { _selectionRead?.Invoke(new List<long>(), "Open a Revit project first."); return; }
                List<long> walls = uiDoc.Selection.GetElementIds()
                    .Where(id => uiDoc.Document.GetElement(id) is Wall).Select(id => id.Value).ToList();
                _selectionRead?.Invoke(walls, walls.Count == 0 ? "No walls are selected in Revit. Select some walls, then click again." : "");
            }
            catch (Exception ex)
            {
                _selectionRead?.Invoke(new List<long>(), "Reading the selection failed: " + ex.Message);
            }
        }
    }
}

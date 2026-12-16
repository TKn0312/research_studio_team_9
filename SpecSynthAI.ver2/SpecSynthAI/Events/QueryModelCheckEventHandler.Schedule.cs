using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using System;
using System.Collections.Generic;
using System.Linq;

namespace SpecSynthAI.Events
{
    /// <summary>One layer of a wall type in the wall schedule (exterior first).</summary>
    public sealed class ScheduleLayer
    {
        public string Material { get; init; } = "";
        public double ThicknessMm { get; init; }
        public string Function { get; init; } = "";
    }

    /// <summary>One wall type used by placed walls, for the wall schedule (3 · Results › Schedule).</summary>
    public sealed class ScheduleWallType
    {
        public long TypeId { get; init; }
        public string Name { get; init; } = "";
        public string TypeMark { get; init; } = "";
        public string Function { get; init; } = "";
        public string Kind { get; init; } = "";
        public double WidthMm { get; init; }
        public string FireRating { get; init; } = "";
        public string Comments { get; init; } = "";
        public int WallCount { get; init; }
        public List<ScheduleLayer> Layers { get; init; } = new();
    }

    /// <summary>
    /// 2026-12-15 (user: "After clicking 'Schedule', create a wall schedule in excel and open it for users to check. Refer to
    /// 'ref_Wall Schedule'. The goal is to create a final wall schedule when all the walls are fixed"): reads every wall type
    /// that placed walls use, with its layers (exterior to interior), fire rating, comments and type mark. Read-only:
    /// no transaction, nothing in the model changes.
    /// </summary>
    public partial class QueryModelCheckEventHandler
    {
        private Action<List<ScheduleWallType>?, string, string>? _schedule;

        /// <param name="done">the types (null on failure), a message, the model's title.</param>
        public void RequestWallSchedule(Action<List<ScheduleWallType>?, string, string> done)
        {
            Enqueue(Mode.WallSchedule); _schedule = done;
        }

        private void RunWallSchedule(UIApplication app)
        {
            Action<List<ScheduleWallType>?, string, string>? done = _schedule;
            _schedule = null;
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null || doc.IsFamilyDocument) { done?.Invoke(null, "Open a Revit project first.", ""); return; }
                var byType = new FilteredElementCollector(doc).OfClass(typeof(Wall)).WhereElementIsNotElementType().Cast<Wall>()
                    .GroupBy(w => w.GetTypeId().Value).ToList();
                var list = new List<ScheduleWallType>();
                foreach (var g in byType)
                {
                    if (doc.GetElement(new ElementId(g.Key)) is not WallType wt) continue;
                    var layers = new List<ScheduleLayer>();
                    if (wt.Kind == WallKind.Basic && wt.GetCompoundStructure() is CompoundStructure cs)
                        foreach (CompoundStructureLayer l in cs.GetLayers())
                            layers.Add(new ScheduleLayer
                            {
                                Material = doc.GetElement(l.MaterialId) is Material m ? m.Name : "Unassigned material",
                                ThicknessMm = UnitUtils.ConvertFromInternalUnits(l.Width, UnitTypeId.Millimeters),
                                Function = l.Function.ToString()
                            });
                    list.Add(new ScheduleWallType
                    {
                        TypeId = g.Key, Name = wt.Name, Kind = wt.Kind.ToString(), Function = wt.Function.ToString(),
                        TypeMark = wt.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK)?.AsString() ?? "",
                        FireRating = wt.get_Parameter(BuiltInParameter.FIRE_RATING)?.AsString() ?? "",
                        Comments = wt.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)?.AsString() ?? "",
                        WidthMm = UnitUtils.ConvertFromInternalUnits(wt.Width, UnitTypeId.Millimeters),
                        WallCount = g.Count(), Layers = layers
                    });
                }
                done?.Invoke(list, list.Count == 0 ? "No placed walls in this model." : "", doc.Title ?? "");
            }
            catch (Exception ex)
            {
                done?.Invoke(null, "The walls could not be read for the schedule: " + ex.Message, "");
            }
        }
    }
}

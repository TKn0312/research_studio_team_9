using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Models;

using ThermalEngine.Models;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SpecSynthAI.Events
{
    /// <summary>One layer of a new wall type made by "Apply to Revit" (Assistant stage 2).</summary>
    public sealed class NewLayerSpec
    {
        /// <summary>0-based index in the source type's CompoundStructure (layer swap only).</summary>
        public int Index { get; init; }
        public double ThicknessMm { get; init; }
        public string MaterialName { get; init; } = "";
        public double? LambdaWmK { get; init; }
        /// <summary>Where the λ comes from (shown in the material's description).</summary>
        public string Source { get; init; } = "";
    }

    /// <summary>
    /// A new wall type: a duplicate of <see cref="SourceTypeId"/> where either some layers are replaced
    /// (<see cref="ReplaceLayers"/>) or the whole build-up is replaced (<see cref="AllLayers"/>, catalogue walls).
    /// </summary>
    public sealed class NewWallTypeSpec
    {
        public long SourceTypeId { get; init; }
        public string Name { get; init; } = "";
        public string Evidence { get; init; } = "";
        public List<NewLayerSpec> ReplaceLayers { get; init; } = new();
        public List<NewLayerSpec>? AllLayers { get; init; }
    }

    /// <summary>
    /// Assistant stages (2026-12-05): ReadWall = the same wall read as a pick, for a wall the pane already knows
    /// (from the project list), so the user doesn't have to click it in a view. CreateType = "Apply to Revit":
    /// after the user confirms, ONE undo-able transaction duplicates the wall type and sets the chosen layers.
    /// Placed walls are never changed or swapped (user decision 2026-12-05, CLAUDE.md); the architect swaps them
    /// with Revit's Type Selector.
    /// </summary>
    public partial class QueryModelCheckEventHandler
    {
        private long _readWallId;
        private NewWallTypeSpec? _newType;
        private Action<bool, string, long?>? _typeCreated;

        public void RequestReadWall(long wallId, Action<PerformanceWallSelectionResult, string> done)
        {
            _mode = Mode.ReadWall; _readWallId = wallId; _wallPicked = done;
        }

        public void RequestCreateType(NewWallTypeSpec spec, Action<bool, string, long?> done)
        {
            _mode = Mode.CreateType; _newType = spec; _typeCreated = done;
        }

        private void RunReadWall(UIApplication app)
        {
            PerformanceWallSelectionResult r;
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                ProductCatalog? catalog = LoadCatalog();
                if (doc == null) r = PerformanceWallSelectionResult.Failed("No active Revit document is available.");
                else if (catalog == null) r = PerformanceWallSelectionResult.Failed("Product catalogue not found (products.json next to the add-in).");
                else if (doc.GetElement(new ElementId(_readWallId)) is not Wall wall) r = PerformanceWallSelectionResult.Failed("That wall no longer exists. Read the project again.");
                else
                {
                    // Same extraction as the wall pick (PerformanceWallSelectionHandler), without PickObject.
                    WallAssembly assembly = _extraction.ExtractAssembly(doc, wall, catalog);
                    r = new PerformanceWallSelectionResult
                    {
                        Success = true, WallId = wall.Id.Value.ToString(CultureInfo.InvariantCulture),
                        WallTypeId = wall.WallType.Id.Value.ToString(CultureInfo.InvariantCulture),
                        WallName = wall.Name, WallTypeName = wall.WallType.Name, Assembly = assembly,
                        Message = "Wall extraction completed successfully."
                    };
                }
            }
            catch (Exception ex)
            {
                r = PerformanceWallSelectionResult.Failed(ex.Message);
            }
            string function = r.Success ? FillAssistantExtras(app, r) : "";
            _wallPicked?.Invoke(r, function);
        }

        private static readonly char[] BadNameChars = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };

        private static string CleanName(string s)
        {
            foreach (char c in BadNameChars) s = s.Replace(c, '-');
            return s.Trim();
        }

        private void RunCreateType(UIApplication app)
        {
            NewWallTypeSpec? spec = _newType;
            Action<bool, string, long?>? done = _typeCreated;
            _newType = null; _typeCreated = null;
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null || spec == null) { done?.Invoke(false, "Open a Revit project first.", null); return; }
                if (doc.IsReadOnly) { done?.Invoke(false, "This document is read-only.", null); return; }
                if (doc.GetElement(new ElementId(spec.SourceTypeId)) is not WallType source || source.Kind != WallKind.Basic)
                {
                    done?.Invoke(false, "The wall type to copy is missing or is not a basic wall (curtain and stacked walls can't be changed here).", null);
                    return;
                }

                var existingTypes = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(WallType)).Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
                string baseName = CleanName(spec.Name == "" ? source.Name + " · SpecSynth" : spec.Name);
                string name = baseName;
                for (int i = 2; existingTypes.Contains(name); i++) name = $"{baseName} ({i})";

                IEnumerable<NewLayerSpec> layers = spec.AllLayers ?? spec.ReplaceLayers;
                string summary = string.Join("\n", layers.Select(l => $"  • {l.ThicknessMm:0.#} mm {l.MaterialName}" + (l.LambdaWmK is double lam ? $" (λ {lam.ToString("0.###", CultureInfo.InvariantCulture)} W/mK)" : " (no λ)")));
                var ask = new TaskDialog("SpecSynth AI.ver2 · Create wall type")
                {
                    MainInstruction = $"Create the wall type “{name}”?",
                    MainContent = (spec.AllLayers != null ? "New build-up (whole wall):\n" : $"Copy of “{source.Name}” with:\n") + summary +
                                  "\n\nPlaced walls are NOT changed. To use it, select walls and pick this type in the Type Selector. Undo removes it.",
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (ask.Show() != TaskDialogResult.Yes) { done?.Invoke(false, "Cancelled: no wall type was created.", null); return; }

                using var t = new Transaction(doc, "SpecSynth AI.ver2 - Create wall type");
                t.Start();
                try
                {
                    var newType = (WallType)source.Duplicate(name);
                    CompoundStructure cs;
                    var notes = new List<string>();
                    if (spec.AllLayers != null)
                    {
                        var list = new List<CompoundStructureLayer>();
                        foreach (NewLayerSpec l in spec.AllLayers)
                        {
                            ElementId mat = MaterialFor(doc, l, notes);
                            bool membrane = l.ThicknessMm <= 0;
                            var fn = membrane ? MaterialFunctionAssignment.Membrane
                                : l.LambdaWmK is < 0.07 ? MaterialFunctionAssignment.Insulation : MaterialFunctionAssignment.Structure;
                            list.Add(new CompoundStructureLayer(membrane ? 0 : UnitUtils.ConvertToInternalUnits(l.ThicknessMm, UnitTypeId.Millimeters), fn, mat));
                        }
                        cs = CompoundStructure.CreateSimpleCompoundStructure(list);
                    }
                    else
                    {
                        cs = newType.GetCompoundStructure() ?? throw new InvalidOperationException("The wall type has no layers.");
                        int count = cs.LayerCount;
                        foreach (NewLayerSpec l in spec.ReplaceLayers)
                        {
                            if (l.Index < 0 || l.Index >= count) throw new InvalidOperationException($"Layer {l.Index + 1} does not exist in this wall type.");
                            cs.SetLayerWidth(l.Index, UnitUtils.ConvertToInternalUnits(l.ThicknessMm, UnitTypeId.Millimeters));
                            cs.SetMaterialId(l.Index, MaterialFor(doc, l, notes));
                        }
                    }
                    newType.SetCompoundStructure(cs);
                    Parameter? comments = newType.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                    if (comments is { IsReadOnly: false })
                        comments.Set(Truncate($"SpecSynth AI.ver2 option ({DateTime.Now:yyyy-MM-dd}) from '{source.Name}'. {spec.Evidence}", 1000));
                    t.Commit();
                    done?.Invoke(true, $"Created “{name}”. Placed walls are unchanged: select walls and pick it in the Type Selector." +
                                       (notes.Count > 0 ? " " + string.Join(" ", notes.Distinct()) : ""), newType.Id.Value);
                }
                catch
                {
                    if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
                    throw;
                }
            }
            catch (Exception ex)
            {
                done?.Invoke(false, "No wall type was created: " + ex.Message, null);
            }
        }

        private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

        /// <summary>
        /// The material for a new layer: an existing material with exactly this name, else a new SpecSynth material
        /// with a solid thermal asset (λ), so the new type's U can be read back. No λ = material without thermal data.
        /// </summary>
        private static ElementId MaterialFor(Document doc, NewLayerSpec l, List<string> notes)
        {
            string label = CleanName("SpecSynth · " + l.MaterialName + (l.LambdaWmK is double lam ? " · λ " + lam.ToString("0.###", CultureInfo.InvariantCulture) : ""));
            Material? existing = new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>()
                .FirstOrDefault(m => string.Equals(m.Name, label, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing.Id;

            Material mat = (Material)doc.GetElement(Material.Create(doc, label));
            Parameter? desc = mat.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION);
            if (desc is { IsReadOnly: false }) desc.Set(Truncate("SpecSynth AI.ver2: " + (l.Source == "" ? "no source" : l.Source), 250));
            if (l.LambdaWmK is double lambda && lambda > 0)
            {
                try
                {
                    using var asset = new ThermalAsset(label + " thermal " + Guid.NewGuid().ToString("N")[..6], ThermalMaterialType.Solid)
                    {
                        Behavior = StructuralBehavior.Isotropic,
                        ThermalConductivity = UnitUtils.ConvertToInternalUnits(lambda, UnitTypeId.WattsPerMeterKelvin)
                    };
                    PropertySetElement pse = PropertySetElement.Create(doc, asset);
                    mat.SetMaterialAspectByPropertySet(MaterialAspect.Thermal, pse.Id);
                }
                catch (Exception ex)
                {
                    notes.Add($"λ could not be stored on '{label}' ({ex.Message}), so its U shows CANNOT VERIFY.");
                }
            }
            else notes.Add($"'{l.MaterialName}' has no λ, so the new type's U shows CANNOT VERIFY.");
            return mat.Id;
        }
    }
}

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

        /// <summary>
        /// 2026-12-09: NEW layers added to the copy (insulation on a solid wall); every existing layer stays.
        /// Added on the exterior face (<see cref="InsertOnExterior"/>) or on the interior face, as a shell layer.
        /// </summary>
        public List<NewLayerSpec> InsertLayers { get; init; } = new();
        public bool InsertOnExterior { get; init; } = true;
    }

    /// <summary>
    /// Assistant stages (2026-12-05): ReadWall = the same wall read as a pick, for a wall the pane already knows
    /// (from the project list), so the user doesn't have to click it in a view. CreateType = "Apply to Revit":
    /// after the user confirms, ONE undo-able transaction duplicates the wall type and sets the chosen layers.
    /// Placed walls of the open model are never changed or swapped (user decision 2026-12-05, CLAUDE.md); the architect
    /// swaps them with Revit's Type Selector. 2026-12-12: "Change the wall" swaps them only in a saved COPY of the model
    /// (RunUpdatedCopy), so the original file stays unchanged for comparison.
    /// 2026-12-15 (user decision): ④ Create's "Change the wall" offers two options after one confirmation (RunChangeWalls):
    /// change the walls in this model (one undo-able transaction: new type + placed walls of the fixed type), or in an
    /// updated copy. "Create wall type" alone (RunCreateType) still changes no placed wall.
    /// </summary>
    public partial class QueryModelCheckEventHandler
    {
        private long _readWallId;
        private NewWallTypeSpec? _newType;
        private Action<bool, string, long?>? _typeCreated;

        public void RequestReadWall(long wallId, Action<PerformanceWallSelectionResult, string> done)
        {
            Enqueue(Mode.ReadWall); _readWallId = wallId; _wallPicked = done;
        }

        public void RequestCreateType(NewWallTypeSpec spec, Action<bool, string, long?> done)
        {
            Enqueue(Mode.CreateType); _newType = spec; _typeCreated = done;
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

                string name = UniqueTypeName(doc, spec, source);
                string summary = LayerSummary(spec);
                var ask = new TaskDialog("SpecSynth.AI · Create wall type")
                {
                    MainInstruction = $"Create the wall type “{name}”?",
                    MainContent = (spec.AllLayers != null ? "New build-up (whole wall):\n"
                                   : spec.InsertLayers.Count > 0 ? $"Copy of “{source.Name}” with every layer kept, plus on the {(spec.InsertOnExterior ? "exterior" : "interior")} face:\n"
                                   : $"Copy of “{source.Name}” with:\n") + summary +
                                  "\n\nPlaced walls are NOT changed. To use it, select walls and pick this type in the Type Selector. Undo removes it.",
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (ask.Show() != TaskDialogResult.Yes) { done?.Invoke(false, "Cancelled: no wall type was created.", null); return; }

                using var t = new Transaction(doc, "SpecSynth.AI - Create wall type");
                t.Start();
                try
                {
                    var notes = new List<string>();
                    WallType newType = BuildNewType(doc, source, spec, name, notes);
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

        /// <summary>The new type's name: the user's (cleaned), or "source · SpecSynth"; " (2)", " (3)" … when it exists.</summary>
        private static string UniqueTypeName(Document doc, NewWallTypeSpec spec, WallType source)
        {
            var existingTypes = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(WallType)).Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
            string baseName = CleanName(spec.Name == "" ? source.Name + " · SpecSynth" : spec.Name);
            string name = baseName;
            for (int i = 2; existingTypes.Contains(name); i++) name = $"{baseName} ({i})";
            return name;
        }

        private static string LayerSummary(NewWallTypeSpec spec)
        {
            IEnumerable<NewLayerSpec> layers = spec.AllLayers ?? spec.ReplaceLayers.Concat(spec.InsertLayers);
            return string.Join("\n", layers.Select(l => $"  • {l.ThicknessMm:0.#} mm {l.MaterialName}" + (l.LambdaWmK is double lam ? $" (λ {lam.ToString("0.###", CultureInfo.InvariantCulture)} W/mK)" : " (no λ)")));
        }

        /// <summary>
        /// Duplicates the source type and sets the chosen layers (inside the caller's open transaction). Shared by
        /// "Create wall type" (RunCreateType) and "Change the wall" (RunChangeWalls, 2026-12-15); same result for both.
        /// </summary>
        private static WallType BuildNewType(Document doc, WallType source, NewWallTypeSpec spec, string name, List<string> notes)
        {
                    var newType = (WallType)source.Duplicate(name);
                    CompoundStructure cs;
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
                        if (spec.InsertLayers.Count > 0) cs = InsertWithFallback(doc, cs, spec.InsertLayers, spec.InsertOnExterior, notes, source.Name);
                    }
                    newType.SetCompoundStructure(cs);
                    Parameter? comments = newType.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
                    if (comments is { IsReadOnly: false })
                        comments.Set(Truncate($"SpecSynth.AI option ({DateTime.Now:yyyy-MM-dd}) from '{source.Name}'. {spec.Evidence}", 1000));
                    return newType;
        }

        private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

        /// <summary>
        /// 2026-12-12 (found in Revit, Villa62 "WF_Int_IPPL-001_30" + 140 mm URSA TERRA: "CompoundStructure is not valid").
        /// Tries, in order, and keeps the first build-up Revit's own IsValid accepts:
        ///   A · the new layer as a shell layer on the chosen face (the route used until now, unchanged when it works);
        ///   B · the new layer as the first / last CORE layer on that face (shell counts kept);
        ///   C · one simple build-up of every layer in the same order (drops core boundaries / vertical regions; noted).
        /// Each failed try is written to the pane log with Revit's per-layer errors; if all fail the message lists them.
        /// </summary>
        private static CompoundStructure InsertWithFallback(Document doc, CompoundStructure cs, List<NewLayerSpec> add, bool exterior, List<string> notes, string sourceName)
        {
            List<CompoundStructureLayer> before = cs.GetLayers().ToList();
            int ext0 = cs.GetNumberOfShellLayers(ShellLayerType.Exterior);
            int inn0 = cs.GetNumberOfShellLayers(ShellLayerType.Interior);
            int structural0 = cs.StructuralMaterialIndex;
            var fresh = add.Select(l => new CompoundStructureLayer(
                UnitUtils.ConvertToInternalUnits(Math.Max(1, l.ThicknessMm), UnitTypeId.Millimeters),
                MaterialFunctionAssignment.Insulation, MaterialFor(doc, l, notes))).ToList();
            var tries = new List<string>();
            string layout = $"source '{sourceName}': {before.Count} layers [{string.Join(", ", before.Select(x => $"{x.Function} {UnitUtils.ConvertFromInternalUnits(x.Width, UnitTypeId.Millimeters):0.#}mm"))}], " +
                            $"exterior shell {ext0}, interior shell {inn0}, structural {structural0}, vertically compound {cs.IsVerticallyCompound}";

            // A: shell layer (as before)
            try
            {
                InsertShellLayers(doc, cs, add, exterior, notes, fresh);
                if (Valid(doc, cs, out string why)) return cs;
                tries.Add("as a shell layer: " + why);
            }
            catch (Exception ex) { tries.Add("as a shell layer: " + ex.Message); }

            // B: first / last core layer, shell counts kept
            try
            {
                List<CompoundStructureLayer> list = before.ToList();
                int at = exterior ? ext0 : list.Count - inn0;
                list.InsertRange(at, fresh);
                cs.SetLayers(list);
                cs.SetNumberOfShellLayers(ShellLayerType.Exterior, ext0);
                cs.SetNumberOfShellLayers(ShellLayerType.Interior, inn0);
                if (structural0 >= 0) { try { cs.StructuralMaterialIndex = structural0 >= at ? structural0 + fresh.Count : structural0; } catch { } }
                if (Valid(doc, cs, out string why))
                {
                    notes.Add($"Revit did not accept the insulation outside the core of this wall type, so it was added as the {(exterior ? "first" : "last")} layer inside the core boundary (same layers, same U).");
                    return cs;
                }
                tries.Add("inside the core: " + why);
            }
            catch (Exception ex) { tries.Add("inside the core: " + ex.Message); }

            // C: simple build-up, same order
            try
            {
                List<CompoundStructureLayer> list = before.ToList();
                if (exterior) list.InsertRange(0, fresh); else list.AddRange(fresh);
                CompoundStructure simple = CompoundStructure.CreateSimpleCompoundStructure(list);
                if (Valid(doc, simple, out string why))
                {
                    notes.Add("Revit did not accept the original layer set-up with the new layer, so the new type uses one simple build-up of the same layers in the same order (core boundaries / vertical regions of the original are not copied: check Edit Structure).");
                    return simple;
                }
                tries.Add("as a simple build-up: " + why);
            }
            catch (Exception ex) { tries.Add("as a simple build-up: " + ex.Message); }

            string all = string.Join(" | ", tries);
            LogError(Mode.CreateType, new InvalidOperationException("Insert insulation failed. " + layout + ". Tries: " + all));
            throw new InvalidOperationException("Revit does not accept a new insulation layer in this wall type (" + all + "). Details in %TEMP%\\SpecSynth_ver2_pane.log.");
        }

        private static bool Valid(Document doc, CompoundStructure cs, out string why)
        {
            bool ok = cs.IsValid(doc, out IDictionary<int, CompoundStructureError> errs, out IDictionary<int, int> pairs);
            why = ok ? "" : string.Join("; ", errs.Select(e => $"layer {e.Key + 1}: {e.Value}")
                                .Concat(pairs.Select(p => $"layers {p.Key + 1}/{p.Value + 1}"))) is { Length: > 0 } s ? s : "not valid";
            return ok;
        }

        /// <summary>
        /// Adds new insulation layers on one face of the compound structure as shell layers (outside the core), so the
        /// existing core (block, concrete …) and its other layers stay exactly as they were.
        /// </summary>
        private static void InsertShellLayers(Document doc, CompoundStructure cs, List<NewLayerSpec> add, bool exterior, List<string> notes,
                                              List<CompoundStructureLayer>? freshLayers = null)
        {
            int ext = cs.GetNumberOfShellLayers(ShellLayerType.Exterior);
            int inn = cs.GetNumberOfShellLayers(ShellLayerType.Interior);
            int structural = cs.StructuralMaterialIndex;   // SetLayers clears it (found in Revit 2026-12-09: "Structural Material" went blank)
            List<CompoundStructureLayer> list = cs.GetLayers().ToList();
            var fresh = freshLayers ?? add.Select(l => new CompoundStructureLayer(
                UnitUtils.ConvertToInternalUnits(Math.Max(1, l.ThicknessMm), UnitTypeId.Millimeters),
                MaterialFunctionAssignment.Insulation, MaterialFor(doc, l, notes))).ToList();
            if (exterior) { list.InsertRange(0, fresh); ext += fresh.Count; }
            else { list.AddRange(fresh); inn += fresh.Count; }
            cs.SetLayers(list);
            cs.SetNumberOfShellLayers(ShellLayerType.Exterior, ext);
            cs.SetNumberOfShellLayers(ShellLayerType.Interior, inn);
            if (structural >= 0)
            {
                try { cs.StructuralMaterialIndex = exterior ? structural + fresh.Count : structural; }
                catch (Exception ex) { notes.Add("The structural material flag could not be kept: " + ex.Message); }
            }
        }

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
            if (desc is { IsReadOnly: false }) desc.Set(Truncate("SpecSynth.AI: " + (l.Source == "" ? "no source" : l.Source), 250));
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

        // ------------------------------------------------------------------ "Change the wall" (2026-12-12)
        // User: "keep the original one but create model that has updated walls so that we can compare the original and
        // updated model". After the user confirms: Save As a COPY of the model (<name>_SpecSynth_updated.rvt, same folder),
        // then, in the copy only, ONE transaction gives every placed wall of the fixed type the new SpecSynth type, and the
        // copy is saved. The original .rvt on disk is not touched. Nothing is drawn, no geometry is edited.

        private long _swapFrom, _swapTo;
        private Action<bool, string, string>? _swapped;
        private string _openPath = "";
        private Action<string>? _opened;

        public void RequestUpdatedCopy(long fromTypeId, long toTypeId, Action<bool, string, string> done)
        {
            Enqueue(Mode.UpdatedCopy); _swapFrom = fromTypeId; _swapTo = toTypeId; _swapped = done;
        }

        public void RequestOpenModel(string path, Action<string> done)
        {
            Enqueue(Mode.OpenModel); _openPath = path; _opened = done;
        }

        private void RunUpdatedCopy(UIApplication app)
        {
            Action<bool, string, string>? done = _swapped;
            _swapped = null;
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null || doc.IsFamilyDocument) { done?.Invoke(false, "Open a Revit project first.", ""); return; }
                if (doc.IsReadOnly) { done?.Invoke(false, "This document is read-only.", ""); return; }
                if (string.IsNullOrWhiteSpace(doc.PathName) || doc.IsModelInCloud)
                { done?.Invoke(false, "CANNOT VERIFY: save this model as a local .rvt file first, so the original can be kept next to the copy.", ""); return; }
                if (doc.IsWorkshared)
                { done?.Invoke(false, "CANNOT VERIFY: this is a workshared (central) model. Copies of central models are not made here; use the Type Selector instead.", ""); return; }
                if (doc.GetElement(new ElementId(_swapFrom)) is not WallType from || doc.GetElement(new ElementId(_swapTo)) is not WallType to)
                { done?.Invoke(false, "The old or the new wall type no longer exists. Create the wall type again.", ""); return; }

                List<Wall> walls = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>()
                    .Where(w => w.GetTypeId() == from.Id).ToList();
                if (walls.Count == 0) { done?.Invoke(false, $"No placed walls use “{from.Name}”, so there is nothing to change.", ""); return; }

                string original = doc.PathName;
                string dir = System.IO.Path.GetDirectoryName(original) ?? "";
                string stem = System.IO.Path.GetFileNameWithoutExtension(original) + "_SpecSynth_updated";
                string copy = System.IO.Path.Combine(dir, stem + ".rvt");
                for (int i = 2; System.IO.File.Exists(copy); i++) copy = System.IO.Path.Combine(dir, $"{stem} ({i}).rvt");

                var ask = new TaskDialog("SpecSynth.AI · Change the wall")
                {
                    MainInstruction = $"Make an updated copy of the model with {walls.Count} wall(s) changed?",
                    MainContent =
                        $"1 · The model is saved as a COPY:\n   {System.IO.Path.GetFileName(copy)}\n   (same folder as the original)\n" +
                        $"2 · In the copy only, the {walls.Count} wall(s) of type “{from.Name}” get the type “{to.Name}”.\n" +
                        "3 · Revit then shows the copy. The pane can open the original next to it, to compare.\n\n" +
                        $"The original file “{System.IO.Path.GetFileName(original)}” on disk is NOT changed (it stays as it was last saved). " +
                        "Changes not saved yet, such as the new wall type, go into the copy only.",
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (ask.Show() != TaskDialogResult.Yes) { done?.Invoke(false, "Cancelled: no copy was made, no wall was changed.", ""); return; }

                doc.SaveAs(copy, new SaveAsOptions { OverwriteExistingFile = false });   // doc is now the copy

                int changed = 0;
                var failed = new List<string>();
                using (var t = new Transaction(doc, "SpecSynth.AI - Change the wall (updated copy)"))
                {
                    t.Start();
                    foreach (Wall w in walls)
                    {
                        try { w.ChangeTypeId(to.Id); changed++; }
                        catch (Exception ex) { failed.Add($"{w.Id.Value}: {ex.Message}"); }
                    }
                    // Revit can show "Can't keep elements joined" here; Cancel there rolls the change back (tested 2026-12-12).
                    if (t.Commit() != TransactionStatus.Committed)
                    {
                        done?.Invoke(false, $"Revit cancelled the wall change, so the copy {System.IO.Path.GetFileName(copy)} was saved with its walls unchanged. " +
                                            "Click Change the wall again and choose “Unjoin Elements” if Revit says walls can't stay joined. The original is unchanged.", original);
                        return;
                    }
                }
                doc.Save();
                done?.Invoke(true,
                    $"Updated copy saved: {copy}\n{changed} of {walls.Count} wall(s) now use “{to.Name}”. The original “{System.IO.Path.GetFileName(original)}” is unchanged." +
                    (failed.Count > 0 ? $" {failed.Count} wall(s) could not be changed (e.g. {failed[0]})." : ""), original);
            }
            catch (Exception ex)
            {
                done?.Invoke(false, "The updated copy could not be made: " + ex.Message, "");
            }
        }

        // ------------------------------------------------------------------ "Change the wall" (2026-12-15)
        // User (261215_SpecSynth changes.pdf, Create tab): "User will select one of the two options, then click 'Change the
        // wall' … when you press 'yes' in the message box, the selected material should be applied to the colored wall". Asked
        // in chat whether SpecSynth may swap placed walls in the open model: "We made two options for users to chose from; one
        // to change the walls in the model, and the other to make a copy and the change the walls in the copied model. Can you
        // make those two options?" So, after ONE confirmation:
        //   in this model: one transaction makes the new type and gives it to every placed wall of the fixed type (Ctrl+Z undoes both);
        //   in a copy:     Save As <name>_SpecSynth_updated.rvt first, then the same transaction in the copy, then Save.
        // Nothing is drawn, no geometry is edited. The original file on disk is never changed by the copy option.

        private NewWallTypeSpec? _changeSpec;
        private bool _changeInCopy, _changeOnlySelected;
        private List<long>? _changeIds;
        private Action<bool, string, string, long?>? _changed;

        /// <param name="done">ok, message, the original file's path (copy option; "" otherwise), the new type's id.</param>
        public void RequestChangeWalls(NewWallTypeSpec spec, bool inCopy, Action<bool, string, string, long?> done)
        {
            RequestChangeWalls(spec, inCopy, false, null, done);
        }

        /// <param name="onlySelected">2026-12-16 (user: "Yes, add that option"): only the walls of the type selected in Revit
        /// (a selected finish wall counts for its core wall); the other walls of the type keep their type.</param>
        /// <param name="ids">the walls the pane read from Revit's selection ("Use the walls selected in Revit"); null = read the selection now.</param>
        public void RequestChangeWalls(NewWallTypeSpec spec, bool inCopy, bool onlySelected, List<long>? ids, Action<bool, string, string, long?> done)
        {
            Enqueue(Mode.ChangeWalls); _changeSpec = spec; _changeInCopy = inCopy; _changeOnlySelected = onlySelected; _changeIds = ids; _changed = done;
        }

        private void RunChangeWalls(UIApplication app)
        {
            NewWallTypeSpec? spec = _changeSpec;
            bool inCopy = _changeInCopy, onlySelected = _changeOnlySelected;
            Action<bool, string, string, long?>? done = _changed;
            List<long>? givenIds = _changeIds;
            _changeSpec = null; _changed = null; _changeOnlySelected = false; _changeIds = null;
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null || doc.IsFamilyDocument || spec == null) { done?.Invoke(false, "Open a Revit project first.", "", null); return; }
                if (doc.IsReadOnly) { done?.Invoke(false, "This document is read-only.", "", null); return; }
                if (doc.GetElement(new ElementId(spec.SourceTypeId)) is not WallType from || from.Kind != WallKind.Basic)
                { done?.Invoke(false, "The wall type to change is missing or is not a basic wall (curtain and stacked walls can't be changed here).", "", null); return; }
                if (inCopy && (string.IsNullOrWhiteSpace(doc.PathName) || doc.IsModelInCloud))
                { done?.Invoke(false, "CANNOT VERIFY: save this model as a local .rvt file first, so the original can be kept next to the copy. Or choose “Change the walls in the model”.", "", null); return; }
                if (inCopy && doc.IsWorkshared)
                { done?.Invoke(false, "CANNOT VERIFY: this is a workshared (central) model. Copies of central models are not made here; choose “Change the walls in the model”.", "", null); return; }

                List<Wall> walls = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Where(w => w.GetTypeId() == from.Id).ToList();
                if (walls.Count == 0) { done?.Invoke(false, $"No placed walls use “{from.Name}”, so there is nothing to change.", "", null); return; }
                int ofType = walls.Count, ignored = 0;
                if (onlySelected)
                {
                    // the selection is read here, before Save As: element ids stay the same in the copy
                    IEnumerable<ElementId> selIds = givenIds is { Count: > 0 } ? givenIds.Select(v => new ElementId(v)) : app.ActiveUIDocument?.Selection.GetElementIds() ?? new List<ElementId>();
                    List<Wall> sel = selIds.Select(id => doc.GetElement(id)).OfType<Wall>().ToList();
                    if (sel.Count == 0)
                    { done?.Invoke(false, $"No wall is selected in Revit. Select the walls of “{from.Name}” to change (click, Ctrl+click for more), then press Change the wall again. Nothing was changed.", "", null); return; }
                    var keep = new HashSet<long>();
                    SpecSynthAI.Services.LayeredWallIndex? layered = null;
                    foreach (Wall w in sel)
                    {
                        if (w.GetTypeId() == from.Id) { keep.Add(w.Id.Value); continue; }
                        // a selected finish wall counts for the core wall it sits on
                        layered ??= SpecSynthAI.Services.LayeredWallIndex.Build(doc, new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>());
                        if (layered.CoreOf(w.Id.Value) is long core && doc.GetElement(new ElementId(core)) is Wall cw && cw.GetTypeId() == from.Id) keep.Add(core);
                        else ignored++;
                    }
                    walls = walls.Where(w => keep.Contains(w.Id.Value)).ToList();
                    if (walls.Count == 0)
                    { done?.Invoke(false, $"None of the {sel.Count} selected wall(s) is a “{from.Name}” wall (or a finish wall on one). Nothing was changed.", "", null); return; }
                }
                string whichText = onlySelected ? $"the {walls.Count} CHOSEN wall(s) of type “{from.Name}” (of {ofType}; the others keep their type)" : $"the {walls.Count} wall(s) of type “{from.Name}”";
                string ignoredText = ignored > 0 ? $" {ignored} chosen wall(s) of other types were left out." : "";

                string name = UniqueTypeName(doc, spec, from);
                string original = doc.PathName ?? "";
                string copy = "";
                if (inCopy)
                {
                    string dir = System.IO.Path.GetDirectoryName(original) ?? "";
                    string stem = System.IO.Path.GetFileNameWithoutExtension(original) + "_SpecSynth_updated";
                    copy = System.IO.Path.Combine(dir, stem + ".rvt");
                    for (int i = 2; System.IO.File.Exists(copy); i++) copy = System.IO.Path.Combine(dir, $"{stem} ({i}).rvt");
                }

                var ask = new TaskDialog("SpecSynth.AI · Change the wall")
                {
                    MainInstruction = inCopy ? $"Change {walls.Count} wall(s) in an updated copy of the model?" : $"Change {walls.Count} wall(s) in this model?",
                    MainContent =
                        $"New wall type “{name}” (copy of “{from.Name}”):\n{LayerSummary(spec)}\n\n" +
                        (inCopy
                            ? $"1 · The model is saved as a COPY: {System.IO.Path.GetFileName(copy)} (same folder).\n" +
                              $"2 · In the copy only, {whichText} get the new type.{ignoredText}\n\n" +
                              $"The original file “{System.IO.Path.GetFileName(original)}” on disk is NOT changed."
                            : $"In this model, {whichText} get the new type.{ignoredText}\n\n" +
                              "Undo (Ctrl+Z) puts the walls back and removes the new type."),
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (ask.Show() != TaskDialogResult.Yes) { done?.Invoke(false, "Cancelled: no wall type was made and no wall was changed.", "", null); return; }

                if (inCopy) doc.SaveAs(copy, new SaveAsOptions { OverwriteExistingFile = false });   // doc is now the copy

                int changed = 0;
                var failed = new List<string>();
                var notes = new List<string>();
                long newId;
                var joins = new SwapFailures();
                using (var t = new Transaction(doc, inCopy ? "SpecSynth.AI - Change the wall (updated copy)" : "SpecSynth.AI - Change the wall"))
                {
                    // 2026-12-15 (user: "I cannot apply a material to revit model. i get this message" = Revit's "Can't keep
                    // elements joined", 46 errors, when the walls get thicker): SwapFailures answers those with Revit's own
                    // resolution (Unjoin Elements) and hides warnings; any other error still shows Revit's dialog.
                    FailureHandlingOptions fho = t.GetFailureHandlingOptions();
                    fho.SetFailuresPreprocessor(joins);
                    t.SetFailureHandlingOptions(fho);
                    t.Start();
                    try
                    {
                        WallType to = BuildNewType(doc, from, spec, name, notes);
                        newId = to.Id.Value;
                        foreach (Wall w in walls)
                        {
                            try { w.ChangeTypeId(to.Id); changed++; }
                            catch (Exception ex) { failed.Add($"{w.Id.Value}: {ex.Message}"); }
                        }
                    }
                    catch
                    {
                        if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
                        throw;
                    }
                    // Revit can show "Can't keep elements joined" here; Cancel there rolls the change back.
                    if (t.Commit() != TransactionStatus.Committed)
                    {
                        done?.Invoke(false, "Revit cancelled the change, so no wall was changed" + (inCopy ? $" (the copy {System.IO.Path.GetFileName(copy)} was saved unchanged)" : "") +
                                            ". Click Change the wall again and choose “Unjoin Elements” if Revit says walls can't stay joined.", inCopy ? original : "", null);
                        return;
                    }
                }
                if (inCopy) doc.Save();
                string extra = (onlySelected ? $" Only the chosen walls: the other {ofType - walls.Count} wall(s) of “{from.Name}” keep their type." + ignoredText : "")
                               + (failed.Count > 0 ? $" {failed.Count} wall(s) could not be changed (e.g. {failed[0]})." : "") + (notes.Count > 0 ? " " + string.Join(" ", notes.Distinct()) : "")
                               + (joins.Resolved > 0 ? $" Revit could not keep {joins.Resolved} join(s) with the thicker walls, so they were unjoined (Revit's “Unjoin Elements”); check the corners." : "");
                done?.Invoke(true,
                    inCopy
                        ? $"Updated copy saved: {copy}\n{changed} of {walls.Count} wall(s) now use “{name}”. The original “{System.IO.Path.GetFileName(original)}” is unchanged." + extra
                        : $"{changed} of {walls.Count} wall(s) now use “{name}”. Undo (Ctrl+Z) puts them back." + extra,
                    inCopy ? original : "", newId);
            }
            catch (Exception ex)
            {
                done?.Invoke(false, "The walls could not be changed: " + ex.Message, "", null);
            }
        }

        private void RunOpenModel(UIApplication app)
        {
            Action<string>? done = _opened;
            _opened = null;
            try
            {
                if (!System.IO.File.Exists(_openPath)) { done?.Invoke("The original file was not found: " + _openPath); return; }
                app.OpenAndActivateDocument(_openPath);
                done?.Invoke("Opened the original. Both models are open: View › Tile Views (or switch with the window tabs) to compare.");
            }
            catch (Exception ex)
            {
                done?.Invoke("Revit could not open the original from here (" + ex.Message + "). Open it with File › Open: " + _openPath);
            }
        }

        /// <summary>
        /// 2026-12-15: failures while the placed walls change type. Warnings are hidden; an error Revit can fix itself (e.g.
        /// "Can't keep elements joined" → Unjoin Elements) gets Revit's own default resolution, unless that would delete
        /// elements. Anything else is left to Revit's dialog (Cancel there rolls the whole change back).
        /// </summary>
        private sealed class SwapFailures : IFailuresPreprocessor
        {
            public int Resolved;

            public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
            {
                bool any = false;
                foreach (FailureMessageAccessor f in a.GetFailureMessages())
                {
                    if (f.GetSeverity() == FailureSeverity.Warning) { a.DeleteWarning(f); continue; }
                    if (f.GetSeverity() == FailureSeverity.Error && f.HasResolutions()
                        && f.GetCurrentResolutionType() != FailureResolutionType.DeleteElements)
                    {
                        a.ResolveFailure(f);
                        Resolved++; any = true;
                    }
                }
                return any ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
            }
        }
    }
}

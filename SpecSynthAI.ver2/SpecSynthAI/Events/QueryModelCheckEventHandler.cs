using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Models;
using SpecSynthAI.Services;

using ThermalEngine.Models;
using ThermalEngine.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SpecSynthAI.Events
{
    /// <summary>
    /// ver2 query -> model step 2. Runs inside Revit (ExternalEvent) for the AI Assistant's "Check model" strip:
    /// Check  = read every placed wall type and compare it with the last query's limits (PASS / FAIL / CANNOT VERIFY);
    /// Link   = write the chosen catalogue wall's ID + evidence into SpecSynth shared TYPE parameters of a wall type
    ///          (text only, after the user confirms; layers, thickness and geometry are not touched);
    /// Colour = show those results in the active view with the existing Compliance Heatmap session, so the normal
    ///          Compliance Mode button resets it. Only view graphics are overridden; no element is created or changed.
    /// </summary>
    public partial class QueryModelCheckEventHandler : IExternalEventHandler
    {
        public enum Mode { Check, Colour, Link, Show, OpenPane, PickWall, Insights, ReadWall, CreateType }

        private Mode _mode;
        private LastQuery? _query;
        private Action<List<WallTypeCheckResult>?, string>? _checked;
        private Action<string>? _coloured;
        private long _linkTypeId;
        private CatalogueMatch? _linkMatch;
        private Action<bool, string>? _linked;
        private bool _linkFromSelection;
        private DockablePaneId? _paneToOpen;
        private Action<string>? _paneOpened;
        private List<long> _showIds = new();
        private Action<string>? _shown;
        private UIApplication? _listeningApp;

        /// <summary>Raised (Revit thread) when the user selects walls in Revit that belong to a checked wall type.</summary>
        public event Action<long>? WallTypeSelectedInRevit;

        private readonly RevitWallExtractionService _extraction = new();
        private readonly ThermalCalculator _calculator = new();

        public List<WallTypeCheckResult> LastResults { get; private set; } = new();

        public void RequestCheck(LastQuery query, Action<List<WallTypeCheckResult>?, string> done)
        {
            _mode = Mode.Check; _query = query; _checked = done;
        }

        public void RequestColour(Action<string> done)
        {
            _mode = Mode.Colour; _coloured = done;
        }

        public void RequestLink(long wallTypeId, CatalogueMatch match, Action<bool, string> done)
        {
            _mode = Mode.Link; _linkTypeId = wallTypeId; _linkMatch = match; _linked = done; _linkFromSelection = false;
        }

        /// <summary>Link a catalogue wall to the type of the wall the user has selected in Revit (asks first).</summary>
        public void RequestLinkToSelection(CatalogueMatch match, LastQuery? query, Action<bool, string> done)
        {
            _mode = Mode.Link; _linkMatch = match; _linked = done; _linkFromSelection = true;
            if (query != null) _query = query;
        }

        /// <summary>Show another SpecSynth dockable pane (e.g. OPTIMISE).</summary>
        public void RequestOpenPane(DockablePaneId id, Action<string>? done = null)
        {
            _mode = Mode.OpenPane; _paneToOpen = id; _paneOpened = done;
        }

        private void RunOpenPane(UIApplication app)
        {
            try
            {
                if (_paneToOpen == null) return;
                if (_paneToOpen.Guid == ComplianceModePaneProvider.PaneId.Guid)
                {
                    // same services the "Performance Dashboard" ribbon button starts (both are safe to call twice)
                    PerformanceSelectionEventManager.Initialize();
                    ProjectAnalysisEventManager.Initialize();
                }
                app.GetDockablePane(_paneToOpen).Show();
                _paneOpened?.Invoke("");
            }
            catch (Exception ex)
            {
                _paneOpened?.Invoke("Couldn't open the pane: " + ex.Message);
            }
        }

        private Action<PerformanceWallSelectionResult, string>? _wallPicked;

        /// <summary>Assistant step 5: the user clicks one wall; its layers come back exactly as in the Performance pane's WALL tab.</summary>
        public void RequestPickWall(Action<PerformanceWallSelectionResult, string> done)
        {
            _mode = Mode.PickWall; _wallPicked = done;
        }

        private void RunPickWall(UIApplication app)
        {
            var picker = new PerformanceWallSelectionHandler();
            picker.RequestSelection(r =>
            {
                // The wall type's Function (Exterior / Interior) decides which project / code limit applies.
                string function = FillAssistantExtras(app, r);
                _wallPicked?.Invoke(r, function);
            });
            picker.Execute(app);   // PickObject + layer extraction, same code as the WALL tab
        }

        /// <summary>Read-only extras for the Assistant (F10 geometry; type facts for Compare; layer products for carbon). Returns the type's Function.</summary>
        private string FillAssistantExtras(UIApplication app, PerformanceWallSelectionResult r)
        {
            string function = "";
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc != null && long.TryParse(r.WallId, out long id) && doc.GetElement(new ElementId(id)) is Wall w)
                {
                    function = w.WallType.Function.ToString();
                    try { r.Geometry = WallGeometryReader.Read(doc, w); } catch { r.Geometry = null; }
                    try { r.TypeFacts = ReadFacts(doc, w, new List<long> { w.Id.Value }, LoadCatalog()); } catch { r.TypeFacts = null; }
                    try { r.LayerProducts = WallLayerProductReader.Read(doc, w); } catch { r.LayerProducts = null; }
                }
            }
            catch
            {
                function = "";
            }
            return function;
        }

        public void RequestShow(IEnumerable<long> wallIds, Action<string> done)
        {
            _mode = Mode.Show; _showIds = wallIds.ToList(); _shown = done;
        }

        public string GetName() => "SpecSynth AI.ver2 - Check model against query";

        public void Execute(UIApplication app)
        {
            if (_mode == Mode.Check) RunCheck(app);
            else if (_mode == Mode.Link) RunLink(app);
            else if (_mode == Mode.Show) RunShow(app);
            else if (_mode == Mode.OpenPane) RunOpenPane(app);
            else if (_mode == Mode.PickWall) RunPickWall(app);
            else if (_mode == Mode.Insights) RunInsights(app);
            else if (_mode == Mode.ReadWall) RunReadWall(app);
            else if (_mode == Mode.CreateType) RunCreateType(app);
            else RunColour(app);
        }

        // ------------------------------------------------------------------ project insights (step 6, read-only)

        private Action<ProjectInsightsData?, string>? _insights;

        /// <summary>Assistant step 6: every wall type with its placed walls (area, facing), U, λ completeness, layer products.</summary>
        public void RequestInsights(Action<ProjectInsightsData?, string> done)
        {
            _mode = Mode.Insights; _insights = done;
        }

        private void RunInsights(UIApplication app)
        {
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null) { _insights?.Invoke(null, "Open a Revit project first."); return; }
                ProductCatalog? catalog = LoadCatalog();
                List<Wall> walls = new FilteredElementCollector(doc)
                    .OfClass(typeof(Wall)).WhereElementIsNotElementType()
                    .Cast<Wall>().Where(w => w.WallType != null).ToList();
                var types = new List<InsightType>();
                foreach (var group in walls.GroupBy(w => w.WallType.Id.Value))
                {
                    Wall rep = group.First();
                    ModelWallFacts facts = ReadFacts(doc, rep, group.Select(w => w.Id.Value).ToList(), catalog);
                    int layers = 0, withLambda = 0;
                    var products = new List<WallLayerProduct>();
                    if (!facts.IsCurtainOrStacked)
                    {
                        try
                        {
                            WallAssembly asm = _extraction.ExtractAssembly(doc, rep, catalog);
                            layers = asm.Layers.Count;
                            withLambda = asm.Layers.Count(l => l.ThermalConductivityWmK is > 0);
                        }
                        catch { }
                        try { products = WallLayerProductReader.Read(doc, rep); } catch { }
                    }
                    var placed = new List<InsightWall>();
                    foreach (Wall w in group)
                    {
                        WallGeometryFacts? g = null;
                        try { g = WallGeometryReader.Read(doc, w); } catch { }
                        placed.Add(new InsightWall { Id = w.Id.Value, AreaM2 = g?.NetAreaM2, AzimuthDeg = g?.AzimuthDeg, Compass = g?.Compass ?? "" });
                    }
                    types.Add(new InsightType { Facts = facts, Walls = placed, LayerCount = layers, LayersWithLambda = withLambda, LayerProducts = products });
                }
                _insights?.Invoke(new ProjectInsightsData { DocumentTitle = doc.Title, Types = types },
                    walls.Count == 0 ? "No walls are placed in this project." : "");
            }
            catch (Exception ex)
            {
                _insights?.Invoke(null, "Reading the project failed: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ check

        private void RunCheck(UIApplication app)
        {
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                if (doc == null) { _checked?.Invoke(null, "Open a Revit project first."); return; }
                if (_query == null) { _checked?.Invoke(null, "No query."); return; }

                ProductCatalog? catalog = LoadCatalog();

                List<Wall> walls = new FilteredElementCollector(doc)
                    .OfClass(typeof(Wall)).WhereElementIsNotElementType()
                    .Cast<Wall>().Where(w => w.WallType != null).ToList();

                var results = new List<WallTypeCheckResult>();
                foreach (var group in walls.GroupBy(w => w.WallType.Id.Value))
                {
                    Wall rep = group.First();
                    ModelWallFacts facts = ReadFacts(doc, rep, group.Select(w => w.Id.Value).ToList(), catalog);
                    results.Add(QueryCheckRules.Check(facts, _query.Limits));
                }

                // FAIL first, then CANNOT VERIFY, then PASS; by name inside each group.
                LastResults = results
                    .OrderBy(r => r.Overall == QueryCheckStatus.Fail ? 0 : r.Overall == QueryCheckStatus.CannotVerify ? 1 : 2)
                    .ThenBy(r => r.Facts.TypeName, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                ListenToSelection(app);
                _checked?.Invoke(LastResults, walls.Count == 0 ? "No walls are placed in this project." : "");
            }
            catch (Exception ex)
            {
                _checked?.Invoke(null, "Model check failed: " + ex.Message);
            }
        }

        /// <summary>products.json next to the add-in, as the model check has always used it (null when missing).</summary>
        private static ProductCatalog? LoadCatalog()
        {
            string catalogPath = Path.Combine(
                Path.GetDirectoryName(typeof(QueryModelCheckEventHandler).Assembly.Location) ?? "", "products.json");
            return File.Exists(catalogPath) ? ProductCatalog.Load(catalogPath) : null;
        }

        private ModelWallFacts ReadFacts(Document doc, Wall rep, List<long> ids, ProductCatalog? catalog)
        {
            WallType type = rep.WallType;
            bool special = type.Kind != WallKind.Basic;

            double? thickness = special ? null :
                Math.Round(UnitUtils.ConvertFromInternalUnits(type.Width, UnitTypeId.Millimeters), 1);

            double? u = null; string uProblem = "";
            if (!special)
            {
                try
                {
                    WallAssembly assembly = _extraction.ExtractAssembly(doc, rep, catalog);
                    ThermalCalculationResult calc = _calculator.CalculateAssembly(assembly.Layers);
                    if (calc.IsValid && calc.UValue.HasValue) u = Math.Round(calc.UValue.Value, 3);
                    else uProblem = calc.Errors.FirstOrDefault() ?? "Calculation incomplete.";
                }
                catch (Exception ex) { uProblem = ex.Message; }
            }

            // TLD: Revit has no built-in sound value, so look for a type parameter with "TLD" in its name.
            double? tld = null; string tldName = "";
            foreach (Parameter p in type.Parameters)
            {
                string name = p.Definition?.Name ?? "";
                if (name.IndexOf("TLD", StringComparison.OrdinalIgnoreCase) < 0 || !p.HasValue) continue;
                double? v = p.StorageType switch
                {
                    StorageType.Double => p.AsDouble(),
                    StorageType.Integer => p.AsInteger(),
                    StorageType.String => QueryCheckRules.FirstNumber(p.AsString()),
                    _ => null
                };
                if (v.HasValue) { tld = v; tldName = name; break; }
            }

            string fire = type.get_Parameter(BuiltInParameter.FIRE_RATING)?.AsString() ?? "";

            return new ModelWallFacts
            {
                TypeName = type.Name,
                TypeId = type.Id.Value,
                Function = special ? type.Kind.ToString() : type.Function.ToString(),
                IsCurtainOrStacked = special,
                InstanceIds = ids,
                ThicknessMm = thickness,
                UValue = u,
                UProblem = uProblem,
                TldDb = tld,
                TldParameter = tldName,
                FireRating = fire.Trim()
            };
        }

        // ------------------------------------------------------------------ show / follow selection

        /// <summary>Card click: select the walls of that type and zoom to them (selection + view only, nothing edited).</summary>
        private void RunShow(UIApplication app)
        {
            try
            {
                UIDocument? uiDoc = app.ActiveUIDocument;
                Document? doc = uiDoc?.Document;
                if (uiDoc == null || doc == null) { _shown?.Invoke("Open a Revit project first."); return; }

                List<ElementId> ids = _showIds.Select(i => new ElementId(i)).Where(id => doc.GetElement(id) != null).ToList();
                if (ids.Count == 0) { _shown?.Invoke("These walls no longer exist. Run 'Check model' again."); return; }

                uiDoc.Selection.SetElementIds(ids);

                View view = doc.ActiveView;
                var visible = new FilteredElementCollector(doc, view.Id).WherePasses(new ElementIdSetFilter(ids))
                    .ToElementIds().ToList();
                if (visible.Count > 0)
                {
                    uiDoc.ShowElements(visible);
                    _shown?.Invoke(visible.Count == ids.Count
                        ? $"Selected {ids.Count} wall(s) in '{view.Name}'."
                        : $"Selected {ids.Count} wall(s); {visible.Count} visible in '{view.Name}'.");
                }
                else
                {
                    _shown?.Invoke($"Selected {ids.Count} wall(s), but none are visible in '{view.Name}'. Open a plan or 3D view.");
                }
            }
            catch (Exception ex)
            {
                _shown?.Invoke("Could not show the walls: " + ex.Message);
            }
        }

        private void ListenToSelection(UIApplication app)
        {
            if (_listeningApp != null) return;
            _listeningApp = app;
            app.SelectionChanged += OnRevitSelectionChanged;
        }

        private void OnRevitSelectionChanged(object? sender, Autodesk.Revit.UI.Events.SelectionChangedEventArgs args)
        {
            try
            {
                if (LastResults.Count == 0 || WallTypeSelectedInRevit == null) return;
                var selected = args.GetSelectedElements();
                if (selected.Count == 0) return;
                long first = selected.First().Value;
                WallTypeCheckResult? hit = LastResults.FirstOrDefault(r => r.Facts.InstanceIds.Contains(first));
                if (hit != null) WallTypeSelectedInRevit(hit.Facts.TypeId);
            }
            catch
            {
                // Selection following is a convenience; never disturb Revit.
            }
        }

        // ------------------------------------------------------------------ link

        // Fixed GUIDs so the same parameters are recognised in every project and on every computer.
        private static readonly (string Name, Guid Guid, bool Url, string Description)[] LinkParams =
        {
            ("SpecSynth_Catalogue_ID", new Guid("6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C41"), false, "SpecSynth Production Catalogue v3.0 assembly ID linked to this wall type"),
            ("SpecSynth_Catalogue_Name", new Guid("6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C42"), false, "Name and manufacturer of the linked catalogue wall"),
            ("SpecSynth_Evidence", new Guid("6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C43"), false, "Source document and data status of the linked catalogue wall"),
            ("SpecSynth_Evidence_URL", new Guid("6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C44"), true, "Link to the manufacturer source document"),
            ("SpecSynth_Linked_Query", new Guid("6F1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C45"), false, "AI Assistant question, check result and date of the link"),
        };

        public static string SharedParameterFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpecSynthAI", "SpecSynth_ver2_SharedParameters.txt");

        private void RunLink(UIApplication app)
        {
            try
            {
                Document? doc = app.ActiveUIDocument?.Document;
                CatalogueMatch? m = _linkMatch;
                if (doc == null || m == null) { _linked?.Invoke(false, "Open a Revit project first."); return; }
                if (!m.HasEvidence)
                {
                    _linked?.Invoke(false, $"{m.Id} has no source document, so it can't be linked with evidence.");
                    return;
                }
                if (_linkFromSelection)
                {
                    Wall? picked = app.ActiveUIDocument!.Selection.GetElementIds()
                        .Select(id => doc.GetElement(id)).OfType<Wall>().FirstOrDefault();
                    if (picked == null)
                    {
                        _linked?.Invoke(false, "Select a wall in Revit first, then press Link again.");
                        return;
                    }
                    _linkTypeId = picked.GetTypeId().Value;
                }
                if (doc.GetElement(new ElementId(_linkTypeId)) is not WallType type)
                {
                    _linked?.Invoke(false, "The wall type no longer exists. Run 'Check model' again.");
                    return;
                }

                WallTypeCheckResult? check = LastResults.FirstOrDefault(r => r.Facts.TypeId == _linkTypeId);
                int placed = check?.Facts.InstanceIds.Count ?? new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Count(w => w.GetTypeId().Value == _linkTypeId);

                var values = new Dictionary<string, string>
                {
                    ["SpecSynth_Catalogue_ID"] = m.Id,
                    ["SpecSynth_Catalogue_Name"] = $"{m.Name} ({m.Manufacturer})",
                    ["SpecSynth_Evidence"] = m.EvidenceText,
                    ["SpecSynth_Evidence_URL"] = m.SourceUrl,
                    ["SpecSynth_Linked_Query"] =
                        $"\"{_query?.Query}\" · model check {(check == null ? "not run" : QueryCheckRules.StatusText(check.Overall))}" +
                        $" · linked {DateTime.Now:yyyy-MM-dd HH:mm} by SpecSynth AI.ver2"
                };

                string existing = type.get_Parameter(LinkParams[0].Guid)?.AsString() ?? "";
                var ask = new TaskDialog("SpecSynth AI.ver2 - Link catalogue wall")
                {
                    MainInstruction = $"Link {m.Id} to wall type '{type.Name}'?",
                    MainContent =
                        $"Writes these text type parameters (group 'SpecSynth') on '{type.Name}' ({placed} placed walls):\n\n" +
                        string.Join("\n", values.Select(kv => $"• {kv.Key}: {kv.Value}")) +
                        (existing != "" ? $"\n\nReplaces the current link: {existing}." : "") +
                        "\n\nOnly text is written. The wall's layers, thickness and geometry are NOT changed, so the model " +
                        "check result stays the same until the wall type itself is edited. Undo with Ctrl+Z.",
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };
                if (ask.Show() != TaskDialogResult.Yes) { _linked?.Invoke(false, "Link cancelled."); return; }

                using (var tx = new Transaction(doc, "SpecSynth AI.ver2 - Link catalogue wall to wall type"))
                {
                    tx.Start();
                    EnsureLinkParameters(app, doc);
                    doc.Regenerate();
                    foreach (var p in LinkParams)
                    {
                        Parameter? par = type.get_Parameter(p.Guid);
                        if (par == null || par.IsReadOnly)
                            throw new InvalidOperationException($"Parameter {p.Name} is not available on wall types.");
                        par.Set(values[p.Name]);
                    }
                    tx.Commit();
                }

                _linked?.Invoke(true, $"Linked {m.Id} to '{type.Name}'. See Properties > Edit Type > SpecSynth.");
            }
            catch (Exception ex)
            {
                _linked?.Invoke(false, "Link failed: " + ex.Message);
            }
        }

        /// <summary>Adds the SpecSynth shared type parameters to the Walls category once per project.</summary>
        private static void EnsureLinkParameters(UIApplication app, Document doc)
        {
            if (LinkParams.All(p => SharedParameterElement.Lookup(doc, p.Guid) != null)) return;

            Directory.CreateDirectory(Path.GetDirectoryName(SharedParameterFile)!);
            if (!File.Exists(SharedParameterFile)) File.WriteAllText(SharedParameterFile, "");

            string previous = app.Application.SharedParametersFilename;
            try
            {
                app.Application.SharedParametersFilename = SharedParameterFile;
                DefinitionFile file = app.Application.OpenSharedParameterFile()
                    ?? throw new InvalidOperationException("Could not open " + SharedParameterFile);
                DefinitionGroup group = file.Groups.get_Item("SpecSynth") ?? file.Groups.Create("SpecSynth");

                CategorySet cats = app.Application.Create.NewCategorySet();
                cats.Insert(Category.GetCategory(doc, BuiltInCategory.OST_Walls));

                foreach (var p in LinkParams)
                {
                    if (SharedParameterElement.Lookup(doc, p.Guid) != null) continue;
                    Definition def = group.Definitions.get_Item(p.Name) ?? group.Definitions.Create(
                        new ExternalDefinitionCreationOptions(p.Name, p.Url ? SpecTypeId.String.Url : SpecTypeId.String.Text)
                        {
                            GUID = p.Guid, Description = p.Description, UserModifiable = true
                        });
                    if (!doc.ParameterBindings.Insert(def, app.Application.Create.NewTypeBinding(cats), GroupTypeId.IdentityData))
                        throw new InvalidOperationException($"Could not add parameter {p.Name} to Walls.");
                }
            }
            finally
            {
                // Put the user's own shared parameter file back.
                app.Application.SharedParametersFilename = previous ?? "";
            }
        }

        // ------------------------------------------------------------------ colour

        private void RunColour(UIApplication app)
        {
            bool sessionStarted = false;
            try
            {
                UIDocument? uiDoc = app.ActiveUIDocument;
                Document? doc = uiDoc?.Document;
                View? view = doc?.ActiveView;
                if (doc == null || view == null || view.IsTemplate) { _coloured?.Invoke("Open a model view first."); return; }
                if (LastResults.Count == 0) { _coloured?.Invoke("Run 'Check model' first."); return; }

                if (ComplianceHeatmapSession.IsActive ||
                    PersistentHeatmapRecoveryStore.TryGetRecoveryRecord(doc, out _))
                {
                    _coloured?.Invoke("A heatmap is already shown. Reset it first: SpecSynth AI.ver2 tab > Check > Compliance Mode.");
                    return;
                }

                var statusByWall = new Dictionary<long, QueryCheckStatus>();
                foreach (WallTypeCheckResult r in LastResults)
                    foreach (long id in r.Facts.InstanceIds) statusByWall[id] = r.Overall;

                List<Wall> inView = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Wall)).WhereElementIsNotElementType().Cast<Wall>()
                    .Where(w => statusByWall.ContainsKey(w.Id.Value)).ToList();
                if (inView.Count == 0) { _coloured?.Invoke("None of the checked walls are visible in the active view."); return; }

                FillPatternElement? solid = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>().FirstOrDefault(x => x.GetFillPattern().IsSolidFill);

                int pass = 0, fail = 0, cv = 0;
                ComplianceHeatmapSession.BeginSession(doc, view);
                sessionStarted = true;

                using (var tx = new Transaction(doc, "SpecSynth AI.ver2 - Colour walls by query check"))
                {
                    tx.Start();
                    PersistentHeatmapRecoveryStore.CreateRecoverySnapshot(doc, view, inView.Select(w => w.Id));
                    foreach (Wall w in inView)
                    {
                        QueryCheckStatus s = statusByWall[w.Id.Value];
                        ComplianceHeatmapSession.SaveOriginalOverride(view, w.Id);
                        // Same colours as the Compliance Heatmap legend: green PASS, red FAIL, blue CANNOT VERIFY.
                        Color c = s switch
                        {
                            QueryCheckStatus.Pass => new Color(46, 160, 90),
                            QueryCheckStatus.Fail => new Color(220, 53, 69),
                            _ => new Color(52, 120, 190)
                        };
                        var ogs = new OverrideGraphicSettings();
                        ogs.SetProjectionLineColor(c); ogs.SetCutLineColor(c); ogs.SetSurfaceTransparency(35);
                        if (solid != null)
                        {
                            ogs.SetSurfaceForegroundPatternId(solid.Id); ogs.SetSurfaceForegroundPatternColor(c);
                            ogs.SetSurfaceForegroundPatternVisible(true);
                            ogs.SetCutForegroundPatternId(solid.Id); ogs.SetCutForegroundPatternColor(c);
                            ogs.SetCutForegroundPatternVisible(true);
                        }
                        view.SetElementOverrides(w.Id, ogs);
                        if (s == QueryCheckStatus.Pass) pass++; else if (s == QueryCheckStatus.Fail) fail++; else cv++;
                    }
                    tx.Commit();
                }

                ComplianceModePaneProvider.UpdateState(true, pass, fail, 0, cv, view.Name + " · query check");
                _coloured?.Invoke($"Coloured {inView.Count} walls in '{view.Name}': {pass} PASS (green), {fail} FAIL (red), " +
                                  $"{cv} CANNOT VERIFY (blue). Reset with Check > Compliance Mode.");
            }
            catch (Exception ex)
            {
                if (sessionStarted) ComplianceHeatmapSession.EndSession();
                _coloured?.Invoke("Colouring failed: " + ex.Message);
            }
        }
    }
}

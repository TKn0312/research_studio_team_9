using Autodesk.Revit.UI;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;

using SpecSynthAI.Models;

using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace SpecSynthAI
{
    public class App : IExternalApplication
    {
        private const string TabName = "SpecSynth.AI";
        private const string CommandNamespace = "SpecSynthAI.Commands.";

        private static string _assemblyPath = "";
        private static string _iconDirectory = "";

        // ============================================================
        // STARTUP
        // ============================================================

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                application.CreateRibbonTab(TabName);
            }
            catch
            {
                // Tab may already exist.
            }

            // Register document-opened event.
            application.ControlledApplication.DocumentOpened +=
                OnDocumentOpened;

            // Active model title for the Workflow pane heading (2026-12-11).
            application.ViewActivated += OnViewActivated;

            // Register Compliance Mode dockable pane.
            application.RegisterDockablePane(
                ComplianceModePaneProvider.PaneId,
                "SpecSynth.AI",
                new ComplianceModePaneProvider()
            );

            // Register the AI Spec Assistant pane (team feature from GitHub, own pane id for ver2).
            application.RegisterDockablePane(
                AiAssistantPaneProvider.PaneId,
                "SpecSynth.AI Assistant",
                new AiAssistantPaneProvider()
            );

            // Technical Companion pane: the team's Streamlit app shown in WebView2 (view-only, started on demand).
            application.RegisterDockablePane(
                CompanionPaneProvider.PaneId,
                "SpecSynth.AI Companion",
                new CompanionPaneProvider()
            );

            _assemblyPath = Assembly.GetExecutingAssembly().Location;
            _iconDirectory = Path.GetDirectoryName(_assemblyPath)!;

            BuildRibbon(application);

            return Result.Succeeded;
        }

        // ============================================================
        // RIBBON LAYOUT
        // Everyday tools first, grouped by task. Test / research tools
        // are kept in a single "Developer" drop-down so they stay
        // available without crowding the ribbon.
        // ============================================================

        private static void BuildRibbon(UIControlledApplication application)
        {
            // 2026-12-15 (user: "update the ribbon according to the updates for the SpecSynth.AI assistant … compliance mode and
            // performance dashboard are now integrated into the assistant so that it is not necessary to open another pane"):
            // the assistant comes first and is named after it; Compliance Mode and Performance Dashboard moved into the
            // Developer Tools drop-down (user's choice: "Move under Developer Tools"), so both still work. Panel and button
            // names are unchanged, so the pane's links (RibbonCommandId) keep finding them.
            // ---------------- 0. AI (first) ----------------
            RibbonPanel ai = application.CreateRibbonPanel(TabName, "AI");

            ai.AddItem(Button(
                "OpenAiAssistant", "SpecSynth.AI\nAssistant", "OpenAiAssistantCommand",
                "Open the SpecSynth.AI Assistant: check the project, fix a wall, see the results.",
                "Needs the local AI backend (http://127.0.0.1:8000) for the catalogue. Use 'Start AI Backend' in the pane. " +
                "PDF extraction also needs a Gemini API key. Extracted products are staged for review, not verified."));

            // ---------------- 1. CHECK ----------------
            RibbonPanel check = application.CreateRibbonPanel(TabName, "Check");

            check.AddItem(Button(
                "InspectElement", "Inspect\nElement", "InspectElementCommand",
                "Select a wall and check its insulation product against the project requirements.",
                "Shows the mapped manufacturer product, its thermal conductivity and the result " +
                "(PASS / FAIL / CANNOT VERIFY). PASS is not a certification.",
                "InspectElement.png"));

            check.AddItem(Button(
                "CalculateWallPerformance", "Wall\nPerformance", "CalculateWallPerformanceCommand",
                "Select a wall and calculate its thermal performance (U-value) layer by layer."));


            // ---------------- 2. PROJECT ----------------
            RibbonPanel project = application.CreateRibbonPanel(TabName, "Project");

            project.AddItem(Button(
                "ProjectRequirements", "Project\nRequirements", "OpenRequirementsDialogCommand",
                "Set the requirement thresholds this project is checked against."));

            project.AddItem(Button(
                "MaterialImporter", "Material\nImporter", "MaterialImporterCommand",
                "Browse the product library (records, variants, evidence) and import an eligible product into Revit."));

            // ---------------- 3. EXPORT ----------------
            RibbonPanel export = application.CreateRibbonPanel(TabName, "Export");

            export.AddItem(Button(
                "ExportThermalSchedule", "Thermal\nSchedule", "ExportThermalScheduleCommand",
                "Export the insulation layers of all placed wall types to an Excel workbook.",
                null,
                "ExportThermalSchedule.png"));

            export.AddItem(Button(
                "ExportProjectWallAssemblies", "Project\nWalls", "ExportProjectWallAssembliesCommand",
                "Export thermal performance for every placed wall to a JSON file."));

            // ---------------- 4. COMPANION ----------------
            // Companion: click = the website in the web browser; the drop-down keeps the in-Revit panel.
            var companionData = new SplitButtonData("CompanionSplit", "Companion");
            if (ai.AddItem(companionData) is SplitButton companion)
            {
                companion.AddPushButton(Button(
                    "OpenCompanion", "Companion", "OpenCompanionWebCommand",
                    "Open the team's Technical Companion website in your web browser: catalogue cluster map (UMAP / t-SNE / PCA), Pareto and database explorer.",
                    "View-only: it reads the catalogue databases and does not see or change the Revit model. " +
                    "Starts the companion app on this computer only (http://127.0.0.1:8501); the first start takes about 10–30 s. " +
                    "Use the arrow below for the Revit panel instead."));
                companion.AddPushButton(Button(
                    "OpenCompanionPane", "Companion\nin Revit", "OpenCompanionCommand",
                    "Show the Technical Companion inside Revit, in a dockable panel.",
                    "Same app as the website, shown in a Revit panel (view-only)."));
                companion.IsSynchronizedWithCurrentItem = false;   // the main click always opens the website
            }

            // ---------------- 5. DEVELOPER ----------------
            RibbonPanel developer = application.CreateRibbonPanel(TabName, "Developer");

            var devData = new PulldownButtonData("DeveloperTools", "Developer\nTools")
            {
                ToolTip = "Test and research tools used while developing SpecSynth AI.",
                LargeImage = UI.SpecSynthTheme.RibbonIcon(UI.SpecSynthTheme.Glyph.Tools, 32),
                Image = UI.SpecSynthTheme.RibbonIcon(UI.SpecSynthTheme.Glyph.Tools, 16)
            };

            if (developer.AddItem(devData) is PulldownButton devTools)
            {
                // 2026-12-15: moved here from the Check panel (now part of the SpecSynth.AI Assistant)
                devTools.AddPushButton(Button(
                    "ToggleComplianceMode", "Compliance Mode", "ToggleComplianceModeCommand",
                    "Open the SpecSynth AI pane and colour walls in the active view by compliance status."));

                devTools.AddPushButton(Button(
                    "PerformanceDashboard", "Performance Dashboard", "OpenPerformanceDashboardCommand",
                    "Open the performance dashboard for the walls in this project."));

                devTools.AddSeparator();

                devTools.AddPushButton(Button(
                    "ThermalExtractionTest", "Thermal Extraction Test", "TestThermalExtractionCommand",
                    "Validate thermal data extraction from a selected wall (T01)."));

                devTools.AddPushButton(Button(
                    "ThermalClassificationValidation", "Validate Thermal Classification",
                    "ProjectThermalClassificationValidationCommand",
                    "Check how every wall in the project is classified for thermal analysis."));

                devTools.AddSeparator();

                devTools.AddPushButton(Button(
                    "RunAssemblyEvaluation", "Assembly Evaluation", "RunAssemblyEvaluationCommand",
                    "Evaluate generated wall assemblies against the v1.2.0 product databases (you pick the files)."));

                devTools.AddPushButton(Button(
                    "RunAssemblyPipelineTest", "Pipeline Integration Test", "RunAssemblyPipelineTestCommand",
                    "Run the assembly pipeline integration test."));

                devTools.AddPushButton(Button(
                    "RunAssemblyDatasetPipeline", "Assembly Dataset Pipeline",
                    "RunAssemblyDatasetPipelineTestCommand",
                    "Run the assembly dataset pipeline on product and assembly JSON files you select."));

                devTools.AddSeparator();

                devTools.AddPushButton(Button(
                    "OptimisationIntegrationTest", "Test Optimisation Result", "OptimisationIntegrationTestCommand",
                    "Load a Python optimisation result JSON and check it can be read."));
            }
        }

        private static PushButtonData Button(
            string name,
            string text,
            string commandClass,
            string toolTip,
            string? longDescription = null,
            string? iconFileName = null)
        {
            var data = new PushButtonData(name, text, _assemblyPath, CommandNamespace + commandClass)
            {
                ToolTip = toolTip
            };

            if (!string.IsNullOrEmpty(longDescription))
                data.LongDescription = longDescription;

            // Promo-style brand icons (dark tile, blue glyph) for every ver2 button.
            UI.SpecSynthTheme.Glyph glyph = GlyphFor(name);
            data.LargeImage = UI.SpecSynthTheme.RibbonIcon(glyph, 32);
            data.Image = UI.SpecSynthTheme.RibbonIcon(glyph, 16);

            return data;
        }

        private static UI.SpecSynthTheme.Glyph GlyphFor(string name) => name switch
        {
            "InspectElement" => UI.SpecSynthTheme.Glyph.Inspect,
            "CalculateWallPerformance" => UI.SpecSynthTheme.Glyph.Wall,
            "ToggleComplianceMode" => UI.SpecSynthTheme.Glyph.Compliance,
            "PerformanceDashboard" => UI.SpecSynthTheme.Glyph.Dashboard,
            "ProjectRequirements" => UI.SpecSynthTheme.Glyph.Requirements,
            "MaterialImporter" => UI.SpecSynthTheme.Glyph.Library,
            "ExportThermalSchedule" => UI.SpecSynthTheme.Glyph.Schedule,
            "ExportProjectWallAssemblies" => UI.SpecSynthTheme.Glyph.Export,
            "OpenAiAssistant" => UI.SpecSynthTheme.Glyph.Assistant,
            "OpenCompanion" => UI.SpecSynthTheme.Glyph.Dashboard,
            "OpenCompanionPane" => UI.SpecSynthTheme.Glyph.Dashboard,
            _ => UI.SpecSynthTheme.Glyph.Tools
        };

        // ============================================================
        // AUTOMATIC HEATMAP RECOVERY
        // ============================================================

        private void OnViewActivated(object? sender, Autodesk.Revit.UI.Events.ViewActivatedEventArgs args)
        {
            try
            {
                Document? doc = args.Document;
                if (doc != null && doc.IsValidObject)
                    Services.ActiveModel.Set(doc.Title);
            }
            catch
            {
                // Never break Revit's view switching.
            }
        }

        private void OnDocumentOpened(
            object? sender,
            DocumentOpenedEventArgs args)
        {
            Document doc = args.Document;

            bool recoveryRecordFound = false;

            try
            {
                if (doc == null || !doc.IsValidObject)
                    return;

                bool found =
                    PersistentHeatmapRecoveryStore.TryGetRecoveryRecord(
                        doc,
                        out PersistentHeatmapRecoveryStore.RecoveryRecord? record
                    );

                recoveryRecordFound = found && record != null;

                ComplianceModePaneProvider.UpdateRecoveryState(
                    recoveryRecordFound
                );

                if (!recoveryRecordFound || record == null)
                    return;

                // ----------------------------------------------------
                // READ-ONLY DOCUMENT CHECK
                // ----------------------------------------------------

                if (doc.IsReadOnly)
                {
                    TaskDialog.Show(
                        "SpecSynth AI - Automatic Recovery",
                        "A previous Compliance Heatmap session was detected, " +
                        "but this model is read-only.\n\n" +
                        "Recovery information has been preserved."
                    );

                    return;
                }

                int restoredCount = 0;
                int skippedCount = 0;

                // ----------------------------------------------------
                // RESTORE GRAPHICS
                // ----------------------------------------------------

                using (Transaction transaction = new Transaction(
                    doc,
                    "SpecSynth AI - Automatic Heatmap Recovery"))
                {
                    transaction.Start();

                    View? originalView =
                        doc.GetElement(record.OriginalViewId) as View;

                    View? recoveryView =
                        doc.GetElement(record.RecoveryViewId) as View;

                    if (originalView == null || recoveryView == null)
                    {
                        throw new InvalidOperationException(
                            "The original view or recovery view could not be found. " +
                            "Recovery information has been preserved."
                        );
                    }

                    foreach (ElementId elementId in record.ElementIds)
                    {
                        if (doc.GetElement(elementId) == null)
                        {
                            skippedCount++;
                            continue;
                        }

                        OverrideGraphicSettings originalSettings =
                            recoveryView.GetElementOverrides(elementId);

                        originalView.SetElementOverrides(
                            elementId,
                            originalSettings
                        );

                        restoredCount++;
                    }

                    // Delete recovery snapshot only when all elements
                    // have been successfully restored.

                    if (skippedCount == 0)
                    {
                        PersistentHeatmapRecoveryStore
                            .DeleteRecoverySnapshot(doc, record);
                    }

                    transaction.Commit();
                }

                // ----------------------------------------------------
                // UPDATE RECOVERY STATE
                // ----------------------------------------------------

                bool recoveryStillExists = skippedCount > 0;

                ComplianceModePaneProvider.UpdateRecoveryState(
                    recoveryStillExists
                );

                if (skippedCount == 0)
                {
                    ComplianceModePaneProvider.UpdateState(false);
                }

                // ----------------------------------------------------
                // RECOVERY RESULT
                // ----------------------------------------------------

                TaskDialog.Show(
                    "SpecSynth AI - Automatic Recovery",

                    "A previous Compliance Heatmap session was detected.\n\n" +
                    $"Elements restored: {restoredCount}\n" +
                    $"Elements skipped: {skippedCount}\n\n" +

                    (skippedCount == 0
                        ? "Original graphics have been restored successfully."
                        : "Some elements could not be restored. " +
                          "Recovery information has been preserved.")
                );
            }
            catch (Exception ex)
            {
                if (recoveryRecordFound)
                {
                    ComplianceModePaneProvider.UpdateRecoveryState(true);
                }

                TaskDialog.Show(
                    "SpecSynth AI - Recovery Error",
                    "Automatic heatmap recovery could not be completed.\n\n" +
                    ex.Message
                );
            }
        }

        // ============================================================
        // RIBBON ICON LOADER
        // ============================================================

        private static BitmapImage LoadRibbonIcon(string imagePath)
        {
            BitmapImage image = new BitmapImage();

            image.BeginInit();
            image.UriSource = new Uri(imagePath, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();

            return image;
        }

        // ============================================================
        // SHUTDOWN
        // ============================================================

        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentOpened -=
                OnDocumentOpened;
            application.ViewActivated -= OnViewActivated;

            // Stop the companion app only if this add-in started it.
            Services.CompanionLauncher.StopOurs();

            return Result.Succeeded;
        }
    }
}

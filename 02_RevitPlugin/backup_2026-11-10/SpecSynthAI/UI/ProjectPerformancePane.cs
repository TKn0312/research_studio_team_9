using Microsoft.Win32;

using SpecSynthAI.Events;
using SpecSynthAI.Services;

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ThermalEngine.Configuration;
using ThermalEngine.Models;
using ThermalEngine.Services;
using ThermalEngine.UI.Services;
using ThermalEngine.UI.ViewModels;
using ThermalEngine.UI.Views;

namespace SpecSynthAI.UI
{
    public partial class ProjectPerformancePane : UserControl
    {
        private readonly TextBlock _statusText;

        private readonly DashboardViewModel _viewModel;
        private readonly ProjectWallJsonImportService _importService;
        private readonly ProjectThermalClassificationService
            _classificationService;

        private readonly ProjectOverviewView _projectOverviewView;
        private readonly Expander _projectOverviewExpander;

        // KPI values
        private readonly TextBlock _totalWallsValue;
        private readonly TextBlock _averageUValueValue;
        private readonly TextBlock _compliantValue;
        private readonly TextBlock _needsReviewValue;

        // Distribution values
        private readonly TextBlock _goodCount;
        private readonly TextBlock _moderateCount;
        private readonly TextBlock _poorCount;
        private readonly TextBlock _notAnalysedCount;

        private readonly Border _goodBar;
        private readonly Border _moderateBar;
        private readonly Border _poorBar;
        private readonly Border _notAnalysedBar;

        // Project insights
        private readonly TextBlock _bestAssemblyText;
        private readonly TextBlock _worstAssemblyText;
        private readonly TextBlock _improvementText;
        private readonly TextBlock _dataQualityText;

        // Selected wall thermal analysis
        private readonly TextBlock _selectedWallNameText;
        private readonly TextBlock _selectedWallUValueText;
        private readonly TextBlock _selectedWallResistanceText;
        private readonly StackPanel _selectedWallLayersPanel;

        private const double DistributionBarWidth = 300;

        // =========================================
        // COLOUR HELPER
        // =========================================

        private static Brush BrushFromHex(string hex)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(hex)!);
        }

        // =========================================
        // CONSTRUCTOR
        // =========================================

        public ProjectPerformancePane()
        {
            MinWidth = 320;
            Background = BrushFromHex("#F4F6F8");

            // Initialise services
            _viewModel = new DashboardViewModel();

            _importService = new ProjectWallJsonImportService();

            _classificationService =
                new ProjectThermalClassificationService();

            // Initialise project overview
            _projectOverviewView = new ProjectOverviewView
            {
                DataContext = _viewModel
            };

            _projectOverviewExpander = new Expander
            {
                Header = "PROJECT MODEL OVERVIEW",
                IsExpanded = false,
                Content = _projectOverviewView,
                Background = Brushes.White,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 0, 0, 14)
            };

            var root = new DockPanel
            {
                LastChildFill = true,
                Background = BrushFromHex("#F4F6F8")
            };

            // =====================================
            // HEADER
            // =====================================

            var header = new Border
            {
                Background = BrushFromHex("#172B4D"),
                Padding = new Thickness(18, 20, 18, 20)
            };

            var headerStack = new StackPanel();

            headerStack.Children.Add(new TextBlock
            {
                Text = "SPECSYNTH AI",
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            });

            headerStack.Children.Add(new TextBlock
            {
                Text = "THERMAL PERFORMANCE",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#70E1C1"),
                Margin = new Thickness(0, 6, 0, 0)
            });

            headerStack.Children.Add(new TextBlock
            {
                Text = "Building Performance Intelligence",
                FontSize = 11,
                Foreground = BrushFromHex("#D6DFEA"),
                Margin = new Thickness(0, 8, 0, 0)
            });

            header.Child = headerStack;

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // =====================================
            // MAIN BODY
            // =====================================

            var body = new StackPanel
            {
                Margin = new Thickness(16)
            };

            body.Children.Add(new TextBlock
            {
                Text = "PROJECT PERFORMANCE",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 0, 0, 14)
            });

            // PROJECT OVERVIEW
            body.Children.Add(_projectOverviewExpander);

            // =====================================
            // KPI CARDS
            // =====================================

            body.Children.Add(CreateKpiCard(
                "TOTAL WALLS",
                "—",
                "Walls in active project",
                "#172B4D",
                out _totalWallsValue
            ));

            body.Children.Add(CreateKpiCard(
                "AVERAGE U-VALUE",
                "—",
                "W/(m²·K)",
                "#2685A6",
                out _averageUValueValue
            ));

            body.Children.Add(CreateKpiCard(
                "COMPLIANT",
                "—",
                "Walls passing project targets",
                "#269B70",
                out _compliantValue
            ));

            body.Children.Add(CreateKpiCard(
                "NEEDS REVIEW",
                "—",
                "Walls requiring inspection",
                "#D99A32",
                out _needsReviewValue
            ));

            // =====================================
            // PERFORMANCE DISTRIBUTION
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "PERFORMANCE DISTRIBUTION",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 22, 0, 6)
            });

            body.Children.Add(new TextBlock
            {
                Text = "Thermal performance across project wall types",
                FontSize = 10,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 0, 0, 14)
            });

            var distributionCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(8),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14)
            };

            var distributionStack = new StackPanel();

            distributionStack.Children.Add(
                CreateDistributionRow(
                    "Good performance",
                    "#269B70",
                    out _goodCount,
                    out _goodBar
                )
            );

            distributionStack.Children.Add(
                CreateDistributionRow(
                    "Moderate performance",
                    "#D99A32",
                    out _moderateCount,
                    out _moderateBar
                )
            );

            distributionStack.Children.Add(
                CreateDistributionRow(
                    "Poor performance",
                    "#D9534F",
                    out _poorCount,
                    out _poorBar
                )
            );

            distributionStack.Children.Add(
                CreateDistributionRow(
                    "Not analysed",
                    "#98A2B3",
                    out _notAnalysedCount,
                    out _notAnalysedBar
                )
            );

            distributionCard.Child = distributionStack;
            body.Children.Add(distributionCard);

            // =====================================
            // PROJECT INSIGHTS
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "PROJECT INSIGHTS",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 24, 0, 6)
            });

            body.Children.Add(new TextBlock
            {
                Text = "Key findings from thermal performance analysis",
                FontSize = 10,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 0, 0, 14)
            });

            body.Children.Add(CreateInsightCard(
                "BEST-PERFORMING ASSEMBLY",
                "Awaiting project analysis.",
                "#269B70",
                out _bestAssemblyText
            ));

            body.Children.Add(CreateInsightCard(
                "LOWEST-PERFORMING ASSEMBLY",
                "Awaiting project analysis.",
                "#D9534F",
                out _worstAssemblyText
            ));

            body.Children.Add(CreateInsightCard(
                "IMPROVEMENT OPPORTUNITIES",
                "Thermal improvement opportunities will appear here.",
                "#D99A32",
                out _improvementText
            ));

            body.Children.Add(CreateInsightCard(
                "DATA QUALITY",
                "Missing and unverified thermal properties will be identified here.",
                "#2685A6",
                out _dataQualityText
            ));

            // =====================================
            // SELECTED WALL THERMAL ANALYSIS
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "SELECTED WALL THERMAL ANALYSIS",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 24, 0, 10)
            });

            var selectedWallCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(8),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var selectedWallLayout = new StackPanel();

            _selectedWallNameText = new TextBlock
            {
                Text = "No wall selected",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#172B4D"),
                TextWrapping = TextWrapping.Wrap
            };

            selectedWallLayout.Children.Add(_selectedWallNameText);

            _selectedWallUValueText = new TextBlock
            {
                Text = "U-value: — W/(m²·K)",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#2685A6"),
                Margin = new Thickness(0, 12, 0, 4)
            };

            selectedWallLayout.Children.Add(_selectedWallUValueText);

            _selectedWallResistanceText = new TextBlock
            {
                Text = "Total resistance: — m²·K/W",
                FontSize = 11,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 0, 0, 12)
            };

            selectedWallLayout.Children.Add(_selectedWallResistanceText);

            selectedWallLayout.Children.Add(new TextBlock
            {
                Text = "LAYER RESISTANCE BREAKDOWN",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#475467"),
                Margin = new Thickness(0, 4, 0, 8)
            });

            _selectedWallLayersPanel = new StackPanel();

            _selectedWallLayersPanel.Children.Add(new TextBlock
            {
                Text = "Select a wall to view its thermal layer breakdown.",
                FontSize = 11,
                Foreground = BrushFromHex("#98A2B3"),
                TextWrapping = TextWrapping.Wrap
            });

            selectedWallLayout.Children.Add(_selectedWallLayersPanel);

            selectedWallCard.Child = selectedWallLayout;
            body.Children.Add(selectedWallCard);

            // =====================================
            // ANALYSIS SECTION
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "ANALYSIS",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 24, 0, 12)
            });

            var projectButton = new Button
            {
                Content = "Load Project Overview",
                Height = 38,
                Margin = new Thickness(0, 0, 0, 8),
                Background = BrushFromHex("#172B4D"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };

            projectButton.Click += ProjectButton_Click;
            body.Children.Add(projectButton);

            var selectionButton = new Button
            {
                Content = "Inspect Selection",
                Height = 38,
                Background = BrushFromHex("#E8EEF5"),
                Foreground = BrushFromHex("#172B4D"),
                BorderThickness = new Thickness(0)
            };

            selectionButton.Click += SelectionButton_Click;
            body.Children.Add(selectionButton);

            // =====================================
            // SYSTEM STATUS
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "SYSTEM STATUS",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 22, 0, 8)
            });

            _statusText = new TextBlock
            {
                Text = "Dashboard initialized. Awaiting project data.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11,
                Foreground = BrushFromHex("#667085")
            };

            body.Children.Add(_statusText);

            // =====================================
            // FOOTER
            // =====================================

            body.Children.Add(new TextBlock
            {
                Text = "SpecSynth AI | IAAC Research Studio",
                FontSize = 10,
                Foreground = BrushFromHex("#98A2B3"),
                Margin = new Thickness(0, 25, 0, 0)
            });

            // =====================================
            // SCROLL VIEWER
            // =====================================

            var scrollViewer = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            root.Children.Add(scrollViewer);

            Content = root;
        }

        // =========================================
        // LOAD PROJECT AND CLASSIFY
        // =========================================

        private void ProjectButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if (!ProjectAnalysisEventManager.IsInitialized)
                {
                    UpdateStatus(
                        "Project analysis is not initialized. " +
                        "Close and reopen the Performance Dashboard.");

                    return;
                }

                UpdateStatus(
                    "Project analysis requested. " +
                    "Collecting walls from the active Revit model...");

                if (sender is Button button)
                    button.IsEnabled = false;

                ProjectAnalysisEventManager.RequestAnalysis(result =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (!result.Success)
                            {
                                UpdateStatus(
                                    "Project analysis failed:\n" +
                                    result.Message);

                                return;
                            }

                            // 1. Import the JSON generated by Revit.
                            var project = _importService.ImportProject(
                                result.JsonFilePath);

                            // 2. Update the existing dashboard ViewModel.
                            _viewModel.LoadProjectData(project);

                            _projectOverviewExpander.IsExpanded = true;

                            // 3. Classify each unique wall type.
                            ProjectThermalClassificationResult classification =
                                _classificationService.ClassifyProject(
                                    project.WallTypes);

                            // 4. Calculate average U-value.
                            var validRecords = project.WallTypes
                                .Where(w =>
                                    w.ThermalPerformance?.IsValid == true &&
                                    w.ThermalPerformance.UValue.HasValue)
                                .ToList();

                            string averageUValue = "—";

                            if (validRecords.Count > 0)
                            {
                                double average = validRecords.Average(
                                    w => w.ThermalPerformance!.UValue!.Value);

                                averageUValue = average.ToString("F3");
                            }

                            // 5. Update KPI cards.
                            UpdateKpiValues(
                                project.TotalPlacedWalls.ToString(),
                                averageUValue,
                                classification.GoodCount.ToString(),
                                classification.NeedsReviewCount.ToString());

                            // 6. Update performance distribution.
                            //
                            // Unsupported functions are grouped into
                            // Not Analysed in the four-category chart.
                            // Their separate count is shown in Data Quality.

                            int notAnalysed =
                                classification.NotAnalysedCount +
                                classification.UnsupportedCount;

                            UpdateDistribution(
                                classification.GoodCount,
                                classification.ModerateCount,
                                classification.PoorCount,
                                notAnalysed);

                            // 7. Find best and worst valid assemblies.
                            var validAssemblies = _viewModel.Assemblies
                                .Where(a => a.IsValid)
                                .OrderBy(a => a.UValue)
                                .ToList();

                            string bestAssembly =
                                "No valid assembly available.";

                            string worstAssembly =
                                "No valid assembly available.";

                            if (validAssemblies.Count > 0)
                            {
                                var best = validAssemblies.First();
                                var worst = validAssemblies.Last();

                                bestAssembly =
                                    $"{best.AssemblyName} — " +
                                    $"{best.UValue:F3} W/(m²·K)";

                                worstAssembly =
                                    $"{worst.AssemblyName} — " +
                                    $"{worst.UValue:F3} W/(m²·K)";
                            }

                            // 8. Update project insights.
                            string dataQuality =
                                $"Successful extractions: {project.SuccessfulExtractions}\n" +
                                $"Failed extractions: {project.FailedExtractions}\n" +
                                $"Invalid calculations: {project.InvalidAssemblies}\n" +
                                $"Unsupported wall functions: {classification.UnsupportedCount}\n" +
                                $"Not analysed: {classification.NotAnalysedCount}";

                            UpdateInsights(
                                bestAssembly,
                                worstAssembly,
                                $"{_viewModel.BestImprovement:F1}% improvement compared with baseline.",
                                dataQuality);

                            // 9. Update system status.
                            UpdateStatus(
                                $"Project analysis completed.\n" +
                                $"Project: {project.ProjectName}\n" +
                                $"Placed walls: {project.TotalPlacedWalls}\n" +
                                $"Unique wall types: {project.UniqueWallTypes}\n\n" +
                                $"GOOD: {classification.GoodCount}\n" +
                                $"MODERATE: {classification.ModerateCount}\n" +
                                $"POOR: {classification.PoorCount}\n" +
                                $"NOT ANALYSED: {classification.NotAnalysedCount}\n" +
                                $"UNSUPPORTED: {classification.UnsupportedCount}\n\n" +
                                $"Export: {result.JsonFilePath}");
                        }
                        catch (Exception ex)
                        {
                            UpdateStatus(
                                "Dashboard update failed:\n" + ex.Message);
                        }
                        finally
                        {
                            if (sender is Button completedButton)
                                completedButton.IsEnabled = true;
                        }
                    }));
                });
            }
            catch (Exception ex)
            {
                if (sender is Button button)
                    button.IsEnabled = true;

                UpdateStatus(
                    "Unable to start project analysis:\n" + ex.Message);
            }
        }

        // =========================================
        // INSPECT SELECTED REVIT WALL
        // =========================================

        private void SelectionButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if (!PerformanceSelectionEventManager.IsInitialized)
                {
                    UpdateStatus(
                        "Selection service is not initialized. " +
                        "Close and reopen the Performance Dashboard.");

                    return;
                }

                UpdateStatus(
                    "Selection request sent to Revit. Select a wall in the model.");

                PerformanceSelectionEventManager.SetCompletionCallback(
                    result =>
                    {
                        Dispatcher.BeginInvoke(
                            new Action(() => DisplaySelectionResult(result)));
                    });

                PerformanceSelectionEventManager.Raise();
            }
            catch (Exception ex)
            {
                UpdateStatus(
                    "Unable to start wall selection.\n" + ex.Message);
            }
        }

        // =========================================
        // DISPLAY EXTRACTED WALL INFORMATION
        // =========================================

        private void DisplaySelectionResult(
            PerformanceWallSelectionResult result)
        {
            if (result.WasCancelled)
            {
                UpdateStatus("Wall selection cancelled.");
                return;
            }

            if (!result.Success)
            {
                UpdateStatus(
                    "Wall extraction failed.\n" + result.Message);

                return;
            }

            if (result.Assembly == null)
            {
                UpdateStatus(
                    "Wall was selected, but no thermal assembly was returned.");

                return;
            }

            _selectedWallNameText.Text =
                $"{result.WallName} | {result.WallTypeName}";

            _selectedWallLayersPanel.Children.Clear();

            var calculator = new ThermalCalculator();

            ThermalCalculationResult calculation =
                calculator.CalculateAssembly(
                    result.Assembly.Layers,
                    HeatFlowDirection.Horizontal);

            if (!calculation.IsValid)
            {
                _selectedWallUValueText.Text =
                    "U-value: Cannot verify";

                _selectedWallResistanceText.Text =
                    "Total resistance: Not calculated";

                _selectedWallUValueText.Foreground =
                    BrushFromHex("#D99A32");

                _selectedWallLayersPanel.Children.Add(new TextBlock
                {
                    Text = "Calculation issues:",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#D9534F"),
                    Margin = new Thickness(0, 0, 0, 5)
                });

                foreach (string error in calculation.Errors)
                {
                    _selectedWallLayersPanel.Children.Add(new TextBlock
                    {
                        Text = "• " + error,
                        FontSize = 11,
                        Foreground = BrushFromHex("#667085"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 4)
                    });
                }

                UpdateStatus(
                    $"Wall extracted: {result.WallName}. " +
                    "Thermal calculation could not be verified.");

                return;
            }

            _selectedWallUValueText.Text =
                $"U-value: {calculation.UValue.Value:F3} W/(m²·K)";

            _selectedWallUValueText.Foreground =
                BrushFromHex("#2685A6");

            _selectedWallResistanceText.Text =
                $"Total resistance: {calculation.TotalResistance:F3} m²·K/W  |  " +
                $"Layer resistance: {calculation.LayerResistance:F3} m²·K/W";

            for (int index = 0;
                 index < result.Assembly.Layers.Count;
                 index++)
            {
                var layer = result.Assembly.Layers[index];
                var layerResult = calculation.LayerResults[index];

                var layerCard = new Border
                {
                    Background = BrushFromHex("#F7F9FB"),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(9),
                    Margin = new Thickness(0, 0, 0, 7)
                };

                var layerContent = new StackPanel();

                layerContent.Children.Add(new TextBlock
                {
                    Text = $"{index + 1}. {layer.LayerName}",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#172B4D"),
                    TextWrapping = TextWrapping.Wrap
                });

                layerContent.Children.Add(new TextBlock
                {
                    Text =
                        $"Thickness: {layer.ThicknessMm:F1} mm  |  " +
                        $"Conductivity: {layer.ThermalConductivityWmK!.Value:F4} W/(m·K)",
                    FontSize = 10,
                    Foreground = BrushFromHex("#667085"),
                    Margin = new Thickness(0, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });

                layerContent.Children.Add(new TextBlock
                {
                    Text =
                        $"Resistance: {layerResult.ThermalResistance:F3} m²·K/W  |  " +
                        $"Contribution: {layerResult.ResistanceContributionPercentage:F1}%",
                    FontSize = 10,
                    Foreground = BrushFromHex("#2685A6"),
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });

                layerContent.Children.Add(new TextBlock
                {
                    Text = $"Conductivity source: {layer.ConductivitySource}",
                    FontSize = 9,
                    Foreground = BrushFromHex("#98A2B3"),
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });

                layerCard.Child = layerContent;

                _selectedWallLayersPanel.Children.Add(layerCard);
            }

            // Surface resistances
            _selectedWallLayersPanel.Children.Add(new TextBlock
            {
                Text =
                    $"Surface resistances: Internal " +
                    $"{calculation.InternalSurfaceResistance:F2} + External " +
                    $"{calculation.ExternalSurfaceResistance:F2} m²·K/W",
                FontSize = 10,
                Foreground = BrushFromHex("#667085"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            UpdateStatus(
                $"Thermal calculation completed for {result.WallName}. " +
                $"U-value: {calculation.UValue.Value:F3} W/(m²·K).");
        }

        // =========================================
        // KPI CARD BUILDER
        // =========================================

        private Border CreateKpiCard(
            string title,
            string value,
            string description,
            string accentColour,
            out TextBlock valueText)
        {
            var card = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(8),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var layout = new StackPanel();

            layout.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#667085")
            });

            valueText = new TextBlock
            {
                Text = value,
                FontSize = 25,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex(accentColour),
                Margin = new Thickness(0, 8, 0, 4)
            };

            layout.Children.Add(valueText);

            layout.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 10,
                Foreground = BrushFromHex("#98A2B3")
            });

            card.Child = layout;

            return card;
        }

        // =========================================
        // DISTRIBUTION ROW BUILDER
        // =========================================

        private StackPanel CreateDistributionRow(
            string category,
            string colour,
            out TextBlock countText,
            out Border progressBar)
        {
            var row = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 16)
            };

            var labelGrid = new Grid();

            labelGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(
                        1,
                        GridUnitType.Star)
                });

            labelGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            var label = new TextBlock
            {
                Text = category,
                FontSize = 11,
                Foreground = BrushFromHex("#475467")
            };

            countText = new TextBlock
            {
                Text = "—",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex("#172B4D")
            };

            Grid.SetColumn(label, 0);
            Grid.SetColumn(countText, 1);

            labelGrid.Children.Add(label);
            labelGrid.Children.Add(countText);

            row.Children.Add(labelGrid);

            var barBackground = new Border
            {
                Height = 8,
                Background = BrushFromHex("#EDF0F4"),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            progressBar = new Border
            {
                Width = 0,
                Height = 8,
                Background = BrushFromHex(colour),
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Left
            };

            barBackground.Child = progressBar;

            row.Children.Add(barBackground);

            return row;
        }

        // =========================================
        // INSIGHT CARD BUILDER
        // =========================================

        private Border CreateInsightCard(
            string title,
            string description,
            string accentColour,
            out TextBlock descriptionText)
        {
            var card = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(8),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var layout = new StackPanel();

            layout.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFromHex(accentColour)
            });

            descriptionText = new TextBlock
            {
                Text = description,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 8, 0, 0)
            };

            layout.Children.Add(descriptionText);

            card.Child = layout;

            return card;
        }

        // =========================================
        // UPDATE KPI VALUES
        // =========================================

        public void UpdateKpiValues(
            string totalWalls,
            string averageUValue,
            string compliant,
            string needsReview)
        {
            _totalWallsValue.Text = totalWalls;
            _averageUValueValue.Text = averageUValue;
            _compliantValue.Text = compliant;
            _needsReviewValue.Text = needsReview;
        }

        // =========================================
        // UPDATE PERFORMANCE DISTRIBUTION
        // =========================================

        public void UpdateDistribution(
            int good,
            int moderate,
            int poor,
            int notAnalysed)
        {
            if (good < 0 || moderate < 0 ||
                poor < 0 || notAnalysed < 0)
            {
                return;
            }

            int total =
                good + moderate + poor + notAnalysed;

            _goodCount.Text = good.ToString();
            _moderateCount.Text = moderate.ToString();
            _poorCount.Text = poor.ToString();
            _notAnalysedCount.Text = notAnalysed.ToString();

            if (total == 0)
            {
                _goodBar.Width = 0;
                _moderateBar.Width = 0;
                _poorBar.Width = 0;
                _notAnalysedBar.Width = 0;

                return;
            }

            _goodBar.Width =
                DistributionBarWidth * good / total;

            _moderateBar.Width =
                DistributionBarWidth * moderate / total;

            _poorBar.Width =
                DistributionBarWidth * poor / total;

            _notAnalysedBar.Width =
                DistributionBarWidth * notAnalysed / total;
        }

        // =========================================
        // UPDATE PROJECT INSIGHTS
        // =========================================

        public void UpdateInsights(
            string bestAssembly,
            string worstAssembly,
            string improvement,
            string dataQuality)
        {
            _bestAssemblyText.Text = bestAssembly;
            _worstAssemblyText.Text = worstAssembly;
            _improvementText.Text = improvement;
            _dataQualityText.Text = dataQuality;
        }

        // =========================================
        // UPDATE SYSTEM STATUS
        // =========================================

        public void UpdateStatus(string message)
        {
            _statusText.Text = message;
        }
    }
}
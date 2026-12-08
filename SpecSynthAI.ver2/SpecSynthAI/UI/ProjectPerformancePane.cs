using Microsoft.Win32;

using SpecSynthAI.Events;
using SpecSynthAI.Services;
using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;
using SpecSynthAI.AssemblyOptimisation.Services.MultiObjective.Integration;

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

        // Multi-objective optimisation results
        private readonly StackPanel _optimisationResultsHost;

        // User-selected optimisation objectives
        private readonly CheckBox _objectiveUValueCheckBox;
        private readonly CheckBox _objectiveCarbonCheckBox;
        private readonly CheckBox _objectiveCostCheckBox;

        // Optimisation run history
        private readonly OptimisationRunHistoryService _runHistoryService;
        private readonly ListBox _runHistoryList;
        private readonly TextBlock _runHistoryStatusText;

        // Optimisation run comparison
        private readonly OptimisationRunComparisonService _runComparisonService;
        private readonly ComboBox _compareRunACombo;
        private readonly ComboBox _compareRunBCombo;
        private readonly StackPanel _runComparisonHost;

        // Optimisation inputs (OPTIMISE tab)
        private readonly ComboBox _engineCombo;
        private readonly TextBlock _engineNoteText;
        private readonly ComboBox _replaceableLayerCombo;
        private readonly TextBox _weightUValueBox;
        private readonly TextBox _weightCarbonBox;
        private readonly TextBox _weightCostBox;
        private readonly TextBox _maxWallBox;
        private readonly TextBox _minInsulationBox;
        private readonly TextBox _maxInsulationBox;
        private readonly TextBox _stepBox;
        private readonly TextBox _populationBox;
        private readonly TextBox _generationsBox;
        private readonly StackPanel _algorithmPanel;
        private readonly TextBlock _baselineStatusText;
        private readonly CheckBox _excludeUnknownLayersCheckBox;
        private readonly Border _optimiseMessageBorder;
        private readonly TextBlock _optimiseMessageText;

        // RUNS tab
        private readonly StackPanel _runResultsHost;
        private readonly TextBlock _runHistoryHeadlineText;
        private readonly Expander _integrityExpander;
        private readonly TextBlock _integrityWarningsText;

        /// <summary>The wall last inspected in the WALL tab: the optimisation baseline.</summary>
        private BaselineAssemblyContext? _selectedBaseline;

        private readonly DashboardViewModel _viewModel;
        private readonly ProjectWallJsonImportService _importService;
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
        private readonly TextBlock _unsupportedCount;

        private readonly Border _goodBar;
        private readonly Border _moderateBar;
        private readonly Border _poorBar;
        private readonly Border _notAnalysedBar;
        private readonly Border _unsupportedBar;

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
        private readonly StackPanel _selectedWallDiagnosticsPanel;
        private readonly StackPanel _selectedWallQualityPanel;

        private const double DistributionBarWidth = 300;

        // =========================================
        // COLOUR HELPER
        // =========================================

        private static Brush BrushFromHex(string hex)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(SpecSynthTheme.MapHex(hex))!);
        }

        // =========================================
        // CONSTRUCTOR
        // =========================================

        public ProjectPerformancePane()
        {
            Loaded += (_, _) => SpecSynthTheme.Apply(this);
            MinWidth = 320;
            Background = BrushFromHex("#F4F6F8");

            // Initialise services
            _viewModel = new DashboardViewModel();

            _importService = new ProjectWallJsonImportService();

            _runHistoryService = new OptimisationRunHistoryService();
            _runComparisonService = new OptimisationRunComparisonService();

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
                Background = SpecSynthTheme.Panel,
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
                Background = SpecSynthTheme.Header,
                Padding = new Thickness(18, 20, 18, 20)
            };

            var headerStack = new StackPanel();

            headerStack.Children.Add(SpecSynthTheme.Brandbar("Thermal performance"));

            

            headerStack.Children.Add(SpecSynthTheme.Heading("Building performance", "intelligence", 18, onHeader: true));

            header.Child = headerStack;

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // =====================================
            // SYSTEM STATUS (always visible, below the tabs)
            // =====================================

            var statusBar = new Border
            {
                Background = SpecSynthTheme.Panel,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 8, 16, 8)
            };

            _statusText = new TextBlock
            {
                Text = "Dashboard initialized. Awaiting project data.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 10,
                Foreground = BrushFromHex("#667085")
            };

            // Multi-line reports (project analysis, optimisation) used to be cut off at 90 px.
            statusBar.Child = new ScrollViewer
            {
                Content = _statusText,
                MaxHeight = 150,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            DockPanel.SetDock(statusBar, Dock.Bottom);
            root.Children.Add(statusBar);

            // =====================================
            // TABS: OVERVIEW | WALL | OPTIMISE | RUNS | AI INSIGHTS
            // =====================================

            var overviewTab = NewTabBody();
            var wallTab = NewTabBody();
            var optimiseTab = NewTabBody();
            var runsTab = NewTabBody();
            var insightsTab = NewTabBody();

            var mainTabs = new TabControl
            {
                Background = BrushFromHex("#F4F6F8"),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 6, 0, 0)
            };
            mainTabs.Items.Add(new TabItem { Header = "OVERVIEW", Content = WrapTab(overviewTab) });
            mainTabs.Items.Add(new TabItem { Header = "WALL", Content = WrapTab(wallTab) });
            mainTabs.Items.Add(new TabItem { Header = "OPTIMISE", Content = WrapTab(optimiseTab) });
            mainTabs.Items.Add(new TabItem { Header = "RUNS", Content = WrapTab(runsTab) });
            mainTabs.Items.Add(new TabItem { Header = "AI INSIGHTS", Content = WrapTab(insightsTab) });
            root.Children.Add(mainTabs);
            _mainTabs = mainTabs;   // ver2: lets the AI Assistant open the OPTIMISE tab

            // =====================================
            // OVERVIEW TAB
            // =====================================

            var projectButton = new Button
            {
                Content = "Open Detailed Project Analysis",
                Height = 38,
                Margin = new Thickness(0, 0, 0, 14),
                Background = SpecSynthTheme.Header,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            projectButton.Click += ProjectButton_Click;
            overviewTab.Children.Add(projectButton);

            overviewTab.Children.Add(SectionTitle("PROJECT PERFORMANCE", 0));
            overviewTab.Children.Add(_projectOverviewExpander);

            overviewTab.Children.Add(CreateKpiCard("TOTAL WALLS", "—", "Walls in active project", "#172B4D", out _totalWallsValue));
            overviewTab.Children.Add(CreateKpiCard("AVERAGE U-VALUE", "—", "W/(m²·K)", "#2685A6", out _averageUValueValue));
            overviewTab.Children.Add(CreateKpiCard("COMPLIANT", "—", "Walls passing project targets", "#269B70", out _compliantValue));
            overviewTab.Children.Add(CreateKpiCard("NEEDS IMPROVEMENT", "—", "Walls with poor thermal performance", "#D99A32", out _needsReviewValue));

            overviewTab.Children.Add(SectionTitle("PERFORMANCE DISTRIBUTION", 22));
            overviewTab.Children.Add(SectionNote("Thermal performance across project wall types"));

            var distributionCard = new Border
            {
                Background = SpecSynthTheme.Panel,
                CornerRadius = new CornerRadius(8),
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14)
            };
            var distributionStack = new StackPanel();
            distributionStack.Children.Add(CreateDistributionRow("Good performance", "#269B70", out _goodCount, out _goodBar));
            distributionStack.Children.Add(CreateDistributionRow("Moderate performance", "#D99A32", out _moderateCount, out _moderateBar));
            distributionStack.Children.Add(CreateDistributionRow("Poor performance", "#D9534F", out _poorCount, out _poorBar));
            distributionStack.Children.Add(CreateDistributionRow("Not analysed", "#98A2B3", out _notAnalysedCount, out _notAnalysedBar));
            distributionStack.Children.Add(CreateDistributionRow("Unsupported", "#667085", out _unsupportedCount, out _unsupportedBar));
            distributionCard.Child = distributionStack;
            overviewTab.Children.Add(distributionCard);

            // =====================================
            // WALL TAB
            // =====================================

            wallTab.Children.Add(SectionNote("Select a wall in the Revit model to extract its layers and calculate its thermal performance. The selected wall is also the baseline for optimisation."));

            var selectionButton = new Button
            {
                Content = "Inspect Wall in Revit",
                Height = 38,
                Margin = new Thickness(0, 0, 0, 12),
                Background = SpecSynthTheme.Header,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            selectionButton.Click += SelectionButton_Click;
            wallTab.Children.Add(selectionButton);

            var selectedWallCard = new Border
            {
                Background = SpecSynthTheme.Panel,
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
            _selectedWallDiagnosticsPanel = new StackPanel();
            _selectedWallQualityPanel = new StackPanel();
            AddEmptyState(_selectedWallLayersPanel, "Select a wall to view its layer resistance breakdown.");
            AddEmptyState(_selectedWallDiagnosticsPanel, "Select a wall to view its thermal diagnostics.");
            AddEmptyState(_selectedWallQualityPanel, "Select a wall to assess material data quality.");

            var analysisTabs = new TabControl
            {
                Margin = new Thickness(0, 8, 0, 0),
                Background = SpecSynthTheme.Panel,
                BorderThickness = new Thickness(0)
            };
            analysisTabs.Items.Add(new TabItem { Header = "LAYERS", Content = CreateTabContent(_selectedWallLayersPanel) });
            analysisTabs.Items.Add(new TabItem { Header = "DIAGNOSTICS", Content = CreateTabContent(_selectedWallDiagnosticsPanel) });
            analysisTabs.Items.Add(new TabItem { Header = "DATA QUALITY", Content = CreateTabContent(_selectedWallQualityPanel) });
            selectedWallLayout.Children.Add(analysisTabs);
            selectedWallCard.Child = selectedWallLayout;
            wallTab.Children.Add(selectedWallCard);

            // =====================================
            // OPTIMISE TAB
            // =====================================

            optimiseTab.Children.Add(SectionTitle("MULTI-OBJECTIVE OPTIMISATION", 0));
            optimiseTab.Children.Add(SectionNote("Compare material alternatives for one layer of the selected wall across thermal performance, embodied carbon and cost."));

            _baselineStatusText = new TextBlock
            {
                Text = "No wall baseline yet. Open the WALL tab, click 'Inspect Wall in Revit' and select a wall.",
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#9A5B13"),
                Background = BrushFromHex("#FFF4E5"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            optimiseTab.Children.Add(_baselineStatusText);

            var inputsCard = NewCard();
            var inputs = new StackPanel();
            inputsCard.Child = inputs;
            optimiseTab.Children.Add(inputsCard);

            inputs.Children.Add(CardTitle("OPTIMISATION INPUTS"));
            inputs.Children.Add(SectionNote("Choose the engine and the layer to replace, the objectives and their priorities, and the thickness constraints."));

            inputs.Children.Add(FieldLabel("OPTIMISATION ENGINE"));
            _engineCombo = new ComboBox { Height = 30, Margin = new Thickness(0, 0, 0, 6) };
            _engineCombo.Items.Add(new ComboBoxItem { Content = "Stage 9.10 — Synthetic NSGA-II", Tag = OptimisationEngineModes.Stage910 });
            _engineCombo.Items.Add(new ComboBoxItem { Content = "Catalogue — Discrete Product Variants", Tag = OptimisationEngineModes.Catalogue });
            _engineCombo.SelectedIndex = 0;
            inputs.Children.Add(_engineCombo);

            _engineNoteText = new TextBlock
            {
                FontSize = 9,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 0, 0, 10)
            };
            inputs.Children.Add(_engineNoteText);

            inputs.Children.Add(FieldLabel("REPLACEABLE LAYER"));
            _replaceableLayerCombo = new ComboBox
            {
                Height = 30,
                Margin = new Thickness(0, 0, 0, 10),
                IsEnabled = false
            };
            inputs.Children.Add(_replaceableLayerCombo);
            _replaceableLayerCombo.SelectionChanged += (_, _) =>
            {
                // A manual change replaces the suggestion text.
                if (_selectedBaseline != null && _replaceableLayerCombo.SelectedItem is ComboBoxItem { Tag: int chosen } &&
                    _selectedBaseline.Layers.FirstOrDefault(l => l.LayerOrder == chosen) is { } layer &&
                    layer.MaterialName != _replaceableSuggestedName)
                {
                    _replaceableSuggestedName = layer.MaterialName;
                    _replaceableSuggestedReason = null;
                }
                RefreshBaselineStatus();
            };

            var chooseLayerButton = new Button
            {
                Content = "Choose layer from wall section…",
                Height = 30,
                Margin = new Thickness(0, -4, 0, 10),
                Background = BrushFromHex("#E8EEF5"),
                Foreground = BrushFromHex("#172B4D"),
                BorderThickness = new Thickness(0)
            };
            chooseLayerButton.Click += (_, _) =>
            {
                if (_selectedBaseline == null)
                    ShowOptimiseMessage("No wall yet. Open the WALL tab, click 'Inspect Wall in Revit' and select a wall.", OptimiseMessageKind.Info);
                else
                    AskForReplaceableLayer();
            };
            inputs.Children.Add(chooseLayerButton);

            _excludeUnknownLayersCheckBox = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = "Keep layers without a verified λ (e.g. air gaps, metal studs) and count their thermal " +
                           "resistance as 0. The U-value is then conservative (the real wall performs the same or better). " +
                           "No conductivity is invented.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 10
                },
                IsChecked = true,
                Foreground = BrushFromHex("#344054"),
                Margin = new Thickness(0, 0, 0, 12)
            };
            _excludeUnknownLayersCheckBox.Checked += (_, _) => RefreshBaselineStatus();
            _excludeUnknownLayersCheckBox.Unchecked += (_, _) => RefreshBaselineStatus();
            inputs.Children.Add(_excludeUnknownLayersCheckBox);

            inputs.Children.Add(FieldLabel("OBJECTIVES AND PRIORITY (relative weight)"));
            _objectiveUValueCheckBox = new CheckBox { Content = "Minimise U-value (thermal performance)", IsChecked = true, Foreground = BrushFromHex("#344054"), VerticalAlignment = VerticalAlignment.Center };
            _objectiveCarbonCheckBox = new CheckBox { Content = "Minimise embodied carbon", IsChecked = true, Foreground = BrushFromHex("#344054"), VerticalAlignment = VerticalAlignment.Center };
            _objectiveCostCheckBox = new CheckBox { Content = "Minimise material cost", IsChecked = true, Foreground = BrushFromHex("#344054"), VerticalAlignment = VerticalAlignment.Center };
            inputs.Children.Add(ObjectiveRow(_objectiveUValueCheckBox, "5", out _weightUValueBox));
            inputs.Children.Add(ObjectiveRow(_objectiveCarbonCheckBox, "3", out _weightCarbonBox));
            inputs.Children.Add(ObjectiveRow(_objectiveCostCheckBox, "2", out _weightCostBox));
            inputs.Children.Add(SectionNote("Select at least one objective. Weights are normalised over the selected objectives and only rank the Pareto set (Stage 9.10); they never remove a Pareto solution."));

            inputs.Children.Add(FieldLabel("OPTIMISATION CONSTRAINTS"));
            inputs.Children.Add(BuildQueryLimitsRow()); // ver2 step 4: limits from the AI Assistant query
            inputs.Children.Add(NumberRow("Maximum wall thickness (mm)", "350", out _maxWallBox));
            inputs.Children.Add(NumberRow("Minimum insulation (mm)", "40", out _minInsulationBox));
            inputs.Children.Add(NumberRow("Maximum insulation (mm)", "200", out _maxInsulationBox));
            inputs.Children.Add(NumberRow("Thickness increment (mm)", "10", out _stepBox));

            _algorithmPanel = new StackPanel();
            _algorithmPanel.Children.Add(FieldLabel("ALGORITHM SETTINGS"));
            _algorithmPanel.Children.Add(NumberRow("Population size", "40", out _populationBox));
            _algorithmPanel.Children.Add(NumberRow("Generations", "60", out _generationsBox));
            inputs.Children.Add(_algorithmPanel);

            _engineCombo.SelectionChanged += (_, _) => UpdateEngineUi();

            var loadOptimisationButton = new Button
            {
                Content = "Run Multi-Objective Optimisation",
                Height = 38,
                Margin = new Thickness(0, 4, 0, 8),
                Background = BrushFromHex("#2685A6"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            loadOptimisationButton.Click += LoadOptimisationResults_Click;
            optimiseTab.Children.Add(loadOptimisationButton);

            var exportRequestButton = new Button
            {
                Content = "Export Optimisation Request (JSON)",
                Height = 34,
                Margin = new Thickness(0, 0, 0, 10),
                Background = BrushFromHex("#E8EEF5"),
                Foreground = BrushFromHex("#172B4D"),
                BorderThickness = new Thickness(0)
            };
            exportRequestButton.Click += ExportOptimisationRequest_Click;
            optimiseTab.Children.Add(exportRequestButton);

            // Run messages are shown here, next to the button, not only in the status bar at the bottom.
            _optimiseMessageText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
            _optimiseMessageBorder = new Border
            {
                Child = _optimiseMessageText,
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            optimiseTab.Children.Add(_optimiseMessageBorder);

            _optimisationResultsHost = new StackPanel();
            _optimisationResultsHost.Children.Add(new TextBlock
            {
                Text = "No optimisation results loaded.",
                FontSize = 11,
                Foreground = BrushFromHex("#98A2B3"),
                Margin = new Thickness(0, 8, 0, 8)
            });
            optimiseTab.Children.Add(_optimisationResultsHost);

            // =====================================
            // RUNS TAB
            // =====================================

            runsTab.Children.Add(SectionTitle("SAVED OPTIMISATION RUNS", 0));
            runsTab.Children.Add(SectionNote("Runs are read from the Stage 9.10 and catalogue run folders. Loading a run shows its saved result; it does not rerun Python."));

            _runHistoryList = new ListBox
            {
                Height = 190,
                Background = SpecSynthTheme.Panel,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                FontSize = 10,
                DisplayMemberPath = nameof(OptimisationRunHistoryItem.DisplayLabel),
                SelectionMode = SelectionMode.Single
            };
            runsTab.Children.Add(_runHistoryList);

            _runHistoryHeadlineText = new TextBlock
            {
                Text = "History has not been scanned yet.",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#B54708"),
                Margin = new Thickness(0, 8, 0, 2)
            };
            runsTab.Children.Add(_runHistoryHeadlineText);

            _runHistoryStatusText = new TextBlock
            {
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            runsTab.Children.Add(_runHistoryStatusText);

            _integrityWarningsText = new TextBlock
            {
                FontSize = 9,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#667085")
            };
            _integrityExpander = new Expander
            {
                Header = "DATA INTEGRITY · 0 WARNINGS",
                IsExpanded = false,
                Content = new ScrollViewer { Content = _integrityWarningsText, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                Background = BrushFromHex("#FFF9EB"),
                Foreground = BrushFromHex("#9A5B13"),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 8)
            };
            runsTab.Children.Add(_integrityExpander);

            var historyButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 12) };
            var loadHistoryButton = new Button
            {
                Content = "Load Selected Run",
                Height = 32,
                Width = 150,
                Margin = new Thickness(0, 0, 8, 0),
                Background = BrushFromHex("#2685A6"),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            loadHistoryButton.Click += LoadSelectedOptimisationRun_Click;
            var refreshHistoryButton = new Button
            {
                Content = "Refresh History",
                Height = 32,
                Width = 130,
                Background = BrushFromHex("#E8EEF5"),
                Foreground = BrushFromHex("#172B4D"),
                BorderThickness = new Thickness(0)
            };
            refreshHistoryButton.Click += (sender, args) => RefreshOptimisationHistory();
            historyButtons.Children.Add(loadHistoryButton);
            historyButtons.Children.Add(refreshHistoryButton);
            runsTab.Children.Add(historyButtons);

            runsTab.Children.Add(SectionTitle("PARETO FRONT — SELECTED RUN", 8));
            runsTab.Children.Add(SectionNote("Load a saved run above to view its actual Pareto solutions. The chart uses the saved optimisation result; it does not rerun the Python engine."));
            _runResultsHost = new StackPanel();
            _runResultsHost.Children.Add(new TextBlock
            {
                Text = "No historical run loaded. Select a run and click Load Selected Run to display its Pareto front.",
                FontSize = 10,
                Foreground = BrushFromHex("#98A2B3"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 8)
            });
            runsTab.Children.Add(_runResultsHost);

            runsTab.Children.Add(SectionTitle("COMPARE OPTIMISATION RUNS", 16));
            runsTab.Children.Add(SectionNote("Choose two different saved runs from the same engine. Run A is the reference; Run B is the run being compared."));
            runsTab.Children.Add(FieldLabel("RUN A — BASE RUN"));
            _compareRunACombo = new ComboBox { Margin = new Thickness(0, 0, 0, 6), DisplayMemberPath = nameof(OptimisationRunHistoryItem.DisplayLabel) };
            runsTab.Children.Add(_compareRunACombo);
            runsTab.Children.Add(FieldLabel("RUN B — COMPARISON RUN"));
            _compareRunBCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 8), DisplayMemberPath = nameof(OptimisationRunHistoryItem.DisplayLabel) };
            runsTab.Children.Add(_compareRunBCombo);

            var compareRunsButton = new Button
            {
                Content = "Compare Selected Runs",
                Height = 34,
                Margin = new Thickness(0, 0, 0, 10),
                Background = SpecSynthTheme.Header,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            compareRunsButton.Click += CompareSelectedRuns_Click;
            runsTab.Children.Add(compareRunsButton);

            _runComparisonHost = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };
            _runComparisonHost.Children.Add(new TextBlock
            {
                Text = "Select two different runs and click Compare Selected Runs.",
                FontSize = 10,
                Foreground = BrushFromHex("#667085"),
                TextWrapping = TextWrapping.Wrap
            });
            runsTab.Children.Add(_runComparisonHost);

            // =====================================
            // AI INSIGHTS TAB
            // =====================================

            insightsTab.Children.Add(SectionTitle("ASSEMBLY INSIGHTS", 0));
            insightsTab.Children.Add(SectionNote("Key findings from the project thermal analysis (OVERVIEW → Open Detailed Project Analysis)."));
            insightsTab.Children.Add(CreateInsightCard("BEST U-VALUE", "Awaiting project analysis.", "#269B70", out _bestAssemblyText));
            insightsTab.Children.Add(CreateInsightCard("HIGHEST U-VALUE", "Awaiting project analysis.", "#D9534F", out _worstAssemblyText));
            insightsTab.Children.Add(CreateInsightCard("IMPROVEMENT", "Thermal improvement opportunities will appear here.", "#D99A32", out _improvementText));
            insightsTab.Children.Add(CreateInsightCard("DATA QUALITY", "Missing and unverified thermal properties will be identified here.", "#2685A6", out _dataQualityText));
            insightsTab.Children.Add(new TextBlock
            {
                Text = "SpecSynth AI | IAAC Research Studio",
                FontSize = 10,
                Foreground = BrushFromHex("#98A2B3"),
                Margin = new Thickness(0, 25, 0, 0)
            });

            Content = root;

            UpdateEngineUi();

            // Wait until the dashboard is fully constructed before
            // refreshing history because RefreshOptimisationHistory
            // also updates the system-status text.
            Loaded += (sender, args) => RefreshOptimisationHistory();
        }

        // =========================================
        // LOAD MULTI-OBJECTIVE OPTIMISATION RESULTS
        // =========================================

        private async void LoadOptimisationResults_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;

            // Inside Revit a click can arrive without a WPF synchronisation context; then the code after
            // 'await' would resume on a worker thread and every UI update would throw. Make sure it returns here.
            if (System.Threading.SynchronizationContext.Current is not System.Windows.Threading.DispatcherSynchronizationContext)
                System.Threading.SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));

            // No layer chosen yet (or a 0 mm layer): ask with the wall's layers instead of refusing.
            if (_selectedBaseline != null && !HasUsableReplaceableLayer())
            {
                if (!AskForReplaceableLayer())
                {
                    ShowOptimiseMessage("Optimisation not started: no layer was chosen to optimise.", OptimiseMessageKind.Info);
                    return;
                }
            }

            OptimisationRequest request;
            try
            {
                request = BuildOptimisationRequest();
            }
            catch (Exception ex)
            {
                ShowOptimiseMessage("Optimisation not started:\n" + ex.Message, OptimiseMessageKind.Error);
                return;
            }

            string engine = OptimisationEngineModes.Label(request.Execution.Mode);
            string objectivesSummary = string.Join(", ", request.Optimisation.Objectives);

            button.IsEnabled = false;
            button.Content = "Running Optimisation...";
            UpdateStatus(
                $"Starting {engine} optimisation for {request.BaselineAssembly?.AssemblyName}.\n" +
                $"Selected objectives: {objectivesSummary}\nPython engine is running...");
            ShowOptimiseMessage($"Running {engine} for {request.BaselineAssembly?.AssemblyName}…", OptimiseMessageKind.Info);

            try
            {
                var executionService = new OptimisationExecutionService();
                OptimisationResult result = await executionService.RunAsync(request);

                ShowResult(_optimisationResultsHost, result);
                ShowQueryLimitCheck(_optimisationResultsHost, result); // ver2 step 4
                RefreshOptimisationHistory();

                if (result.IsCatalogue)
                {
                    UpdateStatus(
                        "Catalogue optimisation completed.\n" +
                        $"Request ID: {result.RequestId}\n" +
                        $"Candidates: {result.Summary.CandidateCount} · evaluated: {result.Summary.EvaluatedVariantCount} · " +
                        $"excluded: {result.Summary.ExcludedByAssemblyConstraints} · Pareto: {result.ParetoSolutions.Count}\n" +
                        (result.Message ?? string.Empty));
                }
                else
                {
                    UpdateStatus(
                        "Stage 9.10 optimisation completed.\n" +
                        $"Request ID: {result.RequestId}\n" +
                        $"Candidates: {result.Summary.CandidateCount} · Pareto solutions: {result.Solutions.Count}\n" +
                        $"Exhaustive reference match: {(result.Summary.MatchesExhaustiveReference ? "YES" : "NO / NOT CONFIRMED")}");
                }

                ShowOptimiseMessage(
                    $"{engine} completed: {result.ParetoCount} Pareto solutions (request {result.RequestId}). Results are shown below.\n" +
                    (result.Message ?? string.Empty) +
                    (SingleLayerWarning() is string warning ? "\nWARNING: " + warning : string.Empty),
                    OptimiseMessageKind.Success);
            }
            catch (Exception ex)
            {
                ShowOptimiseMessage("Optimisation failed:\n" + ex.Message, OptimiseMessageKind.Error);
            }
            finally
            {
                button.IsEnabled = true;
                button.Content = "Run Multi-Objective Optimisation";
            }
        }

        // =========================================
        // EXPORT THE REQUEST WITHOUT RUNNING IT
        // =========================================

        private void ExportOptimisationRequest_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                OptimisationRequest request = BuildOptimisationRequest();
                request.RequestId = OptimisationEngineLocations.RequestIdPrefix(request.Execution.Mode) +
                                    DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");

                var dialog = new SaveFileDialog
                {
                    Title = "Export optimisation request",
                    Filter = "JSON files (*.json)|*.json",
                    FileName = $"request_{request.RequestId}.json"
                };
                if (dialog.ShowDialog() != true)
                    return;

                new OptimisationExecutionService().ExportRequest(request, dialog.FileName);
                UpdateStatus($"Optimisation request exported (not run):\n{dialog.FileName}");
            }
            catch (Exception ex)
            {
                UpdateStatus("Request not exported:\n" + ex.Message);
            }
        }

        // =========================================
        // BUILD THE REQUEST FROM THE OPTIMISE TAB
        // =========================================

        private string SelectedEngineMode =>
            (_engineCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? OptimisationEngineModes.Stage910;

        private OptimisationRequest BuildOptimisationRequest()
        {
            if (_selectedBaseline == null)
                throw new InvalidOperationException(
                    "No wall baseline. Open the WALL tab, click 'Inspect Wall in Revit' and select a wall first.");

            if (_replaceableLayerCombo.SelectedItem is not ComboBoxItem { Tag: int replaceableOrder })
                throw new InvalidOperationException("Choose the wall layer the optimiser may replace (REPLACEABLE LAYER).");

            var objectives = new System.Collections.Generic.List<string>();
            var weights = new System.Collections.Generic.Dictionary<string, double>();
            void AddObjective(CheckBox box, TextBox weightBox, string key, string label)
            {
                if (box.IsChecked != true) return;
                objectives.Add(key);
                weights[key] = ReadNumber(weightBox, $"{label} priority", allowZero: false);
            }
            AddObjective(_objectiveUValueCheckBox, _weightUValueBox, "minimise_u_value", "U-value");
            AddObjective(_objectiveCarbonCheckBox, _weightCarbonBox, "minimise_carbon", "Carbon");
            AddObjective(_objectiveCostCheckBox, _weightCostBox, "minimise_cost", "Cost");
            if (objectives.Count == 0)
                throw new InvalidOperationException("Select at least one optimisation objective.");
            double weightSum = weights.Values.Sum();
            var normalised = weights.ToDictionary(pair => pair.Key, pair => pair.Value / weightSum);

            BaselineAssemblyContext baseline = BuildThermalBaseline(
                _selectedBaseline, replaceableOrder, _excludeUnknownLayersCheckBox.IsChecked == true);

            return new OptimisationRequest
            {
                Project = new ProjectContext
                {
                    ProjectId = $"REVIT-WALL-{_selectedBaseline.AssemblyId}",
                    ProjectName = "Revit Assembly Optimisation"
                },
                BaselineAssembly = baseline,
                Optimisation = new OptimisationSettings
                {
                    Objectives = objectives,
                    PriorityWeights = normalised,
                    Constraints = new OptimisationConstraints
                    {
                        MaximumWallThicknessMm = ReadNumber(_maxWallBox, "Maximum wall thickness"),
                        MinimumInsulationThicknessMm = ReadNumber(_minInsulationBox, "Minimum insulation"),
                        MaximumInsulationThicknessMm = ReadNumber(_maxInsulationBox, "Maximum insulation"),
                        ThicknessStepMm = ReadNumber(_stepBox, "Thickness increment")
                    },
                    Algorithm = new AlgorithmSettings
                    {
                        PopulationSize = (int)ReadNumber(_populationBox, "Population size"),
                        Generations = (int)ReadNumber(_generationsBox, "Generations")
                    }
                },
                Execution = new ExecutionSettings { Mode = SelectedEngineMode }
            };
        }

        private static double ReadNumber(TextBox box, string label, bool allowZero = false)
        {
            string text = (box.Text ?? string.Empty).Trim().Replace(',', '.');
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double value) ||
                double.IsNaN(value) || double.IsInfinity(value) || value < 0 || (!allowZero && value == 0))
                throw new InvalidOperationException($"{label}: enter a positive number (got '{box.Text}').");
            return value;
        }

        private void UpdateEngineUi()
        {
            bool catalogue = SelectedEngineMode == OptimisationEngineModes.Catalogue;

            _algorithmPanel.IsEnabled = !catalogue;
            _stepBox.IsEnabled = !catalogue;
            _algorithmPanel.Opacity = catalogue ? 0.5 : 1.0;

            string note = catalogue
                ? "Catalogue: every real product variant from the master catalogue (296 thermal / 55 with carbon EPD / 3 with price) is tried " +
                  "in the chosen layer at its declared thickness, and the exact Pareto set is returned. Carbon and cost cannot be combined " +
                  "(no variant has evidence for both). Thickness increment and NSGA-II settings are not used."
                : "Stage 9.10: NSGA-II searches synthetic insulation archetypes and thicknesses (step) for the chosen layer. " +
                  "U-values are exact for the wall; carbon and cost are synthetic and illustrative.";

            if (catalogue && _objectiveCarbonCheckBox.IsChecked == true && _objectiveCostCheckBox.IsChecked == true)
            {
                _objectiveCostCheckBox.IsChecked = false;
                note += "\nCost was unticked because carbon is selected; tick cost and untick carbon to rank by price instead.";
            }

            _engineNoteText.Text = note;
        }

        // =========================================
        // SELECTED WALL → OPTIMISATION BASELINE
        // =========================================

        private void SetOptimisationBaseline(PerformanceWallSelectionResult result, double? uValue)
        {
            var layers = result.Assembly!.Layers;
            _selectedBaseline = new BaselineAssemblyContext
            {
                AssemblyId = string.IsNullOrWhiteSpace(result.WallId) ? result.WallTypeId : result.WallId,
                AssemblyName = result.WallTypeName,
                UValueWm2K = uValue,
                TotalThicknessMm = layers.Sum(layer => layer.ThicknessMm),
                Layers = layers.Select((layer, index) => new BaselineAssemblyLayer
                {
                    LayerOrder = index + 1,
                    MaterialName = layer.LayerName,
                    ThicknessMm = layer.ThicknessMm,
                    ThermalConductivityWmK = layer.ThermalConductivityWmK,
                    ConductivitySource = layer.ConductivitySource.ToString()
                }).ToList()
            };

            _replaceableLayerCombo.Items.Clear();
            foreach (var layer in _selectedBaseline.Layers)
            {
                string lambda = layer.ThermalConductivityWmK.HasValue
                    ? $"λ {layer.ThermalConductivityWmK.Value:0.###}"
                    : "λ unknown";
                var item = new ComboBoxItem
                {
                    Content = $"{layer.LayerOrder}. {layer.MaterialName} — {layer.ThicknessMm:F1} mm, {lambda}",
                    Tag = layer.LayerOrder
                };
                _replaceableLayerCombo.Items.Add(item);
            }

            // Pre-select the recommended layer; the user can change it here or in the layer dialog.
            (int? order, string? reason) = RecommendReplaceableLayer(_selectedBaseline.Layers);
            _replaceableLayerCombo.IsEnabled = true;
            _replaceableLayerCombo.SelectedItem = _replaceableLayerCombo.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => Equals(i.Tag, order));
            _replaceableSuggestedName = order == null
                ? null
                : _selectedBaseline.Layers.First(l => l.LayerOrder == order).MaterialName;
            _replaceableSuggestedReason = reason;

            RefreshBaselineStatus();
        }

        private string? _replaceableSuggestedName;
        private string? _replaceableSuggestedReason;

        /// <summary>
        /// Picks the layer most likely meant to be optimised, from the wall assembly itself:
        /// 1) an insulation layer, 2) a stud / cavity / frame layer, 3) an air layer with a thickness,
        /// 4) the layer with the lowest known λ, 5) the thickest layer. 0 mm layers are never picked.
        /// </summary>
        private static (int? order, string? reason) RecommendReplaceableLayer(IEnumerable<BaselineAssemblyLayer> all) =>
            OptimiseBaseline.RecommendLayer(all);

        private bool HasUsableReplaceableLayer() =>
            _selectedBaseline != null &&
            _replaceableLayerCombo.SelectedItem is ComboBoxItem { Tag: int order } &&
            _selectedBaseline.Layers.Any(l => l.LayerOrder == order && l.ThicknessMm > 0);

        /// <summary>Opens the layer dialog; returns false if the user cancelled.</summary>
        private bool AskForReplaceableLayer()
        {
            if (_selectedBaseline == null) return false;

            (int? order, string? reason) = RecommendReplaceableLayer(_selectedBaseline.Layers);
            if (_replaceableLayerCombo.SelectedItem is ComboBoxItem { Tag: int current })
            {
                order = current;
                reason = null;
            }

            var dialog = new ReplaceableLayerDialog(_selectedBaseline.AssemblyName, _selectedBaseline.Layers, order, reason);
            Window? owner = Window.GetWindow(this);
            if (owner != null && owner.IsVisible)
                dialog.Owner = owner;
            else
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            if (dialog.ShowDialog() != true || dialog.SelectedLayerOrder is not int chosen)
                return false;

            _replaceableLayerCombo.SelectedItem = _replaceableLayerCombo.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => Equals(i.Tag, chosen));
            _replaceableSuggestedName = _selectedBaseline.Layers.First(l => l.LayerOrder == chosen).MaterialName;
            _replaceableSuggestedReason = null;
            RefreshBaselineStatus();
            return true;
        }

        /// <summary>Explains, above the inputs, which layers the request will use and whether it can run.</summary>
        private void RefreshBaselineStatus()
        {
            if (_selectedBaseline == null || _excludeUnknownLayersCheckBox == null)
                return;

            var zeroThickness = _selectedBaseline.Layers.Where(l => l.ThicknessMm <= 0).Select(l => l.MaterialName).ToList();
            var unknown = _selectedBaseline.Layers
                .Where(l => l.ThicknessMm > 0 && l.ThermalConductivityWmK is not > 0)
                .Select(l => $"{l.LayerOrder}. {l.MaterialName}").ToList();
            bool keepUnknown = _excludeUnknownLayersCheckBox.IsChecked == true;

            double? u = _selectedBaseline.UValueWm2K;
            string uText;
            if (u.HasValue)
                uText = $"{u.Value:F3} W/(m²·K)";
            else if (keepUnknown)
                uText = $"{ConservativeUValue(_selectedBaseline.Layers):F3} W/(m²·K) conservative (unknown-λ layers at R = 0)";
            else
                uText = "not verified (a layer has no conductivity)";

            var lines = new System.Collections.Generic.List<string>
            {
                $"Baseline ready: {_selectedBaseline.AssemblyName} (wall {_selectedBaseline.AssemblyId}), U = {uText}, " +
                $"{_selectedBaseline.Layers.Count} layers, {_selectedBaseline.TotalThicknessMm:F1} mm."
            };
            if (zeroThickness.Count > 0)
                lines.Add($"0 mm layers left out (no thermal resistance): {string.Join(", ", zeroThickness)}.");
            if (unknown.Count > 0)
                lines.Add(keepUnknown
                    ? $"No verified λ, counted as R = 0 unless chosen as the replaceable layer: {string.Join(", ", unknown)}."
                    : $"No verified λ: {string.Join(", ", unknown)}. Choose one of them as the replaceable layer, or tick the option below, or the run will be refused.");
            lines.Add(_replaceableSuggestedName == null
                ? "Choose the REPLACEABLE LAYER below before running."
                : _replaceableSuggestedReason == null
                    ? $"Layer to optimise: '{_replaceableSuggestedName}'."
                    : $"Pre-selected layer to optimise: {_replaceableSuggestedReason} Change it if needed.");

            string? singleLayer = SingleLayerWarning();
            if (singleLayer != null)
                lines.Add("WARNING: " + singleLayer);

            bool ok = (u.HasValue || keepUnknown) && singleLayer == null;
            _baselineStatusText.Text = string.Join("\n", lines);
            _baselineStatusText.Foreground = BrushFromHex(ok ? "#26734D" : "#9A5B13");
            _baselineStatusText.Background = BrushFromHex(ok ? "#EAF7F0" : "#FFF4E5");
        }

        /// <summary>
        /// When the chosen layer is the wall's only layer with a thickness, "replace this layer" replaces the
        /// whole wall: every result is the insulation product on its own. Not blocked, but said plainly.
        /// </summary>
        private string? SingleLayerWarning()
        {
            if (_selectedBaseline == null || _replaceableLayerCombo.SelectedItem is not ComboBoxItem { Tag: int order })
                return null;
            bool othersHaveThickness = _selectedBaseline.Layers.Any(l => l.LayerOrder != order && l.ThicknessMm > 0);
            if (othersHaveThickness)
                return null;
            return $"'{_selectedBaseline.AssemblyName}' has only one layer in Revit, so optimising it replaces the whole wall. " +
                   "Each result is then the insulation product alone, not insulation added to this wall. " +
                   "For a real comparison, give the wall type its layers in Revit (Edit Type > Structure > Edit) and inspect it again.";
        }

        // Same 1D method and wall surface resistances as the thermal engine (Rsi 0.13, Rse 0.04).
        private const double InternalSurfaceResistance = 0.13;
        private const double ExternalSurfaceResistance = 0.04;

        /// <summary>U-value from the layers with a verified λ only (others R = 0): an upper bound on the true U.</summary>
        private static double ConservativeUValue(System.Collections.Generic.IEnumerable<BaselineAssemblyLayer> layers) =>
            OptimiseBaseline.ConservativeUValue(layers);

        /// <summary>
        /// The wall as sent to the optimiser. 0 mm layers (membranes, empty air layers) are left out: they have no
        /// thermal resistance. With <paramref name="keepUnknown"/>, fixed layers without a verified λ keep their
        /// thickness and are flagged thermal_resistance_excluded (R = 0). No conductivity is ever filled in.
        /// </summary>
        private static BaselineAssemblyContext BuildThermalBaseline(
            BaselineAssemblyContext source, int replaceableOrder, bool keepUnknown) =>
            OptimiseBaseline.BuildThermalBaseline(source, replaceableOrder, keepUnknown);

        private enum OptimiseMessageKind { Info, Success, Error }

        /// <summary>Shows a message under the Run button (and in the status bar).</summary>
        private void ShowOptimiseMessage(string message, OptimiseMessageKind kind)
        {
            UpdateStatus(message);
            _optimiseMessageText.Text = message;
            (string fg, string bg) = kind switch
            {
                OptimiseMessageKind.Error => ("#FF5A6E", "#2A1216"),
                OptimiseMessageKind.Success => ("#2EC4B6", "#0F2A27"),
                _ => ("#C5CAD8", "#151B33")
            };
            _optimiseMessageText.Foreground = BrushFromHex(fg);
            _optimiseMessageBorder.Background = BrushFromHex(bg);
            _optimiseMessageBorder.Visibility = Visibility.Visible;
            _optimiseMessageBorder.BringIntoView();
        }

        // =========================================
        // RESULT VIEW BY ENGINE
        // =========================================

        private static void ShowResult(StackPanel host, OptimisationResult result)
        {
            host.Children.Clear();
            host.Children.Add(result.IsCatalogue
                ? new CatalogueOptimisationResultsView(result)
                : new OptimisationResultsView(result));
        }

        // REFRESH OPTIMISATION RUN HISTORY
        // =========================================

        private void RefreshOptimisationHistory()
        {
            try
            {
                var history = _runHistoryService.GetHistory();

                _runHistoryList.ItemsSource = null;
                _runHistoryList.ItemsSource = history;
                if (history.Count > 0)
                    _runHistoryList.SelectedIndex = 0;

                _compareRunACombo.ItemsSource = null;
                _compareRunBCombo.ItemsSource = null;
                _compareRunACombo.ItemsSource = history;
                _compareRunBCombo.ItemsSource = history;
                if (history.Count > 0)
                    _compareRunACombo.SelectedIndex = 0;
                if (history.Count > 1)
                    _compareRunBCombo.SelectedIndex = 1;

                var warnings = _runHistoryService.LastScanWarnings;
                _runHistoryHeadlineText.Text = _runHistoryService.LastScanHeadline;
                _runHistoryStatusText.Text =
                    _runHistoryService.LastScanSummary + "\nFolders: " +
                    string.Join("; ", _runHistoryService.OutputDirectories);
                _integrityExpander.Header = $"DATA INTEGRITY · {warnings.Count} WARNINGS";
                _integrityWarningsText.Text = warnings.Count == 0
                    ? "No data-integrity warnings."
                    : "• " + string.Join("\n• ", warnings);

                UpdateStatus(
                    history.Count > 0
                        ? $"Optimisation history loaded. {history.Count} valid runs found."
                        : "No complete optimisation runs were found.");
            }
            catch (Exception ex)
            {
                _runHistoryList.ItemsSource = null;
                _runHistoryHeadlineText.Text = "History scan failed: " + ex.Message;
                _runHistoryHeadlineText.Foreground = BrushFromHex("#D92D20");
                UpdateStatus("Unable to load optimisation history:\n" + ex.Message);
            }
        }


        // =========================================
        // LOAD SELECTED HISTORICAL RUN
        // =========================================

        private void LoadSelectedOptimisationRun_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if (_runHistoryList.SelectedItem is not OptimisationRunHistoryItem selectedRun)
                {
                    UpdateStatus("Please select an optimisation run first.");
                    return;
                }

                OptimisationResult result = _runHistoryService.LoadResult(selectedRun);
                ShowResult(_runResultsHost, result);

                UpdateStatus(
                    "Historical optimisation result loaded.\n" +
                    $"Request ID: {result.RequestId}  |  Engine: {OptimisationEngineModes.Label(result.Mode)}\n" +
                    $"Status: {result.Status}  |  Candidates: {result.Summary.CandidateCount}  |  " +
                    $"Pareto solutions: {result.ParetoCount}");
            }
            catch (Exception ex)
            {
                UpdateStatus("Unable to load historical optimisation result:\n" + ex.Message);
            }
        }


        // =========================================
        // COMPARE SELECTED OPTIMISATION RUNS
        // =========================================

        private void CompareSelectedRuns_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if (_compareRunACombo.SelectedItem is not OptimisationRunHistoryItem runAItem ||
                    _compareRunBCombo.SelectedItem is not OptimisationRunHistoryItem runBItem)
                {
                    UpdateStatus("Select two optimisation runs before comparing.");
                    return;
                }

                if (string.Equals(runAItem.RequestId, runBItem.RequestId, StringComparison.Ordinal))
                {
                    UpdateStatus("Choose two different optimisation runs.");
                    return;
                }

                // Load the saved JSON results. This does not execute Python.
                OptimisationResult runA = _runHistoryService.LoadResult(runAItem);
                OptimisationResult runB = _runHistoryService.LoadResult(runBItem);

                if (runA.IsCatalogue != runB.IsCatalogue)
                {
                    _runComparisonHost.Children.Clear();
                    _runComparisonHost.Children.Add(new TextBlock
                    {
                        Text = $"Run A is a {OptimisationEngineModes.Label(runA.Mode)} run and Run B is a {OptimisationEngineModes.Label(runB.Mode)} run. " +
                               "They search different candidate sets (catalogue products vs synthetic archetypes), so compare runs from the same engine.",
                        FontSize = 10,
                        Foreground = BrushFromHex("#B54708"),
                        TextWrapping = TextWrapping.Wrap
                    });
                    UpdateStatus("Choose two runs from the same engine to compare.");
                    return;
                }

                if (runA.IsCatalogue)
                {
                    RenderCatalogueRunComparison(runAItem, runA, runBItem, runB);
                }
                else
                {
                    OptimisationRunComparison comparison = _runComparisonService.Compare(runA, runB);
                    RenderRunComparison(comparison);
                }

                UpdateStatus(
                    "Optimisation runs compared successfully.\n" +
                    $"Run A: {runA.RequestId}\nRun B: {runB.RequestId}");
            }
            catch (Exception ex)
            {
                _runComparisonHost.Children.Clear();
                _runComparisonHost.Children.Add(new TextBlock
                {
                    Text = "Comparison failed: " + ex.Message,
                    FontSize = 10,
                    Foreground = BrushFromHex("#D92D20"),
                    TextWrapping = TextWrapping.Wrap
                });
                UpdateStatus("Unable to compare optimisation runs:\n" + ex.Message);
            }
        }

        // =========================================
        // CATALOGUE RUN COMPARISON
        // =========================================

        private void RenderCatalogueRunComparison(
            OptimisationRunHistoryItem itemA, OptimisationResult runA,
            OptimisationRunHistoryItem itemB, OptimisationResult runB)
        {
            _runComparisonHost.Children.Clear();
            _runComparisonHost.Children.Add(new TextBlock
            {
                Text = "CATALOGUE RUN COMPARISON",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#172B4D"),
                Margin = new Thickness(0, 0, 0, 8)
            });

            _runComparisonHost.Children.Add(CatalogueRunCard("RUN A · REFERENCE", itemA, runA));
            _runComparisonHost.Children.Add(CatalogueRunCard("RUN B · COMPARED", itemB, runB));

            var idsA = runA.ParetoSolutions.Select(s => s.VariantId).ToHashSet(StringComparer.Ordinal);
            var idsB = runB.ParetoSolutions.Select(s => s.VariantId).ToHashSet(StringComparer.Ordinal);
            var common = idsA.Intersect(idsB).OrderBy(x => x).ToList();
            var onlyB = idsB.Except(idsA).OrderBy(x => x).ToList();
            var onlyA = idsA.Except(idsB).OrderBy(x => x).ToList();

            string List(System.Collections.Generic.List<string> ids) => ids.Count == 0 ? "none" : string.Join(", ", ids.Take(8)) + (ids.Count > 8 ? $" … (+{ids.Count - 8})" : "");

            _runComparisonHost.Children.Add(new TextBlock
            {
                Text = $"Pareto variants in both runs: {common.Count}\n{List(common)}\n\n" +
                       $"Only in Run B (new): {onlyB.Count}\n{List(onlyB)}\n\n" +
                       $"Only in Run A (no longer on the front): {onlyA.Count}\n{List(onlyA)}",
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFromHex("#344054"),
                Background = BrushFromHex("#F7F9FB"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        private Border CatalogueRunCard(string title, OptimisationRunHistoryItem item, OptimisationResult run)
        {
            var s = run.Summary;
            double? bestU = run.ParetoSolutions.Count > 0 ? run.ParetoSolutions.Min(x => x.UValueWm2K) : null;
            double? lowestGwp = run.ParetoSolutions.Where(x => x.GwpPerM2.HasValue).Select(x => x.GwpPerM2).DefaultIfEmpty(null).Min();
            var priced = run.ParetoSolutions.Where(x => x.PricePerM2.HasValue).ToList();
            string lowestPrice = priced.Count == 0 ? "—" : $"{priced.Min(x => x.PricePerM2):F2} {priced.First().PriceCurrency}";
            string quality = string.Join(", ", run.ParetoSolutions.Select(x => x.DataStatus).Distinct().OrderBy(x => x));

            var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            void Row(string label, string value)
            {
                int r = grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = new TextBlock { Text = label, FontSize = 10, Foreground = BrushFromHex("#667085"), Margin = new Thickness(0, 1, 0, 1) };
                var v = new TextBlock { Text = value, FontSize = 10, Foreground = BrushFromHex("#172B4D"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                Grid.SetRow(l, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                grid.Children.Add(l); grid.Children.Add(v);
            }
            Row("Objectives", string.Join(", ", s.SelectedObjectives ?? item.Objectives));
            Row("Wall", run.Assembly?.AssemblyName ?? item.AssemblyName);
            Row("Replaced layer", $"{run.Assembly?.ReplaceableLayerOrder}. {run.Assembly?.ReplacedLayerMaterialName}");
            Row("Candidates", s.CandidateCount.ToString());
            Row("Evaluated variants", s.EvaluatedVariantCount?.ToString() ?? "—");
            Row("Excluded variants", s.ExcludedByAssemblyConstraints?.ToString() ?? "—");
            Row("Pareto solutions", run.ParetoSolutions.Count.ToString());
            Row("Baseline U-value", s.BaselineUValueWm2K.HasValue ? $"{s.BaselineUValueWm2K:F3} W/(m²·K)" : "not recorded");
            Row("Best U-value", bestU.HasValue ? $"{bestU:F3} W/(m²·K)" : "—");
            Row("Lowest GWP on front", lowestGwp.HasValue ? $"{lowestGwp:F2} kgCO₂e/m²" : "—");
            Row("Lowest price on front", lowestPrice);
            Row("Data quality", string.IsNullOrWhiteSpace(quality) ? "—" : quality);

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = title, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = BrushFromHex("#26734D") });
            stack.Children.Add(new TextBlock { Text = run.RequestId, FontSize = 9, Foreground = BrushFromHex("#667085") });
            stack.Children.Add(grid);

            return new Border
            {
                Child = stack,
                Background = SpecSynthTheme.Panel,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 8)
            };
        }

        // =========================================
        // TAB LAYOUT HELPERS
        // =========================================

        private static StackPanel NewTabBody() => new() { Margin = new Thickness(16) };

        private static ScrollViewer WrapTab(UIElement content) => new()
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        private static TextBlock SectionTitle(string text, double top) => new()
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = BrushFromHex("#172B4D"),
            Margin = new Thickness(0, top, 0, 6)
        };

        private static TextBlock SectionNote(string text) => new()
        {
            Text = text,
            FontSize = 10,
            Foreground = BrushFromHex("#667085"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };

        private static TextBlock CardTitle(string text) => new()
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = BrushFromHex("#26734D"),
            Margin = new Thickness(0, 0, 0, 4)
        };

        private static TextBlock FieldLabel(string text) => new()
        {
            Text = text,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = BrushFromHex("#475467"),
            Margin = new Thickness(0, 6, 0, 4)
        };

        private static Border NewCard() => new()
        {
            Background = SpecSynthTheme.Panel,
            BorderBrush = BrushFromHex("#DCE3EA"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12)
        };

        private static Grid NumberRow(string label, string value, out TextBox box)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            var text = new TextBlock { Text = label, FontSize = 10, Foreground = BrushFromHex("#344054"), VerticalAlignment = VerticalAlignment.Center };
            box = new TextBox { Text = value, Height = 26, TextAlignment = TextAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center };
            Grid.SetColumn(box, 1);
            grid.Children.Add(text);
            grid.Children.Add(box);
            return grid;
        }

        private static Grid ObjectiveRow(CheckBox checkBox, string weight, out TextBox weightBox)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            weightBox = new TextBox { Text = weight, Height = 24, TextAlignment = TextAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Relative priority weight" };
            Grid.SetColumn(weightBox, 1);
            grid.Children.Add(checkBox);
            grid.Children.Add(weightBox);
            return grid;
        }

        // =========================================
        // RENDER OPTIMISATION RUN COMPARISON
        // =========================================

        private void RenderRunComparison(
            OptimisationRunComparison comparison)
        {
            _runComparisonHost.Children.Clear();

            string objectivesA = FormatObjectives(
                comparison.RunASelectedObjectives);

            string objectivesB = FormatObjectives(
                comparison.RunBSelectedObjectives);

            var summary = new TextBlock
            {
                Text =
                    $"RUN A: {comparison.RunARequestId}\n" +
                    $"RUN B: {comparison.RunBRequestId}\n\n" +
                    $"Selected objectives — A: {objectivesA}\n" +
                    $"Selected objectives — B: {objectivesB}\n\n" +
                    $"Candidates: {comparison.RunACandidateCount}  |  " +
                    $"{comparison.RunBCandidateCount}\n" +
                    $"Pareto solutions: {comparison.RunAParetoCount}  |  " +
                    $"{comparison.RunBParetoCount}\n" +
                    $"Out-of-domain solutions: {comparison.RunAOutOfDomainCount}  |  " +
                    $"{comparison.RunBOutOfDomainCount}\n\n" +
                    "INDEPENDENT OBJECTIVE MINIMA\n" +
                    $"Lowest U-value (W/m²·K): {FormatComparisonMetric(comparison.RunABestUValue)}  |  " +
                    $"{FormatComparisonMetric(comparison.RunBBestUValue)}\n" +
                    $"Lowest carbon (kgCO₂e/m²): {FormatComparisonMetric(comparison.RunABestCarbon)}  |  " +
                    $"{FormatComparisonMetric(comparison.RunBBestCarbon)}\n" +
                    $"Lowest cost (€/m²): {FormatComparisonMetric(comparison.RunABestCost)}  |  " +
                    $"{FormatComparisonMetric(comparison.RunBBestCost)}\n\n" +
                    $"Common alternatives: {comparison.CommonAlternatives.Count}\n" +
                    $"New alternatives in Run B: {comparison.NewAlternatives.Count}\n" +
                    $"Removed from Run B: {comparison.RemovedAlternatives.Count}",
                FontSize = 10,
                Foreground = BrushFromHex("#344054"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };

            _runComparisonHost.Children.Add(new Border
            {
                Background = SpecSynthTheme.Panel,
                BorderBrush = BrushFromHex("#DCE3EA"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Child = summary
            });

            _runComparisonHost.Children.Add(new TextBlock
            {
                Text = "COMMON ALTERNATIVE METRIC COMPARISON",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#26734D"),
                Margin = new Thickness(0, 12, 0, 6)
            });

            if (comparison.CommonAlternativeDetails.Count == 0)
            {
                _runComparisonHost.Children.Add(new TextBlock
                {
                    Text = "No common material/thickness alternatives.",
                    FontSize = 10,
                    Foreground = BrushFromHex("#667085")
                });
            }
            else
            {
                foreach (var item in comparison.CommonAlternativeDetails.Take(30))
                {
                    var detail = new TextBlock
                    {
                        Text =
                            $"{item.MaterialId} | {item.ThicknessMm:F0} mm\n" +
                            $"U-value: {item.RunAUValue:F3} → {item.RunBUValue:F3} W/(m²·K)\n" +
                            $"Carbon: {FormatComparisonMetric(item.RunACarbon)} → " +
                            $"{FormatComparisonMetric(item.RunBCarbon)} kgCO₂e/m²\n" +
                            $"Cost: {FormatComparisonMetric(item.RunACost)} → " +
                            $"{FormatComparisonMetric(item.RunBCost)} €/m²\n" +
                            $"Out-of-domain: {(item.RunAOutOfDomain ? "YES" : "NO")} → " +
                            $"{(item.RunBOutOfDomain ? "YES" : "NO")}",
                        FontSize = 10,
                        Foreground = BrushFromHex("#475467"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 0, 0, 8)
                    };

                    _runComparisonHost.Children.Add(new Border
                    {
                        Background = SpecSynthTheme.Panel,
                        BorderBrush = BrushFromHex("#E4E7EC"),
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(8),
                        Margin = new Thickness(0, 2, 0, 2),
                        Child = detail
                    });
                }

                if (comparison.CommonAlternativeDetails.Count > 30)
                {
                    _runComparisonHost.Children.Add(new TextBlock
                    {
                        Text = $"Showing 30 of {comparison.CommonAlternativeDetails.Count} common alternatives.",
                        FontSize = 9,
                        Foreground = BrushFromHex("#667085")
                    });
                }
            }

            AddComparisonList(
                "NEW IN RUN B",
                comparison.NewAlternatives,
                "#2685A6");

            AddComparisonList(
                "REMOVED FROM RUN A",
                comparison.RemovedAlternatives,
                "#9A5B13");

            _runComparisonHost.Children.Add(new TextBlock
            {
                Text =
                    "Interpretation: each row compares the same material and thickness " +
                    "across the two saved Pareto sets. Objective minima above are " +
                    "independent values and may come from different solutions. " +
                    "Carbon and cost remain illustrative; out-of-domain predictions " +
                    "require verification.",
                FontSize = 10,
                Foreground = BrushFromHex("#9A5B13"),
                Background = BrushFromHex("#FFF4E5"),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
        }

        private static string FormatObjectives(
            System.Collections.Generic.IReadOnlyCollection<string> objectives)
        {
            if (objectives == null || objectives.Count == 0)
                return "Not recorded in saved run";

            return string.Join(", ", objectives.Select(objective =>
            {
                return objective switch
                {
                    "minimise_u_value" => "U-value",
                    "minimise_carbon" => "Embodied carbon",
                    "minimise_cost" => "Material cost",
                    _ => objective
                };
            }));
        }

        private void AddComparisonList(
            string heading,
            System.Collections.Generic.IReadOnlyCollection<string> items,
            string headingColour)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(0, 8, 0, 0)
            };

            panel.Children.Add(new TextBlock
            {
                Text = $"{heading} ({items.Count})",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex(headingColour),
                Margin = new Thickness(0, 0, 0, 4)
            });

            string content = items.Count == 0
                ? "None"
                : string.Join("\n", items.Take(12));

            if (items.Count > 12)
                content += $"\n...and {items.Count - 12} more.";

            panel.Children.Add(new TextBlock
            {
                Text = content,
                FontSize = 10,
                Foreground = BrushFromHex("#475467"),
                TextWrapping = TextWrapping.Wrap
            });

            _runComparisonHost.Children.Add(panel);
        }


        private static string FormatComparisonMetric(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("F3")
                : "N/A";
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

                            // 3. Read classification persisted in JSON.
                            int goodCount =
                                CountClassifiedInstances(project.WallTypes, "GOOD");

                            int moderateCount =
                                CountClassifiedInstances(project.WallTypes, "MODERATE");

                            int poorCount =
                                CountClassifiedInstances(project.WallTypes, "POOR");

                            int notAnalysedCount =
                                CountClassifiedInstances(project.WallTypes, "NOT ANALYSED");

                            int unsupportedCount =
                                CountClassifiedInstances(project.WallTypes, "UNSUPPORTED");

                            // 4. Calculate instance-weighted average U-value.
                            var validRecords = project.WallTypes
                                .Where(w =>
                                    w.ThermalPerformance?.IsValid == true &&
                                    w.ThermalPerformance.UValue.HasValue &&
                                    double.IsFinite(
                                        w.ThermalPerformance.UValue.Value) &&
                                    w.ThermalPerformance.UValue.Value > 0 &&
                                    w.InstanceCount > 0)
                                .ToList();

                            string averageUValue = "—";

                            if (validRecords.Count > 0)
                            {
                                double totalWeightedUValue =
                                    validRecords.Sum(w =>
                                        w.ThermalPerformance!.UValue!.Value *
                                        w.InstanceCount);

                                int totalValidInstances =
                                    validRecords.Sum(w => w.InstanceCount);

                                if (totalValidInstances > 0)
                                {
                                    double weightedAverage =
                                        totalWeightedUValue /
                                        totalValidInstances;

                                    averageUValue =
                                        weightedAverage.ToString("F3");
                                }
                            }

                            // 5. Calculate KPI values.
                            //
                            // COMPLIANT = GOOD
                            // NEEDS IMPROVEMENT = POOR
                            //
                            // NOT ANALYSED and UNSUPPORTED remain
                            // separate in the performance distribution.

                            int needsImprovement = poorCount;

                            UpdateKpiValues(
                                project.TotalPlacedWalls.ToString(),
                                averageUValue,
                                goodCount.ToString(),
                                needsImprovement.ToString());

                            // 6. Update five-category performance distribution.
                            UpdateDistribution(
                                goodCount,
                                moderateCount,
                                poorCount,
                                notAnalysedCount,
                                unsupportedCount);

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
                                $"Unsupported wall functions: {unsupportedCount}\n" +
                                $"Not analysed: {notAnalysedCount}";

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
                                $"GOOD: {goodCount}\n" +
                                $"MODERATE: {moderateCount}\n" +
                                $"POOR: {poorCount}\n" +
                                $"NOT ANALYSED: {notAnalysedCount}\n" +
                                $"UNSUPPORTED: {unsupportedCount}\n\n" +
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
            _selectedWallDiagnosticsPanel.Children.Clear();
            _selectedWallQualityPanel.Children.Clear();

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

                var invalidReport =
                    new AssemblyDiagnosticReportService().Generate(
                        result.Assembly,
                        calculation);

                RenderAssemblyDiagnosticReport(invalidReport);
                RenderMaterialQuality(invalidReport.MaterialDataQuality);

                // Still usable by the catalogue engine if only the replaced layer lacks data.
                SetOptimisationBaseline(result, null);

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

            // The calculator leaves 0 mm layers out, so match results against the same list.
            var calculatedLayers = result.Assembly.Layers
                .Where(l => l != null && l.ThicknessMm != 0)
                .ToList();

            for (int index = 0;
                 index < Math.Min(calculatedLayers.Count, calculation.LayerResults.Count);
                 index++)
            {
                var layer = calculatedLayers[index];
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

                string conductivityDisplay =
                    layer.ThermalConductivityWmK.HasValue
                        ? layer.ThermalConductivityWmK.Value.ToString("F4")
                        : "Unknown";

                layerContent.Children.Add(new TextBlock
                {
                    Text =
                        $"Thickness: {layer.ThicknessMm:F1} mm  |  " +
                        $"Conductivity: {conductivityDisplay} W/(m·K)",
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

            var assemblyReport =
                new AssemblyDiagnosticReportService().Generate(
                    result.Assembly,
                    calculation);

            RenderAssemblyDiagnosticReport(assemblyReport);
            RenderMaterialQuality(assemblyReport.MaterialDataQuality);

            SetOptimisationBaseline(result, calculation.UValue);

            UpdateStatus(
                $"Thermal calculation completed for {result.WallName}. " +
                $"U-value: {calculation.UValue.Value:F3} W/(m²·K).");
        }

        // =========================================
        // CLASSIFICATION COUNTS FROM IMPORTED JSON
        // =========================================

        private static int CountClassifiedInstances(
            System.Collections.Generic.IEnumerable<ThermalEngine.UI.Models.ProjectWallRecord> records,
            string status)
        {
            return records
                .Where(record => string.Equals(
                    record.ThermalClassificationStatus?.Trim(),
                    status,
                    StringComparison.OrdinalIgnoreCase))
                .Sum(record => Math.Max(0, record.InstanceCount));
        }

        // =========================================
        // SELECTED WALL TAB HELPERS
        // =========================================

        private static ScrollViewer CreateTabContent(UIElement content)
        {
            return new ScrollViewer
            {
                Content = content,
                MaxHeight = 460,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
        }

        private static void AddEmptyState(StackPanel panel, string message)
        {
            panel.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 11,
                Foreground = BrushFromHex("#98A2B3"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 4, 4, 8)
            });
        }

        private static void AddFinding(
            StackPanel panel,
            string message,
            string colour = "#667085")
        {
            panel.Children.Add(new TextBlock
            {
                Text = "• " + message,
                FontSize = 11,
                Foreground = BrushFromHex(colour),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 2, 4, 6)
            });
        }

        private static void AddSectionHeading(StackPanel panel, string title)
        {
            panel.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#475467"),
                Margin = new Thickness(4, 12, 4, 5)
            });
        }

        private void RenderLayerDiagnostics(LayerDiagnosticResult diagnostic)
        {
            _selectedWallDiagnosticsPanel.Children.Clear();

            if (diagnostic.DominantLayer != null)
            {
                var dominant = diagnostic.DominantLayer;
                var card = new Border
                {
                    Background = BrushFromHex("#EAF4F8"),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 0, 10)
                };

                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = "DOMINANT RESISTANCE LAYER",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = BrushFromHex("#2685A6")
                });
                stack.Children.Add(new TextBlock
                {
                    Text = dominant.LayerName,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#172B4D"),
                    Margin = new Thickness(0, 5, 0, 3)
                });
                stack.Children.Add(new TextBlock
                {
                    Text = $"{dominant.ResistanceContributionPercentage:F1}% of total assembly resistance",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#2685A6")
                });
                stack.Children.Add(new TextBlock
                {
                    Text = dominant.Explanation,
                    FontSize = 10,
                    Foreground = BrushFromHex("#667085"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 5, 0, 0)
                });

                card.Child = stack;
                _selectedWallDiagnosticsPanel.Children.Add(card);
            }

            AddSectionHeading(_selectedWallDiagnosticsPanel, "SUMMARY");
            AddFinding(_selectedWallDiagnosticsPanel, diagnostic.Summary, "#172B4D");

            AddSectionHeading(_selectedWallDiagnosticsPanel, "KEY FINDINGS");
            foreach (string finding in diagnostic.Findings)
                AddFinding(_selectedWallDiagnosticsPanel, finding);

            AddSectionHeading(_selectedWallDiagnosticsPanel, "LAYER CONTRIBUTIONS");

            foreach (var layer in diagnostic.Layers)
            {
                var row = new Grid { Margin = new Thickness(4, 4, 4, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var name = new TextBlock
                {
                    Text = layer.LayerName,
                    FontSize = 10,
                    Foreground = BrushFromHex("#475467"),
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var percentage = new TextBlock
                {
                    Text = $"{layer.ResistanceContributionPercentage:F1}%",
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#172B4D"),
                    Margin = new Thickness(8, 0, 0, 0)
                };

                Grid.SetColumn(name, 0);
                Grid.SetColumn(percentage, 1);
                row.Children.Add(name);
                row.Children.Add(percentage);
                _selectedWallDiagnosticsPanel.Children.Add(row);

                _selectedWallDiagnosticsPanel.Children.Add(new Border
                {
                    Height = 7,
                    Background = BrushFromHex("#EDF0F4"),
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(4, 2, 4, 8),
                    Child = new Border
                    {
                        Height = 7,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Width = 260 * Math.Max(0, Math.Min(100, layer.ResistanceContributionPercentage)) / 100.0,
                        Background = BrushFromHex(layer.ContributionCategory == "DOMINANT" ? "#2685A6" : "#98A2B3"),
                        CornerRadius = new CornerRadius(4)
                    }
                });
            }
        }

        private void RenderAssemblyDiagnosticReport(
            AssemblyDiagnosticReport report)
        {
            // Preserve the detailed layer contribution visualization.
            RenderLayerDiagnostics(report.LayerDiagnostics);

            // Add a concise architect-facing summary at the top of Diagnostics.
            var summaryCard = new Border
            {
                Background = BrushFromHex("#F0F5FA"),
                BorderBrush = BrushFromHex("#D8E4EF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var summaryStack = new StackPanel();

            summaryStack.Children.Add(new TextBlock
            {
                Text = "ARCHITECT SUMMARY",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#2685A6")
            });

            summaryStack.Children.Add(new TextBlock
            {
                Text = report.ArchitectSummary,
                FontSize = 11,
                Foreground = BrushFromHex("#172B4D"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });

            var statusGrid = new Grid
            {
                Margin = new Thickness(0, 9, 0, 0)
            };
            statusGrid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var calculationStatus = new TextBlock
            {
                Text = $"CALCULATION: {report.CalculationStatus}",
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex(
                    report.CalculationIsValid ? "#239B75" : "#D9534F")
            };

            var inputStatus = new TextBlock
            {
                Text = $"INPUT DATA: {report.InputDataStatus}",
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex(
                    report.InputDataRequiresReview ? "#D99A32" : "#239B75"),
                TextWrapping = TextWrapping.Wrap
            };

            Grid.SetColumn(calculationStatus, 0);
            Grid.SetColumn(inputStatus, 1);
            statusGrid.Children.Add(calculationStatus);
            statusGrid.Children.Add(inputStatus);
            summaryStack.Children.Add(statusGrid);

            summaryCard.Child = summaryStack;

            // Put the architect summary first, ahead of technical evidence.
            _selectedWallDiagnosticsPanel.Children.Insert(0, summaryCard);

            AddSectionHeading(_selectedWallDiagnosticsPanel, "RECOMMENDED VERIFICATION");

            foreach (string action in report.VerificationActions)
            {
                AddFinding(_selectedWallDiagnosticsPanel, action, "#8A641D");
            }

            AddSectionHeading(_selectedWallDiagnosticsPanel, "DIAGNOSTIC OBSERVATIONS");

            foreach (string observation in report.Observations)
            {
                AddFinding(_selectedWallDiagnosticsPanel, observation);
            }
        }

        private void RenderMaterialQuality(MaterialDataQualityResult quality)
        {
            _selectedWallQualityPanel.Children.Clear();

            string statusColour = quality.Status switch
            {
                "COMPLETE" => "#239B75",
                "REQUIRES REVIEW" => "#D99A32",
                "INVALID DATA" => "#D9534F",
                _ => "#667085"
            };

            var statusCard = new Border
            {
                Background = BrushFromHex("#F5F7FA"),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var statusStack = new StackPanel();
            statusStack.Children.Add(new TextBlock
            {
                Text = quality.Status,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex(statusColour)
            });
            statusStack.Children.Add(new TextBlock
            {
                Text = $"{quality.LayersRequiringReview} of {quality.TotalLayers} layers require review.",
                FontSize = 11,
                Foreground = BrushFromHex("#667085"),
                Margin = new Thickness(0, 4, 0, 0)
            });
            statusCard.Child = statusStack;
            _selectedWallQualityPanel.Children.Add(statusCard);

            AddSectionHeading(_selectedWallQualityPanel, "DATA SUMMARY");
            AddFinding(_selectedWallQualityPanel, $"Verified manufacturer data: {quality.VerifiedLayers}");
            AddFinding(_selectedWallQualityPanel, $"Revit thermal asset data: {quality.RevitAssetLayers}");
            AddFinding(_selectedWallQualityPanel, $"Unknown sources: {quality.UnknownSourceLayers}");
            AddFinding(_selectedWallQualityPanel, $"Missing conductivity: {quality.MissingConductivityLayers}");
            AddFinding(_selectedWallQualityPanel, $"Invalid conductivity: {quality.InvalidConductivityLayers}");
            AddFinding(_selectedWallQualityPanel, $"Invalid thickness: {quality.InvalidThicknessLayers}");
            AddFinding(_selectedWallQualityPanel, $"Missing material names: {quality.MissingNameLayers}");

            AddSectionHeading(_selectedWallQualityPanel, "MATERIAL REVIEW");

            foreach (var layer in quality.Layers)
            {
                string colour = layer.RequiresReview ? "#D99A32" : "#239B75";
                var card = new Border
                {
                    Background = SpecSynthTheme.Panel,
                    BorderBrush = BrushFromHex("#E4E9EF"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(9),
                    Margin = new Thickness(0, 0, 0, 7)
                };

                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = layer.LayerName,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex("#172B4D"),
                    TextWrapping = TextWrapping.Wrap
                });
                stack.Children.Add(new TextBlock
                {
                    Text = layer.DataStatus,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrushFromHex(colour),
                    Margin = new Thickness(0, 3, 0, 0)
                });
                stack.Children.Add(new TextBlock
                {
                    Text = $"Thickness: {layer.ThicknessStatus} | Conductivity: {layer.ConductivityStatus}",
                    FontSize = 10,
                    Foreground = BrushFromHex("#667085"),
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
                stack.Children.Add(new TextBlock
                {
                    Text = layer.SourceDescription,
                    FontSize = 10,
                    Foreground = BrushFromHex("#667085"),
                    Margin = new Thickness(0, 2, 0, 0)
                });

                foreach (string finding in layer.Findings)
                    AddFinding(stack, finding);

                card.Child = stack;
                _selectedWallQualityPanel.Children.Add(card);
            }

            AddSectionHeading(_selectedWallQualityPanel, "QUALITY FINDINGS");
            foreach (string finding in quality.Findings)
                AddFinding(_selectedWallQualityPanel, finding);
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
                Background = SpecSynthTheme.Panel,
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
                Background = SpecSynthTheme.Panel,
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
            int notAnalysed,
            int unsupported)
        {
            if (good < 0 || moderate < 0 ||
                poor < 0 || notAnalysed < 0 ||
                unsupported < 0)
            {
                return;
            }

            int total =
                good + moderate + poor + notAnalysed + unsupported;

            _goodCount.Text = good.ToString();
            _moderateCount.Text = moderate.ToString();
            _poorCount.Text = poor.ToString();
            _notAnalysedCount.Text = notAnalysed.ToString();
            _unsupportedCount.Text = unsupported.ToString();

            if (total == 0)
            {
                _goodBar.Width = 0;
                _moderateBar.Width = 0;
                _poorBar.Width = 0;
                _notAnalysedBar.Width = 0;
                _unsupportedBar.Width = 0;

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

            _unsupportedBar.Width =
                DistributionBarWidth * unsupported / total;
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
            // Startup callbacks may arrive before the status control is ready.
            if (_statusText == null)
                return;

            _statusText.Text = message;
        }
    }
}
using Autodesk.Revit.UI;
using SpecSynthAI.UI;
using SpecSynthAI.Services;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace SpecSynthAI
{
    public class ComplianceModePaneProvider : IDockablePaneProvider
    {
        // Keep the existing GUID so existing references remain valid.
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(
                new Guid("3C8D2E71-5B94-4A1F-8E62-9D07B4C15A28"));

        private static ComplianceModePane? _compliancePane;
        private static ProjectPerformancePane? _performancePane;
        private static TabControl? _tabControl;

        public ComplianceModePaneProvider()
        {
            _compliancePane = new ComplianceModePane();
            _performancePane = new ProjectPerformancePane();

            CreateSharedPane();
        }

        // ==========================================
        // CREATE SHARED DOCKABLE PANE
        // ==========================================

        private static void CreateSharedPane()
        {
            _tabControl = new TabControl
            {
                Background = SpecSynthAI.UI.SpecSynthTheme.Ground,
                BorderBrush = SpecSynthAI.UI.SpecSynthTheme.Ground,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };

            _tabControl.Template = (ControlTemplate)XamlReader.Parse(@"
            <ControlTemplate
                xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                TargetType='{x:Type TabControl}'>

                <Grid Background='White' ClipToBounds='True'>
                    <Grid.RowDefinitions>
                        <RowDefinition Height='Auto'/>
                        <RowDefinition Height='*'/>
                    </Grid.RowDefinitions>

                    <TabPanel
                        Grid.Row='0'
                        IsItemsHost='True'
                        Background='White'/>

                    <Border Grid.Row='1' Background='White'>
                        <ContentPresenter
                            ContentSource='SelectedContent'
                            HorizontalAlignment='Stretch'
                            VerticalAlignment='Stretch'/>
                    </Border>
                </Grid>
            </ControlTemplate>");

            // COMPLIANCE TAB
            var complianceTab = new TabItem
            {
                Header = "Compliance",
                Content = _compliancePane,
                Background = SpecSynthAI.UI.SpecSynthTheme.Ground
            };

            // PERFORMANCE TAB
            var performanceTab = new TabItem
            {
                Header = "Performance Dashboard",
                Content = _performancePane,
                Background = SpecSynthAI.UI.SpecSynthTheme.Ground
            };

            // IMPORTANT: Add both tabs to the TabControl
            _tabControl.Items.Add(complianceTab);
            _tabControl.Items.Add(performanceTab);

            // Open Compliance by default
            _tabControl.SelectedIndex = 0;
        }

        // ==========================================
        // TAB NAVIGATION
        // ==========================================

        public static void SelectComplianceTab()
        {
            if (_tabControl == null)
                return;

            RunOnUIThread(() =>
            {
                _tabControl.SelectedIndex = 0;
            });
        }

        /// <summary>ver2 Assistant step 5: Performance tab → OPTIMISE, limits from the last AI query.</summary>
        public static void OpenOptimiseWithQueryLimits()
        {
            SelectPerformanceTab();
            RunOnUIThread(() => _performancePane?.OpenOptimiseWithQueryLimits());
        }

        public static void SelectPerformanceTab()
        {
            if (_tabControl == null)
                return;

            RunOnUIThread(() =>
            {
                _tabControl.SelectedIndex = 1;
            });
        }

        private static void RunOnUIThread(Action action)
        {
            if (_tabControl == null)
                return;

            if (_tabControl.Dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                _tabControl.Dispatcher.BeginInvoke(action);
            }
        }

        // ==========================================
        // COMPLIANCE MODE UPDATES
        // Existing functionality preserved
        // ==========================================

        public static void UpdateState(
            bool active,
            int pass = 0,
            int fail = 0,
            int warning = 0,
            int cannotVerify = 0,
            string viewName = "")
        {
            if (_compliancePane == null)
                return;

            RunOnUIThread(() =>
                _compliancePane.SetModeState(
                    active,
                    pass,
                    fail,
                    warning,
                    cannotVerify,
                    viewName));
        }

        public static void UpdateSelection(string message)
        {
            if (_compliancePane == null)
                return;

            RunOnUIThread(() =>
                _compliancePane.SetSelectionInfo(message));
        }

        public static void UpdateInspection(
            WallInspectionData inspection)
        {
            if (_compliancePane == null)
                return;

            RunOnUIThread(() =>
                _compliancePane.SetInspectionData(inspection));
        }

        public static void UpdateRecoveryState(bool hasRecovery)
        {
            if (_compliancePane == null)
                return;

            RunOnUIThread(() =>
                _compliancePane.SetRecoveryState(hasRecovery));
        }

        // ==========================================
        // PERFORMANCE DASHBOARD UPDATES
        // ==========================================

        public static void UpdatePerformanceStatus(string message)
        {
            if (_performancePane == null)
                return;

            RunOnUIThread(() =>
                _performancePane.UpdateStatus(message));
        }

        // ==========================================
        // REVIT DOCKABLE PANE REGISTRATION
        // ==========================================

        public void SetupDockablePane(
            DockablePaneProviderData data)
        {
            data.FrameworkElement = _tabControl;

            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right
            };
        }
    }
}
using Autodesk.Revit.UI;
using System;
using SpecSynthAI.UI;
using SpecSynthAI.Services;

namespace SpecSynthAI
{
    public class ComplianceModePaneProvider : IDockablePaneProvider
    {
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(
                new Guid("6F6E9A42-7E23-4C66-9E15-2C8A1F0B7D31"));

        private static ComplianceModePane _pane;

        public ComplianceModePaneProvider()
        {
            _pane = new ComplianceModePane();
        }

        // Updates overall compliance mode and counts.
        public static void UpdateState(
            bool active,
            int pass = 0,
            int fail = 0,
            int warning = 0,
            int cannotVerify = 0,
            string viewName = "")
        {
            if (_pane == null)
                return;

            if (_pane.Dispatcher.CheckAccess())
            {
                _pane.SetModeState(
                    active, pass, fail, warning, cannotVerify, viewName);
            }
            else
            {
                _pane.Dispatcher.BeginInvoke(new Action(() =>
                    _pane.SetModeState(
                        active, pass, fail, warning, cannotVerify, viewName)));
            }
        }

        // Updates selected element information.
        public static void UpdateSelection(string message)
        {
            if (_pane == null)
                return;

            if (_pane.Dispatcher.CheckAccess())
            {
                _pane.SetSelectionInfo(message);
            }
            else
            {
                _pane.Dispatcher.BeginInvoke(new Action(() =>
                    _pane.SetSelectionInfo(message)));
            }
        }

        // Updates detailed wall inspection information.
        public static void UpdateInspection(WallInspectionData inspection)
        {
            if (_pane == null)
                return;

            if (_pane.Dispatcher.CheckAccess())
            {
                _pane.SetInspectionData(inspection);
            }
            else
            {
                _pane.Dispatcher.BeginInvoke(new Action(() =>
                    _pane.SetInspectionData(inspection)));
            }
        }

        // Updates persistent heatmap recovery status.
        public static void UpdateRecoveryState(bool hasRecovery)
        {
            if (_pane == null)
                return;

            if (_pane.Dispatcher.CheckAccess())
            {
                _pane.SetRecoveryState(hasRecovery);
            }
            else
            {
                _pane.Dispatcher.BeginInvoke(new Action(() =>
                    _pane.SetRecoveryState(hasRecovery)));
            }
        }

        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = _pane;

            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right
            };
        }
    }
}
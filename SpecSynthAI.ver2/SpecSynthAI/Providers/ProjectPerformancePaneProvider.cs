using Autodesk.Revit.UI;
using System;
using System.Windows;
using SpecSynthAI.UI;

namespace SpecSynthAI
{
    public class ProjectPerformancePaneProvider
        : IDockablePaneProvider
    {
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(
                new Guid(
                    "E19F4C36-2A7B-4D58-B3C1-6F82A0D59E47"
                )
            );

        private static ProjectPerformancePane? _pane;

        public ProjectPerformancePaneProvider()
        {
            _pane = new ProjectPerformancePane();
        }

        public static void UpdateStatus(string message)
        {
            if (_pane == null)
                return;

            if (_pane.Dispatcher.CheckAccess())
            {
                _pane.UpdateStatus(message);
            }
            else
            {
                _pane.Dispatcher.BeginInvoke(
                    new Action(() =>
                        _pane?.UpdateStatus(message)
                    )
                );
            }
        }

        public void SetupDockablePane(
            DockablePaneProviderData data)
        {
            data.FrameworkElement = _pane;

            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right
            };
        }
    }
}
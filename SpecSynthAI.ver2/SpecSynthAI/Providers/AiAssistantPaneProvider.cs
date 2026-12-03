using Autodesk.Revit.UI;
using System;
using SpecSynthAI.UI;
using SpecSynthAI.UI.Workflow;

namespace SpecSynthAI
{
    /// <summary>
    /// Dockable pane for the ver2 AI Assistant.
    /// ver2 uses its OWN pane id: the team add-in ("SpecSynth AI" tab) registers
    /// B83E1C42-74F5-4D9A-82F3-6C4B5D7E204C, and Revit refuses a second pane with the same id.
    /// Since 2026-12-03 the pane shows the ver2 step-by-step workflow (Ask → Results → Assembly → Model → Optimise),
    /// modelled on the team's "Architect's Journey" poster. The team's AiAssistantPane.cs is unchanged and still
    /// used by the team add-in; it is no longer shown in ver2.
    /// </summary>
    public class AiAssistantPaneProvider : IDockablePaneProvider
    {
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(new Guid("35BF05F3-7281-4724-BB8E-3FA36DEAA76D"));

        private static SpecSynthWorkflowPane? _host;

        public AiAssistantPaneProvider()
        {
            _host = new SpecSynthWorkflowPane();
            // ver2 control styles (dark scrollbars, inputs) and reliable mouse-wheel scrolling in Revit.
            SpecSynthTheme.Apply(_host);
        }

        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = _host;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right
            };
        }
    }
}

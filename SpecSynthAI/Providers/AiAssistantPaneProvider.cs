using Autodesk.Revit.UI;
using System;
using SpecSynthAI.UI;

namespace SpecSynthAI
{
    public class AiAssistantPaneProvider : IDockablePaneProvider
    {
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(new Guid("B83E1C42-74F5-4D9A-82F3-6C4B5D7E204C"));

        private static AiAssistantPane? _pane;

        public AiAssistantPaneProvider()
        {
            _pane = new AiAssistantPane();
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

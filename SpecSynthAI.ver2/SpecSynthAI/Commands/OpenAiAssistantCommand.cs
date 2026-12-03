using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenAiAssistantCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            try
            {
                DockablePane pane = commandData.Application.GetDockablePane(
                    AiAssistantPaneProvider.PaneId);
                pane.Show();
                return Result.Succeeded;
            }
            catch (System.Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("SpecSynth AI", "Could not open AI Spec Assistant:\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }
}

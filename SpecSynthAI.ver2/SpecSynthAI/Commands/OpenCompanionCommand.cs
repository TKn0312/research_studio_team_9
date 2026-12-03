using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SpecSynthAI.Commands
{
    /// <summary>Opens the Technical Companion pane (team's Streamlit app, view-only, see CompanionPaneProvider).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenCompanionCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                commandData.Application.GetDockablePane(CompanionPaneProvider.PaneId).Show();
                return Result.Succeeded;
            }
            catch (System.Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("SpecSynth AI.ver2", "Could not open the Technical Companion:\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }
}

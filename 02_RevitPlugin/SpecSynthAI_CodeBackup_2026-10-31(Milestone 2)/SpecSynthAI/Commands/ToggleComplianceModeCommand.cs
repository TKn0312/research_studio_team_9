using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SpecSynthAI.Models;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class ToggleComplianceModeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                DockablePane pane = commandData.Application.GetDockablePane(
                    ComplianceModePaneProvider.PaneId);
                pane.Show();

                if (ComplianceHeatmapSession.IsActive)
                {
                    var reset = new ResetComplianceHeatmapCommand();
                    return reset.Execute(commandData, ref message, elements);
                }
                else
                {
                    var apply = new ApplyComplianceHeatmapCommand();
                    return apply.Execute(commandData, ref message, elements);
                }
            }
            catch (System.Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("SpecSynth AI", "Could not toggle Compliance Mode:\n\n" + ex.Message);
                return Result.Failed;
            }
        }
    }
}

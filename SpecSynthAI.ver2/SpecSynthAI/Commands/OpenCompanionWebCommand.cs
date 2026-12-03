using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Services;

using System;
using System.Threading.Tasks;

namespace SpecSynthAI.Commands
{
    /// <summary>
    /// Opens the team's Technical Companion website (companion_app.py, unchanged) in the normal web browser.
    /// If the app is not running yet it is started in the background; the browser first shows a small
    /// "starting…" page that switches to the companion as soon as it answers. Revit is never blocked.
    /// The in-Revit panel (OpenCompanionCommand) stays available in the button's drop-down.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenCompanionWebCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                _ = Task.Run(OpenAsync);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("SpecSynth AI.ver2", "Could not open the Technical Companion:\n\n" + ex.Message);
                return Result.Failed;
            }
        }

        internal static async Task OpenAsync()
        {
            try
            {
                if (await CompanionLauncher.IsRunningAsync())
                {
                    CompanionLauncher.OpenInBrowser();
                    return;
                }
                CompanionLauncher.OpenStartingPage();
                string problem = await CompanionLauncher.EnsureRunningAsync(TimeSpan.FromSeconds(90));
                if (problem != "")
                    System.Windows.MessageBox.Show(problem, "SpecSynth AI.ver2 · Companion",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("The companion could not be opened: " + ex.Message, "SpecSynth AI.ver2 · Companion");
            }
        }
    }
}

using Autodesk.Revit.UI;
using System;
using System.Reflection;

namespace SpecSynthAI
{
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            string tabName = "SpecSynth AI";

            application.CreateRibbonTab(tabName);

            RibbonPanel panel = application.CreateRibbonPanel(
                tabName,
                "Inspection"
            );

            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            PushButtonData buttonData = new PushButtonData(
                "InspectElement",
                "Inspect\nElement",
                assemblyPath,
                "SpecSynthAI.Commands.InspectElementCommand"
            );

            panel.AddItem(buttonData);

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }

}
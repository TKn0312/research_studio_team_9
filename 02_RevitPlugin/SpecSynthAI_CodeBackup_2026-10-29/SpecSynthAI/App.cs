using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;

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

            string iconDirectory =
                Path.GetDirectoryName(assemblyPath)!;

            string inspectIconPath = Path.Combine(
                iconDirectory,
                "InspectElement.png"
            );

            string exportIconPath = Path.Combine(
                iconDirectory,
                "ExportThermalSchedule.png"
            );

            // Button 1: Inspect Element
            PushButtonData inspectButtonData = new PushButtonData(
                "InspectElement",
                "Inspect\nElement",
                assemblyPath,
                "SpecSynthAI.Commands.InspectElementCommand"
            );

            if (File.Exists(inspectIconPath))
            {
                inspectButtonData.LargeImage =
                    LoadRibbonIcon(inspectIconPath);
            }

            panel.AddItem(inspectButtonData);

            // Button 2: Export Thermal Schedule
            PushButtonData exportButtonData = new PushButtonData(
                "ExportThermalSchedule",
                "Export Thermal\nSchedule",
                assemblyPath,
                "SpecSynthAI.Commands.ExportThermalScheduleCommand"
            );

            if (File.Exists(exportIconPath))
            {
                exportButtonData.LargeImage =
                    LoadRibbonIcon(exportIconPath);
            }

            panel.AddItem(exportButtonData);

            return Result.Succeeded;
        }

        // Loads an icon from a PNG file.
        private static BitmapImage LoadRibbonIcon(string imagePath)
        {
            var image = new BitmapImage();

            image.BeginInit();
            image.UriSource = new Uri(imagePath, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();

            return image;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }
    }
}

using System;
using System.Windows;

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using SpecSynthAI.Commands;
using SpecSynthAI.Models;
using SpecSynthAI.UI;

namespace SpecSynthAI.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class MaterialImporterCommand : IExternalCommand
    {
        public Result Execute(
        ExternalCommandData commandData,
        ref string message,
        ElementSet elements)
        {
            try
            {
                // 1. Create the Revit import handler.
                MaterialImportEventHandler handler =
                new MaterialImportEventHandler();

            // 2. Create the ExternalEvent.
            ExternalEvent externalEvent =
                ExternalEvent.Create(handler);

                // 3. Create the Material Importer window.
                MaterialImporterWindow window =
                    new MaterialImporterWindow();

                // 4. Connect the Import button to Revit.
                window.ImportRequested += product =>
                {
                    handler.RequestImport(product);

                    ExternalEventRequest request =
                        externalEvent.Raise();

                    if (request != ExternalEventRequest.Accepted &&
                        request != ExternalEventRequest.Pending)
                    {
                        MessageBox.Show(
                            "Revit could not accept the import request.\n" +
                            "Please try again.",
                            "SpecSynth AI",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                };

                // 5. Display the importer.
                window.Show();

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

}

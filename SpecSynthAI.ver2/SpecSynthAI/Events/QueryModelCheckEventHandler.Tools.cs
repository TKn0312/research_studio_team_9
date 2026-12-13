using Autodesk.Revit.UI;

using System;

namespace SpecSynthAI.Events
{
    /// <summary>
    /// One pane (2026-12-09, user: "we need only 1 final pane which has all the features"): the pane's "More tools"
    /// list starts the SAME ribbon buttons (Inspect Element, Wall Performance, exports …) through Revit's PostCommand,
    /// so each tool keeps its own code and its ribbon button keeps working exactly as before.
    /// </summary>
    public partial class QueryModelCheckEventHandler
    {
        private string _postCommandId = "";
        private Action<string>? _posted;

        /// <summary>Ribbon button id as Revit names it: CustomCtrl_%CustomCtrl_%Tab%Panel%Button.</summary>
        public static string RibbonCommandId(string panel, string button) => $"CustomCtrl_%CustomCtrl_%SpecSynth.AI%{panel}%{button}";

        public void RequestPostCommand(string commandId, Action<string>? done = null)
        {
            Enqueue(Mode.PostCommand); _postCommandId = commandId; _posted = done;
        }

        private void RunPostCommand(UIApplication app)
        {
            try
            {
                RevitCommandId? id = RevitCommandId.LookupCommandId(_postCommandId);
                if (id == null || !app.CanPostCommand(id))
                {
                    _posted?.Invoke("This tool could not be started from the pane. Use the ribbon tab SpecSynth.AI instead.");
                    return;
                }
                app.PostCommand(id);   // runs after this handler returns, like a ribbon click
                _posted?.Invoke("");
            }
            catch (Exception ex)
            {
                _posted?.Invoke("Couldn't start the tool: " + ex.Message + ". Use the ribbon tab SpecSynth.AI instead.");
            }
        }
    }
}

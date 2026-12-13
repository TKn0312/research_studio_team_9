using System;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Title of the model that is active in Revit now (2026-12-11). Set by App from Revit's ViewActivated event,
    /// so the Workflow pane's "Your project: …" heading follows the model the user switches to, even before Read again.
    /// </summary>
    public static class ActiveModel
    {
        public static string Title { get; private set; } = "";

        /// <summary>Raised on Revit's UI thread when the active model's title changes.</summary>
        public static event Action? Changed;

        public static void Set(string? title)
        {
            string t = title ?? "";
            if (t == Title) return;
            Title = t;
            try { Changed?.Invoke(); }
            catch { /* a listener must never break Revit's event */ }
        }
    }
}

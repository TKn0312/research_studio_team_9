using System;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// 2026-12-14 (user: an exterior wall in Villa62 was recommended "Tiger Dreamy 65", an interior partition system):
    /// what a wall is for, and whether a catalogue wall may be offered for it. Used by Fix a wall (Similar walls,
    /// catalogue answers and the ★ recommendation). Read-only; nothing in the model changes.
    ///
    /// Revit wall: exterior when its type's Function is Exterior or its name starts WS_Ext_ / WF_Ext_ / CW_ (the
    /// project's naming); interior when the Function is Interior / CoreShaft or the name starts WS_Int_ / WF_Int_;
    /// otherwise not known (""), and then nothing is filtered (the behaviour before this rule).
    ///
    /// Catalogue wall: the use the backend sends (similar_walls_ver2.py), or the same rule here for catalogue answers
    /// that come without one. Keep both in step.
    /// </summary>
    public static class WallUseRule
    {
        public const string Exterior = "exterior", Interior = "interior", Both = "both";

        public static string OfWall(string? revitFunction, string? typeName)
        {
            string f = (revitFunction ?? "").Trim();
            string n = (typeName ?? "").Trim();
            if (f.Equals("Exterior", StringComparison.OrdinalIgnoreCase) || Starts(n, "WS_Ext_", "WF_Ext_", "CW_")) return Exterior;
            if (f.Equals("Interior", StringComparison.OrdinalIgnoreCase) || f.Equals("CoreShaft", StringComparison.OrdinalIgnoreCase)
                || Starts(n, "WS_Int_", "WF_Int_")) return Interior;
            return "";
        }

        /// <summary>interior / exterior / both / "" for a catalogue wall (backend value first).</summary>
        public static string OfCatalogueWall(string? id, string? name, string? backendUse)
        {
            string b = (backendUse ?? "").Trim().ToLowerInvariant();
            if (b is Exterior or Interior or Both) return b;
            string i = id ?? "", n = name ?? "";
            // Magon Master Panel families (intended use in the Master Panel catalogue, dataset magon_masterpanel_walls.json)
            if (n.StartsWith("Master-Frigo", StringComparison.OrdinalIgnoreCase)) return Interior;
            if (n.StartsWith("Master-Modul", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Master-Basic", StringComparison.OrdinalIgnoreCase)) return Both;
            if (n.StartsWith("Master-F ", StringComparison.OrdinalIgnoreCase)) return Exterior;
            if (i.StartsWith("CMP_", StringComparison.Ordinal)) return Exterior;   // computed envelope walls (templates T1-T6)
            // Yoshino Fire & Sound partition systems and the rule templates (party, corridor, plant, core / shaft walls)
            if (i.StartsWith("ACT_V15_YG_", StringComparison.Ordinal) || i.StartsWith("APP_W_", StringComparison.Ordinal)) return Interior;
            if (i.StartsWith("EXP-", StringComparison.Ordinal) || i.StartsWith("EXH-", StringComparison.Ordinal)) return Exterior;   // Tiger EX systems
            return "";
        }

        /// <summary>True when a catalogue item of this use may be offered for a wall of this use ("" = not known: yes).</summary>
        public static bool Fits(string? itemUse, string? wallUse) =>
            string.IsNullOrEmpty(wallUse) || string.IsNullOrEmpty(itemUse) || itemUse == Both || itemUse == wallUse;

        /// <summary>"exterior walls" / "interior walls" / "" for messages.</summary>
        public static string Plural(string? use) => use == Exterior ? "exterior walls" : use == Interior ? "interior walls" : "";

        private static bool Starts(string n, params string[] prefixes)
        {
            foreach (string p in prefixes) if (n.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}

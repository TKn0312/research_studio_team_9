namespace SpecSynthAI.Requirements
{
    /// <summary>
    /// One optional project requirement for walls (2026-12-13, user: "under Project requirement, add sections where wall
    /// thickness, and embodied carbon can be entered by users"). Stored as a row of project_requirements.json
    /// (MaximumAllowedValue holds the number, also for a minimum). Empty in the window = not set = not checked.
    /// </summary>
    public sealed record OptionalRequirement(string RequirementId, string PropertyName, string Unit, string Description)
    {
        public const string CarbonUnit = "kg CO2e/m²";

        public static readonly OptionalRequirement ExteriorMaxThickness = new(
            "REQ-WALL-001", "ExternalWallMaxThickness", "mm", "Maximum total thickness of exterior wall types");
        public static readonly OptionalRequirement ExteriorMinThickness = new(
            "REQ-WALL-002", "ExternalWallMinThickness", "mm", "Minimum total thickness of exterior wall types");
        public static readonly OptionalRequirement InteriorMaxThickness = new(
            "REQ-WALL-003", "InternalWallMaxThickness", "mm", "Maximum total thickness of interior wall types");
        public static readonly OptionalRequirement InteriorMinThickness = new(
            "REQ-WALL-004", "InternalWallMinThickness", "mm", "Minimum total thickness of interior wall types");
        public static readonly OptionalRequirement ExteriorMaxCarbon = new(
            "REQ-CARBON-001", "ExternalWallMaxEmbodiedCarbon", CarbonUnit,
            "Maximum embodied carbon of exterior wall types, EPD GWP-total A1–A3 per m² of wall");
        public static readonly OptionalRequirement InteriorMaxCarbon = new(
            "REQ-CARBON-002", "InternalWallMaxEmbodiedCarbon", CarbonUnit,
            "Maximum embodied carbon of interior wall types, EPD GWP-total A1–A3 per m² of wall");

        /// <summary>The carbon requirement for a wall Function ("Exterior" / "Interior", as the U-value requirements); null for other Functions.</summary>
        public static OptionalRequirement? Carbon(string function) =>
            function == "Exterior" ? ExteriorMaxCarbon : function == "Interior" ? InteriorMaxCarbon : null;
    }
}

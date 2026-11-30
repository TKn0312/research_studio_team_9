using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

using SpecSynthAI.AssemblyOptimisation.Services.ML;
using SpecSynthAI.AssemblyOptimisation.Services.MultiObjective;
using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Contracts;

// =====================================================
// SPECSYNTH AI - DATASET VALIDATION TESTS
// =====================================================

Console.WriteLine("==============================================");
Console.WriteLine("       SPECSYNTH AI - DATASET VALIDATION");
Console.WriteLine("==============================================");

// =====================================================
// DATASET PATHS
// =====================================================

string datasetFolder =
    @"D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI\04_Product_Dataset\06_ML\01_Datasets";

string thermalCsvPath =
    Path.Combine(datasetFolder, "thermal_surrogate_baseline_v2.csv");

string syntheticCsvPath =
    Path.Combine(datasetFolder, "synthetic_multiobjective_assembly_scenarios_v1.0.csv");

// =====================================================
// TEST 1 - THERMAL BASELINE READER
// =====================================================

Console.WriteLine("\n==============================================");
Console.WriteLine("TEST 1 - THERMAL BASELINE");
Console.WriteLine("==============================================");

bool thermalTestPassed = false;
bool mappingTestPassed = false;

try
{
    if (!File.Exists(thermalCsvPath))
        throw new FileNotFoundException("Thermal baseline CSV not found.", thermalCsvPath);

    Console.WriteLine("[1] Dataset found.");

    var reader = new ThermalBaselineCsvReader();

    Console.WriteLine("[2] Reader initialized.");

    var records = reader.Read(thermalCsvPath);

    Console.WriteLine("[3] CSV successfully loaded.");

    // =====================================================
    // TEST 3 - UNIFIED ASSEMBLY MAPPING
    // =====================================================

    Console.WriteLine("\n========== UNIFIED MAPPING TEST ==========");

    var mapper = new AssemblyMLRecordMapper();

    var unifiedRecords = mapper.Map(records);

    int correctPartitions = unifiedRecords.Count(
        r => r.Provenance.DatasetPartition ==
             DatasetPartition.ThermalEngineBaseline);

    int nonSyntheticRecords = unifiedRecords.Count(
        r => !r.Provenance.SyntheticRecord);

    int missingCarbonAndCost = unifiedRecords.Count(
        r => r.Objectives.EmbodiedCarbonA1A3KgCo2eM2 == null &&
             r.Objectives.MaterialCostEurM2 == null);

    int preservedUValues = records.Zip(unifiedRecords).Count(
        pair => pair.First.UValue_Wm2K ==
                pair.Second.Objectives.UValueWm2K);

    int preservedSourceIds = records.Zip(unifiedRecords).Count(
        pair => pair.First.SourceIds.SequenceEqual(
                pair.Second.Provenance.EvidenceIds));

    int validUnifiedRecords = unifiedRecords.Count(
        r => r.IsStructurallyValid);

    Console.WriteLine($"Mapped records: {unifiedRecords.Count}");
    Console.WriteLine($"Correct dataset partition: {correctPartitions}");
    Console.WriteLine($"Non-synthetic records: {nonSyntheticRecords}");
    Console.WriteLine($"Carbon and cost correctly null: {missingCarbonAndCost}");
    Console.WriteLine($"Preserved U-values: {preservedUValues}");
    Console.WriteLine($"Preserved source IDs: {preservedSourceIds}");
    Console.WriteLine($"Structurally valid records: {validUnifiedRecords}");

    mappingTestPassed =
        unifiedRecords.Count == 77 &&
        correctPartitions == 77 &&
        nonSyntheticRecords == 77 &&
        missingCarbonAndCost == 77 &&
        preservedUValues == 77 &&
        preservedSourceIds == 77 &&
        validUnifiedRecords == 77;

    Console.WriteLine(
        mappingTestPassed
            ? "UNIFIED MAPPING TEST PASSED"
            : "UNIFIED MAPPING TEST NEEDS REVIEW");

    int duplicateIds = records
        .GroupBy(r => r.RecordId)
        .Count(g => g.Count() > 1);

    int validCalculations = records.Count(
        r => r.IsThermalCalculationValid);

    int missingLayer1Conductivity = records.Count(
        r => r.Layer1ConductivityWmK == null);

    int validUValues = records.Count(
        r => r.UValue_Wm2K.HasValue &&
             double.IsFinite(r.UValue_Wm2K.Value) &&
             r.UValue_Wm2K.Value > 0);

    Console.WriteLine($"\nTotal records: {records.Count}");
    Console.WriteLine($"Duplicate record groups: {duplicateIds}");
    Console.WriteLine($"Valid thermal calculations: {validCalculations}");
    Console.WriteLine($"Missing Layer 1 conductivity: {missingLayer1Conductivity}");
    Console.WriteLine($"Valid positive U-values: {validUValues}");

    Console.WriteLine("\nPROVENANCE:");

    foreach (var group in records.GroupBy(r => r.TargetProvenance))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    Console.WriteLine("\nTRAINING RESTRICTIONS:");

    foreach (var group in records.GroupBy(r => r.TrainingUse))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    thermalTestPassed =
        records.Count == 77 &&
        duplicateIds == 0 &&
        validCalculations == 77 &&
        validUValues == 77;

    Console.WriteLine(
        thermalTestPassed
            ? "\nTHERMAL BASELINE TEST PASSED"
            : "\nTHERMAL BASELINE TEST NEEDS REVIEW");
}
catch (Exception ex)
{
    Console.WriteLine("\nTHERMAL BASELINE TEST FAILED");
    Console.WriteLine(ex);
}

// =====================================================
// TEST 2 - SYNTHETIC MULTI-OBJECTIVE SCENARIOS
// =====================================================

Console.WriteLine("\n==============================================");
Console.WriteLine("TEST 2 - SYNTHETIC MULTI-OBJECTIVE DATASET");
Console.WriteLine("==============================================");

bool syntheticTestPassed = false;
bool syntheticMappingTestPassed = false;
bool eligibilityTestPassed = false;

try
{
    if (!File.Exists(syntheticCsvPath))
        throw new FileNotFoundException(
            "Synthetic scenario CSV not found.",
            syntheticCsvPath);

    Console.WriteLine("[1] Dataset found.");

    // Read CSV

    var rows = ReadCsv(syntheticCsvPath);

    Console.WriteLine("[2] CSV successfully loaded.");

    // =====================================================
    // TEST 4 - SYNTHETIC UNIFIED MAPPING
    // =====================================================

    Console.WriteLine("\n========== SYNTHETIC UNIFIED MAPPING ==========");

    var syntheticMapper = new SyntheticScenarioCsvMapper();

    var unifiedSyntheticRecords = syntheticMapper.Map(rows);

    int correctSyntheticPartitions = unifiedSyntheticRecords.Count(
        r => r.Provenance.DatasetPartition ==
             DatasetPartition.SyntheticMultiObjectiveScenario);

    int correctlySynthetic = unifiedSyntheticRecords.Count(
        r => r.Provenance.SyntheticRecord &&
             r.Objectives.SyntheticRecord);

    int preservedSyntheticUValues = rows.Zip(unifiedSyntheticRecords).Count(
        pair => double.TryParse(
                    pair.First["u_value_w_m2k"],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double original) &&
                pair.Second.Objectives.UValueWm2K == original);

    int preservedCarbon = rows.Zip(unifiedSyntheticRecords).Count(
        pair => double.TryParse(
                    pair.First["embodied_carbon_a1_a3_kgco2e_m2"],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double original) &&
                pair.Second.Objectives.EmbodiedCarbonA1A3KgCo2eM2 == original);

    int preservedCost = rows.Zip(unifiedSyntheticRecords).Count(
        pair => double.TryParse(
                    pair.First["material_cost_eur_m2"],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double original) &&
                pair.Second.Objectives.MaterialCostEurM2 == original);

    int correctSyntheticProvenance = unifiedSyntheticRecords.Count(
        r => r.Provenance.TargetProvenance ==
             "CALCULATED_1D_STEADY_STATE_SCENARIO_NOT_MEASURED" &&
             r.Provenance.CarbonProvenance ==
             "ILLUSTRATIVE_ASSUMPTION_NOT_EPD" &&
             r.Provenance.CostProvenance ==
             "ILLUSTRATIVE_ASSUMPTION_NOT_QUOTATION");

    int compatibilityNotAssessedCount = unifiedSyntheticRecords.Count(
        r => r.Provenance.CompatibilityStatus == "NOT_ASSESSED");

    int validSyntheticUnifiedRecords = unifiedSyntheticRecords.Count(
        r => r.IsStructurallyValid);

    Console.WriteLine($"Mapped records: {unifiedSyntheticRecords.Count}");
    Console.WriteLine($"Correct dataset partition: {correctSyntheticPartitions}");
    Console.WriteLine($"Correct synthetic flags: {correctlySynthetic}");
    Console.WriteLine($"Preserved U-values: {preservedSyntheticUValues}");
    Console.WriteLine($"Preserved carbon values: {preservedCarbon}");
    Console.WriteLine($"Preserved cost values: {preservedCost}");
    Console.WriteLine($"Correct provenance: {correctSyntheticProvenance}");
    Console.WriteLine($"Compatibility not assessed: {compatibilityNotAssessedCount}");
    Console.WriteLine($"Structurally valid records: {validSyntheticUnifiedRecords}");

    syntheticMappingTestPassed =
        unifiedSyntheticRecords.Count == 720 &&
        correctSyntheticPartitions == 720 &&
        correctlySynthetic == 720 &&
        preservedSyntheticUValues == 720 &&
        preservedCarbon == 720 &&
        preservedCost == 720 &&
        correctSyntheticProvenance == 720 &&
        compatibilityNotAssessedCount == 720 &&
        validSyntheticUnifiedRecords == 720;

    Console.WriteLine(
        syntheticMappingTestPassed
            ? "SYNTHETIC UNIFIED MAPPING TEST PASSED"
            : "SYNTHETIC UNIFIED MAPPING TEST NEEDS REVIEW");

    // Required columns

    string[] requiredColumns =
    {
        "simulation_id",
        "assembly_family_group",
        "substrate_id",
        "substrate_resistance_m2k_w",
        "insulation_product_id",
        "insulation_thickness_mm",
        "insulation_lambda_w_mk",
        "lining_id",
        "total_thickness_mm",
        "r_total_m2k_w",
        "u_value_w_m2k",
        "embodied_carbon_a1_a3_kgco2e_m2",
        "material_cost_eur_m2",
        "data_class",
        "synthetic_record",
        "target_provenance",
        "carbon_provenance",
        "cost_provenance",
        "compatibility_status",
        "use_restriction"
    };

    var headers = rows[0].Keys.ToHashSet(
        StringComparer.OrdinalIgnoreCase);

    var missingColumns = requiredColumns
        .Where(c => !headers.Contains(c))
        .ToList();

    if (missingColumns.Count > 0)
    {
        throw new InvalidDataException(
            "Missing columns: " + string.Join(", ", missingColumns));
    }

    Console.WriteLine("[3] Required columns validated.");

    // Record summary

    Console.WriteLine("\n========== RECORD SUMMARY ==========");

    Console.WriteLine($"Total scenarios: {rows.Count}");

    // Duplicate IDs

    int duplicateIds = rows
        .GroupBy(r => r["simulation_id"])
        .Count(g => g.Count() > 1);

    Console.WriteLine($"Duplicate simulation IDs: {duplicateIds}");

    // Assembly families

    int uniqueFamilies = rows
        .Select(r => r["assembly_family_group"])
        .Distinct()
        .Count();

    Console.WriteLine($"Unique assembly families: {uniqueFamilies}");

    // Synthetic flag

    int syntheticRecords = rows.Count(
        r => bool.TryParse(r["synthetic_record"], out bool value) && value);

    Console.WriteLine($"Synthetic records: {syntheticRecords}");

    // Thermal values

    int validUValues = rows.Count(r =>
        double.TryParse(r["u_value_w_m2k"], out double value) &&
        double.IsFinite(value) &&
        value > 0);

    int validResistance = rows.Count(r =>
        double.TryParse(r["r_total_m2k_w"], out double value) &&
        double.IsFinite(value) &&
        value > 0);

    Console.WriteLine($"Valid positive U-values: {validUValues}");
    Console.WriteLine($"Valid positive R-values: {validResistance}");

    // Carbon

    int validCarbon = rows.Count(r =>
        double.TryParse(
            r["embodied_carbon_a1_a3_kgco2e_m2"],
            out double value) &&
        double.IsFinite(value) &&
        value >= 0);

    Console.WriteLine($"Valid carbon values: {validCarbon}");

    // Cost

    int validCost = rows.Count(r =>
        double.TryParse(
            r["material_cost_eur_m2"],
            out double value) &&
        double.IsFinite(value) &&
        value >= 0);

    Console.WriteLine($"Valid cost values: {validCost}");

    // Provenance

    Console.WriteLine("\n========== PROVENANCE ==========");

    foreach (var group in rows.GroupBy(r => r["target_provenance"]))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    Console.WriteLine("\nCARBON PROVENANCE:");

    foreach (var group in rows.GroupBy(r => r["carbon_provenance"]))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    Console.WriteLine("\nCOST PROVENANCE:");

    foreach (var group in rows.GroupBy(r => r["cost_provenance"]))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    // Compatibility

    Console.WriteLine("\n========== COMPATIBILITY ==========");

    foreach (var group in rows.GroupBy(r => r["compatibility_status"]))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    // Restrictions

    Console.WriteLine("\n========== USE RESTRICTIONS ==========");

    foreach (var group in rows.GroupBy(r => r["use_restriction"]))
        Console.WriteLine($"{group.Key}: {group.Count()}");

    // First record

    var first = rows[0];

    Console.WriteLine("\n========== FIRST SCENARIO ==========");

    Console.WriteLine($"Simulation ID: {first["simulation_id"]}");
    Console.WriteLine($"Assembly family: {first["assembly_family_group"]}");
    Console.WriteLine($"Insulation: {first["insulation_product_id"]}");
    Console.WriteLine($"Insulation thickness: {first["insulation_thickness_mm"]} mm");
    Console.WriteLine($"U-value: {first["u_value_w_m2k"]}");
    Console.WriteLine($"Embodied carbon: {first["embodied_carbon_a1_a3_kgco2e_m2"]}");
    Console.WriteLine($"Material cost: {first["material_cost_eur_m2"]}");

    // Final validation

    bool allSynthetic = rows.All(
        r => r["data_class"] == "SYNTHETIC_SCENARIO_SIMULATION" &&
             bool.TryParse(r["synthetic_record"], out bool value) &&
             value);

    bool provenanceCorrect = rows.All(
        r => r["target_provenance"] ==
             "CALCULATED_1D_STEADY_STATE_SCENARIO_NOT_MEASURED" &&
             r["carbon_provenance"] ==
             "ILLUSTRATIVE_ASSUMPTION_NOT_EPD" &&
             r["cost_provenance"] ==
             "ILLUSTRATIVE_ASSUMPTION_NOT_QUOTATION");

    bool compatibilityNotAssessed = rows.All(
        r => r["compatibility_status"] == "NOT_ASSESSED");

    syntheticTestPassed =
        rows.Count == 720 &&
        duplicateIds == 0 &&
        uniqueFamilies == 80 &&
        syntheticRecords == 720 &&
        validUValues == 720 &&
        validResistance == 720 &&
        validCarbon == 720 &&
        validCost == 720 &&
        allSynthetic &&
        provenanceCorrect &&
        compatibilityNotAssessed;

    Console.WriteLine("\n========== TEST RESULT ==========");

    Console.WriteLine(
        syntheticTestPassed
            ? "SYNTHETIC SCENARIO TEST PASSED"
            : "SYNTHETIC SCENARIO TEST NEEDS REVIEW");
}
catch (Exception ex)
{
    Console.WriteLine("\nSYNTHETIC SCENARIO TEST FAILED");
    Console.WriteLine(ex);
}

// =====================================================
// TEST 5 - DATA PROVENANCE ELIGIBILITY POLICY
// =====================================================

Console.WriteLine("\n==============================================");
Console.WriteLine("TEST 5 - DATA PROVENANCE ELIGIBILITY");
Console.WriteLine("==============================================");

// Reload data here intentionally. Variables declared inside the earlier
// try blocks are local to those blocks and cannot be used here.
var policyBaselineSource = new ThermalBaselineCsvReader().Read(thermalCsvPath);
var policyBaselineUnified = new AssemblyMLRecordMapper().Map(policyBaselineSource);

var policySyntheticRows = ReadCsv(syntheticCsvPath);
var policySyntheticUnified = new SyntheticScenarioCsvMapper().Map(policySyntheticRows);

int baselineExperimentAllowed = policyBaselineUnified.Count(
    r => DatasetProvenanceGuard.IsEligibleForPurpose(
        r, "BaselineExperiment", out _));

int baselineEmpiricalBlocked = policyBaselineUnified.Count(
    r => !DatasetProvenanceGuard.IsEligibleForPurpose(
        r, "EmpiricalModelTraining", out _));

int syntheticOptimisationAllowed = policySyntheticUnified.Count(
    r => DatasetProvenanceGuard.IsEligibleForPurpose(
        r, "OptimisationDemonstration", out _));

int syntheticEmpiricalBlocked = policySyntheticUnified.Count(
    r => !DatasetProvenanceGuard.IsEligibleForPurpose(
        r, "EmpiricalModelTraining", out _));

int syntheticReleaseBlocked = policySyntheticUnified.Count(
    r => !DatasetProvenanceGuard.IsEligibleForPurpose(
        r, "VerifiedProductRelease", out _));

bool verifiedProductPolicy = DatasetProvenanceGuard.IsEligibleForPartition(
    DatasetPartition.VerifiedProductCatalogue,
    syntheticRecord: false,
    preliminaryRecord: false,
    verificationStatus: "MANUFACTURER_VERIFIED",
    purpose: "ProductPropertyAnalysis",
    out _);

bool preliminaryEpdReviewAllowed = DatasetProvenanceGuard.IsEligibleForPartition(
    DatasetPartition.PreliminaryEPD,
    syntheticRecord: false,
    preliminaryRecord: true,
    verificationStatus: "PRELIMINARY",
    purpose: "PreliminaryEvidenceReview",
    out _);

bool preliminaryEpdReleaseBlocked = !DatasetProvenanceGuard.IsEligibleForPartition(
    DatasetPartition.PreliminaryEPD,
    syntheticRecord: false,
    preliminaryRecord: true,
    verificationStatus: "PRELIMINARY",
    purpose: "VerifiedProductRelease",
    out _);

Console.WriteLine($"Baseline experiment allowed: {baselineExperimentAllowed}");
Console.WriteLine($"Baseline empirical training blocked: {baselineEmpiricalBlocked}");
Console.WriteLine($"Synthetic optimisation allowed: {syntheticOptimisationAllowed}");
Console.WriteLine($"Synthetic empirical training blocked: {syntheticEmpiricalBlocked}");
Console.WriteLine($"Synthetic verified release blocked: {syntheticReleaseBlocked}");
Console.WriteLine($"Verified product property policy allowed: {verifiedProductPolicy}");
Console.WriteLine($"Preliminary EPD manual review allowed: {preliminaryEpdReviewAllowed}");
Console.WriteLine($"Preliminary EPD verified release blocked: {preliminaryEpdReleaseBlocked}");

eligibilityTestPassed =
    baselineExperimentAllowed == 77 &&
    baselineEmpiricalBlocked == 77 &&
    syntheticOptimisationAllowed == 720 &&
    syntheticEmpiricalBlocked == 720 &&
    syntheticReleaseBlocked == 720 &&
    verifiedProductPolicy &&
    preliminaryEpdReviewAllowed &&
    preliminaryEpdReleaseBlocked;

Console.WriteLine(
    eligibilityTestPassed
        ? "DATA PROVENANCE ELIGIBILITY TEST PASSED"
        : "DATA PROVENANCE ELIGIBILITY TEST NEEDS REVIEW");


// =====================================================
// TEST 6 - UNIFIED DATASET INTEGRATION
// =====================================================

Console.WriteLine("\n==============================================");
Console.WriteLine("TEST 6 - UNIFIED DATASET INTEGRATION");
Console.WriteLine("==============================================");

bool integrationTestPassed = false;
var integrationService = new UnifiedDatasetIntegrationService();

var baselineIntegration = integrationService.Integrate(
    policyBaselineUnified,
    DataUsePurpose.BaselineExperiment);

var baselineTrainingIntegration = integrationService.Integrate(
    policyBaselineUnified,
    DataUsePurpose.EmpiricalModelTraining);

var syntheticOptimisationIntegration = integrationService.Integrate(
    policySyntheticUnified,
    DataUsePurpose.OptimisationDemonstration);

var syntheticReleaseIntegration = integrationService.Integrate(
    policySyntheticUnified,
    DataUsePurpose.VerifiedProductRelease);

Console.WriteLine(
    $"Baseline experiment: accepted {baselineIntegration.EligibleRecords}, " +
    $"rejected {baselineIntegration.RejectedRecords}");

Console.WriteLine(
    $"Baseline empirical training: accepted {baselineTrainingIntegration.EligibleRecords}, " +
    $"rejected {baselineTrainingIntegration.RejectedRecords}");

Console.WriteLine(
    $"Synthetic optimisation: accepted {syntheticOptimisationIntegration.EligibleRecords}, " +
    $"rejected {syntheticOptimisationIntegration.RejectedRecords}");

Console.WriteLine(
    $"Synthetic verified release: accepted {syntheticReleaseIntegration.EligibleRecords}, " +
    $"rejected {syntheticReleaseIntegration.RejectedRecords}");

bool baselineIntegrationCorrect =
    baselineIntegration.EligibleRecords == 77 &&
    baselineIntegration.RejectedRecords == 0 &&
    baselineIntegration.StructurallyValidRecords == 77 &&
    baselineIntegration.StructurallyInvalidRecords == 0 &&
    baselineIntegration.IsIntegrationSuccessful;

bool baselineTrainingBlocked =
    baselineTrainingIntegration.EligibleRecords == 0 &&
    baselineTrainingIntegration.RejectedRecords == 77;

bool syntheticOptimisationCorrect =
    syntheticOptimisationIntegration.EligibleRecords == 720 &&
    syntheticOptimisationIntegration.RejectedRecords == 0 &&
    syntheticOptimisationIntegration.StructurallyValidRecords == 720 &&
    syntheticOptimisationIntegration.StructurallyInvalidRecords == 0 &&
    syntheticOptimisationIntegration.IsIntegrationSuccessful;

bool syntheticReleaseIntegrationBlocked =
    syntheticReleaseIntegration.EligibleRecords == 0 &&
    syntheticReleaseIntegration.RejectedRecords == 720;

integrationTestPassed =
    baselineIntegrationCorrect &&
    baselineTrainingBlocked &&
    syntheticOptimisationCorrect &&
    syntheticReleaseIntegrationBlocked;

Console.WriteLine(
    integrationTestPassed
        ? "UNIFIED DATASET INTEGRATION TEST PASSED"
        : "UNIFIED DATASET INTEGRATION TEST NEEDS REVIEW");

// Export the integration reports for inspection.
string integrationReportFolder =
    Path.Combine(AppContext.BaseDirectory, "IntegrationReports");

Directory.CreateDirectory(integrationReportFolder);

var integrationReports = new Dictionary<string, UnifiedDatasetIntegrationReport>
{
    ["baseline_experiment"] = baselineIntegration,
    ["baseline_empirical_training_blocked"] = baselineTrainingIntegration,
    ["synthetic_optimisation_demonstration"] = syntheticOptimisationIntegration,
    ["synthetic_verified_release_blocked"] = syntheticReleaseIntegration
};

foreach (var report in integrationReports)
{
    string reportPath = Path.Combine(
        integrationReportFolder,
        $"{report.Key}.json");

    File.WriteAllText(
        reportPath,
        JsonSerializer.Serialize(
            report.Value,
            new JsonSerializerOptions { WriteIndented = true }));

    Console.WriteLine($"Integration report exported: {reportPath}");
}

// =====================================================
// FINAL SUMMARY
// =====================================================

Console.WriteLine("\n==============================================");
Console.WriteLine("FINAL VALIDATION SUMMARY");
Console.WriteLine("==============================================");

Console.WriteLine($"Thermal baseline: {(thermalTestPassed ? "PASSED" : "FAILED")}");
Console.WriteLine($"Baseline mapping: {(mappingTestPassed ? "PASSED" : "FAILED")}");
Console.WriteLine($"Synthetic scenarios: {(syntheticTestPassed ? "PASSED" : "FAILED")}");
Console.WriteLine($"Synthetic mapping: {(syntheticMappingTestPassed ? "PASSED" : "FAILED")}");
Console.WriteLine($"Eligibility policy: {(eligibilityTestPassed ? "PASSED" : "FAILED")}");
Console.WriteLine($"Unified integration: {(integrationTestPassed ? "PASSED" : "FAILED")}");

Console.WriteLine(
    thermalTestPassed && mappingTestPassed && syntheticTestPassed && syntheticMappingTestPassed && eligibilityTestPassed && integrationTestPassed
        ? "\nALL SIX DATA, POLICY AND INTEGRATION TESTS PASSED"
        : "\nSOME DATASET TESTS NEED REVIEW");

Console.WriteLine("\nPress any key to exit.");
Console.ReadKey();


// =====================================================
// CSV READER HELPER
// Handles commas and escaped quotation marks.
// =====================================================

static List<Dictionary<string, string>> ReadCsv(string path)
{
    var lines = File.ReadAllLines(path);

    if (lines.Length < 2)
        throw new InvalidDataException("CSV contains no data rows.");

    var headers = ParseCsvLine(lines[0]);

    var results = new List<Dictionary<string, string>>();

    for (int i = 1; i < lines.Length; i++)
    {
        if (string.IsNullOrWhiteSpace(lines[i]))
            continue;

        var values = ParseCsvLine(lines[i]);

        if (values.Count != headers.Count)
        {
            throw new InvalidDataException(
                $"CSV line {i + 1}: Expected {headers.Count} fields, found {values.Count}.");
        }

        var record = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        for (int j = 0; j < headers.Count; j++)
            record[headers[j]] = values[j];

        results.Add(record);
    }

    return results;
}


// =====================================================
// CSV LINE PARSER
// =====================================================

static List<string> ParseCsvLine(string line)
{
    var values = new List<string>();
    var current = new StringBuilder();

    bool insideQuotes = false;

    for (int i = 0; i < line.Length; i++)
    {
        char c = line[i];

        if (c == '"')
        {
            if (insideQuotes &&
                i + 1 < line.Length &&
                line[i + 1] == '"')
            {
                current.Append('"');
                i++;
            }
            else
            {
                insideQuotes = !insideQuotes;
            }
        }
        else if (c == ',' && !insideQuotes)
        {
            values.Add(current.ToString());
            current.Clear();
        }
        else
        {
            current.Append(c);
        }
    }

    if (insideQuotes)
        throw new InvalidDataException("Unclosed quotation mark in CSV.");

    values.Add(current.ToString());

    return values;
}
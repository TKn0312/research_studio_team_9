using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

using SpecSynthAI.Models;
using SpecSynthAI.Services;
using SpecSynthAI.UnifiedData.Models;
using SpecSynthAI.UnifiedData.Services;

using SpecSynth.Catalogue;
using SpecSynth.Catalogue.Contracts;

// Explicit alias avoids collision with the legacy type.
using UnifiedRecord =
    SpecSynthAI.UnifiedData.Models.UnifiedProductRecord;

namespace SpecSynthValidationTest
{
    internal class Program
    {
        private static int passed = 0;
        private static int failed = 0;

        private const string JsonPath =
            @"D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI\04_Product_Dataset\02_Datasets\Development\specsynth_products_seed_v1.0.0.json";

        private const string DatabasePath =
            @"D:\02_LEARNING\02_Masters_IAAC_AI_Architecture\10-Term_01\03-Research Studio\SpecSynth_AI\02_RevitPlugin\SpecSynthAI\SpecSynthAI\Data\Catalogue\SpecSynth_Production_Catalogue_v3.0.1_CONSOLIDATED.sqlite";

        static void Main(string[] args)
        {
            Console.WriteLine("==============================================");
            Console.WriteLine("       SPECSYNTH VALIDATION TEST SUITE");
            Console.WriteLine("==============================================");

            Console.WriteLine($"JSON: {JsonPath}");
            Console.WriteLine($"SQLite: {DatabasePath}");

            RunJsonTests();
            RunSqliteTests();

            Console.WriteLine();
            Console.WriteLine("==============================================");
            Console.WriteLine("             FINAL TEST SUMMARY");
            Console.WriteLine("==============================================");

            Console.WriteLine($"PASSED: {passed}");
            Console.WriteLine($"FAILED: {failed}");
            Console.WriteLine($"TOTAL:  {passed + failed}");

            Console.WriteLine();

            Console.WriteLine(
                failed == 0
                    ? "RESULT: ALL TESTS PASSED"
                    : "RESULT: SOME TESTS FAILED");

            Console.WriteLine();
            Console.WriteLine("Press ENTER to exit.");
            Console.ReadLine();
        }

        // =====================================================
        // TEST RESULT HELPERS
        // =====================================================

        private static void Pass(string name, string detail = "")
        {
            passed++;
            Console.WriteLine($"[PASS] {name}");

            if (!string.IsNullOrWhiteSpace(detail))
                Console.WriteLine($"       {detail}");
        }

        private static void Fail(string name, string detail)
        {
            failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {detail}");
        }

        private static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("----------------------------------------------");
            Console.WriteLine(title);
            Console.WriteLine("----------------------------------------------");
        }

        // =====================================================
        // EXISTING JSON TESTS — PRESERVED
        // =====================================================

        private static void RunJsonTests()
        {
            Section("JSON CATALOGUE TESTS");

            if (!File.Exists(JsonPath))
            {
                Fail("JSON file exists", JsonPath);
                return;
            }

            Pass("JSON file exists");

            try
            {
                // TEST 1: LEGACY PRODUCT VALIDATION

                Console.WriteLine();
                Console.WriteLine("TEST 1 - LEGACY PRODUCT VALIDATION");

                ProductCatalog catalog =
                    ProductCatalog.Load(JsonPath);

                var validator =
                    new ProductValidationService();

                CatalogueValidationResult result =
                    validator.ValidateCatalog(catalog);

                Console.WriteLine(
                    $"Dataset: {catalog.Metadata?.DatasetName ?? "Unknown"}");

                Console.WriteLine(
                    $"Version: {catalog.Metadata?.DatasetVersion ?? "Unknown"}");

                Console.WriteLine($"Total Products: {result.TotalProducts}");
                Console.WriteLine($"Ready: {result.ReadyProducts}");
                Console.WriteLine($"Incomplete: {result.IncompleteProducts}");
                Console.WriteLine($"Invalid: {result.InvalidProducts}");

                Pass("Legacy product validation completed");

                foreach (ProductValidationResult product
                    in result.ProductResults)
                {
                    Console.WriteLine();
                    Console.WriteLine($"Product: {product.ProductName}");
                    Console.WriteLine($"Status: {product.Status}");

                    foreach (string warning in product.Warnings)
                        Console.WriteLine($"WARNING: {warning}");

                    foreach (string error in product.Errors)
                        Console.WriteLine($"ERROR: {error}");
                }

                // TEST 2: UNIFIED DATASET LOADER

                Console.WriteLine();
                Console.WriteLine("TEST 2 - UNIFIED DATASET LOADER");

                UnifiedProductDataset dataset =
                    UnifiedProductDatasetLoader.Load(JsonPath);

                Console.WriteLine($"Dataset: {dataset.DatasetName}");
                Console.WriteLine($"Version: {dataset.DatasetVersion}");
                Console.WriteLine($"Total Records: {dataset.Products.Count}");

                Pass(
                    "Unified dataset loaded",
                    $"Records: {dataset.Products.Count}");

                // TEST 3: PRODUCT COMPLETENESS

                Console.WriteLine();
                Console.WriteLine("TEST 3 - PRODUCT COMPLETENESS");

                foreach (UnifiedRecord record in dataset.Products)
                {
                    ProductAssessment assessment =
                        ProductCompletenessEvaluator.Evaluate(record);

                    Console.WriteLine();
                    Console.WriteLine($"Product: {record.ProductName}");
                    Console.WriteLine($"Record Type: {assessment.RecordType}");
                    Console.WriteLine(
                        $"Identity Complete: {assessment.IdentityComplete}");

                    Console.WriteLine(
                        $"Technical Complete: {assessment.TechnicalComplete}");

                    Console.WriteLine(
                        $"Revit Eligible: {assessment.IsRevitImportEligible}");
                }

                Pass(
                    "Product completeness assessment completed",
                    $"Assessed {dataset.Products.Count} records");

                // TEST 4: PRODUCT FAMILY -> SELECTED VARIANT

                Console.WriteLine();
                Console.WriteLine("TEST 4 - PRODUCT VARIANT RESOLUTION");

                const string familyId =
                    "KNAUF_SMART_WALL_FKD_S_THERMAL";

                const string selectedVariantId =
                    "KNAUF_SMART_WALL_FKD_S_THERMAL_100MM";

                UnifiedRecord? family =
                    dataset.Products.FirstOrDefault(
                        p => string.Equals(
                            p.ProductId,
                            familyId,
                            StringComparison.OrdinalIgnoreCase));

                if (family == null)
                {
                    Fail(
                        "Product family resolution",
                        $"Family '{familyId}' was not found.");
                }
                else
                {
                    UnifiedRecord variant =
                        ProductVariantResolver.ResolveVariant(
                            family,
                            selectedVariantId);

                    ProductAssessment variantAssessment =
                        ProductCompletenessEvaluator.Evaluate(variant);

                    Console.WriteLine($"Family: {family.ProductName}");
                    Console.WriteLine($"Variant: {variant.ProductName}");
                    Console.WriteLine($"Variant ID: {variant.ProductId}");

                    Console.WriteLine(
                        $"Technical Complete: {variantAssessment.TechnicalComplete}");

                    Console.WriteLine(
                        $"Revit Eligible: {variantAssessment.IsRevitImportEligible}");

                    ProductAssessment originalFamilyAssessment =
                        ProductCompletenessEvaluator.Evaluate(family);

                    bool familyUnchanged =
                        family.RecordType == UnifiedRecordType.ProductFamily &&
                        !originalFamilyAssessment.TechnicalComplete;

                    Console.WriteLine(
                        $"Original family unchanged: {familyUnchanged}");

                    if (familyUnchanged)
                        Pass("Product family remains unchanged");
                    else
                        Fail(
                            "Product family remains unchanged",
                            "The original family state changed.");
                }
            }
            catch (Exception ex)
            {
                Fail("JSON catalogue tests", ex.ToString());
            }
        }

        // =====================================================
        // SQLITE TESTS
        // =====================================================

        private static void RunSqliteTests()
        {
            Section("SQLITE PRODUCTION CATALOGUE TESTS");

            // TEST 5: DATABASE FILE EXISTS

            if (!File.Exists(DatabasePath))
            {
                Fail("SQLite database exists", DatabasePath);
                return;
            }

            Pass("SQLite database file exists");

            try
            {
                // TEST 6: OPEN REPOSITORY

                using var repository =
                    new SqliteCatalogueRepository(DatabasePath);

                Pass("SQLite repository opened read-only");

                // TEST 7: CATALOGUE METADATA

                CatalogueInfo info =
                    repository.GetCatalogueInfo();

                Console.WriteLine();
                Console.WriteLine($"Schema Version: {info.SchemaVersion}");
                Console.WriteLine($"Dataset Version: {info.DatasetVersion}");
                Console.WriteLine($"Build Timestamp: {info.BuildTimestamp}");

                Pass(
                    "Catalogue metadata retrieved",
                    $"Schema {info.SchemaVersion}, dataset {info.DatasetVersion}");

                // TEST 8: SCHEMA VERSION

                if (info.SchemaVersion.StartsWith(
                    "3.",
                    StringComparison.Ordinal))
                {
                    Pass("Supported schema version");
                }
                else
                {
                    Fail(
                        "Supported schema version",
                        $"Unexpected schema: {info.SchemaVersion}");
                }

                // TEST 9: PRODUCT SEARCH

                IReadOnlyList<ProductSummary> products =
                    repository.SearchProducts(
                        new ProductSearchQuery
                        {
                            Limit = 10
                        });

                Console.WriteLine();
                Console.WriteLine($"Products returned: {products.Count}");

                foreach (ProductSummary product in products)
                {
                    Console.WriteLine(
                        $"{product.ProductId} | {product.ProductName}");
                }

                if (products.Count > 0)
                    Pass("Product search", $"{products.Count} records returned");
                else
                    Fail("Product search", "No products returned.");

                // TEST 10: PRODUCT RETRIEVAL

                ProductSummary? firstProduct =
                    products.FirstOrDefault();

                ProductRecord? productRecord = null;

                if (firstProduct?.ProductId != null)
                {
                    productRecord =
                        repository.GetProduct(firstProduct.ProductId);
                }

                if (productRecord != null)
                    Pass(
                        "Product retrieval",
                        productRecord.ProductName);
                else
                    Fail(
                        "Product retrieval",
                        "Could not retrieve the first product.");

                // TEST 11: VARIANT RETRIEVAL

                ProductVariantRecord? firstVariant = null;

                if (productRecord != null)
                {
                    var variants =
                        repository.GetVariants(productRecord.ProductId);

                    Console.WriteLine(
                        $"Variants for selected product: {variants.Count}");

                    firstVariant = variants.FirstOrDefault();

                    if (firstVariant != null)
                    {
                        Pass(
                            "Variant retrieval",
                            firstVariant.VariantId);
                    }
                    else
                    {
                        Fail(
                            "Variant retrieval",
                            "No variants found for selected product.");
                    }
                }
                else
                {
                    Fail(
                        "Variant retrieval",
                        "Cannot test variants without a product.");
                }

                // TEST 12: THERMAL CONDUCTIVITY

                if (firstVariant != null)
                {
                    ThermalConductivityValue? thermal =
                        repository.GetThermalConductivity(
                            firstVariant.VariantId);

                    if (thermal != null)
                    {
                        Console.WriteLine(
                            $"Variant: {thermal.VariantId}");

                        Console.WriteLine(
                            $"Lambda: {thermal.LambdaWMK} W/mK");

                        Console.WriteLine(
                            $"Verification: {thermal.VerificationStatus}");

                        Pass("Thermal conductivity retrieval");
                    }
                    else
                    {
                        Console.WriteLine(
                            "No current thermal conductivity record for this variant.");

                        Pass(
                            "Thermal conductivity query executed",
                            "No applicable current value for selected variant.");
                    }
                }

                // TEST 13: DATABASE INTEGRITY

                RunIntegrityCheck(DatabasePath);

                // TEST 14: FOREIGN KEY CHECK

                RunForeignKeyCheck(DatabasePath);

                // TEST 15: REQUIRED SCHEMA OBJECTS

                RunSchemaObjectCheck(DatabasePath);
            }
            catch (Exception ex)
            {
                Fail("SQLite repository tests", ex.ToString());
            }
        }

        // =====================================================
        // SQLITE INTEGRITY CHECK
        // =====================================================

        private static void RunIntegrityCheck(string path)
        {
            try
            {
                var rows = ReadOnlySqliteDiagnostics.Query(
                    path,
                    "PRAGMA integrity_check;");

                string result =
                    rows.FirstOrDefault() ?? "No result returned";

                if (string.Equals(
                    result,
                    "ok",
                    StringComparison.OrdinalIgnoreCase))
                {
                    Pass("SQLite integrity check", result);
                }
                else
                {
                    Fail("SQLite integrity check", result);
                }
            }
            catch (Exception ex)
            {
                Fail("SQLite integrity check", ex.Message);
            }
        }

        // =====================================================
        // FOREIGN KEY CHECK
        // =====================================================

        private static void RunForeignKeyCheck(string path)
        {
            try
            {
                var rows = ReadOnlySqliteDiagnostics.Query(
                    path,
                    "PRAGMA foreign_key_check;");

                if (rows.Count == 0)
                {
                    Pass("Foreign-key check", "Zero violations");
                }
                else
                {
                    Fail(
                        "Foreign-key check",
                        $"{rows.Count} violation(s) detected.");

                    foreach (string row in rows.Take(20))
                        Console.WriteLine(row);
                }
            }
            catch (Exception ex)
            {
                Fail("Foreign-key check", ex.Message);
            }
        }

        // =====================================================
        // REQUIRED TABLES AND VIEWS
        // =====================================================

        private static void RunSchemaObjectCheck(string path)
        {
            string[] requiredObjects =
            {
                "schema_info",
                "products",
                "manufacturers",
                "product_variants",
                "technical_properties",
                "property_source_links",
                "sources",
                "environmental_properties",
                "certifications",
                "ml_eligibility",
                "ai_predictions",
                "assemblies",
                "assembly_layers",
                "assembly_performance",
                "v_product_catalogue",
                "v_thermal_conductivity",
                "v_evidence",
                "v_product_verification",
                "v_value_with_origin"
            };

            try
            {
                var rows = ReadOnlySqliteDiagnostics.Query(
                    path,
                    "SELECT name FROM sqlite_master " +
                    "WHERE type IN ('table','view');");

                var available = new HashSet<string>(
                    rows,
                    StringComparer.OrdinalIgnoreCase);

                var missing = requiredObjects
                    .Where(name => !available.Contains(name))
                    .ToList();

                if (missing.Count == 0)
                {
                    Pass(
                        "Required tables and views",
                        $"{requiredObjects.Length} objects found");
                }
                else
                {
                    Fail(
                        "Required tables and views",
                        "Missing: " + string.Join(", ", missing));
                }
            }
            catch (Exception ex)
            {
                Fail("Required tables and views", ex.Message);
            }
        }
    }

    // =========================================================
    // SEPARATE READ-ONLY SQLITE DIAGNOSTIC CONNECTION
    // =========================================================

    internal static class ReadOnlySqliteDiagnostics
    {
        private const string Library = "winsqlite3";

        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_DONE = 101;

        private const int SQLITE_OPEN_READONLY = 0x00000001;
        private const int SQLITE_OPEN_FULLMUTEX = 0x00010000;

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_open_v2(
            byte[] filename,
            out IntPtr database,
            int flags,
            IntPtr vfs);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_close_v2(
            IntPtr database);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_prepare_v2(
            IntPtr database,
            byte[] sql,
            int byteCount,
            out IntPtr statement,
            IntPtr tail);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_step(
            IntPtr statement);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern int sqlite3_finalize(
            IntPtr statement);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_column_text(
            IntPtr statement,
            int column);

        [DllImport(
            Library,
            CallingConvention = CallingConvention.StdCall)]
        private static extern IntPtr sqlite3_errmsg(
            IntPtr database);

        public static List<string> Query(
            string databasePath,
            string sql)
        {
            IntPtr database = IntPtr.Zero;
            IntPtr statement = IntPtr.Zero;

            try
            {
                byte[] filename =
                    Encoding.UTF8.GetBytes(
                        Path.GetFullPath(databasePath) + "\0");

                int rc = sqlite3_open_v2(
                    filename,
                    out database,
                    SQLITE_OPEN_READONLY | SQLITE_OPEN_FULLMUTEX,
                    IntPtr.Zero);

                if (rc != SQLITE_OK)
                {
                    throw new InvalidOperationException(
                        "SQLite open failed: " + GetError(database));
                }

                byte[] sqlBytes =
                    Encoding.UTF8.GetBytes(sql + "\0");

                rc = sqlite3_prepare_v2(
                    database,
                    sqlBytes,
                    -1,
                    out statement,
                    IntPtr.Zero);

                if (rc != SQLITE_OK)
                {
                    throw new InvalidOperationException(
                        "SQLite prepare failed: " + GetError(database));
                }

                var results = new List<string>();

                while (true)
                {
                    rc = sqlite3_step(statement);

                    if (rc == SQLITE_DONE)
                        break;

                    if (rc != SQLITE_ROW)
                    {
                        throw new InvalidOperationException(
                            "SQLite query failed: " + GetError(database));
                    }

                    IntPtr value =
                        sqlite3_column_text(statement, 0);

                    results.Add(
                        value == IntPtr.Zero
                            ? ""
                            : Marshal.PtrToStringUTF8(value) ?? "");
                }

                return results;
            }
            finally
            {
                if (statement != IntPtr.Zero)
                    sqlite3_finalize(statement);

                if (database != IntPtr.Zero)
                    sqlite3_close_v2(database);
            }
        }

        private static string GetError(IntPtr database)
        {
            if (database == IntPtr.Zero)
                return "Unknown SQLite error.";

            return Marshal.PtrToStringUTF8(
                sqlite3_errmsg(database))
                ?? "Unknown SQLite error.";
        }
    }
}
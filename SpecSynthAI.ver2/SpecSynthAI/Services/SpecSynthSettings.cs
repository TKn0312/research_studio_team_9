using System;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Machine-specific paths, read from specsynth_settings.json next to SpecSynthAI.dll.
    /// Replaces paths that were previously hardcoded to one team member's computer.
    /// Empty values mean "not configured"; features that need them explain how to fix it.
    /// </summary>
    public sealed class SpecSynthSettings
    {
        public const string FileName = "specsynth_settings.json";

        /// <summary>Root folder of the SpecSynth research workspace
        /// (contains 05_Research_Experiments\04_Integration).</summary>
        public string ResearchProjectRoot { get; set; } = "";

        /// <summary>Full path to python.exe used by the optimisation engine.</summary>
        public string PythonExecutable { get; set; } = "";

        /// <summary>Product dataset the Material Library opens by default
        /// (e.g. Production Catalogue v3.0 02_Catalogue_Data\products.json).</summary>
        public string ProductDatasetPath { get; set; } = "";

        /// <summary>Folder of the shared CTE dataset (data\CTE_Dataset\data). Optional: found next to the ver2 folder when empty.</summary>
        public string CteDatasetPath { get; set; } = "";

        public static string FilePath =>
            Path.Combine(
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
                FileName);

        private static SpecSynthSettings? _current;

        public static SpecSynthSettings Current => _current ??= Load();

        public static SpecSynthSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var settings = JsonSerializer.Deserialize<SpecSynthSettings>(
                        File.ReadAllText(FilePath),
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true,
                            ReadCommentHandling = JsonCommentHandling.Skip,
                            AllowTrailingCommas = true
                        });

                    if (settings != null)
                        return settings;
                }
            }
            catch (Exception)
            {
                // Invalid settings file: fall back to "not configured".
            }

            return new SpecSynthSettings();
        }

        public static string NotConfiguredMessage(string settingName) =>
            $"'{settingName}' is not set for this computer.\n\n" +
            $"Open {FilePath}\nand fill in '{settingName}', then run the command again.";
    }
}

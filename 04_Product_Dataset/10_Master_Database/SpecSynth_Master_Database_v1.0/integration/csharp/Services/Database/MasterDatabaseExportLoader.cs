using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SpecSynthAI.AssemblyOptimisation.Models;
using SpecSynthAI.AssemblyOptimisation.Services;

namespace SpecSynthAI.Services.Database;

/// <summary>
/// Additive bridge from the SQLite master database to the existing JSON
/// ProductDatabaseReader contract. Existing loaders and callers are unchanged.
/// </summary>
public sealed class MasterDatabaseExportLoader
{
    private readonly ProductDatabaseReader _jsonReader;

    public MasterDatabaseExportLoader()
        : this(new ProductDatabaseReader())
    {
    }

    public MasterDatabaseExportLoader(ProductDatabaseReader jsonReader)
    {
        _jsonReader = jsonReader ?? throw new ArgumentNullException(nameof(jsonReader));
    }

    public async Task<ProductDatabase> LoadAsync(
        string pythonExecutable,
        string exporterScriptPath,
        string sqliteDatabasePath,
        string exportDirectory,
        CancellationToken cancellationToken = default)
    {
        ValidateFile(pythonExecutable, nameof(pythonExecutable));
        ValidateFile(exporterScriptPath, nameof(exporterScriptPath));
        ValidateFile(sqliteDatabasePath, nameof(sqliteDatabasePath));

        if (string.IsNullOrWhiteSpace(exportDirectory))
            throw new ArgumentException("Export directory is required.", nameof(exportDirectory));

        Directory.CreateDirectory(exportDirectory);

        var startInfo = new ProcessStartInfo
        {
            FileName = pythonExecutable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exporterScriptPath)!
        };

        startInfo.ArgumentList.Add(exporterScriptPath);
        startInfo.ArgumentList.Add("--db");
        startInfo.ArgumentList.Add(sqliteDatabasePath);
        startInfo.ArgumentList.Add("--out");
        startInfo.ArgumentList.Add(exportDirectory);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Could not start the dataset export process.");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to start Python dataset exporter: {ex.Message}", ex);
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { /* Preserve the cancellation exception. */ }

            throw;
        }

        string stdout = await stdoutTask.ConfigureAwait(false);
        string stderr = await stderrTask.ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Master database export failed (exit {process.ExitCode}).{Environment.NewLine}" +
                $"STDOUT:{Environment.NewLine}{stdout}{Environment.NewLine}" +
                $"STDERR:{Environment.NewLine}{stderr}");
        }

        string products = Path.Combine(exportDirectory, "products.json");
        string variants = Path.Combine(exportDirectory, "variants.json");
        string sources = Path.Combine(exportDirectory, "sources.json");

        ValidateFile(products, "products export");
        ValidateFile(variants, "variants export");
        ValidateFile(sources, "sources export");

        // Existing loader remains the single JSON contract validator and joiner.
        ProductDatabase database = _jsonReader.Load(products, variants, sources);

        if (database.Products.Count == 0)
            throw new InvalidDataException("Master database export contains no products.");

        return database;
    }

    private static void ValidateFile(string path, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException($"{parameterName} path is required.", parameterName);

        if (!File.Exists(path))
            throw new FileNotFoundException($"{parameterName} was not found.", path);
    }
}

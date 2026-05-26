using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;
using SeismicEEGAnalyzer.Models;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Runs EEG inference via local Python scripts (braindecode / PierreGtch checkpoints).
/// Use when Hugging Face serverless hf-inference does not host the configured model ids.
/// </summary>
public sealed class LocalPythonInferenceService : IEEGInferenceService
{
    private readonly LocalInferenceOptions _options;
    private readonly ModelsOptions _modelsOptions;
    private readonly OutputOptions _outputOptions;
    private readonly ILogger<LocalPythonInferenceService> _logger;

    public LocalPythonInferenceService(
        IOptions<LocalInferenceOptions> options,
        IOptions<ModelsOptions> modelsOptions,
        IOptions<OutputOptions> outputOptions,
        ILogger<LocalPythonInferenceService> logger)
    {
        _options = options.Value;
        _modelsOptions = modelsOptions.Value;
        _outputOptions = outputOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ModelResult> RunInferenceAsync(
        string modelKey,
        float[][] channelData,
        CancellationToken cancellationToken = default)
    {
        var definition = _modelsOptions.GetByKey(modelKey);
        var architectureNotes =
            $"{definition.Architecture} — {definition.Role} (local Python inference)";

        var pythonExe = ResolvePythonExecutable();
        var scriptPath = ResolveScriptPath();
        var workingDir = ResolveWorkingDirectory(scriptPath);

        if (!File.Exists(pythonExe))
        {
            return Failed(
                modelKey,
                definition,
                architectureNotes,
                0,
                string.Empty,
                $"Python not found at '{pythonExe}'. Set Inference:PythonExecutable or run setup in local-eeg-inference.");
        }

        if (!File.Exists(scriptPath))
        {
            return Failed(
                modelKey,
                definition,
                architectureNotes,
                0,
                string.Empty,
                $"Inference script not found at '{scriptPath}'.");
        }

        Directory.CreateDirectory(ResolveOutputDirectory());
        var inputPath = Path.Combine(
            ResolveOutputDirectory(),
            $"local_input_{modelKey}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");

        var payload = JsonSerializer.Serialize(new { inputs = channelData });
        await File.WriteAllTextAsync(inputPath, payload, cancellationToken).ConfigureAwait(false);

        var labelsJson = JsonSerializer.Serialize(definition.ClassLabels ?? Array.Empty<string>());

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments =
                    $"\"{scriptPath}\" --model {modelKey} --input \"{inputPath}\" " +
                    $"--labels {EscapeArg(labelsJson)}",
                WorkingDirectory = workingDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var process = new Process { StartInfo = psi };
            process.Start();

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best effort.
                }

                return Failed(
                    modelKey,
                    definition,
                    architectureNotes,
                    stopwatch.ElapsedMilliseconds,
                    string.Empty,
                    $"{definition.DisplayName}: Local inference timed out after {_options.TimeoutSeconds}s.");
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            stopwatch.Stop();

            if (process.ExitCode != 0)
            {
                var err = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                return Failed(
                    modelKey,
                    definition,
                    architectureNotes,
                    stopwatch.ElapsedMilliseconds,
                    stdout,
                    $"{definition.DisplayName}: Local Python failed (exit {process.ExitCode}): {Trim(err, 500)}");
            }

            var rawJson = ExtractJson(stdout);
            return ParseLocalResult(
                modelKey,
                definition,
                architectureNotes,
                rawJson,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Local inference failed for {ModelKey}", modelKey);
            return Failed(
                modelKey,
                definition,
                architectureNotes,
                stopwatch.ElapsedMilliseconds,
                string.Empty,
                $"{definition.DisplayName}: {ex.Message}");
        }
    }

    private static ModelResult ParseLocalResult(
        string modelKey,
        ModelDefinition definition,
        string architectureNotes,
        string rawJson,
        long latencyMs)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var success = root.TryGetProperty("success", out var successProp) &&
                          successProp.GetBoolean();

            var localCheckpoint = root.TryGetProperty("local_checkpoint", out var ckptProp)
                ? ckptProp.GetString() ?? definition.LocalCheckpoint
                : definition.LocalCheckpoint;

            if (!success)
            {
                var err = root.TryGetProperty("error", out var errProp)
                    ? errProp.GetString() ?? "Local inference failed"
                    : "Local inference failed";
                return Failed(
                    modelKey,
                    definition,
                    architectureNotes,
                    latencyMs,
                    rawJson,
                    $"{definition.DisplayName}: {err}",
                    localCheckpoint);
            }

            var label = root.TryGetProperty("label", out var labelProp)
                ? labelProp.GetString()
                : "unknown";
            double? confidence = root.TryGetProperty("confidence", out var confProp)
                ? confProp.GetDouble()
                : null;

            if (root.TryGetProperty("latency_ms", out var latProp) &&
                latProp.TryGetInt64(out var scriptLatency))
            {
                latencyMs = scriptLatency;
            }

            var status = root.TryGetProperty("status", out var statusProp)
                ? statusProp.GetString() ?? "Success"
                : "Success";

            var classProbs = ParseClassProbabilities(root);

            return new ModelResult(
                ModelKey: modelKey,
                ModelId: definition.Id,
                DisplayName: definition.DisplayName,
                Success: true,
                PredictedLabel: label,
                Confidence: confidence,
                LatencyMs: latencyMs,
                RawJson: rawJson,
                ErrorMessage: null,
                ArchitectureNotes: architectureNotes,
                AllClassProbabilities: classProbs,
                ModelStatus: status,
                LocalCheckpoint: localCheckpoint);
        }
        catch (JsonException)
        {
            return Failed(
                modelKey,
                definition,
                architectureNotes,
                latencyMs,
                rawJson,
                $"{definition.DisplayName}: Could not parse local Python JSON output.",
                definition.LocalCheckpoint);
        }
    }

    private static IReadOnlyDictionary<string, double>? ParseClassProbabilities(JsonElement root)
    {
        if (!root.TryGetProperty("all_class_probs", out var probsProp) ||
            probsProp.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var dict = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var item in probsProp.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!item.TryGetProperty("class", out var classProp)) continue;
            if (!item.TryGetProperty("p", out var pProp)) continue;
            var className = classProp.GetString();
            if (string.IsNullOrEmpty(className)) continue;
            if (pProp.ValueKind == JsonValueKind.Number)
            {
                dict[className] = pProp.GetDouble();
            }
        }

        return dict.Count == 0 ? null : dict;
    }

    private static string EscapeArg(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    private static string ExtractJson(string stdout)
    {
        var trimmed = stdout.Trim();
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return trimmed[start..(end + 1)];
        }

        return trimmed;
    }

    private string ResolvePythonExecutable()
    {
        if (!string.IsNullOrWhiteSpace(_options.PythonExecutable))
        {
            return Path.GetFullPath(_options.PythonExecutable);
        }

        var repoRoot = FindRepositoryRoot();
        var venvPython = OperatingSystem.IsWindows()
            ? Path.Combine(repoRoot, "local-eeg-inference", ".venv", "Scripts", "python.exe")
            : Path.Combine(repoRoot, "local-eeg-inference", ".venv", "bin", "python");

        if (File.Exists(venvPython))
        {
            return venvPython;
        }

        return "python";
    }

    private string ResolveScriptPath()
    {
        if (!string.IsNullOrWhiteSpace(_options.ScriptPath))
        {
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, _options.ScriptPath));
        }

        return Path.Combine(FindRepositoryRoot(), "local-eeg-inference", "run_inference.py");
    }

    private static string ResolveWorkingDirectory(string scriptPath) =>
        Path.GetDirectoryName(scriptPath) ?? AppContext.BaseDirectory;

    private string ResolveOutputDirectory()
    {
        var dir = _outputOptions.Directory;
        return Path.IsPathRooted(dir)
            ? dir
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, dir));
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "local-eeg-inference")))
            {
                return dir.FullName;
            }

            if (Directory.Exists(Path.Combine(dir.FullName, "SeismicEEGAnalyzer")) &&
                Directory.Exists(Path.Combine(dir.FullName, "local-eeg-inference")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return AppContext.BaseDirectory;
    }

    private static ModelResult Failed(
        string modelKey,
        ModelDefinition definition,
        string architectureNotes,
        long latencyMs,
        string rawJson,
        string error,
        string? localCheckpoint = null) =>
        new(
            ModelKey: modelKey,
            ModelId: definition.Id,
            DisplayName: definition.DisplayName,
            Success: false,
            PredictedLabel: null,
            Confidence: null,
            LatencyMs: latencyMs,
            RawJson: rawJson,
            ErrorMessage: error,
            ArchitectureNotes: architectureNotes,
            AllClassProbabilities: null,
            ModelStatus: "Failed",
            LocalCheckpoint: localCheckpoint ?? definition.LocalCheckpoint);

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];
}

using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SeismicEEGAnalyzer.Configuration;

namespace SeismicEEGAnalyzer.Services;

/// <summary>
/// Probes the local Python venv once at startup for version metadata used in the PDF appendix.
/// </summary>
public sealed class PythonEnvironmentProbe
{
    private readonly Lazy<PythonEnvironmentInfo> _info;

    public PythonEnvironmentProbe(IOptions<InferenceOptions> inferenceOptions)
    {
        _info = new Lazy<PythonEnvironmentInfo>(() => Probe(inferenceOptions.Value));
    }

    public PythonEnvironmentInfo GetInfo() => _info.Value;

    private static PythonEnvironmentInfo Probe(InferenceOptions options)
    {
        var pythonExe = ResolvePythonExecutable(options);
        var pythonVersion = RunCommand(pythonExe, "--version");
        var braindecodeVersion = RunCommand(pythonExe, "-m pip show braindecode");
        var scipyVersion = RunCommand(pythonExe, "-m pip show scipy");

        return new PythonEnvironmentInfo(
            PythonExecutable: pythonExe,
            PythonVersion: ExtractVersionLine(pythonVersion) ?? pythonVersion.Trim(),
            BraindecodeVersion: ExtractPipVersion(braindecodeVersion) ?? "unknown",
            ScipyVersion: ExtractPipVersion(scipyVersion) ?? "unknown");
    }

    private static string ResolvePythonExecutable(InferenceOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PythonExecutable))
        {
            return Path.GetFullPath(options.PythonExecutable);
        }

        var repoRoot = FindRepositoryRoot();
        var venvPython = OperatingSystem.IsWindows()
            ? Path.Combine(repoRoot, "local-eeg-inference", ".venv", "Scripts", "python.exe")
            : Path.Combine(repoRoot, "local-eeg-inference", ".venv", "bin", "python");

        return File.Exists(venvPython) ? venvPython : "python";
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

            dir = dir.Parent;
        }

        return AppContext.BaseDirectory;
    }

    private static string RunCommand(string executable, string arguments)
    {
        try
        {
            if (!File.Exists(executable) && !OperatingSystem.IsWindows())
            {
                return string.Empty;
            }

            var psi = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                return string.Empty;
            }

            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(TimeSpan.FromSeconds(15));

            var output = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
            return output.Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? ExtractVersionLine(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        return line;
    }

    private static string? ExtractPipVersion(string pipShowOutput)
    {
        if (string.IsNullOrWhiteSpace(pipShowOutput))
        {
            return null;
        }

        var match = Regex.Match(pipShowOutput, @"^Version:\s*(.+)$", RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }
}

/// <summary>Cached Python / braindecode environment metadata.</summary>
public sealed record PythonEnvironmentInfo(
    string PythonExecutable,
    string PythonVersion,
    string BraindecodeVersion,
    string ScipyVersion);

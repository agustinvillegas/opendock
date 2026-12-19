using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;

namespace OpenDock.Host.Actions;

public sealed class SystemLockAction : IActionExecutor
{
    public string Type => "system.lock";

    public bool TryValidateParameters(JsonElement? parameters, out string? error)
    {
        error = null;
        return true;
    }

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var ok = LockWorkStation();
        return Task.FromResult(ok
            ? ActionOutcome.Success()
            : ActionOutcome.Failure($"LockWorkStation failed ({Marshal.GetLastWin32Error()})"));
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();
}

public sealed class VolumeSetAction : IActionExecutor
{
    public string Type => "volume.set";

    public bool TryValidateParameters(JsonElement? parameters, out string? error)
    {
        return TryGetValue(parameters, out _, out error);
    }

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (!TryGetValue(parameters, out var value, out var error))
        {
            return Task.FromResult(ActionOutcome.Failure(error!));
        }

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.MasterVolumeLevelScalar = value / 100f;
            return Task.FromResult(ActionOutcome.Success($"Volume set to {value}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ActionOutcome.Failure($"Audio device unavailable: {ex.Message}"));
        }
    }

    private static bool TryGetValue(JsonElement? parameters, out int value, out string? error)
    {
        value = 0;
        error = null;
        if (parameters is not { ValueKind: JsonValueKind.Object } obj
            || !obj.TryGetProperty("value", out var valueElement)
            || valueElement.ValueKind != JsonValueKind.Number
            || !valueElement.TryGetInt32(out value))
        {
            error = "Parameter 'value' (integer 0..100) is required";
            return false;
        }

        if (value < 0 || value > 100)
        {
            error = "Parameter 'value' must be between 0 and 100";
            return false;
        }

        return true;
    }
}

public sealed class ApplicationLaunchAction : IActionExecutor
{
    public string Type => "application.launch";

    public bool TryValidateParameters(JsonElement? parameters, out string? error)
    {
        return TryParse(parameters, out _, out _, out error);
    }

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (!TryParse(parameters, out var rawPath, out var args, out var error))
        {
            return Task.FromResult(ActionOutcome.Failure(error!));
        }

        var path = Environment.ExpandEnvironmentVariables(rawPath!);
        if (!File.Exists(path))
        {
            return Task.FromResult(ActionOutcome.Failure($"File not found: {path}"));
        }

        try
        {
            var info = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = args.Length == 0,
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty
            };
            foreach (var arg in args)
            {
                info.ArgumentList.Add(arg);
            }

            Process.Start(info);
            return Task.FromResult(ActionOutcome.Success());
        }
        catch (Exception ex)
        {
            return Task.FromResult(ActionOutcome.Failure(ex.Message));
        }
    }

    private static bool TryParse(JsonElement? parameters, out string? path, out string[] args, out string? error)
    {
        path = null;
        args = [];
        error = null;
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            error = "Parameters object is required";
            return false;
        }

        path = ActionJson.GetString(obj, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Parameter 'path' is required";
            return false;
        }

        return ActionJson.TryGetStringArray(obj, "args", out args, out error);
    }
}

public sealed class FolderOpenAction : IActionExecutor
{
    public string Type => "folder.open";

    public bool TryValidateParameters(JsonElement? parameters, out string? error)
    {
        error = null;
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            error = "Parameters object is required";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ActionJson.GetString(obj, "path")))
        {
            error = "Parameter 'path' is required";
            return false;
        }

        return true;
    }

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            return Task.FromResult(ActionOutcome.Failure("Parameters object is required"));
        }

        var rawPath = ActionJson.GetString(obj, "path");
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return Task.FromResult(ActionOutcome.Failure("Parameter 'path' is required"));
        }

        var path = Environment.ExpandEnvironmentVariables(rawPath);
        if (!Directory.Exists(path))
        {
            return Task.FromResult(ActionOutcome.Failure($"Directory not found: {path}"));
        }

        try
        {
            var info = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = false };
            info.ArgumentList.Add(path);
            Process.Start(info);
            return Task.FromResult(ActionOutcome.Success());
        }
        catch (Exception ex)
        {
            return Task.FromResult(ActionOutcome.Failure(ex.Message));
        }
    }
}

public sealed class ProcessRunAction : IActionExecutor
{
    private const int DefaultTimeoutSeconds = 15;
    private const int MaxOutputChars = 4000;

    public string Type => "process.run";

    public bool TryValidateParameters(JsonElement? parameters, out string? error)
    {
        return TryParse(parameters, out _, out error);
    }

    public async Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (!TryParse(parameters, out var options, out var error))
        {
            return ActionOutcome.Failure(error!);
        }

        var file = Environment.ExpandEnvironmentVariables(options!.File);
        if (!File.Exists(file))
        {
            return ActionOutcome.Failure($"Executable not found: {file}");
        }

        var workingDir = options.WorkingDir;
        if (!string.IsNullOrWhiteSpace(workingDir))
        {
            workingDir = Environment.ExpandEnvironmentVariables(workingDir);
            if (!Directory.Exists(workingDir))
            {
                return ActionOutcome.Failure($"Working directory not found: {workingDir}");
            }
        }

        try
        {
            var info = new ProcessStartInfo
            {
                FileName = file,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            if (!string.IsNullOrWhiteSpace(workingDir))
            {
                info.WorkingDirectory = workingDir;
            }

            foreach (var arg in options.Args)
            {
                info.ArgumentList.Add(arg);
            }

            if (!options.Detach)
            {
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
            }

            using var process = new Process { StartInfo = info };
            if (!process.Start())
            {
                return ActionOutcome.Failure("Process could not be started");
            }

            if (options.Detach)
            {
                return ActionOutcome.Success("Started");
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                }

                return cancellationToken.IsCancellationRequested
                    ? ActionOutcome.Failure("Cancelled")
                    : ActionOutcome.Failure($"Timed out after {options.TimeoutSeconds}s");
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            var output = FormatOutput(stdout, stderr);
            return process.ExitCode == 0
                ? ActionOutcome.Success(null, output, 0)
                : ActionOutcome.Failure($"Exit code {process.ExitCode}", output, process.ExitCode);
        }
        catch (Exception ex)
        {
            return ActionOutcome.Failure(ex.Message);
        }
    }

    private static bool TryParse(JsonElement? parameters, out ProcessRunOptions? options, out string? error)
    {
        options = null;
        error = null;
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            error = "Parameters object is required";
            return false;
        }

        var file = ActionJson.GetString(obj, "file");
        if (string.IsNullOrWhiteSpace(file))
        {
            error = "Parameter 'file' is required";
            return false;
        }

        if (!ActionJson.TryGetStringArray(obj, "args", out var args, out error))
        {
            return false;
        }

        if (obj.TryGetProperty("workingDir", out var workingDirElement) && workingDirElement.ValueKind != JsonValueKind.Null && workingDirElement.ValueKind != JsonValueKind.String)
        {
            error = "Parameter 'workingDir' must be a string";
            return false;
        }

        var workingDir = ActionJson.GetString(obj, "workingDir");

        if (obj.TryGetProperty("detach", out var detachElement) && detachElement.ValueKind != JsonValueKind.Null && detachElement.ValueKind != JsonValueKind.True && detachElement.ValueKind != JsonValueKind.False)
        {
            error = "Parameter 'detach' must be a boolean";
            return false;
        }

        var detach = ActionJson.GetBool(obj, "detach", false);
        var timeoutSeconds = DefaultTimeoutSeconds;
        if (obj.TryGetProperty("timeoutSeconds", out var timeoutElement) && timeoutElement.ValueKind != JsonValueKind.Null)
        {
            if (timeoutElement.ValueKind != JsonValueKind.Number || !timeoutElement.TryGetInt32(out timeoutSeconds) || timeoutSeconds < 1 || timeoutSeconds > 120)
            {
                error = "Parameter 'timeoutSeconds' must be an integer between 1 and 120";
                return false;
            }
        }

        options = new ProcessRunOptions(file, args, workingDir, detach, timeoutSeconds);
        return true;
    }

    private static string FormatOutput(string stdout, string stderr)
    {
        var combined = string.IsNullOrEmpty(stderr)
            ? stdout
            : (string.IsNullOrEmpty(stdout) ? "[stderr]\n" + stderr : stdout + "\n[stderr]\n" + stderr);
        combined = combined.TrimEnd();
        if (combined.Length > MaxOutputChars)
        {
            combined = combined[..MaxOutputChars] + "…";
        }

        return combined;
    }

    private sealed record ProcessRunOptions(string File, string[] Args, string? WorkingDir, bool Detach, int TimeoutSeconds);
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;

namespace OpenDock.Host.Actions;

public sealed class SystemLockAction : IActionExecutor
{
    public string Type => "system.lock";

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

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } obj
            || !obj.TryGetProperty("value", out var valueElement)
            || valueElement.ValueKind != JsonValueKind.Number
            || !valueElement.TryGetInt32(out var value))
        {
            return Task.FromResult(ActionOutcome.Failure("Parameter 'value' (integer) is required"));
        }

        if (value < 0 || value > 100)
        {
            return Task.FromResult(ActionOutcome.Failure("Parameter 'value' must be between 0 and 100"));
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
}

public sealed class ApplicationLaunchAction : IActionExecutor
{
    public string Type => "application.launch";

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            return Task.FromResult(ActionOutcome.Failure("Parameters object is required"));
        }

        var path = ActionJson.GetString(obj, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            return Task.FromResult(ActionOutcome.Failure("Parameter 'path' is required"));
        }

        path = Environment.ExpandEnvironmentVariables(path);
        if (!File.Exists(path))
        {
            return Task.FromResult(ActionOutcome.Failure($"File not found: {path}"));
        }

        if (!ActionJson.TryGetStringArray(obj, "args", out var args, out var argsError))
        {
            return Task.FromResult(ActionOutcome.Failure(argsError!));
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
}

public sealed class FolderOpenAction : IActionExecutor
{
    public string Type => "folder.open";

    public Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            return Task.FromResult(ActionOutcome.Failure("Parameters object is required"));
        }

        var path = ActionJson.GetString(obj, "path");
        if (string.IsNullOrWhiteSpace(path))
        {
            return Task.FromResult(ActionOutcome.Failure("Parameter 'path' is required"));
        }

        path = Environment.ExpandEnvironmentVariables(path);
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

    public async Task<ActionOutcome> ExecuteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } obj)
        {
            return ActionOutcome.Failure("Parameters object is required");
        }

        var file = ActionJson.GetString(obj, "file");
        if (string.IsNullOrWhiteSpace(file))
        {
            return ActionOutcome.Failure("Parameter 'file' is required");
        }

        file = Environment.ExpandEnvironmentVariables(file);
        if (!File.Exists(file))
        {
            return ActionOutcome.Failure($"Executable not found: {file}");
        }

        if (!ActionJson.TryGetStringArray(obj, "args", out var args, out var argsError))
        {
            return ActionOutcome.Failure(argsError!);
        }

        var workingDir = ActionJson.GetString(obj, "workingDir");
        if (!string.IsNullOrWhiteSpace(workingDir))
        {
            workingDir = Environment.ExpandEnvironmentVariables(workingDir);
            if (!Directory.Exists(workingDir))
            {
                return ActionOutcome.Failure($"Working directory not found: {workingDir}");
            }
        }

        var detach = ActionJson.GetBool(obj, "detach", false);
        var timeoutSeconds = DefaultTimeoutSeconds;
        if (obj.TryGetProperty("timeoutSeconds", out var timeoutElement)
            && timeoutElement.ValueKind == JsonValueKind.Number
            && timeoutElement.TryGetInt32(out var parsedTimeout))
        {
            timeoutSeconds = Math.Clamp(parsedTimeout, 1, 120);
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

            foreach (var arg in args)
            {
                info.ArgumentList.Add(arg);
            }

            if (!detach)
            {
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
            }

            using var process = new Process { StartInfo = info };
            if (!process.Start())
            {
                return ActionOutcome.Failure("Process could not be started");
            }

            if (detach)
            {
                return ActionOutcome.Success("Started");
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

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
                    : ActionOutcome.Failure($"Timed out after {timeoutSeconds}s");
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
}

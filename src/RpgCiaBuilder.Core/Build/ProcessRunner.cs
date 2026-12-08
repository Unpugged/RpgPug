using System.Diagnostics;

namespace RpgCiaBuilder.Core.Build;

public static class ProcessRunner
{
    /// <summary>Runs a console tool, streaming its stdout/stderr lines, and returns the exit code.</summary>
    public static async Task<int> RunAsync(string exe, IEnumerable<string> args, string workingDirectory,
        Action<string> onOutput, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onOutput(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onOutput(e.Data); };

        if (!process.Start()) throw new BuildException($"Could not start {Path.GetFileName(exe)}.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
        return process.ExitCode;
    }
}

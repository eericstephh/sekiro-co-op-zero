using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class SystemProcessRunner : IProcessRunner
{
    public IManagedProcess Start(ProcessStartRequest request, bool redirectOutput)
    {
        if (string.IsNullOrWhiteSpace(request.FileName) || !File.Exists(request.FileName))
        {
            throw new FileNotFoundException("The executable file was not found.", request.FileName);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            CreateNoWindow = redirectOutput,
            RedirectStandardOutput = redirectOutput,
            RedirectStandardError = redirectOutput
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory) &&
            Directory.Exists(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                process.Dispose();
                throw new InvalidOperationException("Windows did not return a process handle.");
            }
        }
        catch
        {
            process.Dispose();
            throw;
        }

        return new SystemManagedProcess(process);
    }
}

internal sealed class SystemManagedProcess : IManagedProcess
{
    private readonly Process _process;

    public SystemManagedProcess(Process process)
    {
        _process = process;
    }

    public int Id => _process.Id;

    public bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public int ExitCode => _process.ExitCode;

    public Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken) =>
        _process.StandardOutput.ReadToEndAsync(cancellationToken);

    public Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken) =>
        _process.StandardError.ReadToEndAsync(cancellationToken);

    public void Dispose() => _process.Dispose();
}

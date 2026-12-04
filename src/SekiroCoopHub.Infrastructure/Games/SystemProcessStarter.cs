using System.ComponentModel;
using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class SystemProcessStarter : IProcessStarter
{
    public ProcessStartOutcome Start(ProcessStartRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FileName) || !File.Exists(request.FileName))
        {
            return ProcessStartOutcome.Failure("The executable file was not found.");
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = request.FileName,
                UseShellExecute = false,
                CreateNoWindow = false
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

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return ProcessStartOutcome.Failure("Windows did not return a process handle.");
            }

            return ProcessStartOutcome.Success(process.Id);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return ProcessStartOutcome.Failure(ex.Message);
        }
    }
}

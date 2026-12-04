using System.Diagnostics;

namespace SekiroCoopHub.Infrastructure.Games;

internal static class ProcessQuery
{
    public static bool IsRunning(string processName) => FindProcessId(processName) is not null;

    public static int? FindProcessId(string processName)
    {
        try
        {
            var processes = Process.GetProcessesByName(processName);
            try
            {
                return processes.Length == 0 ? null : processes[0].Id;
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}

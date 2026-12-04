using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class SystemGameProcessQuery : IGameProcessQuery
{
    public IReadOnlyList<int> FindProcessIds(string processName)
    {
        try
        {
            var processes = Process.GetProcessesByName(processName);
            try
            {
                return processes.Select(p => p.Id).ToArray();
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
            return Array.Empty<int>();
        }
    }

    public bool IsProcessRunning(int processId)
    {
        if (processId <= 0)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

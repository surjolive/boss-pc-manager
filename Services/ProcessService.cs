using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using BossPcManager.Models;

namespace BossPcManager.Services;

public sealed class ProcessService
{
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon", "fontdrvhost",
        "svchost", "sihost", "dwm", "taskhostw", "securityhealthservice", "msmpeng"
    };

    private readonly Dictionary<int, TimeSpan> _previousCpu = new();
    private DateTime _previousSample = DateTime.UtcNow;

    public async Task<IReadOnlyList<ProcessEntry>> GetProcessesAsync(CancellationToken cancellationToken = default)
    {
        var first = CaptureProcesses();
        await Task.Delay(750, cancellationToken);
        var second = CaptureProcesses();
        var elapsed = Math.Max((DateTime.UtcNow - _previousSample).TotalSeconds, 0.1);
        var processorCount = Environment.ProcessorCount;
        var nextCpu = new Dictionary<int, TimeSpan>();
        var rows = new List<ProcessEntry>(second.Count);
        foreach (var item in second)
        {
            nextCpu[item.Id] = item.CpuTime;
            var cpu = _previousCpu.TryGetValue(item.Id, out var previous)
                ? Math.Clamp((item.CpuTime - previous).TotalSeconds * 100 / (elapsed * processorCount), 0, 100)
                : 0;
            var protectedProcess = item.SessionId == 0 || item.Id == Environment.ProcessId || ProtectedNames.Contains(item.Name);
            rows.Add(new ProcessEntry(item.Id, item.Name, $"{cpu:0.0}%", SystemMonitorService.FormatBytes((ulong)Math.Max(item.MemoryBytes, 0)),
                !protectedProcess, protectedProcess ? "Protected" : "User process"));
        }
        _previousCpu.Clear();
        foreach (var item in nextCpu)
            _previousCpu[item.Key] = item.Value;
        _previousSample = DateTime.UtcNow;
        return rows.OrderByDescending(row => double.TryParse(row.Cpu.TrimEnd('%'), out var cpu) ? cpu : 0).ToArray();
    }

    public void StopProcess(int processId)
    {
        using var process = Process.GetProcessById(processId);
        var sessionId = process.SessionId;
        if (sessionId == 0 || processId == Environment.ProcessId || ProtectedNames.Contains(process.ProcessName))
            throw new InvalidOperationException("This process is protected and cannot be stopped here.");
        if (sessionId != Process.GetCurrentProcess().SessionId)
            throw new InvalidOperationException("Only applications in your current Windows session can be stopped.");
        process.Kill(entireProcessTree: false);
    }

    private static List<(int Id, string Name, TimeSpan CpuTime, long MemoryBytes, int SessionId)> CaptureProcesses()
    {
        var processes = new List<(int, string, TimeSpan, long, int)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    processes.Add((process.Id, process.ProcessName, process.TotalProcessorTime, process.WorkingSet64, process.SessionId));
                }
                catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                }
            }
        }
        return processes;
    }
}
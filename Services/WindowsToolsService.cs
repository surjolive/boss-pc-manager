using System.Diagnostics;
using System.IO;
using System.Text.Json;
using BossPcManager.Models;

namespace BossPcManager.Services;

public sealed class WindowsToolsService
{
    private const string HighPerformancePlan = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    private readonly string _powerBackupPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BossPcManager", "power-plan.json");

    public void OpenShortcut(string target)
    {
        var knownTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["windows-update"] = "ms-settings:windowsupdate",
            ["system-restore"] = "rstrui.exe",
            ["disk-cleanup"] = "cleanmgr.exe",
            ["event-viewer"] = "eventvwr.msc",
            ["task-manager"] = "taskmgr.exe",
            ["windows-security"] = "windowsdefender:",
            ["uninstall-apps"] = "appwiz.cpl",
            ["network-settings"] = "ms-settings:network"
        };
        if (!knownTargets.TryGetValue(target, out var executable))
            throw new ArgumentException("Unknown Windows tool.", nameof(target));
        Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
    }

    public void StartRepairScan(string command)
    {
        var allowed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sfc"] = "/k sfc /scannow",
            ["dism-check"] = "/k DISM /Online /Cleanup-Image /CheckHealth",
            ["dism-repair"] = "/k DISM /Online /Cleanup-Image /RestoreHealth"
        };
        if (!allowed.TryGetValue(command, out var arguments))
            throw new ArgumentException("Unknown repair command.", nameof(command));
        Process.Start(new ProcessStartInfo("cmd.exe", arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Environment.SystemDirectory
        });
    }

    public async Task<IReadOnlyDictionary<string, string>> GetSecurityStatusAsync(CancellationToken cancellationToken = default)
    {
        var output = await RunPowerShellAsync(
            "$d=Get-MpComputerStatus -ErrorAction Stop; [pscustomobject]@{DefenderService=$d.AMServiceEnabled; Antivirus=$d.AntivirusEnabled; RealTimeProtection=$d.RealTimeProtectionEnabled} | ConvertTo-Json -Compress",
            cancellationToken);
        using var document = JsonDocument.Parse(output);
        var result = document.RootElement;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Defender service"] = ReadBoolean(result, "DefenderService"),
            ["Antivirus"] = ReadBoolean(result, "Antivirus"),
            ["Real-time protection"] = ReadBoolean(result, "RealTimeProtection")
        };

        var firewall = await RunPowerShellAsync(
            "Get-NetFirewallProfile | Select-Object Name,Enabled | ConvertTo-Json -Compress",
            cancellationToken);
        using var firewallDocument = JsonDocument.Parse(firewall);
        foreach (var profile in firewallDocument.RootElement.ValueKind == JsonValueKind.Array
                     ? firewallDocument.RootElement.EnumerateArray().ToArray()
                     : new[] { firewallDocument.RootElement })
        {
            var name = profile.GetProperty("Name").GetString() ?? "Firewall";
            values[$"Firewall ({name})"] = profile.GetProperty("Enabled").GetBoolean() ? "On" : "Off";
        }
        return values;
    }

    public async Task<string> GetActivePowerPlanAsync(CancellationToken cancellationToken = default)
    {
        var output = await RunProcessAsync("powercfg.exe", ["/getactivescheme"], cancellationToken);
        var match = System.Text.RegularExpressions.Regex.Match(output, @"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
        return match.Success ? match.Value : throw new InvalidOperationException("Windows did not report an active power plan.");
    }

    public async Task SetGamingPowerPlanAsync(CancellationToken cancellationToken = default)
    {
        var current = await GetActivePowerPlanAsync(cancellationToken);
        if (!File.Exists(_powerBackupPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_powerBackupPath)!);
            await File.WriteAllTextAsync(_powerBackupPath, JsonSerializer.Serialize(current), cancellationToken);
        }
        await RunProcessAsync("powercfg.exe", ["/setactive", HighPerformancePlan], cancellationToken);
    }

    public async Task<string> RestorePowerPlanAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_powerBackupPath))
            throw new InvalidOperationException("No saved power plan is available to restore.");
        var original = JsonSerializer.Deserialize<string>(await File.ReadAllTextAsync(_powerBackupPath, cancellationToken));
        if (original is null || !System.Text.RegularExpressions.Regex.IsMatch(original, @"^[0-9a-fA-F-]{36}$"))
            throw new InvalidDataException("The saved power plan is invalid.");
        await RunProcessAsync("powercfg.exe", ["/setactive", original], cancellationToken);
        File.Delete(_powerBackupPath);
        return original;
    }

    private static string ReadBoolean(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True ? "On" : "Off";

    private static async Task<string> RunPowerShellAsync(string script, CancellationToken cancellationToken)
    {
        var output = await RunProcessAsync("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script], cancellationToken);
        return output.Trim();
    }

    private static async Task<string> RunProcessAsync(string executable, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var stdout = await output;
        var stderr = await error;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
        return stdout;
    }
}
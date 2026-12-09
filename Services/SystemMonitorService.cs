using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace BossPcManager.Services;

public sealed record SystemSnapshot(
    string CpuUsage,
    string CpuTemperature,
    string GpuUsage,
    string GpuTemperature,
    string MemoryUsage,
    string MemoryDetail,
    string SystemDriveUsage,
    string SystemDriveDetail,
    string DownloadRate,
    string UploadRate,
    string Uptime,
    string WindowsVersion,
    string CpuName,
    string GpuName,
    string MotherboardName,
    string DiskTemperature,
    string ComputerName,
    string AdministratorStatus);

public sealed class SystemMonitorService : IDisposable
{
    private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true, IsStorageEnabled = true };
    private readonly Stopwatch _sampleClock = Stopwatch.StartNew();
    private readonly Dictionary<string, (long Received, long Sent)> _networkPrevious = new();
    private (ulong Idle, ulong Kernel, ulong User) _cpuPrevious;
    private bool _hardwareOpened;
    private bool _hardwareOpenAttempted;
    private bool _disposed;

    public SystemMonitorService()
    {
        _cpuPrevious = ReadCpuTimes();
    }

    private void EnsureHardwareOpen()
    {
        if (_hardwareOpenAttempted)
            return;
        _hardwareOpenAttempted = true;
        try
        {
            _computer.Open();
            _hardwareOpened = true;
        }
        catch (Exception exception)
        {
            AppLogger.Write("LibreHardwareMonitor could not initialize; sensor values will be unavailable", exception);
        }
    }

    public SystemSnapshot ReadSnapshot()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureHardwareOpen();
        if (_hardwareOpened)
        {
            foreach (var hardware in _computer.Hardware)
                UpdateHardware(hardware);
        }

        var (cpuUsage, cpuTemperature, gpuUsage, gpuTemperature, cpuName, gpuName, motherboardName, diskTemperature) = ReadHardware();
        var memory = ReadMemory();
        var drive = ReadSystemDrive();
        var (download, upload) = ReadNetworkRates();
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return new SystemSnapshot(
            cpuUsage,
            cpuTemperature,
            gpuUsage,
            gpuTemperature,
            memory.Usage,
            memory.Detail,
            drive.Usage,
            drive.Detail,
            download,
            upload,
            $"{(int)uptime.TotalDays}d {uptime.Hours:00}h {uptime.Minutes:00}m",
            $"{Environment.OSVersion.VersionString} ({(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")})",
            cpuName,
            gpuName,
            motherboardName,
            diskTemperature,
            Environment.MachineName,
            IsAdministrator() ? "Administrator" : "Standard user");
    }

    private (string CpuUsage, string CpuTemperature, string GpuUsage, string GpuTemperature, string CpuName, string GpuName, string MotherboardName, string DiskTemperature) ReadHardware()
    {
        var cpu = FindHardware(HardwareType.Cpu);
        var gpu = _computer.Hardware.FirstOrDefault(hardware =>
            hardware.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel);
        var motherboard = FindHardware(HardwareType.Motherboard);
        var storage = FindHardware(HardwareType.Storage);
        var cpuTemperature = ReadSensor(cpu, SensorType.Temperature, "Package", "Core") ?? ReadSensor(cpu, SensorType.Temperature);
        var gpuTemperature = ReadSensor(gpu, SensorType.Temperature);
        var gpuUsage = ReadSensor(gpu, SensorType.Load);

        return (
            ReadCpuUsage(),
            FormatTemperature(cpuTemperature),
            gpuUsage is null ? "Unavailable" : $"{gpuUsage.Value:0}%",
            FormatTemperature(gpuTemperature),
            cpu?.Name ?? ReadProcessorName(),
            gpu?.Name ?? "Not detected",
            motherboard?.Name ?? "Not detected",
            FormatTemperature(ReadSensor(storage, SensorType.Temperature)));
    }

    private IHardware? FindHardware(HardwareType type) =>
        _computer.Hardware.FirstOrDefault(hardware => hardware.HardwareType == type);

    private static void UpdateHardware(IHardware hardware)
    {
        hardware.Update();
        foreach (var child in hardware.SubHardware)
            UpdateHardware(child);
    }

    private static float? ReadSensor(IHardware? hardware, SensorType type, params string[] preferredNames)
    {
        if (hardware is null)
            return null;

        var sensors = hardware.Sensors.Where(sensor => sensor.SensorType == type && sensor.Value.HasValue).ToArray();
        if (preferredNames.Length > 0)
        {
            var preferred = sensors.FirstOrDefault(sensor => preferredNames.Any(name =>
                sensor.Name.Contains(name, StringComparison.OrdinalIgnoreCase)));
            if (preferred?.Value is { } preferredValue)
                return preferredValue;
        }

        return sensors.FirstOrDefault()?.Value;
    }

    private static string FormatTemperature(float? value) =>
        value is null || !float.IsFinite(value.Value) || value.Value <= 0 || value.Value > 150
            ? "Unavailable"
            : $"{value.Value:0} °C";

    private string ReadCpuUsage()
    {
        var current = ReadCpuTimes();
        var idle = current.Idle - _cpuPrevious.Idle;
        var total = (current.Kernel - _cpuPrevious.Kernel) + (current.User - _cpuPrevious.User);
        _cpuPrevious = current;
        return total == 0 ? "Unavailable" : $"{Math.Clamp(100d * (total - idle) / total, 0, 100):0}%";
    }

    private static (ulong Idle, ulong Kernel, ulong User) ReadCpuTimes()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            return default;
        return (ToUInt64(idle), ToUInt64(kernel), ToUInt64(user));
    }

    private static ulong ToUInt64(SystemTime value) => ((ulong)value.High << 32) | value.Low;

    private static (string Usage, string Detail) ReadMemory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref status))
            return ("Unavailable", "Windows memory counters unavailable");

        var used = status.TotalPhysical - status.AvailablePhysical;
        var percent = status.TotalPhysical == 0 ? 0 : 100d * used / status.TotalPhysical;
        return ($"{percent:0}%", $"{FormatBytes(used)} of {FormatBytes(status.TotalPhysical)}");
    }

    private static (string Usage, string Detail) ReadSystemDrive()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            var used = drive.TotalSize - drive.AvailableFreeSpace;
            var percent = drive.TotalSize == 0 ? 0 : 100d * used / drive.TotalSize;
            return ($"{percent:0}%", $"{FormatBytes((ulong)drive.AvailableFreeSpace)} free of {FormatBytes((ulong)drive.TotalSize)}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ("Unavailable", "System drive information unavailable");
        }
    }

    private (string Download, string Upload) ReadNetworkRates()
    {
        var elapsed = _sampleClock.Elapsed.TotalSeconds;
        _sampleClock.Restart();
        long received = 0;
        long sent = 0;
        var current = new Dictionary<string, (long Received, long Sent)>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces().Where(item => item.OperationalStatus == OperationalStatus.Up))
        {
            try
            {
                var stats = adapter.GetIPv4Statistics();
                current[adapter.Id] = (stats.BytesReceived, stats.BytesSent);
                if (_networkPrevious.TryGetValue(adapter.Id, out var previous))
                {
                    received += Math.Max(0, stats.BytesReceived - previous.Received);
                    sent += Math.Max(0, stats.BytesSent - previous.Sent);
                }
            }
            catch (NetworkInformationException)
            {
            }
        }

        _networkPrevious.Clear();
        foreach (var item in current)
            _networkPrevious[item.Key] = item.Value;
        var divisor = Math.Max(elapsed, 0.1);
        return (FormatRate(received / divisor), FormatRate(sent / divisor));
    }

    private static string FormatRate(double bytesPerSecond) => $"{FormatBytes((ulong)Math.Max(0, bytesPerSecond))}/s";

    public static string FormatBytes(ulong bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }

    private static string ReadProcessorName()
    {
        try
        {
            return Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString", null)?.ToString() ?? "Not reported by Windows";
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return "Not reported by Windows";
        }
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        if (_hardwareOpened)
            _computer.Close();
        _disposed = true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out SystemTime idleTime, out SystemTime kernelTime, out SystemTime userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime { public uint Low; public uint High; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
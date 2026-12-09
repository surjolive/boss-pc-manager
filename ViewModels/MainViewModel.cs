using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Data;
using System.Windows.Threading;
using BossPcManager.Models;
using BossPcManager.Services;

namespace BossPcManager.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly SystemMonitorService _monitor = new();
    private readonly CleanerService _cleaner = new();
    private readonly ProcessService _processService = new();
    private readonly StartupService _startupService = new();
    private readonly InstalledApplicationsService _applicationsService = new();
    private readonly StorageAnalyzerService _storageService = new();
    private readonly NetworkService _networkService = new();
    private readonly WindowsToolsService _windowsTools = new();
    private readonly SettingsService _settingsService = new();
    private readonly IUserInteraction _interaction;
    private readonly DispatcherTimer _monitorTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string _currentPage = "Dashboard";
    private string _statusMessage = "Monitoring started";
    private string _processFilter = "";
    private string _applicationFilter = "";
    private string _networkHost = "1.1.1.1";
    private string _networkResult = "";
    private string _cleanerStatus = "Scan to preview eligible files. Nothing is deleted during a scan.";
    private string _storageFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private string _powerPlanStatus = "Windows power plan is unchanged";
    private string _cpuTemperature = "Unavailable";
    private string _gpuTemperature = "Unavailable";
    private bool _isLightTheme;
    private bool _isReadingSnapshot;
    private bool _isScanningCleaner;
    private bool _isRefreshingProcesses;
    private bool _isApplyingPowerPlan;
    private bool _isExportingReport;
    private SystemSnapshot? _snapshot;

    public MainViewModel(IUserInteraction interaction)
    {
        _interaction = interaction;
        _isLightTheme = _settingsService.Load().LightTheme;
        ProcessesView = CollectionViewSource.GetDefaultView(Processes);
        ProcessesView.Filter = item => item is ProcessEntry process &&
            (string.IsNullOrWhiteSpace(ProcessFilter) || process.Name.Contains(ProcessFilter, StringComparison.OrdinalIgnoreCase));
        ApplicationsView = CollectionViewSource.GetDefaultView(InstalledApplications);
        ApplicationsView.Filter = item => item is InstalledApplication application &&
            (string.IsNullOrWhiteSpace(ApplicationFilter) || application.Name.Contains(ApplicationFilter, StringComparison.OrdinalIgnoreCase));

        NavigateCommand = new RelayCommand<string>(page => CurrentPage = page ?? "Dashboard");
        ScanCleanerCommand = new AsyncRelayCommand(() => RunSafelyAsync("Cleaner scan", ScanCleanerAsync));
        DeleteSelectedCommand = new AsyncRelayCommand(() => RunSafelyAsync("Cleaner delete", DeleteSelectedAsync));
        RefreshProcessesCommand = new AsyncRelayCommand(() => RunSafelyAsync("Process refresh", RefreshProcessesAsync));
        StopProcessCommand = new RelayCommand<ProcessEntry>(StopProcess);
        RefreshStartupCommand = new RelayCommand(RefreshStartup);
        DisableStartupCommand = new RelayCommand<StartupEntry>(DisableStartup);
        RestoreStartupCommand = new RelayCommand(RestoreStartup);
        PingCommand = new AsyncRelayCommand(() => RunSafelyAsync("Ping test", PingAsync));
        SpeedTestCommand = new AsyncRelayCommand(() => RunSafelyAsync("Internet speed test", SpeedTestAsync));
        FlushDnsCommand = new AsyncRelayCommand(() => RunSafelyAsync("DNS flush", FlushDnsAsync));
        RefreshAdaptersCommand = new RelayCommand(RefreshAdapters);
        OpenWindowsToolCommand = new RelayCommand<string>(OpenWindowsTool);
        RunRepairCommand = new RelayCommand<string>(RunRepair);
        RefreshApplicationsCommand = new RelayCommand(RefreshApplications);
        OpenUninstallerCommand = new RelayCommand<InstalledApplication>(OpenUninstaller);
        PickStorageFolderCommand = new RelayCommand(PickStorageFolder);
        FindLargeFilesCommand = new AsyncRelayCommand(() => ScanStorageAsync("large"));
        FindDuplicatesCommand = new AsyncRelayCommand(() => ScanStorageAsync("duplicates"));
        FindEmptyFoldersCommand = new AsyncRelayCommand(() => ScanStorageAsync("empty"));
        CheckSecurityCommand = new AsyncRelayCommand(() => RunSafelyAsync("Security status", CheckSecurityAsync));
        ExportSystemReportCommand = new AsyncRelayCommand(() => RunSafelyAsync("System report export", ExportSystemReportAsync));
        GamingModeCommand = new AsyncRelayCommand(() => RunSafelyAsync("Gaming profile", SetGamingModeAsync));
        RestorePowerPlanCommand = new AsyncRelayCommand(() => RunSafelyAsync("Power plan restore", RestorePowerPlanAsync));
        RestoreDefaultsCommand = new RelayCommand(RestoreDefaults);
        ToggleThemeCommand = new RelayCommand(() => IsLightTheme = !IsLightTheme);

        _monitorTimer.Tick += (_, _) => RefreshSnapshot();
        _monitorTimer.Start();
        RefreshSnapshot();
        RefreshStartup();
        RefreshAdapters();
    }

    public string[] Pages => ["Dashboard", "PC Cleaner", "PC Boost", "Hardware", "Processes", "Startup", "Gaming Mode", "Network", "Windows Tools", "App Manager", "Security", "Storage", "Settings"];
    public RelayCommand<string> NavigateCommand { get; }
    public AsyncRelayCommand ScanCleanerCommand { get; }
    public AsyncRelayCommand DeleteSelectedCommand { get; }
    public AsyncRelayCommand RefreshProcessesCommand { get; }
    public RelayCommand<ProcessEntry> StopProcessCommand { get; }
    public RelayCommand RefreshStartupCommand { get; }
    public RelayCommand<StartupEntry> DisableStartupCommand { get; }
    public RelayCommand RestoreStartupCommand { get; }
    public AsyncRelayCommand PingCommand { get; }
    public AsyncRelayCommand SpeedTestCommand { get; }
    public AsyncRelayCommand FlushDnsCommand { get; }
    public RelayCommand RefreshAdaptersCommand { get; }
    public RelayCommand<string> OpenWindowsToolCommand { get; }
    public RelayCommand<string> RunRepairCommand { get; }
    public RelayCommand RefreshApplicationsCommand { get; }
    public RelayCommand<InstalledApplication> OpenUninstallerCommand { get; }
    public RelayCommand PickStorageFolderCommand { get; }
    public AsyncRelayCommand FindLargeFilesCommand { get; }
    public AsyncRelayCommand FindDuplicatesCommand { get; }
    public AsyncRelayCommand FindEmptyFoldersCommand { get; }
    public AsyncRelayCommand CheckSecurityCommand { get; }
    public AsyncRelayCommand ExportSystemReportCommand { get; }
    public AsyncRelayCommand GamingModeCommand { get; }
    public AsyncRelayCommand RestorePowerPlanCommand { get; }
    public RelayCommand RestoreDefaultsCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }

    public ObservableCollection<CleanerCandidate> CleanerCandidates { get; } = [];
    public ObservableCollection<ProcessEntry> Processes { get; } = [];
    public ObservableCollection<StartupEntry> StartupEntries { get; } = [];
    public ObservableCollection<InstalledApplication> InstalledApplications { get; } = [];
    public ObservableCollection<NetworkAdapterInfo> NetworkAdapters { get; } = [];
    public ObservableCollection<KeyValuePair<string, string>> SecurityStatuses { get; } = [];
    public ObservableCollection<StorageResult> StorageResults { get; } = [];
    public ObservableCollection<double> CpuHistory { get; } = [];
    public ObservableCollection<double> MemoryHistory { get; } = [];
    public ObservableCollection<double> GpuHistory { get; } = [];
    public ICollectionView ProcessesView { get; }
    public ICollectionView ApplicationsView { get; }

    public string CurrentPage { get => _currentPage; set => SetProperty(ref _currentPage, value); }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    public string ProcessFilter
    {
        get => _processFilter;
        set { if (SetProperty(ref _processFilter, value)) ProcessesView.Refresh(); }
    }
    public string ApplicationFilter
    {
        get => _applicationFilter;
        set { if (SetProperty(ref _applicationFilter, value)) ApplicationsView.Refresh(); }
    }
    public string NetworkHost { get => _networkHost; set => SetProperty(ref _networkHost, value); }
    public string NetworkResult { get => _networkResult; private set => SetProperty(ref _networkResult, value); }
    public string CleanerStatus { get => _cleanerStatus; private set => SetProperty(ref _cleanerStatus, value); }
    public bool IsScanningCleaner { get => _isScanningCleaner; private set => SetProperty(ref _isScanningCleaner, value); }
    public bool IsRefreshingProcesses { get => _isRefreshingProcesses; private set => SetProperty(ref _isRefreshingProcesses, value); }
    public bool IsApplyingPowerPlan { get => _isApplyingPowerPlan; private set => SetProperty(ref _isApplyingPowerPlan, value); }
    public bool IsExportingReport { get => _isExportingReport; private set => SetProperty(ref _isExportingReport, value); }
    public string StorageFolder { get => _storageFolder; private set => SetProperty(ref _storageFolder, value); }
    public string PowerPlanStatus { get => _powerPlanStatus; private set => SetProperty(ref _powerPlanStatus, value); }
    public string CpuTemperature { get => _cpuTemperature; private set => SetProperty(ref _cpuTemperature, value); }
    public string GpuTemperature { get => _gpuTemperature; private set => SetProperty(ref _gpuTemperature, value); }
    public bool IsLightTheme
    {
        get => _isLightTheme;
        set
        {
            if (SetProperty(ref _isLightTheme, value))
            {
                try { _settingsService.Save(new AppSettings(value)); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                { AppLogger.Write("Could not save theme setting", exception); }
            }
        }
    }
    public SystemSnapshot? Snapshot { get => _snapshot; private set => SetProperty(ref _snapshot, value); }

    private async void RefreshSnapshot()
    {
        if (_isReadingSnapshot)
            return;
        _isReadingSnapshot = true;
        try
        {
            Snapshot = await Task.Run(_monitor.ReadSnapshot);
            CpuTemperature = Snapshot.CpuTemperature;
            GpuTemperature = Snapshot.GpuTemperature;
            AddHistory(CpuHistory, ParsePercent(Snapshot.CpuUsage));
            AddHistory(MemoryHistory, ParsePercent(Snapshot.MemoryUsage));
            if (Snapshot.GpuUsage != "Unavailable")
                AddHistory(GpuHistory, ParsePercent(Snapshot.GpuUsage));
        }
        catch (Exception exception)
        {
            AppLogger.Write("System monitoring update failed", exception);
            StatusMessage = "Some hardware readings are unavailable";
        }
        finally
        {
            _isReadingSnapshot = false;
        }
    }

    private static double ParsePercent(string value) =>
        double.TryParse(value.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture, out var result) ? result : 0;

    private static void AddHistory(ObservableCollection<double> history, double value)
    {
        history.Add(Math.Clamp(value, 0, 100));
        while (history.Count > 60)
            history.RemoveAt(0);
    }

    private async Task ScanCleanerAsync()
    {
        IsScanningCleaner = true;
        CleanerCandidates.Clear();
        CleanerStatus = "Scanning approved cache and temporary locations...";
        try
        {
            var results = await _cleaner.ScanAsync();
            foreach (var item in results)
                CleanerCandidates.Add(item);
            var bytes = (ulong)results.Sum(item => Math.Max(item.Size, 0));
            CleanerStatus = $"Preview: {results.Count:N0} files, {SystemMonitorService.FormatBytes(bytes)}. Review before deleting.";
            StatusMessage = CleanerStatus;
        }
        finally
        {
            IsScanningCleaner = false;
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var selected = CleanerCandidates.Where(item => item.IsSelected).ToArray();
        if (selected.Length == 0)
        {
            _interaction.Notify("PC Cleaner", "Select one or more scanned files to remove.");
            return;
        }
        var size = (ulong)selected.Sum(item => Math.Max(item.Size, 0));
        if (!_interaction.Confirm("Review cleanup", $"Permanently delete {selected.Length:N0} selected temporary/cache files ({SystemMonitorService.FormatBytes(size)})? Personal documents and protected files are excluded."))
            return;
        var result = await _cleaner.DeleteSelectedAsync(selected);
        foreach (var item in selected)
            CleanerCandidates.Remove(item);
        CleanerStatus = $"Removed {result.Deleted:N0} files, freed {SystemMonitorService.FormatBytes((ulong)result.BytesFreed)}; skipped {result.Skipped:N0}.";
        StatusMessage = CleanerStatus;
    }

    private async Task RefreshProcessesAsync()
    {
        IsRefreshingProcesses = true;
        try
        {
            var items = await _processService.GetProcessesAsync();
            Processes.Clear();
            foreach (var item in items)
                Processes.Add(item);
            StatusMessage = $"Loaded {Processes.Count:N0} running processes";
        }
        finally
        {
            IsRefreshingProcesses = false;
        }
    }

    private void StopProcess(ProcessEntry? entry)
    {
        if (entry is null || !entry.CanStop)
            return;
        if (!_interaction.Confirm("End process", $"End {entry.Name} (PID {entry.Id})? Unsaved work in that app may be lost."))
            return;
        try
        {
            _processService.StopProcess(entry.Id);
            StatusMessage = $"End request sent to {entry.Name}";
            _ = RunSafelyAsync("Process refresh", RefreshProcessesAsync);
        }
        catch (Exception exception)
        {
            AppLogger.Write($"Could not stop process {entry.Id}", exception);
            _interaction.Notify("Process manager", exception.Message);
        }
    }

    private void RefreshStartup()
    {
        try
        {
            StartupEntries.Clear();
            foreach (var entry in _startupService.GetCurrentUserEntries())
                StartupEntries.Add(entry);
            StatusMessage = $"Loaded {StartupEntries.Count:N0} current-user startup entries";
        }
        catch (Exception exception)
        {
            AppLogger.Write("Could not read startup entries", exception);
            _interaction.Notify("Startup manager", exception.Message);
        }
    }

    private void DisableStartup(StartupEntry? entry)
    {
        if (entry is null)
            return;
        if (!_interaction.Confirm("Disable startup entry", $"Remove '{entry.Name}' from your current-user startup list? A backup will be kept so it can be restored."))
            return;
        try
        {
            _startupService.Disable(entry);
            RefreshStartup();
        }
        catch (Exception exception)
        {
            AppLogger.Write("Could not disable startup entry", exception);
            _interaction.Notify("Startup manager", exception.Message);
        }
    }

    private void RestoreStartup()
    {
        if (!_interaction.Confirm("Restore startup entries", "Restore entries previously disabled by BOSS PC MANAGER? Existing entries with the same names will not be overwritten."))
            return;
        try
        {
            var restored = _startupService.RestoreDisabledEntries();
            _interaction.Notify("Startup manager", $"Restored {restored} entries.");
            RefreshStartup();
        }
        catch (Exception exception)
        {
            AppLogger.Write("Could not restore startup entries", exception);
            _interaction.Notify("Startup manager", exception.Message);
        }
    }

    private async Task PingAsync()
    {
        NetworkResult = "Testing...";
        NetworkResult = await _networkService.PingAsync(NetworkHost);
    }

    private async Task SpeedTestAsync()
    {
        NetworkResult = "Testing connection with Cloudflare...";
        var result = await _networkService.RunSpeedTestAsync();
        NetworkResult = $"Download {result.DownloadMbps:0.0} Mbps   /   Upload {result.UploadMbps:0.0} Mbps";
    }

    private async Task FlushDnsAsync()
    {
        if (!_interaction.Confirm("Flush DNS cache", "Clear the local Windows DNS resolver cache? This does not change DNS settings."))
            return;
        NetworkResult = await _networkService.FlushDnsAsync();
    }

    private void RefreshAdapters()
    {
        try
        {
            NetworkAdapters.Clear();
            foreach (var adapter in _networkService.GetAdapters())
                NetworkAdapters.Add(adapter);
        }
        catch (Exception exception)
        {
            AppLogger.Write("Could not read network adapters", exception);
            _interaction.Notify("Network", exception.Message);
        }
    }

    private void OpenWindowsTool(string? target)
    {
        if (target is null) return;
        try { _windowsTools.OpenShortcut(target); }
        catch (Exception exception) { AppLogger.Write($"Could not open Windows tool {target}", exception); _interaction.Notify("Windows tools", exception.Message); }
    }

    private void RunRepair(string? command)
    {
        if (command is null) return;
        var details = command switch
        {
            "sfc" => "Run System File Checker (sfc /scannow) in an elevated Command Prompt.",
            "dism-check" => "Run DISM CheckHealth in an elevated Command Prompt.",
            "dism-repair" => "Run DISM RestoreHealth in an elevated Command Prompt. This may take a long time and use Windows Update.",
            _ => "Run the selected Windows repair operation."
        };
        if (!_interaction.Confirm("Windows repair", $"{details}\n\nWindows will request administrator approval."))
            return;
        try { _windowsTools.StartRepairScan(command); }
        catch (Exception exception) { AppLogger.Write($"Could not start repair command {command}", exception); _interaction.Notify("Windows tools", exception.Message); }
    }

    private void RefreshApplications()
    {
        try
        {
            InstalledApplications.Clear();
            foreach (var app in _applicationsService.GetApplications())
                InstalledApplications.Add(app);
            StatusMessage = $"Found {InstalledApplications.Count:N0} installed applications";
        }
        catch (Exception exception)
        {
            AppLogger.Write("Could not read installed applications", exception);
            _interaction.Notify("App manager", exception.Message);
        }
    }

    private void OpenUninstaller(InstalledApplication? application)
    {
        if (application is null || !_interaction.Confirm("Open Windows uninstall settings", $"Open Installed Apps to uninstall '{application.Name}'? Windows will handle the uninstall."))
            return;
        OpenWindowsTool("uninstall-apps");
    }

    private void PickStorageFolder()
    {
        var folder = _interaction.PickFolder("Choose a folder to analyze");
        if (folder is not null)
            StorageFolder = folder;
    }

    private async Task ScanStorageAsync(string kind)
    {
        if (!Directory.Exists(StorageFolder))
            throw new DirectoryNotFoundException("Choose an existing folder to scan.");
        StorageResults.Clear();
        StatusMessage = $"Scanning {StorageFolder}...";
        IReadOnlyList<StorageResult> results = kind switch
        {
            "large" => await _storageService.FindLargeFilesAsync(StorageFolder, 100L * 1024 * 1024),
            "duplicates" => await _storageService.FindDuplicatesAsync(StorageFolder),
            "empty" => await _storageService.FindEmptyFoldersAsync(StorageFolder),
            _ => []
        };
        foreach (var result in results)
            StorageResults.Add(result);
        StatusMessage = $"Found {results.Count:N0} results. Storage scans never delete files.";
    }

    private async Task CheckSecurityAsync()
    {
        SecurityStatuses.Clear();
        foreach (var item in await _windowsTools.GetSecurityStatusAsync())
            SecurityStatuses.Add(item);
        StatusMessage = "Windows Defender and Firewall status read from Windows";
    }

    private async Task ExportSystemReportAsync()
    {
        if (!_interaction.Confirm(
                "Export system report",
                "The JSON report includes your computer name, Windows version, hardware names, and network adapter names/IP addresses. It is saved only to the location you choose and is not uploaded. Continue?"))
            return;

        var suggestedName = $"BOSS-PC-MANAGER-report-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        var path = _interaction.PickSaveFile("Save BOSS PC MANAGER system report", suggestedName);
        if (path is null)
            return;

        IsExportingReport = true;
        StatusMessage = "Collecting report data...";
        try
        {
            var snapshot = Snapshot ?? await Task.Run(_monitor.ReadSnapshot);
            var adapters = await Task.Run(_networkService.GetAdapters);
            var report = new SystemReport(DateTimeOffset.UtcNow, "BOSS PC MANAGER", snapshot, adapters);
            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(path, json);
            StatusMessage = $"System report saved: {path}";
        }
        finally
        {
            IsExportingReport = false;
        }
    }

    private async Task SetGamingModeAsync()
    {
        if (!_interaction.Confirm("Gaming performance profile", "Save your current Windows power plan and switch to High performance? No security services or processes will be changed."))
            return;
        IsApplyingPowerPlan = true;
        PowerPlanStatus = "Switching Windows power plan...";
        try
        {
            await _windowsTools.SetGamingPowerPlanAsync();
            PowerPlanStatus = "High performance active. Restore returns to the saved plan.";
        }
        finally
        {
            IsApplyingPowerPlan = false;
        }
    }

    private async Task RestorePowerPlanAsync()
    {
        IsApplyingPowerPlan = true;
        PowerPlanStatus = "Restoring saved Windows power plan...";
        try
        {
            var restored = await _windowsTools.RestorePowerPlanAsync();
            PowerPlanStatus = $"Restored power plan {restored}";
        }
        finally
        {
            IsApplyingPowerPlan = false;
        }
    }

    private void RestoreDefaults()
    {
        if (!_interaction.Confirm("Restore defaults", "Reset BOSS PC MANAGER preferences to the default dark theme? Windows settings are not changed."))
            return;
        IsLightTheme = false;
        StatusMessage = "Application preferences restored";
    }

    private async Task RunSafelyAsync(string operation, Func<Task> action)
    {
        try { await action(); }
        catch (Exception exception)
        {
            AppLogger.Write($"{operation} failed", exception);
            StatusMessage = $"{operation} failed: {exception.Message}";
            _interaction.Notify(operation, exception.Message);
        }
    }

    private sealed record SystemReport(
        DateTimeOffset GeneratedAtUtc,
        string Product,
        SystemSnapshot System,
        IReadOnlyList<NetworkAdapterInfo> NetworkAdapters);

    public void Dispose()
    {
        _monitorTimer.Stop();
        _monitor.Dispose();
    }
}
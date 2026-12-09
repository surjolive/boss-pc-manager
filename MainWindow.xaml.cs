using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using BossPcManager.Models;
using BossPcManager.Services;
using BossPcManager.ViewModels;
using Button = System.Windows.Controls.Button;
using DataGrid = System.Windows.Controls.DataGrid;
using TextBox = System.Windows.Controls.TextBox;
using Brush = System.Windows.Media.Brush;

namespace BossPcManager;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<string, Button> _navigationButtons = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Forms.NotifyIcon? _notifyIcon;
    private Forms.ToolStripMenuItem? _trayStatusItem;
    private TrayPopupWindow? _trayPopup;
    private bool _exitRequested;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel(new WpfUserInteraction());
        DataContext = _viewModel;
        _viewModel.PropertyChanged += ViewModelPropertyChanged;
        InitializeSystemTray();
        BuildNavigation();
        ApplyTheme();
        ShowPage(_viewModel.CurrentPage);
        UpdateClock();
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && !_exitRequested)
                HideToTray();
        };
        Closing += MainWindowClosing;
    }

    private void ViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPage))
        {
            ShowPage(_viewModel.CurrentPage);
            UpdateNavigationSelection();
        }
        else if (e.PropertyName == nameof(MainViewModel.IsLightTheme))
            ApplyTheme();
        else if (e.PropertyName == nameof(MainViewModel.Snapshot))
            UpdateTrayStatus();
    }

    private void InitializeSystemTray()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate application executable.");
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(executable)
                   ?? throw new InvalidOperationException("Could not load application icon.");
        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = icon,
            Text = "BOSS PC MANAGER",
            Visible = true
        };
        _trayStatusItem = new Forms.ToolStripMenuItem("Reading system status...") { Enabled = false };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_trayStatusItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Scan junk (preview)", null, (_, _) => Dispatcher.BeginInvoke(ScanCleanerInTray));
        menu.Items.Add("Performance profile", null, (_, _) => Dispatcher.BeginInvoke(ApplyBoostInTray));
        menu.Items.Add("Show processes", null, (_, _) => Dispatcher.BeginInvoke(ShowProcessesInTray));
        menu.Items.Add("Export system report", null, (_, _) => Dispatcher.BeginInvoke(ExportReportInTray));
        menu.Items.Add("Open full PC Manager", null, (_, _) => Dispatcher.BeginInvoke(OpenManager));
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.BeginInvoke(RequestExit));
        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.BeginInvoke(ShowTrayPopup);
        };
        _notifyIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowTrayPopup);
        UpdateTrayStatus();
    }

    private void UpdateTrayStatus()
    {
        var snapshot = _viewModel.Snapshot;
        var cpu = snapshot?.CpuUsage ?? "CPU unavailable";
        var memory = snapshot?.MemoryUsage ?? "RAM unavailable";
        var summary = $"BOSS PC MANAGER | CPU {cpu} | RAM {memory}";
        if (_notifyIcon is not null)
            _notifyIcon.Text = summary.Length <= 63 ? summary : summary[..63];
        if (_trayStatusItem is not null)
            _trayStatusItem.Text = $"CPU {cpu}    |    RAM {memory}";
    }

    public void ShowTrayPopup()
    {
        if (_trayPopup is { IsVisible: true })
        {
            _trayPopup.Activate();
            return;
        }

        CloseTrayPopup();
        _trayPopup = new TrayPopupWindow(_viewModel, OpenManager, ScanCleanerInTray, RequestExit);
        _trayPopup.Closed += (_, _) => _trayPopup = null;
        _trayPopup.Show();
        AppLogger.Write("System tray quick panel opened");
    }

    private void ScanCleanerInTray()
    {
        ShowTrayPopup();
        _trayPopup?.ShowSection("Cleaner");
        _viewModel.ScanCleanerCommand.Execute(null);
    }

    private void ApplyBoostInTray()
    {
        ShowTrayPopup();
        _trayPopup?.ShowSection("Boost");
        _viewModel.GamingModeCommand.Execute(null);
    }

    private void ShowProcessesInTray()
    {
        ShowTrayPopup();
        _trayPopup?.ShowSection("Processes");
        _viewModel.RefreshProcessesCommand.Execute(null);
    }

    private void ExportReportInTray()
    {
        ShowTrayPopup();
        _trayPopup?.ShowSection("Overview");
        _viewModel.ExportSystemReportCommand.Execute(null);
    }

    private void OpenManager()
    {
        CloseTrayPopup();
        ShowInTaskbar = true;
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        CloseTrayPopup();
        ShowInTaskbar = false;
        Hide();
    }

    private void CloseTrayPopup()
    {
        var popup = _trayPopup;
        _trayPopup = null;
        popup?.Close();
    }

    private void MainWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_exitRequested)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _clockTimer.Stop();
        _viewModel.Dispose();
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        _trayPopup?.Close();
    }

    private void RequestExit()
    {
        _exitRequested = true;
        Close();
    }

    private void BuildNavigation()
    {
        foreach (var page in _viewModel.Pages)
        {
            var button = new Button
            {
                Content = page,
                Command = _viewModel.NavigateCommand,
                CommandParameter = page,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 5),
                Padding = new Thickness(12, 10, 12, 10),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = (Brush)Application.Current.Resources["TextMuted"]
            };
            button.SetResourceReference(Control.ForegroundProperty, "TextMuted");
            Navigation.Children.Add(button);
            _navigationButtons[page] = button;
        }
        UpdateNavigationSelection();
    }

    private void UpdateNavigationSelection()
    {
        foreach (var (page, button) in _navigationButtons)
        {
            if (page == _viewModel.CurrentPage)
            {
                button.SetResourceReference(Control.BackgroundProperty, "SurfaceSelected");
                button.SetResourceReference(Control.ForegroundProperty, "Accent");
                button.SetResourceReference(Control.BorderBrushProperty, "SurfaceBorder");
                button.BorderThickness = new Thickness(1);
            }
            else
            {
                button.Background = Brushes.Transparent;
                button.SetResourceReference(Control.ForegroundProperty, "TextMuted");
                button.BorderBrush = Brushes.Transparent;
                button.BorderThickness = new Thickness(0);
            }
        }
    }

    private void ShowPage(string page)
    {
        PageContent.Content = page switch
        {
            "Dashboard" => CreateDashboard(),
            "PC Cleaner" => CreateCleaner(),
            "PC Boost" => CreatePcBoost(),
            "Hardware" => CreateHardware(),
            "Processes" => CreateProcesses(),
            "Startup" => CreateStartup(),
            "Gaming Mode" => CreateGamingMode(),
            "Network" => CreateNetwork(),
            "Windows Tools" => CreateWindowsTools(),
            "App Manager" => CreateAppManager(),
            "Security" => CreateSecurity(),
            "Storage" => CreateStorage(),
            "Settings" => CreateSettings(),
            _ => CreateDashboard()
        };
    }

    private UIElement CreateDashboard()
    {
        var root = PageStack();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var greeting = new StackPanel();
        greeting.Children.Add(new TextBlock { Text = "Device overview", FontSize = 22, FontWeight = FontWeights.SemiBold });
        greeting.Children.Add(BoundText("{0}  /  Windows system monitor", "Snapshot.ComputerName", muted: true));
        header.Children.Add(greeting);
        var liveStatus = new TextBlock { Text = "LIVE MONITORING", FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        liveStatus.SetResourceReference(Control.ForegroundProperty, "Accent");
        DockPanel.SetDock(liveStatus, Dock.Right);
        header.Children.Add(liveStatus);
        root.Children.Add(header);
        root.Children.Add(UsageGrid());
        root.Children.Add(SectionHeader("Sensors and activity", "Live readings from Windows and supported hardware sensors."));
        root.Children.Add(MetricGrid(
            ("CPU TEMPERATURE", "CpuTemperature", "LibreHardwareMonitor sensor"),
            ("GPU LOAD", "Snapshot.GpuUsage", "Unavailable when no sensor is exposed"),
            ("GPU TEMPERATURE", "GpuTemperature", "LibreHardwareMonitor sensor"),
            ("BOARD", "Snapshot.MotherboardName", "Hardware information"),
            ("DISK TEMPERATURE", "Snapshot.DiskTemperature", "Unavailable when not supported"),
            ("DOWNLOAD", "Snapshot.DownloadRate", "Current adapter throughput"),
            ("UPLOAD", "Snapshot.UploadRate", "Current adapter throughput"),
            ("UPTIME", "Snapshot.Uptime", "Time since Windows started")));

        var details = Card();
        var detailGrid = new Grid();
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition());
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition());
        var system = new StackPanel();
        system.Children.Add(Heading("HARDWARE"));
        system.Children.Add(BoundText("Computer:  {0}", "Snapshot.ComputerName"));
        system.Children.Add(BoundText("Processor:  {0}", "Snapshot.CpuName"));
        system.Children.Add(BoundText("Graphics:  {0}", "Snapshot.GpuName"));
        var windows = new StackPanel();
        windows.Children.Add(Heading("WINDOWS"));
        windows.Children.Add(BoundText("Version:  {0}", "Snapshot.WindowsVersion"));
        windows.Children.Add(BoundText("App privilege:  {0}", "Snapshot.AdministratorStatus"));
        Grid.SetColumn(windows, 1);
        detailGrid.Children.Add(system);
        detailGrid.Children.Add(windows);
        details.Child = detailGrid;
        root.Children.Add(details);

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(CommandButton("Open PC Cleaner", nameof(MainViewModel.NavigateCommand), "PC Cleaner", accent: true));
        actions.Children.Add(CommandButton("Performance profile", nameof(MainViewModel.GamingModeCommand)));
        actions.Children.Add(CommandButton("Export system report", nameof(MainViewModel.ExportSystemReportCommand)));
        actions.Children.Add(CommandButton("Check Windows security", nameof(MainViewModel.CheckSecurityCommand)));
        root.Children.Add(actions);
        return root;
    }

    private UIElement UsageGrid()
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 12) };
        grid.Children.Add(UsageCard("PROCESSOR", "CPU", "Snapshot.CpuUsage", "CPU activity", "Accent"));
        grid.Children.Add(UsageCard("MEMORY", "RAM", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail", "AccentSecondary"));
        grid.Children.Add(UsageCard("SYSTEM DRIVE", "SSD", "Snapshot.SystemDriveUsage", "Snapshot.SystemDriveDetail", "Accent"));
        return grid;
    }

    private Border UsageCard(string title, string abbreviation, string valuePath, string detailPath, string accentKey)
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, 10, 10);
        card.MinHeight = 142;
        var stack = new StackPanel();
        var heading = new Grid();
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var mark = new TextBlock { Text = abbreviation, FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        mark.SetResourceReference(Control.ForegroundProperty, accentKey);
        heading.Children.Add(mark);
        var name = new TextBlock { Text = title, FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        name.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(name, 1);
        heading.Children.Add(name);
        stack.Children.Add(heading);
        var value = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 2) };
        value.SetBinding(TextBlock.TextProperty, new Binding(valuePath));
        stack.Children.Add(value);
        var detail = new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        detail.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        detail.SetBinding(TextBlock.TextProperty, new Binding(detailPath));
        stack.Children.Add(detail);
        var progress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6, Margin = new Thickness(0, 12, 0, 0) };
        progress.SetResourceReference(Control.ForegroundProperty, accentKey);
        progress.SetResourceReference(Control.BackgroundProperty, "SurfaceRaised");
        progress.SetBinding(ProgressBar.ValueProperty, new Binding(valuePath) { Converter = PercentageConverter.Instance });
        progress.SetBinding(VisibilityProperty, new Binding(valuePath) { Converter = PercentageVisibilityConverter.Instance });
        stack.Children.Add(progress);
        card.Child = stack;
        return card;
    }

    private UIElement CreateCleaner()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("PC Cleaner", "Only known temporary, browser-cache, thumbnail-cache and crash-dump files are scanned."));
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        commands.Children.Add(CommandButton("Scan and preview", nameof(MainViewModel.ScanCleanerCommand), accent: true));
        commands.Children.Add(CommandButton("Delete selected", nameof(MainViewModel.DeleteSelectedCommand)));
        root.Children.Add(commands);
        root.Children.Add(BoundText("CleanerStatus", "CleanerStatus", muted: true));
        root.Children.Add(CreateGrid(nameof(MainViewModel.CleanerCandidates), 430,
            new DataGridCheckBoxColumn { Header = "Remove", Binding = new Binding("IsSelected") { Mode = BindingMode.TwoWay }, Width = 65, IsReadOnly = false },
            TextColumn("Category", "Category", 150),
            TextColumn("File", "Path", new DataGridLength(1, DataGridLengthUnitType.Star)),
            new DataGridTextColumn { Header = "Size", Binding = new Binding("Size") { StringFormat = "{}{0:N0} B" }, Width = 110 }));
        return root;
    }

    private UIElement CreatePcBoost()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("PC Boost", "Use reversible Windows power-plan settings. No services or security controls are disabled."));
        root.Children.Add(MetricGrid(
            ("MEMORY IN USE", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail"),
            ("CPU LOAD", "Snapshot.CpuUsage", "Live Windows counter"),
            ("SYSTEM DRIVE", "Snapshot.SystemDriveUsage", "Snapshot.SystemDriveDetail")));
        var profile = Card();
        var profileStack = new StackPanel();
        profileStack.Children.Add(Heading("PERFORMANCE PROFILE"));
        profileStack.Children.Add(new TextBlock { Text = "Switch to Windows High performance and save the current power plan for restoration.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextMuted"), Margin = new Thickness(0, 4, 0, 14) });
        profileStack.Children.Add(BoundText("PowerPlanStatus", "PowerPlanStatus", muted: true));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        controls.Children.Add(CommandButton("Enable performance profile", nameof(MainViewModel.GamingModeCommand), accent: true));
        controls.Children.Add(CommandButton("Restore previous plan", nameof(MainViewModel.RestorePowerPlanCommand)));
        profileStack.Children.Add(controls);
        profile.Child = profileStack;
        root.Children.Add(profile);
        return root;
    }

    private UIElement CreateHardware()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Hardware monitor", "Live samples update every two seconds. Missing sensor values are shown as unavailable."));
        root.Children.Add(MetricGrid(
            ("PROCESSOR", "Snapshot.CpuName", "Snapshot.CpuUsage"),
            ("CPU TEMPERATURE", "CpuTemperature", "Hardware sensor"),
            ("GRAPHICS", "Snapshot.GpuName", "Snapshot.GpuUsage"),
            ("GPU TEMPERATURE", "GpuTemperature", "Hardware sensor"),
            ("MOTHERBOARD", "Snapshot.MotherboardName", "LibreHardwareMonitor"),
            ("DISK TEMPERATURE", "Snapshot.DiskTemperature", "Storage sensor"),
            ("MEMORY", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail"),
            ("SYSTEM DRIVE", "Snapshot.SystemDriveUsage", "Snapshot.SystemDriveDetail")));
        root.Children.Add(CreateGraph("CPU utilization", _viewModel.CpuHistory, "Accent"));
        root.Children.Add(CreateGraph("Memory utilization", _viewModel.MemoryHistory, "AccentSecondary"));
        if (_viewModel.GpuHistory.Count > 0)
            root.Children.Add(CreateGraph("GPU utilization", _viewModel.GpuHistory, "Accent"));
        return root;
    }

    private UIElement CreateProcesses()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Process manager", "CPU is sampled over time; stopping a process is limited to your current user session."));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        controls.Children.Add(BoundTextBox("ProcessFilter", "Search processes"));
        controls.Children.Add(CommandButton("Refresh", nameof(MainViewModel.RefreshProcessesCommand), accent: true));
        var grid = CreateGrid(nameof(MainViewModel.ProcessesView), 470,
            TextColumn("Process", "Name", 190),
            TextColumn("PID", "Id", 75),
            TextColumn("CPU", "Cpu", 85),
            TextColumn("Memory", "Memory", 100),
            TextColumn("Access", "Protection", 100));
        controls.Children.Add(CommandButtonForSelection("End selected", nameof(MainViewModel.StopProcessCommand), grid));
        root.Children.Add(controls);
        root.Children.Add(grid);
        return root;
    }

    private UIElement CreateStartup()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Startup manager", "Current-user Run registry entries only. Impact ratings are not estimated."));
        var grid = CreateGrid(nameof(MainViewModel.StartupEntries), 470,
            TextColumn("Application", "Name", 180),
            TextColumn("Launch command", "Command", new DataGridLength(1, DataGridLengthUnitType.Star)));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        controls.Children.Add(CommandButton("Refresh", nameof(MainViewModel.RefreshStartupCommand)));
        controls.Children.Add(CommandButtonForSelection("Disable selected", nameof(MainViewModel.DisableStartupCommand), grid));
        controls.Children.Add(CommandButton("Restore disabled entries", nameof(MainViewModel.RestoreStartupCommand)));
        root.Children.Add(controls);
        root.Children.Add(grid);
        return root;
    }

    private UIElement CreateGamingMode()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Gaming mode", "Changes only the Windows power plan. No background apps are paused and no security settings are altered."));
        root.Children.Add(MetricGrid(
            ("CPU", "Snapshot.CpuUsage", "Snapshot.CpuName"),
            ("GPU", "Snapshot.GpuUsage", "Snapshot.GpuName"),
            ("MEMORY", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail")));
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(Heading("REVERSIBLE SESSION PROFILE"));
        stack.Children.Add(new TextBlock { Text = "The current power plan is saved before switching. Restore it after your session to return Windows to the saved plan.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextMuted"), Margin = new Thickness(0, 6, 0, 14) });
        stack.Children.Add(BoundText("PowerPlanStatus", "PowerPlanStatus", muted: true));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(CommandButton("Start gaming profile", nameof(MainViewModel.GamingModeCommand), accent: true));
        buttons.Children.Add(CommandButton("Restore saved plan", nameof(MainViewModel.RestorePowerPlanCommand)));
        stack.Children.Add(buttons);
        card.Child = stack;
        root.Children.Add(card);
        return root;
    }

    private UIElement CreateNetwork()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Network tools", "Ping and DNS operations use Windows networking APIs. Speed test traffic is sent to Cloudflare."));
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(Heading("CONNECTIVITY"));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 8) };
        controls.Children.Add(BoundTextBox("NetworkHost", "Host or IP address"));
        controls.Children.Add(CommandButton("Ping", nameof(MainViewModel.PingCommand), accent: true));
        controls.Children.Add(CommandButton("Speed test", nameof(MainViewModel.SpeedTestCommand)));
        controls.Children.Add(CommandButton("Flush DNS", nameof(MainViewModel.FlushDnsCommand)));
        stack.Children.Add(controls);
        stack.Children.Add(BoundText("NetworkResult", "NetworkResult", muted: true));
        card.Child = stack;
        root.Children.Add(card);
        var adapterHeader = new DockPanel { Margin = new Thickness(0, 12, 0, 8) };
        adapterHeader.Children.Add(Heading("NETWORK ADAPTERS"));
        var refreshAdapters = CommandButton("Refresh", nameof(MainViewModel.RefreshAdaptersCommand));
        DockPanel.SetDock(refreshAdapters, Dock.Right);
        adapterHeader.Children.Add(refreshAdapters);
        root.Children.Add(adapterHeader);
        root.Children.Add(CreateGrid(nameof(MainViewModel.NetworkAdapters), 300,
            TextColumn("Adapter", "Name", 180),
            TextColumn("Status", "Status", 100),
            TextColumn("Link", "Speed", 100),
            TextColumn("IP addresses", "Addresses", new DataGridLength(1, DataGridLengthUnitType.Star))));
        return root;
    }

    private UIElement CreateWindowsTools()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Windows tools", "Repair commands open a separate elevated console only after confirmation."));
        var shortcuts = Card();
        var grid = new UniformGrid { Columns = 3 };
        grid.Children.Add(CommandButton("Windows Update", nameof(MainViewModel.OpenWindowsToolCommand), "windows-update"));
        grid.Children.Add(CommandButton("System Restore", nameof(MainViewModel.OpenWindowsToolCommand), "system-restore"));
        grid.Children.Add(CommandButton("Disk Cleanup", nameof(MainViewModel.OpenWindowsToolCommand), "disk-cleanup"));
        grid.Children.Add(CommandButton("Event Viewer", nameof(MainViewModel.OpenWindowsToolCommand), "event-viewer"));
        grid.Children.Add(CommandButton("Task Manager", nameof(MainViewModel.OpenWindowsToolCommand), "task-manager"));
        grid.Children.Add(CommandButton("Network Settings", nameof(MainViewModel.OpenWindowsToolCommand), "network-settings"));
        grid.Children.Add(CommandButton("Windows Security", nameof(MainViewModel.OpenWindowsToolCommand), "windows-security"));
        shortcuts.Child = grid;
        root.Children.Add(shortcuts);
        root.Children.Add(SectionHeader("SYSTEM REPAIR", "These commands can take several minutes and may require an internet connection."));
        var repairs = new StackPanel { Orientation = Orientation.Horizontal };
        repairs.Children.Add(CommandButton("SFC /scannow", nameof(MainViewModel.RunRepairCommand), "sfc", true));
        repairs.Children.Add(CommandButton("DISM CheckHealth", nameof(MainViewModel.RunRepairCommand), "dism-check"));
        repairs.Children.Add(CommandButton("DISM RestoreHealth", nameof(MainViewModel.RunRepairCommand), "dism-repair"));
        root.Children.Add(repairs);
        return root;
    }

    private UIElement CreateAppManager()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("App manager", "Installed applications are read from Windows uninstall records. Windows handles uninstall operations."));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        controls.Children.Add(BoundTextBox("ApplicationFilter", "Search applications"));
        controls.Children.Add(CommandButton("Load installed apps", nameof(MainViewModel.RefreshApplicationsCommand), accent: true));
        var grid = CreateGrid(nameof(MainViewModel.ApplicationsView), 470,
            TextColumn("Application", "Name", 280),
            TextColumn("Version", "Version", 120),
            TextColumn("Publisher", "Publisher", new DataGridLength(1, DataGridLengthUnitType.Star)));
        controls.Children.Add(CommandButtonForSelection("Open uninstall settings", nameof(MainViewModel.OpenUninstallerCommand), grid));
        root.Children.Add(controls);
        root.Children.Add(grid);
        return root;
    }

    private UIElement CreateSecurity()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Security center", "Status is queried from Windows Defender and Windows Firewall. This app is not antivirus software."));
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(CommandButton("Check Windows security status", nameof(MainViewModel.CheckSecurityCommand), accent: true));
        stack.Children.Add(CreateGrid(nameof(MainViewModel.SecurityStatuses), 280,
            TextColumn("Component", "Key", 220),
            TextColumn("Windows status", "Value", 160)));
        stack.Children.Add(CommandButton("Open Windows Security", nameof(MainViewModel.OpenWindowsToolCommand), "windows-security"));
        card.Child = stack;
        root.Children.Add(card);
        return root;
    }

    private UIElement CreateStorage()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Storage manager", "Scans are read-only, skip reparse points, and are limited to 100,000 files."));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        controls.Children.Add(BoundText("StorageFolder", "StorageFolder", muted: true));
        controls.Children.Add(CommandButton("Choose folder", nameof(MainViewModel.PickStorageFolderCommand)));
        root.Children.Add(controls);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        actions.Children.Add(CommandButton("Find files over 100 MB", nameof(MainViewModel.FindLargeFilesCommand), accent: true));
        actions.Children.Add(CommandButton("Find duplicates", nameof(MainViewModel.FindDuplicatesCommand)));
        actions.Children.Add(CommandButton("Find empty folders", nameof(MainViewModel.FindEmptyFoldersCommand)));
        root.Children.Add(actions);
        root.Children.Add(CreateGrid(nameof(MainViewModel.StorageResults), 420,
            TextColumn("Type", "Kind", 120),
            TextColumn("Path", "Path", new DataGridLength(1, DataGridLengthUnitType.Star)),
            new DataGridTextColumn { Header = "Size", Binding = new Binding("Size") { StringFormat = "{}{0:N0} B" }, Width = 110 }));
        return root;
    }

    private UIElement CreateSettings()
    {
        var root = PageStack();
        root.Children.Add(SectionHeader("Settings", "Application preferences are stored in your local user profile."));
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(Heading("APPEARANCE"));
        stack.Children.Add(new TextBlock { Text = "Current theme: " + (_viewModel.IsLightTheme ? "Light" : "Dark"), Foreground = Brush("TextMuted"), Margin = new Thickness(0, 8, 0, 10) });
        stack.Children.Add(CommandButton("Toggle light / dark theme", nameof(MainViewModel.ToggleThemeCommand), accent: true));
        stack.Children.Add(Heading("APPLICATION"));
        stack.Children.Add(new TextBlock { Text = "BOSS PC MANAGER 1.0.0\nYour PC. Your Power. Your Control.\nDeveloper: SURJO LIVE", Foreground = Brush("TextMuted"), Margin = new Thickness(0, 8, 0, 14), LineHeight = 24 });
        stack.Children.Add(CommandButton("Restore default preferences", nameof(MainViewModel.RestoreDefaultsCommand)));
        card.Child = stack;
        root.Children.Add(card);
        return root;
    }

    private UIElement MetricGrid(params (string Label, string Value, string Detail)[] metrics)
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var metric in metrics)
        {
            var card = Card();
            card.Margin = new Thickness(0, 0, 10, 10);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = metric.Label, Foreground = Brush("TextMuted"), FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var value = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            value.SetBinding(TextBlock.TextProperty, new Binding(metric.Value));
            stack.Children.Add(value);
            var detail = new TextBlock { Foreground = Brush("TextMuted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) };
            detail.SetBinding(TextBlock.TextProperty, new Binding(metric.Detail));
            stack.Children.Add(detail);
            card.Child = stack;
            grid.Children.Add(card);
        }
        return grid;
    }

    private FrameworkElement CreateGraph(string title, ObservableCollection<double> values, string accentKey)
    {
        var card = Card();
        var stack = new StackPanel();
        stack.Children.Add(Heading(title.ToUpperInvariant()));
        var canvas = new Canvas { Height = 115, Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true };
        canvas.SetResourceReference(Panel.BackgroundProperty, "Surface");
        var line = new Polyline { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        line.SetResourceReference(Shape.StrokeProperty, accentKey);
        canvas.Children.Add(line);
        void Draw(object? sender, EventArgs e)
        {
            var points = new PointCollection();
            if (canvas.ActualWidth > 0 && values.Count > 1)
            {
                for (var index = 0; index < values.Count; index++)
                {
                    var x = index * canvas.ActualWidth / (values.Count - 1);
                    var y = canvas.ActualHeight - values[index] * canvas.ActualHeight / 100;
                    points.Add(new Point(x, y));
                }
            }
            line.Points = points;
        }
        canvas.SizeChanged += Draw;
        NotifyCollectionChangedEventHandler collectionChanged = (_, _) => Draw(null, EventArgs.Empty);
        values.CollectionChanged += collectionChanged;
        canvas.Unloaded += (_, _) => values.CollectionChanged -= collectionChanged;
        stack.Children.Add(canvas);
        stack.Children.Add(new TextBlock { Text = "0%                                      50%                                      100%", Foreground = Brush("TextMuted"), FontSize = 9 });
        card.Child = stack;
        return card;
    }

    private DataGrid CreateGrid(string sourcePath, double height, params DataGridColumn[] columns)
    {
        var grid = new DataGrid { Height = height, Margin = new Thickness(0, 4, 0, 8), SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(sourcePath));
        foreach (var column in columns)
            grid.Columns.Add(column);
        if (columns.Any(column => column is DataGridCheckBoxColumn))
        {
            grid.IsReadOnly = false;
            foreach (var column in columns.OfType<DataGridTextColumn>())
                column.IsReadOnly = true;
        }
        return grid;
    }

    private DataGridTextColumn TextColumn(string header, string binding, double width) =>
        TextColumn(header, binding, new DataGridLength(width));

    private DataGridTextColumn TextColumn(string header, string binding, DataGridLength width) =>
        new() { Header = header, Binding = new Binding(binding), Width = width, IsReadOnly = true };

    private Button CommandButton(string text, string commandPath, string? parameter = null, bool accent = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center };
        button.SetBinding(Button.CommandProperty, new Binding(commandPath));
        if (parameter is not null)
            button.CommandParameter = parameter;
        if (accent)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Accent");
            button.Foreground = Brushes.White;
            button.BorderBrush = Brushes.Transparent;
        }
        return button;
    }

    private Button CommandButtonForSelection(string text, string commandPath, DataGrid grid)
    {
        var button = CommandButton(text, commandPath);
        button.SetBinding(Button.CommandParameterProperty, new Binding(nameof(DataGrid.SelectedItem)) { Source = grid });
        return button;
    }

    private TextBox BoundTextBox(string path, string placeholder)
    {
        var box = new TextBox { MinWidth = 210, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(9, 7, 9, 7), ToolTip = placeholder };
        box.SetResourceReference(Control.BackgroundProperty, "SurfaceRaised");
        box.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        box.SetResourceReference(Control.BorderBrushProperty, "SurfaceBorder");
        box.SetBinding(TextBox.TextProperty, new Binding(path) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        return box;
    }

    private TextBlock BoundText(string label, string path, bool muted = false)
    {
        var text = new TextBlock { Margin = new Thickness(0, 4, 14, 4), TextTrimming = TextTrimming.CharacterEllipsis };
        text.SetBinding(TextBlock.TextProperty, new Binding(path) { StringFormat = label.Contains("{0}") ? label : null });
        if (muted)
            text.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        return text;
    }

    private TextBlock Heading(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeights.SemiBold,
        Foreground = Brush("TextPrimary"),
        Margin = new Thickness(0, 0, 0, 4)
    };

    private StackPanel PageStack() => new() { Margin = new Thickness(0, 0, 6, 14) };

    private UIElement SectionHeader(string title, string subtitle)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
        var description = new TextBlock { Text = subtitle, Foreground = Brush("TextMuted"), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        stack.Children.Add(description);
        return stack;
    }

    private Border Card()
    {
        var card = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 10) };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "SurfaceBorder");
        return card;
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private void ApplyTheme()
    {
        var palette = _viewModel.IsLightTheme
            ? new Dictionary<string, string> { ["Canvas"] = "#F1F4F8", ["Surface"] = "#FFFFFF", ["SurfaceRaised"] = "#E7EDF3", ["TextPrimary"] = "#17202B", ["TextMuted"] = "#5B6777", ["Accent"] = "#0078D4", ["AccentSecondary"] = "#6B58B8", ["SurfaceSelected"] = "#DCECF8", ["SurfaceBorder"] = "#D8E0E8" }
            : new Dictionary<string, string> { ["Canvas"] = "#10131A", ["Surface"] = "#171B25", ["SurfaceRaised"] = "#202634", ["TextPrimary"] = "#F2F5FA", ["TextMuted"] = "#9AA6B8", ["Accent"] = "#39B9FF", ["AccentSecondary"] = "#8A7CFF", ["SurfaceSelected"] = "#20394D", ["SurfaceBorder"] = "#30394A" };
        foreach (var (key, hex) in palette)
            Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        if (PageContent is not null)
            ShowPage(_viewModel.CurrentPage);
        UpdateNavigationSelection();
    }

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("ddd, MMM d  |  h:mm tt");
}

internal sealed class PercentageConverter : IValueConverter
{
    public static PercentageConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is string text && text.EndsWith('%') &&
            double.TryParse(text[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var percent))
            return Math.Clamp(percent, 0, 100);
        return 0d;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

internal sealed class PercentageVisibilityConverter : IValueConverter
{
    public static PercentageVisibilityConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        value is string text && text.EndsWith('%') ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
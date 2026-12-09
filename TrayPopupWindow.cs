using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using BossPcManager.Models;
using BossPcManager.Services;
using BossPcManager.ViewModels;
using Button = System.Windows.Controls.Button;

namespace BossPcManager;

public sealed class TrayPopupWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Action _openManager;
    private readonly Action _scanCleaner;
    private readonly Action _exitApp;
    private readonly ContentControl _sectionContent = new();
    private readonly Dictionary<string, Button> _sectionButtons = new(StringComparer.Ordinal);
    private string _currentSection = "Overview";

    public TrayPopupWindow(MainViewModel viewModel, Action openManager, Action scanCleaner, Action exitApp)
    {
        _viewModel = viewModel;
        _openManager = openManager;
        _scanCleaner = scanCleaner;
        _exitApp = exitApp;
        Title = "BOSS PC MANAGER quick status";
        Width = 450;
        Height = 590;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        DataContext = viewModel;

        var panel = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Opacity = 0.28 }
        };
        panel.SetResourceReference(Border.BackgroundProperty, "Surface");
        panel.SetResourceReference(Border.BorderBrushProperty, "SurfaceBorder");

        var layout = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var close = new Button { Content = "Close", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(8, 0, 0, 0) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);

        var titleStack = new StackPanel();
        var title = new TextBlock { Text = "BOSS PC MANAGER", FontSize = 14, FontWeight = FontWeights.Bold };
        title.SetResourceReference(Control.ForegroundProperty, "Accent");
        titleStack.Children.Add(title);
        var subtitle = new TextBlock { Text = "LIVE DEVICE STATUS", FontSize = 9, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 0) };
        subtitle.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        titleStack.Children.Add(subtitle);
        header.Children.Add(titleStack);
        layout.Children.Add(header);

        var navigation = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 12) };
        AddSectionButton(navigation, "Overview", "Overview");
        AddSectionButton(navigation, "Cleaner", "Cleaner");
        AddSectionButton(navigation, "Processes", "Processes");
        AddSectionButton(navigation, "Boost", "Boost");
        layout.Children.Add(navigation);

        var contentScroll = new ScrollViewer
        {
            Height = 420,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _sectionContent
        };
        layout.Children.Add(contentScroll);

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var openFull = ActionButton("Open full manager", accent: true);
        openFull.Click += (_, _) => _openManager();
        DockPanel.SetDock(openFull, Dock.Left);
        footer.Children.Add(openFull);
        var attribution = new TextBlock { Text = "SURJO LIVE  /  TRAY MONITOR", FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
        attribution.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        DockPanel.SetDock(attribution, Dock.Right);
        footer.Children.Add(attribution);
        layout.Children.Add(footer);
        panel.Child = layout;
        Content = panel;

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 12;
        Top = workArea.Bottom - Height - 12;
        ShowSection("Overview");
    }

    public void ShowSection(string section)
    {
        _currentSection = section;
        _sectionContent.Content = section switch
        {
            "Cleaner" => CreateCleanerSection(),
            "Processes" => CreateProcessesSection(),
            "Boost" => CreateBoostSection(),
            _ => CreateOverviewSection()
        };
        UpdateSectionButtons();
    }

    private void AddSectionButton(UniformGrid host, string label, string section)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 5, 0), Padding = new Thickness(7, 7, 7, 7) };
        button.Click += (_, _) => ShowSection(section);
        host.Children.Add(button);
        _sectionButtons[section] = button;
    }

    private void UpdateSectionButtons()
    {
        foreach (var (section, button) in _sectionButtons)
        {
            if (section == _currentSection)
            {
                button.SetResourceReference(Control.BackgroundProperty, "SurfaceSelected");
                button.SetResourceReference(Control.ForegroundProperty, "Accent");
            }
            else
            {
                button.SetResourceReference(Control.BackgroundProperty, "SurfaceRaised");
                button.SetResourceReference(Control.ForegroundProperty, "TextMuted");
            }
        }
    }

    private UIElement CreateOverviewSection()
    {
        var stack = new StackPanel();
        var machineName = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
        machineName.SetBinding(TextBlock.TextProperty, new Binding("Snapshot.ComputerName"));
        stack.Children.Add(machineName);
        stack.Children.Add(MetricLine("Processor", "Snapshot.CpuUsage", "Snapshot.CpuTemperature"));
        stack.Children.Add(MetricLine("Memory", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail"));
        stack.Children.Add(MetricLine("Graphics", "Snapshot.GpuUsage", "Snapshot.GpuTemperature"));
        stack.Children.Add(MetricLine("System drive", "Snapshot.SystemDriveUsage", "Snapshot.SystemDriveDetail"));
        stack.Children.Add(SectionHeading("QUICK ACTIONS"));
        var actions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 5, 0, 0) };
        AddAction(actions, "Scan junk", _scanCleaner, accent: true);
        AddSectionAction(actions, "Processes", "Processes");
        AddSectionAction(actions, "Performance profile", "Boost");
        AddAction(actions, "Export system report", () => _viewModel.ExportSystemReportCommand.Execute(null));
        AddAction(actions, "Exit app", _exitApp);
        stack.Children.Add(actions);
        stack.Children.Add(ActivityProgress(nameof(MainViewModel.IsExportingReport)));
        stack.Children.Add(BoundText(nameof(MainViewModel.StatusMessage), muted: true));
        return stack;
    }

    private UIElement CreateCleanerSection()
    {
        var stack = new StackPanel();
        stack.Children.Add(SectionHeading("SAFE FILE PREVIEW"));
        var note = new TextBlock
        {
            Text = "Only approved temporary and cache paths are scanned. Review the listed files before removal.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 10,
            Margin = new Thickness(0, 0, 0, 8)
        };
        note.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        stack.Children.Add(note);
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        commands.Children.Add(CommandButton("Scan again", nameof(MainViewModel.ScanCleanerCommand), accent: true));
        commands.Children.Add(CommandButton("Delete selected", nameof(MainViewModel.DeleteSelectedCommand)));
        stack.Children.Add(commands);
        stack.Children.Add(ActivityProgress(nameof(MainViewModel.IsScanningCleaner)));
        stack.Children.Add(BoundText(nameof(MainViewModel.CleanerStatus), muted: true));
        stack.Children.Add(CreateCleanerGrid());
        return stack;
    }

    private UIElement CreateProcessesSection()
    {
        var stack = new StackPanel();
        stack.Children.Add(SectionHeading("RUNNING PROCESSES"));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var search = new TextBox { MinWidth = 155, Margin = new Thickness(0, 0, 6, 4), ToolTip = "Filter process names" };
        search.SetBinding(TextBox.TextProperty, new Binding(nameof(MainViewModel.ProcessFilter)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        controls.Children.Add(search);
        controls.Children.Add(CommandButton("Refresh", nameof(MainViewModel.RefreshProcessesCommand), accent: true));
        stack.Children.Add(controls);
        stack.Children.Add(ActivityProgress(nameof(MainViewModel.IsRefreshingProcesses)));
        stack.Children.Add(BoundText(nameof(MainViewModel.StatusMessage), muted: true));
        var grid = CreateProcessesGrid();
        stack.Children.Add(grid);
        stack.Children.Add(CommandButtonForSelection("End selected process", nameof(MainViewModel.StopProcessCommand), grid));
        return stack;
    }

    private UIElement CreateBoostSection()
    {
        var stack = new StackPanel();
        stack.Children.Add(SectionHeading("PERFORMANCE PROFILE"));
        var note = new TextBlock
        {
            Text = "Switches only the Windows power plan. Your current plan is saved for restoration; security and background processes are untouched.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 10,
            Margin = new Thickness(0, 0, 0, 10)
        };
        note.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        stack.Children.Add(note);
        stack.Children.Add(MetricLine("Processor", "Snapshot.CpuUsage", "Snapshot.CpuName"));
        stack.Children.Add(MetricLine("Memory", "Snapshot.MemoryUsage", "Snapshot.MemoryDetail"));
        stack.Children.Add(BoundText(nameof(MainViewModel.PowerPlanStatus), muted: true));
        stack.Children.Add(ActivityProgress(nameof(MainViewModel.IsApplyingPowerPlan)));
        stack.Children.Add(CommandButton("Enable performance profile", nameof(MainViewModel.GamingModeCommand), accent: true));
        stack.Children.Add(CommandButton("Restore saved power plan", nameof(MainViewModel.RestorePowerPlanCommand)));
        return stack;
    }

    private DataGrid CreateCleanerGrid()
    {
        var grid = new DataGrid { Height = 250, Margin = new Thickness(0, 4, 0, 5), IsReadOnly = false, SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(MainViewModel.CleanerCandidates)));
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Remove", Binding = new Binding(nameof(CleanerCandidate.IsSelected)) { Mode = BindingMode.TwoWay }, Width = 58, IsReadOnly = false });
        grid.Columns.Add(new DataGridTextColumn { Header = "File", Binding = new Binding(nameof(CleanerCandidate.Path)), Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "Size", Binding = new Binding(nameof(CleanerCandidate.Size)) { StringFormat = "{}{0:N0} B" }, Width = 82, IsReadOnly = true });
        return grid;
    }

    private DataGrid CreateProcessesGrid()
    {
        var grid = new DataGrid { Height = 250, Margin = new Thickness(0, 4, 0, 5), SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(MainViewModel.ProcessesView)));
        grid.Columns.Add(new DataGridTextColumn { Header = "Process", Binding = new Binding(nameof(ProcessEntry.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "CPU", Binding = new Binding(nameof(ProcessEntry.Cpu)), Width = 55, IsReadOnly = true });
        grid.Columns.Add(new DataGridTextColumn { Header = "RAM", Binding = new Binding(nameof(ProcessEntry.Memory)), Width = 72, IsReadOnly = true });
        return grid;
    }

    private Border MetricLine(string label, string valuePath, string detailPath)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var labelText = new TextBlock { Text = label, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        labelText.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        row.Children.Add(labelText);

        var values = new StackPanel();
        var valueText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
        valueText.SetBinding(TextBlock.TextProperty, new Binding(valuePath));
        values.Children.Add(valueText);
        var detailText = new TextBlock { FontSize = 9, TextTrimming = TextTrimming.CharacterEllipsis };
        detailText.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        detailText.SetBinding(TextBlock.TextProperty, new Binding(detailPath));
        values.Children.Add(detailText);
        Grid.SetColumn(values, 1);
        row.Children.Add(values);

        var separator = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -4) };
        separator.SetResourceReference(Border.BackgroundProperty, "SurfaceBorder");
        row.Children.Add(separator);
        Grid.SetColumnSpan(separator, 2);
        Panel.SetZIndex(separator, -1);
        return new Border { Child = row, Padding = new Thickness(0, 0, 0, 3) };
    }

    private Button CommandButton(string text, string commandPath, bool accent = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 2, 6, 5), Padding = new Thickness(8, 7, 8, 7) };
        button.SetBinding(Button.CommandProperty, new Binding(commandPath));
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

    private Button ActionButton(string text, Action action, bool accent = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(2, 2, 6, 5), Padding = new Thickness(8, 7, 8, 7) };
        button.Click += (_, _) => action();
        if (accent)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Accent");
            button.Foreground = Brushes.White;
            button.BorderBrush = Brushes.Transparent;
        }
        return button;
    }

    private void AddAction(UniformGrid host, string text, Action action, bool accent = false) =>
        host.Children.Add(ActionButton(text, action, accent));

    private void AddSectionAction(UniformGrid host, string text, string section) =>
        host.Children.Add(ActionButton(text, () => ShowSection(section)));

    private ProgressBar ActivityProgress(string propertyPath)
    {
        var progress = new ProgressBar { IsIndeterminate = true, Height = 5, Margin = new Thickness(0, 3, 0, 5) };
        progress.SetBinding(VisibilityProperty, new Binding(propertyPath) { Converter = new BooleanToVisibilityConverter() });
        return progress;
    }

    private TextBlock BoundText(string propertyPath, bool muted = false)
    {
        var text = new TextBlock { Margin = new Thickness(0, 3, 0, 6), TextWrapping = TextWrapping.Wrap, FontSize = 10 };
        text.SetBinding(TextBlock.TextProperty, new Binding(propertyPath));
        if (muted)
            text.SetResourceReference(Control.ForegroundProperty, "TextMuted");
        return text;
    }

    private TextBlock SectionHeading(string text)
    {
        var heading = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 8) };
        heading.SetResourceReference(Control.ForegroundProperty, "Accent");
        return heading;
    }

    private Button ActionButton(string text, bool accent = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 7, 0), Padding = new Thickness(11, 8, 11, 8) };
        if (accent)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Accent");
            button.Foreground = Brushes.White;
            button.BorderBrush = Brushes.Transparent;
        }
        return button;
    }
}

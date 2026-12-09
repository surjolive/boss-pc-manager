namespace BossPcManager;

public partial class App : System.Windows.Application
{
	public App()
	{
		DispatcherUnhandledException += (_, args) =>
			BossPcManager.Services.AppLogger.Write("Unhandled WPF dispatcher exception", args.Exception);
		AppDomain.CurrentDomain.UnhandledException += (_, args) =>
			BossPcManager.Services.AppLogger.Write("Unhandled application exception", args.ExceptionObject as Exception);
	}

	protected override void OnStartup(System.Windows.StartupEventArgs e)
	{
		base.OnStartup(e);
		try
		{
			BossPcManager.Services.AppLogger.Write("Application startup: creating main window");
			var window = new MainWindow();
			MainWindow = window;
			if (e.Args.Any(argument => string.Equals(argument, "--show-manager", StringComparison.OrdinalIgnoreCase)))
			{
				window.ShowInTaskbar = true;
				window.Show();
				window.Activate();
				BossPcManager.Services.AppLogger.Write("Application started with the full manager window");
				return;
			}

			window.ShowInTaskbar = false;
			Dispatcher.BeginInvoke(
				System.Windows.Threading.DispatcherPriority.ApplicationIdle,
				new Action(window.ShowTrayPopup));
			BossPcManager.Services.AppLogger.Write("Application started minimized to the system tray");
		}
		catch (Exception exception)
		{
			BossPcManager.Services.AppLogger.Write("Main window startup failed", exception);
			throw;
		}
	}
}
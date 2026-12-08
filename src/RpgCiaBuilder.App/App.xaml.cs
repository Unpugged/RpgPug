using System.IO;
using System.Windows;
using System.Windows.Threading;
using RpgCiaBuilder.App.Services;
using RpgCiaBuilder.App.ViewModels;
using RpgCiaBuilder.Core.Build;

namespace RpgCiaBuilder.App;

public partial class App : Application
{
    private static readonly string CrashLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RpgCiaBuilder", "crash.log");

    private static bool _showingError;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => WriteCrashLog(args.ExceptionObject.ToString());
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog(args.Exception.ToString());
            args.SetObserved();
        };

        // Composition root: the only place that knows about concrete services.
        var viewModel = new MainViewModel(new DialogService(), AppSettings.Load());
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Show();

        // "RpgCiaBuilder.exe <game folder>" or dropping a folder on the exe opens it straight away.
        if (e.Args.Length > 0) viewModel.LoadGame(e.Args[0]);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        WriteCrashLog(e.Exception.ToString());

        // The message box pumps messages, so more errors can arrive while it is open. Show only one at a time;
        // otherwise a repeating error stacks dialogs until the process overflows its stack.
        if (_showingError) return;
        _showingError = true;
        try
        {
            MessageBox.Show(
                $"{e.Exception.Message}\n\nThe full details were saved to:\n{CrashLogPath}",
                "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _showingError = false;
        }
    }

    private static void WriteCrashLog(string? details)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {details}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

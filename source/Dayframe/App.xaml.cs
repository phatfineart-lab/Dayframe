using System.Reflection;
using System.Threading;
using System.Windows;

namespace Dayframe;

public partial class App : System.Windows.Application
{
    private const string InstanceMutexName = @"Local\Dayframe.SingleInstance";
    private const string ShowEventName = @"Local\Dayframe.ShowWidget";
    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    private PhotoImportServer? _photoImportServer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Hosts such as the smoke check create their own window; only the real app enforces one instance.
        if (Assembly.GetEntryAssembly()?.GetName().Name != "Dayframe") return;

        // Two running copies would each save their own in-memory library over the other's changes.
        _instanceMutex = new Mutex(true, InstanceMutexName, out var firstInstance);
        if (!firstInstance)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            _instanceMutex.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        MainWindow window;
        try { window = new MainWindow(); }
        catch (OperationCanceledException) { Shutdown(); return; }
        catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Dayframe could not open your library", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        MainWindow = window;
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => Dispatcher.BeginInvoke(window.ShowFromAnotherLaunch), null, Timeout.Infinite, false);
        if (e.Args.Contains("--after-update")) window.ShowActivated = false;
        window.Show();
        _photoImportServer = new PhotoImportServer(Dispatcher, window.ImportPhotoFromCommand);
        _photoImportServer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _photoImportServer?.Dispose();
        _showWait?.Unregister(null);
        _showEvent?.Dispose();
        if (_instanceMutex != null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }
        base.OnExit(e);
    }
}

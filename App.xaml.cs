using System.Windows;
using System.Windows.Threading;
using DD_LogViewer.Services;

namespace DD_LogViewer;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            Loc.F("ErrUnhandledBody", e.Exception.Message, e.Exception.StackTrace ?? string.Empty),
            Loc.T("ErrUnhandledTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using ServsicPV.Legacy.Views;

namespace ServsicPV.Legacy;

public partial class App : Application
{
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception);
        };

        DispatcherUnhandledException += (s, e) =>
        {
            LogCrash("DispatcherUnhandledException", e.Exception);
            MessageBox.Show($"Erro inesperado: {e.Exception.Message}", "SERVSIC PV Legacy", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };

        var ptBr = new CultureInfo("pt-BR");
        CultureInfo.CurrentCulture = ptBr;
        CultureInfo.CurrentUICulture = ptBr;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var login = new LoginView();
        MainWindow = login;
        login.Show();
    }

    private static void LogCrash(string origem, Exception? ex)
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{origem}] {ex?.Message}\n{ex?.StackTrace}\nInner: {ex?.InnerException?.Message}\n\n");
        }
        catch { }
    }
}

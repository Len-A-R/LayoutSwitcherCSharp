using System.Threading;

namespace LayoutSwitcher;

/// <summary>
/// Точка входа приложения: проверяет single-instance, настраивает WinForms и запускает tray context.
/// </summary>
internal static class Program
{
    private const string MutexName = @"Global\LayoutSwitcher.SingleInstance";

    /// <summary>
    /// STA обязателен для WinForms и UI Automation.
    /// </summary>
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();

        var logger = new Logger();
        Application.ThreadException += (_, args) => logger.Error(args.Exception, "Unhandled UI thread exception.");
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                logger.Error(exception, "Unhandled process exception.");
            }
        };

        Application.Run(new TrayApplicationContext(logger));
    }
}

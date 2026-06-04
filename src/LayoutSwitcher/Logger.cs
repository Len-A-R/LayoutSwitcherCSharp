using System.IO;

namespace LayoutSwitcher;

/// <summary>
/// Простой потокобезопасный логгер в %AppData%\LayoutSwitcher\log.txt.
/// Нужен для диагностики hooks, SendInput, VSCode bridge и операций автозапуска.
/// </summary>
internal sealed class Logger
{
    private readonly object _gate = new();
    private readonly string _logPath;

    public Logger()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LayoutSwitcher");

        Directory.CreateDirectory(directory);
        _logPath = Path.Combine(directory, "log.txt");
    }

    /// <summary>
    /// Записывает информационное событие.
    /// </summary>
    public void Info(string message)
    {
        Write("INFO", message);
    }

    /// <summary>
    /// Записывает ошибку с исключением.
    /// </summary>
    public void Error(Exception exception, string message)
    {
        Write("ERROR", $"{message}{Environment.NewLine}{exception}");
    }

    /// <summary>
    /// Записывает ошибку без исключения.
    /// </summary>
    public void Error(string message)
    {
        Write("ERROR", message);
    }

    /// <summary>
    /// Единая точка записи строки в лог.
    /// </summary>
    private void Write(string level, string message)
    {
        var line = $"{DateTimeOffset.Now:O} [{level}] {message}{Environment.NewLine}";
        lock (_gate)
        {
            File.AppendAllText(_logPath, line);
        }
    }
}

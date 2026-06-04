using System.IO;

namespace LayoutSwitcher.Services;

/// <summary>
/// Устанавливает локальное расширение VSCode Bridge в профиль пользователя.
/// Расширение нужно для преобразования выделенного текста в Monaco/VSCode без обращения к буферу обмена.
/// </summary>
internal sealed class VsCodeExtensionInstallerService
{
    private const string ExtensionFolderName = "layoutswitcher-vscode";
    private readonly Logger _logger;

    public VsCodeExtensionInstallerService(Logger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Копирует расширение из папки приложения в стандартную папку расширений VSCode.
    /// Если исходная папка не найдена, установка пропускается и приложение продолжает работу.
    /// </summary>
    public void InstallOrUpdate()
    {
        try
        {
            var sourceDirectory = FindBundledExtensionDirectory();
            if (sourceDirectory is null)
            {
                _logger.Error("VSCode bridge extension source folder was not found.");
                return;
            }

            // Это стандартная пользовательская папка расширений VSCode; установка не требует прав администратора.
            var targetDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".vscode",
                "extensions",
                ExtensionFolderName);

            CopyDirectory(sourceDirectory, targetDirectory);
            _logger.Info($"VSCode bridge extension installed or updated: {targetDirectory}");
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Failed to install VSCode bridge extension.");
        }
    }

    /// <summary>
    /// Ищет папку расширения сначала рядом с exe, затем выше по дереву проекта для отладочного запуска.
    /// </summary>
    private static string? FindBundledExtensionDirectory()
    {
        var baseDirectory = AppContext.BaseDirectory;
        var candidates = new List<string>
        {
            Path.Combine(baseDirectory, "vscode-extension", ExtensionFolderName)
        };

        var current = new DirectoryInfo(baseDirectory);
        for (var i = 0; i < 8 && current is not null; i++)
        {
            // При запуске из IDE exe лежит в bin, поэтому поднимаемся вверх до корня проекта.
            candidates.Add(Path.Combine(current.FullName, "vscode-extension", ExtensionFolderName));
            current = current.Parent;
        }

        return candidates.FirstOrDefault(IsExtensionDirectory);
    }

    /// <summary>
    /// Проверяет, что папка действительно похожа на VSCode extension.
    /// </summary>
    private static bool IsExtensionDirectory(string directory)
    {
        return Directory.Exists(directory)
            && File.Exists(Path.Combine(directory, "package.json"))
            && File.Exists(Path.Combine(directory, "extension.js"));
    }

    /// <summary>
    /// Копирует файлы расширения, перезаписывая изменившиеся файлы и оставляя лишние пользовательские файлы нетронутыми.
    /// </summary>
    private static void CopyDirectory(string sourceDirectory, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);

        foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, sourceFile);
            var targetFile = Path.Combine(targetDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);

            if (FilesAreEqual(sourceFile, targetFile))
            {
                continue;
            }

            File.Copy(sourceFile, targetFile, overwrite: true);
        }
    }

    /// <summary>
    /// Сравнивает файл расширения с уже установленным файлом, чтобы не трогать диск без необходимости.
    /// </summary>
    private static bool FilesAreEqual(string sourceFile, string targetFile)
    {
        if (!File.Exists(targetFile))
        {
            return false;
        }

        var sourceInfo = new FileInfo(sourceFile);
        var targetInfo = new FileInfo(targetFile);
        if (sourceInfo.Length != targetInfo.Length)
        {
            return false;
        }

        // Файлы маленькие, поэтому полное сравнение байтов проще и надёжнее timestamp-сравнения.
        return File.ReadAllBytes(sourceFile).SequenceEqual(File.ReadAllBytes(targetFile));
    }
}

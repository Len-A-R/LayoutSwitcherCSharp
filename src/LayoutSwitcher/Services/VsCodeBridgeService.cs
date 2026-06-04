using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using LayoutSwitcher.Core;
using LayoutSwitcher.Native;

namespace LayoutSwitcher.Services;

/// <summary>
/// Клиент локального VSCode bridge extension.
/// Используется только когда foreground-процесс похож на VSCode/Cursor/VSCodium.
/// </summary>
internal sealed class VsCodeBridgeService
{
    private const string PipeName = "LayoutSwitcher.VsCodeBridge";
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly JsonSerializerOptions BridgeJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly KeyboardLayoutService _keyboardLayoutService;
    private readonly Logger _logger;
    private DateTimeOffset _lastUnavailableLog = DateTimeOffset.MinValue;

    public VsCodeBridgeService(KeyboardLayoutService keyboardLayoutService, Logger logger)
    {
        _keyboardLayoutService = keyboardLayoutService;
        _logger = logger;
    }

    /// <summary>
    /// Отправляет действие в VSCode extension и возвращает true, если выделение было обработано.
    /// </summary>
    public async Task<bool> TryHandleAsync(HotkeyAction action, CancellationToken cancellationToken)
    {
        if (!TryGetForegroundVsCodeProcessName(out var processName))
        {
            return false;
        }

        try
        {
            using var pipe = new NamedPipeClientStream(
                ".",
                PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(ConnectTimeout);
            await pipe.ConnectAsync(connectTimeout.Token);

            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, leaveOpen: true);

            // Протокол намеренно простой: одна JSON-строка запроса и одна JSON-строка ответа.
            await writer.WriteLineAsync(JsonSerializer.Serialize(new BridgeRequest(ToBridgeAction(action)), BridgeJsonOptions));

            using var responseTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            responseTimeout.CancelAfter(ResponseTimeout);
            var responseLine = await reader.ReadLineAsync(responseTimeout.Token);
            if (string.IsNullOrWhiteSpace(responseLine))
            {
                LogUnavailable($"VSCode bridge returned an empty response for {processName}.");
                return false;
            }

            var response = JsonSerializer.Deserialize<BridgeResponse>(responseLine, BridgeJsonOptions);
            if (response?.Success != true)
            {
                LogUnavailable($"VSCode bridge did not handle selection in {processName}. Error: {response?.Error ?? "none"}.");
                return false;
            }

            // После успешной замены в VSCode синхронизируем раскладку активного окна с результатом.
            _keyboardLayoutService.SwitchTo(ParseLayout(response.TargetLayout));
            _logger.Info($"VSCode bridge handled {action} in {processName}.");
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable($"VSCode bridge timeout in {processName}. Make sure VSCode was restarted after extension installation.");
            return false;
        }
        catch (IOException exception)
        {
            LogUnavailable($"VSCode bridge pipe is unavailable in {processName}: {exception.Message}");
            return false;
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "VSCode bridge request failed.");
            return false;
        }
    }

    /// <summary>
    /// Переводит enum горячей клавиши в строковый протокол pipe.
    /// </summary>
    private static string ToBridgeAction(HotkeyAction action)
    {
        return action switch
        {
            HotkeyAction.ConvertLayout => "convertLayout",
            HotkeyAction.UpperCase => "upperCase",
            HotkeyAction.LowerCase => "lowerCase",
            HotkeyAction.InvertCase => "invertCase",
            _ => "unknown"
        };
    }

    /// <summary>
    /// Преобразует строку ответа extension в доменный enum раскладки.
    /// </summary>
    private static TextKeyboardLayout ParseLayout(string? layout)
    {
        return layout switch
        {
            "Russian" => TextKeyboardLayout.Russian,
            "English" => TextKeyboardLayout.English,
            _ => TextKeyboardLayout.Unknown
        };
    }

    /// <summary>
    /// Быстро проверяет, что активное окно принадлежит VSCode-подобному приложению.
    /// </summary>
    private static bool TryGetForegroundVsCodeProcessName(out string processName)
    {
        processName = string.Empty;
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(foreground, out var processId);
        if (processId == 0)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            processName = process.ProcessName;
            // Проверяем только известные редакторы на базе VSCode, чтобы случайно не подключаться к чужому pipe.
            return process.ProcessName.Equals("Code", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.Equals("Code - Insiders", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.Equals("VSCodium", StringComparison.OrdinalIgnoreCase)
                || process.ProcessName.Equals("Cursor", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Логирует недоступность bridge с throttling, чтобы repeated hotkey не забивал log.txt.
    /// </summary>
    private void LogUnavailable(string message)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastUnavailableLog < TimeSpan.FromSeconds(5))
        {
            return;
        }

        _lastUnavailableLog = now;
        _logger.Info(message);
    }

    /// <summary>
    /// Формат запроса, который настольное приложение отправляет VSCode extension.
    /// </summary>
    private sealed record BridgeRequest(string Action);

    /// <summary>
    /// Формат ответа от VSCode extension.
    /// </summary>
    private sealed record BridgeResponse(bool Success, string? TargetLayout, string? Error);
}

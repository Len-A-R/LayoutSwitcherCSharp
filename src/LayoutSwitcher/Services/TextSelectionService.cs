using System.Windows.Automation;
using LayoutSwitcher.Core;
using LayoutSwitcher.Native;

namespace LayoutSwitcher.Services;

/// <summary>
/// Заменяет выделение или последнее слово без использования clipboard.
/// Для VSCode выбранный текст обрабатывает отдельный bridge, этот сервис покрывает UI Automation и last-word replay.
/// </summary>
internal sealed class TextSelectionService
{
    private readonly Logger _logger;
    private readonly KeyboardLayoutService _keyboardLayoutService;

    public TextSelectionService(Logger logger, KeyboardLayoutService keyboardLayoutService)
    {
        _logger = logger;
        _keyboardLayoutService = keyboardLayoutService;
    }

    /// <summary>
    /// Пытается получить выделение через UI Automation и заменить его синтетическим вводом.
    /// </summary>
    public async Task<bool> TryTransformSelectionAsync(
        Func<string, string> transform,
        TextKeyboardLayout preferredTargetLayout,
        CancellationToken cancellationToken)
    {
        if (IsPasswordFieldFocused())
        {
            // В password-полях не читаем и не заменяем текст по соображениям безопасности.
            return false;
        }

        var automationSelectedText = TryGetSelectedTextFromAutomation();
        if (string.IsNullOrEmpty(automationSelectedText))
        {
            return false;
        }

        // Выделение уже активно, поэтому синтетический ввод заменит именно его.
        return await TypeTextOverCurrentSelectionAsync(
            transform(automationSelectedText),
            preferredTargetLayout,
            [],
            cancellationToken);
    }

    /// <summary>
    /// Выделяет последнее слово слева от курсора и набирает replacement поверх выделения.
    /// </summary>
    public async Task<bool> TryReplaceLastWordAsync(
        int sourceLength,
        string replacement,
        TextKeyboardLayout preferredTargetLayout,
        IReadOnlyList<TrackedKeyStroke> preferredKeyStrokes,
        CancellationToken cancellationToken)
    {
        if (sourceLength <= 0 || IsPasswordFieldFocused())
        {
            return false;
        }

        // Выделяем ровно столько символов слева от курсора, сколько было в отслеженном слове.
        if (!NativeMethods.SelectPreviousCharacters(sourceLength))
        {
            _logger.Error(NativeMethods.LastWin32Exception(), "Failed to select the previous word.");
            return false;
        }

        await Task.Delay(50, cancellationToken);
        return await TypeTextOverCurrentSelectionAsync(
            replacement,
            preferredTargetLayout,
            preferredKeyStrokes,
            cancellationToken);
    }

    /// <summary>
    /// Переключает раскладку и вводит replacement либо сохранёнными клавишами, либо таблицей символов.
    /// </summary>
    private async Task<bool> TypeTextOverCurrentSelectionAsync(
        string replacement,
        TextKeyboardLayout preferredTargetLayout,
        IReadOnlyList<TrackedKeyStroke>? preferredKeyStrokes,
        CancellationToken cancellationToken)
    {
        var targetLayout = KeyboardTextInputService.DetectLayout(replacement, preferredTargetLayout);
        _keyboardLayoutService.SwitchTo(targetLayout);
        await Task.Delay(80, cancellationToken);

        // Для исправления раскладки сначала пробуем replay исходных физических клавиш.
        string? preferredError = null;
        if (preferredKeyStrokes is { Count: > 0 }
            && KeyboardTextInputService.TrySendKeyStrokes(preferredKeyStrokes, out preferredError))
        {
            await Task.Delay(30, cancellationToken);
            return true;
        }

        // Если replay невозможен, печатаем replacement по таблице символ -> virtual key.
        if (KeyboardTextInputService.TrySendText(replacement, targetLayout, out var error))
        {
            await Task.Delay(30, cancellationToken);
            return true;
        }

        _logger.Error(preferredError ?? error ?? "Failed to send replacement text through direct keyboard input.");
        return false;
    }

    /// <summary>
    /// Проверяет, что фокус не находится в password-поле.
    /// </summary>
    private static bool IsPasswordFieldFocused()
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            return element?.Current.IsPassword == true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Читает выделение через UI Automation TextPattern, если активный редактор его отдаёт.
    /// </summary>
    private static string? TryGetSelectedTextFromAutomation()
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is null || element.Current.IsPassword)
            {
                return null;
            }

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)
                && pattern is TextPattern textPattern)
            {
                // Обрабатываем только одно сплошное выделение: несколько ranges разные редакторы отдают неодинаково.
                var selections = textPattern.GetSelection();
                if (selections.Length == 1)
                {
                    var text = selections[0].GetText(-1);
                    return string.IsNullOrEmpty(text) ? null : text;
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }
}

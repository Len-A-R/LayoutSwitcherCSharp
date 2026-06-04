using LayoutSwitcher.Core;
using LayoutSwitcher.Services;
using LayoutSwitcher.Settings;

namespace LayoutSwitcher;

/// <summary>
/// Главный контекст tray-приложения: создаёт меню, запускает сервисы и связывает горячие клавиши с преобразованиями текста.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    // Общие сервисы приложения живут столько же, сколько tray-контекст.
    private readonly Logger _logger;
    private readonly SettingsService _settingsService;
    private readonly LayoutConverter _layoutConverter = new();
    private readonly LastWordTracker _lastWordTracker = new();
    private readonly TextSelectionService _textSelectionService;
    private readonly KeyboardHookService _keyboardHookService;
    private readonly MouseHookService _mouseHookService;
    private readonly KeyboardLayoutService _keyboardLayoutService;
    private readonly VsCodeBridgeService _vsCodeBridgeService;
    private readonly VsCodeExtensionInstallerService _vsCodeExtensionInstallerService;
    private readonly StickyKeysService _stickyKeysService;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _enabledMenuItem;
    private readonly ToolStripMenuItem _startupMenuItem;

    // Защита от одновременной обработки нескольких hotkey, если пользователь нажал их очень быстро.
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SynchronizationContext _uiContext;
    private bool _updatingStartupMenu;
    private bool _disposed;

    public TrayApplicationContext(Logger logger)
    {
        _logger = logger;
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _settingsService = new SettingsService(logger);
        _keyboardHookService = new KeyboardHookService(_settingsService.Current, logger);
        _mouseHookService = new MouseHookService(logger);
        _keyboardLayoutService = new KeyboardLayoutService(logger);
        _vsCodeBridgeService = new VsCodeBridgeService(_keyboardLayoutService, logger);
        _vsCodeExtensionInstallerService = new VsCodeExtensionInstallerService(logger);
        _textSelectionService = new TextSelectionService(logger, _keyboardLayoutService);
        _stickyKeysService = new StickyKeysService(_settingsService.Current, logger);

        // Пункт включает/выключает обработку, но не останавливает сами hooks.
        _enabledMenuItem = new ToolStripMenuItem("Включено")
        {
            Checked = _settingsService.Current.Enabled,
            CheckOnClick = true
        };
        _enabledMenuItem.CheckedChanged += (_, _) => SetEnabled(_enabledMenuItem.Checked);

        // Автозапуск хранится в HKCU, поэтому не требует прав администратора.
        _startupMenuItem = new ToolStripMenuItem("Запускать вместе с Windows")
        {
            Checked = _settingsService.Current.StartWithWindows,
            CheckOnClick = true
        };
        _startupMenuItem.CheckedChanged += (_, _) => SetRunAtStartup(_startupMenuItem.Checked);

        var aboutMenuItem = new ToolStripMenuItem("О программе");
        aboutMenuItem.Click += (_, _) => ShowAbout();

        var exitMenuItem = new ToolStripMenuItem("Выход");
        exitMenuItem.Click += (_, _) => ExitThread();

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "LayoutSwitcher",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };
        _notifyIcon.ContextMenuStrip.Items.AddRange(
        [
            _enabledMenuItem,
            _startupMenuItem,
            new ToolStripSeparator(),
            aboutMenuItem,
            exitMenuItem
        ]);

        WireServices();
        StartServices();
    }

    /// <summary>
    /// Останавливает hooks, скрывает tray icon и возвращает системные настройки, которые менялись на время работы.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (disposing)
        {
            _shutdown.Cancel();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _keyboardHookService.Dispose();
            _mouseHookService.Dispose();
            _stickyKeysService.Dispose();
            _operationLock.Dispose();
            _shutdown.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Подписывает центральный контекст на события keyboard/mouse hooks.
    /// </summary>
    private void WireServices()
    {
        _keyboardHookService.HotkeyTriggered += (_, action) =>
        {
            if (!_settingsService.Current.Enabled)
            {
                return;
            }

            _uiContext.Post(_ => _ = HandleHotkeyAsync(action), null);
        };

        _keyboardHookService.TextInput += (_, input) =>
        {
            // Последнее слово отслеживается только когда программа включена.
            if (_settingsService.Current.Enabled)
            {
                _lastWordTracker.HandleTextInput(input);
            }
        };

        _keyboardHookService.BackspacePressed += (_, _) =>
        {
            if (_settingsService.Current.Enabled)
            {
                _lastWordTracker.HandleBackspace();
            }
        };

        _keyboardHookService.CursorMoved += (_, _) => _lastWordTracker.MarkCursorMoved();
        _keyboardHookService.FocusChanged += (_, _) => _lastWordTracker.MarkFocusChanged();
        _mouseHookService.CursorMoved += (_, _) => _lastWordTracker.MarkCursorMoved();
        _mouseHookService.FocusChanged += (_, _) => _lastWordTracker.MarkFocusChanged();
    }

    /// <summary>
    /// Устанавливает VSCode bridge extension, отключает системный prompt Sticky Keys и запускает глобальные hooks.
    /// </summary>
    private void StartServices()
    {
        try
        {
            _vsCodeExtensionInstallerService.InstallOrUpdate();
            _stickyKeysService.DisablePrompt();
            _keyboardHookService.Start();
            _mouseHookService.Start();
            _logger.Info("LayoutSwitcher started.");
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Failed to start LayoutSwitcher services.");
            MessageBox.Show(
                "Не удалось запустить глобальные хуки LayoutSwitcher. Подробности записаны в log.txt.",
                "LayoutSwitcher",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Обрабатывает одно действие hotkey: сначала VSCode bridge, затем выделение UIA, затем последнее набранное слово.
    /// </summary>
    private async Task HandleHotkeyAsync(HotkeyAction action)
    {
        if (!await _operationLock.WaitAsync(0, _shutdown.Token))
        {
            return;
        }

        try
        {
            // VSCode/Monaco корректнее менять через extension API: generic UI Automation не всегда видит выделение.
            if (await _vsCodeBridgeService.TryHandleAsync(action, _shutdown.Token))
            {
                _lastWordTracker.MarkCursorMoved();
                return;
            }

            var targetLayout = TextKeyboardLayout.Unknown;
            var transform = GetTransform(action, layout => targetLayout = layout);

            // Обычные редакторы пробуем обработать через UI Automation без использования clipboard.
            if (await _textSelectionService.TryTransformSelectionAsync(
                    transform,
                    targetLayout,
                    _shutdown.Token))
            {
                SwitchKeyboardLayoutIfNeeded(action, targetLayout);
                _lastWordTracker.MarkCursorMoved();
                return;
            }

            // Если выделения нет, исправляем только слово, которое было напечатано непосредственно перед hotkey.
            if (_lastWordTracker.TryGetLastWordSnapshot(out var lastWord))
            {
                var word = lastWord.Text;
                var replacement = transform(word);
                if (replacement == word)
                {
                    return;
                }

                if (await _textSelectionService.TryReplaceLastWordAsync(
                        word.Length,
                        replacement,
                        targetLayout,
                        GetPreferredReplacementKeys(action, lastWord),
                        _shutdown.Token))
                {
                    SwitchKeyboardLayoutIfNeeded(action, targetLayout);

                    // Обновляем внутренний буфер, чтобы повторное действие работало с уже исправленным словом.
                    _lastWordTracker.SetCurrentWord(
                        replacement,
                        GetTrackedReplacementKeys(action, lastWord, replacement, targetLayout));
                }
                else
                {
                    _logger.Error("Failed to replace the tracked last word.");
                }

                return;
            }

            _logger.Info("No UI Automation selection or tracked last word was available; clipboard fallback was skipped.");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Hotkey handling failed.");
        }
        finally
        {
            _operationLock.Release();
        }
    }

    /// <summary>
    /// Возвращает функцию преобразования и для RU/EN сообщает наружу целевую раскладку результата.
    /// </summary>
    private Func<string, string> GetTransform(HotkeyAction action, Action<TextKeyboardLayout> targetLayoutChanged)
    {
        return action switch
        {
            HotkeyAction.ConvertLayout => text =>
            {
                var result = _layoutConverter.ConvertLayoutWithInfo(text);
                targetLayoutChanged(result.TargetLayout);
                return result.Text;
            },
            HotkeyAction.UpperCase => CaseConverter.ToUpper,
            HotkeyAction.LowerCase => CaseConverter.ToLower,
            HotkeyAction.InvertCase => CaseConverter.InvertCase,
            _ => text => text
        };
    }

    /// <summary>
    /// После исправления раскладки просит активное окно перейти на раскладку получившегося текста.
    /// </summary>
    private void SwitchKeyboardLayoutIfNeeded(HotkeyAction action, TextKeyboardLayout targetLayout)
    {
        if (action == HotkeyAction.ConvertLayout)
        {
            _keyboardLayoutService.SwitchTo(targetLayout);
        }
    }

    /// <summary>
    /// Для RU/EN конвертации предпочитает replay исходных физических клавиш: это даёт поведение, близкое к Punto/Caramba.
    /// </summary>
    private static IReadOnlyList<TrackedKeyStroke> GetPreferredReplacementKeys(
        HotkeyAction action,
        LastWordSnapshot lastWord)
    {
        if (action == HotkeyAction.ConvertLayout && lastWord.KeyStrokes.Count == lastWord.Text.Length)
        {
            return lastWord.KeyStrokes;
        }

        return [];
    }

    /// <summary>
    /// Создаёт набор клавиш, который будет храниться как новое последнее слово после успешной замены.
    /// </summary>
    private static IReadOnlyList<TrackedKeyStroke> GetTrackedReplacementKeys(
        HotkeyAction action,
        LastWordSnapshot lastWord,
        string replacement,
        TextKeyboardLayout targetLayout)
    {
        if (action == HotkeyAction.ConvertLayout && lastWord.KeyStrokes.Count == replacement.Length)
        {
            return lastWord.KeyStrokes;
        }

        return KeyboardTextInputService.TryCreateKeyStrokes(replacement, targetLayout, out var keyStrokes, out _)
            ? keyStrokes
            : [];
    }

    /// <summary>
    /// Меняет флаг активности и инвалидирует буфер последнего слова при выключении.
    /// </summary>
    private void SetEnabled(bool enabled)
    {
        _settingsService.Current.Enabled = enabled;
        _settingsService.Save();
        if (!enabled)
        {
            _lastWordTracker.MarkCursorMoved();
        }
    }

    /// <summary>
    /// Включает или выключает автозапуск приложения вместе с Windows.
    /// </summary>
    private void SetRunAtStartup(bool enabled)
    {
        if (_updatingStartupMenu)
        {
            return;
        }

        try
        {
            _settingsService.SetRunAtStartup(enabled);
        }
        catch (Exception exception)
        {
            _logger.Error(exception, "Failed to update startup registration.");
            _updatingStartupMenu = true;
            _startupMenuItem.Checked = !enabled;
            _updatingStartupMenu = false;
            MessageBox.Show(
                "Не удалось изменить автозапуск. Подробности записаны в log.txt.",
                "LayoutSwitcher",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Показывает краткую справку по горячим клавишам.
    /// </summary>
    private static void ShowAbout()
    {
        MessageBox.Show(
            "LayoutSwitcher\n\nИсправление текста, введенного в неверной раскладке или регистре.\n\nГорячие клавиши:\n" +
            "Двойной Shift: RU/EN\n" +
            "Двойной левый Ctrl: верхний регистр\n" +
            "Двойной правый Ctrl: нижний регистр\n" +
            "Левый+правый Ctrl: инвертировать регистр",
            "О программе",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }
}

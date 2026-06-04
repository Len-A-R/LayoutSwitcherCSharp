namespace LayoutSwitcher.Core;

/// <summary>
/// Результат преобразования раскладки: исправленный текст и раскладка,
/// на которую нужно переключить активное окно после успешной замены.
/// </summary>
public sealed record LayoutConversionResult(string Text, TextKeyboardLayout TargetLayout);

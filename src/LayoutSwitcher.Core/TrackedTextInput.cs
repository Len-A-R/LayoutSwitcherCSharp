namespace LayoutSwitcher.Core;

/// <summary>
/// Наблюдаемое текстовое событие keyboard hook: видимый текст и физические клавиши,
/// если их удалось однозначно связать с символами.
/// </summary>
public sealed record TrackedTextInput(string Text, IReadOnlyList<TrackedKeyStroke> KeyStrokes);

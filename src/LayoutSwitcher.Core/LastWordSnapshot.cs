namespace LayoutSwitcher.Core;

/// <summary>
/// Безопасный снимок последнего слова на момент горячей клавиши.
/// Содержит текст и сохранённые physical keystrokes для качественной замены.
/// </summary>
public sealed record LastWordSnapshot(string Text, IReadOnlyList<TrackedKeyStroke> KeyStrokes);

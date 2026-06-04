namespace LayoutSwitcher.Core;

/// <summary>
/// Физическая клавиша, которой пользователь набрал символ последнего слова.
/// Нужна для replay-подхода: после смены раскладки мы переигрываем те же клавиши без clipboard.
/// </summary>
public readonly record struct TrackedKeyStroke(int VirtualKey, bool Shift);

using System.Text;

namespace LayoutSwitcher.Core;

/// <summary>
/// Отслеживает последнее слово, набранное пользователем глобальным keyboard hook.
/// Если курсор был перемещён или фокус изменился, буфер инвалидируется, чтобы не портить ввод.
/// </summary>
public sealed class LastWordTracker
{
    private const int MaxTrackedWordLength = 128;
    private readonly StringBuilder _currentWord = new();
    private readonly List<TrackedKeyStroke> _currentKeyStrokes = [];
    private bool _cursorStillAtWordEnd = true;

    /// <summary>
    /// Совместимый путь для тестов: принимает только текст без physical keystrokes.
    /// </summary>
    public void HandleTextInput(string? text)
    {
        HandleTextInput(new TrackedTextInput(text ?? string.Empty, []));
    }

    /// <summary>
    /// Добавляет в буфер видимый текст и, если доступны, физические клавиши.
    /// Разделители сбрасывают текущее слово.
    /// </summary>
    public void HandleTextInput(TrackedTextInput input)
    {
        if (string.IsNullOrEmpty(input.Text))
        {
            return;
        }

        for (var i = 0; i < input.Text.Length; i++)
        {
            var ch = input.Text[i];
            if (IsWordSeparator(ch))
            {
                _currentWord.Clear();
                _currentKeyStrokes.Clear();
                _cursorStillAtWordEnd = true;
                continue;
            }

            if (!_cursorStillAtWordEnd)
            {
                _cursorStillAtWordEnd = true;
            }

            _currentWord.Append(ch);
            if (i < input.KeyStrokes.Count)
            {
                _currentKeyStrokes.Add(input.KeyStrokes[i]);
            }

            if (_currentWord.Length > MaxTrackedWordLength)
            {
                MarkCursorMoved();
            }
        }
    }

    /// <summary>
    /// Обрабатывает Backspace: удаляет последний символ и соответствующую физическую клавишу.
    /// </summary>
    public void HandleBackspace()
    {
        if (!_cursorStillAtWordEnd)
        {
            return;
        }

        if (_currentWord.Length > 0)
        {
            _currentWord.Length--;
            if (_currentKeyStrokes.Count > 0)
            {
                _currentKeyStrokes.RemoveAt(_currentKeyStrokes.Count - 1);
            }
        }
    }

    /// <summary>
    /// Инвалидирует буфер после действий, которые могли переместить курсор.
    /// </summary>
    public void MarkCursorMoved()
    {
        _currentWord.Clear();
        _currentKeyStrokes.Clear();
        _cursorStillAtWordEnd = false;
    }

    /// <summary>
    /// Смена фокуса приравнивается к перемещению курсора.
    /// </summary>
    public void MarkFocusChanged()
    {
        MarkCursorMoved();
    }

    /// <summary>
    /// Сбрасывает буфер, когда известно, что пользователь снова печатает в текущей точке вставки.
    /// </summary>
    public void ResetAtInsertionPoint()
    {
        _currentWord.Clear();
        _currentKeyStrokes.Clear();
        _cursorStillAtWordEnd = true;
    }

    /// <summary>
    /// Обновляет буфер после успешной замены слова без сохранённых клавиш.
    /// </summary>
    public void SetCurrentWord(string word)
    {
        SetCurrentWord(word, []);
    }

    /// <summary>
    /// Обновляет буфер после успешной замены слова вместе с новой физической последовательностью.
    /// </summary>
    public void SetCurrentWord(string word, IReadOnlyList<TrackedKeyStroke> keyStrokes)
    {
        _currentWord.Clear();
        _currentWord.Append(word);
        _currentKeyStrokes.Clear();
        _currentKeyStrokes.AddRange(keyStrokes);
        _cursorStillAtWordEnd = true;
    }

    /// <summary>
    /// Возвращает только текст последнего слова.
    /// </summary>
    public bool TryGetLastWord(out string word)
    {
        if (!_cursorStillAtWordEnd || _currentWord.Length == 0)
        {
            word = string.Empty;
            return false;
        }

        word = _currentWord.ToString();
        return true;
    }

    /// <summary>
    /// Возвращает полный снимок последнего слова для Punto/Caramba-подобного replay.
    /// </summary>
    public bool TryGetLastWordSnapshot(out LastWordSnapshot snapshot)
    {
        if (!_cursorStillAtWordEnd || _currentWord.Length == 0)
        {
            snapshot = new LastWordSnapshot(string.Empty, []);
            return false;
        }

        snapshot = new LastWordSnapshot(_currentWord.ToString(), _currentKeyStrokes.ToArray());
        return true;
    }

    /// <summary>
    /// Считает пробелы, пунктуацию и символы границами слова.
    /// </summary>
    private static bool IsWordSeparator(char ch)
    {
        return char.IsWhiteSpace(ch)
            || char.IsSeparator(ch)
            || char.IsPunctuation(ch)
            || char.IsSymbol(ch);
    }
}

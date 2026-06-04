# LayoutSwitcher

LayoutSwitcher is a Windows 11 tray application for fixing text typed in the wrong RU/EN keyboard layout or with the wrong letter case. It runs without a main window, keeps a tray icon, and listens for global hotkeys.

## Requirements

- Windows 11 x64
- .NET 8 SDK or newer for building
- No commercial third-party libraries

## Build

```powershell
dotnet build
```

To create a runnable x64 build:

```powershell
dotnet publish src/LayoutSwitcher/LayoutSwitcher.csproj -c Release -r win-x64 --self-contained false
```

## Run

```powershell
dotnet run --project src/LayoutSwitcher/LayoutSwitcher.csproj
```

The app starts in the system tray. The tray menu contains:

- `Включено` - enable or disable processing.
- `Запускать вместе с Windows` - register or remove the app from the current user's Windows startup.
- `О программе` - show version and hotkey information.
- `Выход` - stop the app and remove the hooks.

## Hotkeys

- Double `Shift`: convert text between RU and EN layout, for example `ghbdtn` -> `привет` and `руддщ` -> `hello`.
- Double left `Ctrl`: convert to upper case.
- Double right `Ctrl`: convert to lower case.
- Hold left and right `Ctrl` together: invert the case of each letter.

After a successful RU/EN conversion, LayoutSwitcher asks the active window to switch to the target keyboard layout: Russian for EN -> RU output and English for RU -> EN output.

The default double-tap interval is 450 ms. It is stored in `%AppData%\LayoutSwitcher\settings.json` as `DoubleTapIntervalMilliseconds`.

## How Text Is Chosen

If the active editor has selected text, LayoutSwitcher transforms the selected text and replaces it when UI Automation exposes the selection. The replacement is typed through synthetic keyboard input and does not write the transformed text to the clipboard.

If there is no selected text, LayoutSwitcher transforms only the last typed word tracked by the global keyboard hook. The tracker stores both visible text and the physical key strokes used to type it. For RU/EN conversion, the app switches the active window to the target layout and replays those physical key strokes over the selected last word, avoiding clipboard history. The word is discarded when focus changes, the mouse is clicked, navigation keys are used, or a separator is typed. If the app cannot determine the text reliably, it does nothing.

## VSCode Selected Text

VSCode/Electron does not reliably expose Monaco editor selections through generic Windows UI Automation. For clipboard-free selected-text conversion in VSCode, LayoutSwitcher automatically copies the bundled bridge extension from `vscode-extension/layoutswitcher-vscode` to `%USERPROFILE%\.vscode\extensions\layoutswitcher-vscode` on startup. Restart VSCode after the first LayoutSwitcher start so VSCode can load the extension.

The extension uses VSCode APIs to replace selected text directly, without `Ctrl+C`, `Ctrl+V`, or clipboard history.

## Sticky Keys

On startup, the app reads the current Sticky Keys settings through `SystemParametersInfo`, clears `SKF_HOTKEYACTIVE` and `SKF_CONFIRMHOTKEY`, and leaves the user's enabled/disabled Sticky Keys state intact. On exit, it restores the original flags only when `RestoreStickyKeysPromptOnExit` is enabled and the settings were not changed externally while the app was running.

## Logs and Settings

- Settings: `%AppData%\LayoutSwitcher\settings.json`
- Log: `%AppData%\LayoutSwitcher\log.txt`
- Startup registration: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\LayoutSwitcher`

## Tests

The test project is a small no-NuGet console harness so it can run without downloading packages:

```powershell
dotnet run --project tests/LayoutSwitcher.Tests/LayoutSwitcher.Tests.csproj
```

It covers RU -> EN, EN -> RU, target layout detection, case preservation, upper/lower/invert case, empty strings, and mixed text.

## Limitations

- In applications running as administrator, global hooks and paste operations may not work unless LayoutSwitcher is running with the same privileges.
- Some protected fields and non-standard editors can block UI Automation access.
- If selected text cannot be read through UI Automation and there is no tracked last word, LayoutSwitcher does nothing to avoid touching clipboard history.
- Mouse cursor movement inside an editor is detected through global mouse clicks and wheel events; if an editor changes the caret without those events, the last-word buffer may be conservatively invalidated only on the next observed input or focus change.

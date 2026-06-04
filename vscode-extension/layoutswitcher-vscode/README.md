# LayoutSwitcher VSCode Bridge

This optional extension lets the LayoutSwitcher desktop app transform selected text in VSCode without using the clipboard.

## Install for local use

The LayoutSwitcher desktop app copies this folder automatically on startup to:

```text
%USERPROFILE%\.vscode\extensions\layoutswitcher-vscode
```

After the first LayoutSwitcher start, restart VSCode. The extension starts a local named pipe:

```text
\\.\pipe\LayoutSwitcher.VsCodeBridge
```

The desktop app uses that pipe only when VSCode is the foreground process. If the extension is not installed or no VSCode selection exists, the desktop app falls back to its normal last-word flow.

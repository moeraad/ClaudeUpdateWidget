# ClaudeUpdateWidget

A Windows 11 desktop widget that shows the installed and latest versions of Claude Code and
Claude Desktop, and updates them with download progress. Unofficial; not an Anthropic product.

## Requirements

- .NET 8 SDK to build
- Claude Code installed with the native installer (`%USERPROFILE%\.local\bin\claude.exe`)
- Claude Desktop installed as an MSIX package

## Build and run

```powershell
dotnet build -c Release
```

```powershell
.\bin\Release\net8.0-windows10.0.19041.0\ClaudeUpdateWidget.exe
```

Add `--no-auto` to check versions without updating automatically (the Update button still works).

Drag the widget to move it. Right-click for: check now, update automatically (on by default),
start with Windows, exit. "Start with Windows" records the path of the running exe.

## Build the installer

Needs Inno Setup 6 (`winget install JRSoftware.InnoSetup`). The result is written to `dist\`.

```powershell
.\installer\build.ps1
```

## How updates work

| | Claude Code | Claude Desktop |
|---|---|---|
| Latest version | `downloads.claude.ai/claude-code-releases/<channel>` | redirect from `api.anthropic.com/api/desktop/win32/<arch>/msix/latest/redirect` |
| Verification | SHA-256 from the release manifest | package name, publisher and version; Windows checks the signature |
| Install | `<downloaded exe> install <channel>` | `PackageManager`, deferred while the app is running |

If Windows refuses to install Claude Desktop without elevation, the row shows
**Install as admin**; the widget never raises a UAC prompt on its own.

The Desktop endpoint is undocumented and may change.

Settings and partial downloads are kept in `%LOCALAPPDATA%\ClaudeUpdateWidget`.

## License

[MIT](LICENSE)

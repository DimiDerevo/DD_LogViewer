# DD Log Viewer (DD_LV)

Desktop GUI utility for reading, filtering, and searching Arma 3 `.rpt` log files.

## Identifiers

| Item | Value |
|---|---|
| Project | `DD_LogViewer` |
| Abbreviation | `DD_LV` |
| Release binary | `DD_LogViewer.exe` |
| Framework | .NET 9.0 WPF (`net9.0-windows`) |

## Use

### From a release

1. Download `DD_LogViewer.exe` from the GitHub Releases page (requires .NET 9 Desktop Runtime on Windows).
2. Double-click `DD_LogViewer.exe` — it automatically opens the newest `.rpt` from `%LOCALAPPDATA%\Arma 3`.
3. Or drag any `.rpt` file onto `DD_LogViewer.exe` or into the open window.

You can also run it from a terminal:

```powershell
DD_LogViewer.exe "C:\path\to\Arma3_x64.rpt"
```

### From source

Requires the .NET 9 SDK on Windows:

```powershell
dotnet run --project DD_LogViewer.csproj
```

## Features

- **Mod category auto-detection**: parses `[CBA]`, `[ACE]`, `[ACRE]`, `[DD_*]`, `Intercept`, `RHS`, `CUP`, and other mod tags with automatic nested subtags such as `(xeh)`, `(medical)`, `(Debug)`, and `(Info)`.
- **Multiline Arma 3 engine parser**: groups startup headers, DLC tables, `Loaded Addons (PBO)`, `List of Mods`, hardware init (DX11 / Audio / Joystick axes), `➥ Context:` lines, and multiline SQF error blocks.
- **Nested filters**: click `+` on any system, mod, or custom category to add a child filter scoped to that category. Use `◎` to isolate a single category or child filter.
- **Uncategorized filter**: dedicated filter that collects all lines matched by no system, mod, or custom include filter.
- **Custom filters**: text or Regex, case-sensitive or case-insensitive, include or exclude (`EXCL`), custom badge colors, saved to `%APPDATA%\DD_LogViewer\settings.json`.
- **GitHub-style neighbor lines**: collapsible gap bars (`↓ +10`, `↕ Show all`, `↑ +10`) between filtered blocks, plus a default context selector (`0`, `±2`, `±5`, `±10`, `±25`) and per-line right-click expansion.
- **Search and word wrap**: inline match highlighting (active `F3` hit in orange, centered in viewport), Regex/case toggles, and word wrap modes (`Off`, `Fit width`, `By chars`).
- **Bilingual UI**: instant `RU` / `EN` switch in the top toolbar.

## Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl+O` | Open an `.rpt` file |
| `Ctrl+F` | Focus search bar |
| `F3` / `Shift+F3` | Jump to next or previous search match (centered) |
| `F5` | Reload current file |
| `Ctrl+C` | Copy selected log lines |

## Build the executable

Run `build_exe.bat` to publish `releases\DD_LogViewer.exe`:

```powershell
build_exe.bat
```

Or publish manually:

```powershell
dotnet publish DD_LogViewer.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o releases
```

# AGENTS.md

Guidance for AI coding agents and human contributors working on this repository.

## Project

ChocoButler is a Chocolatey-based updater that lives in the Windows tray menu. It periodically checks for outdated Chocolatey packages, reports them via icon change/notification, and on request runs `choco upgrade` with administrator rights.

- Language/framework: C# (.NET 8, `net8.0-windows`), Windows Forms, `Nullable` enabled
- Project file: `ChocoButler.csproj` (OutputType `WinExe`)
- License: GPL-3.0

## Structure

| Path | Contents |
|------|----------|
| `src/Program.cs` | Entry point; with `--upgrade-worker` the elevated upgrade worker starts instead of the tray app |
| `src/views/` | UI: `TrayAppContext.cs` (tray icon, context menu, check/upgrade logic), `SettingsForm.cs` (settings dialog), `UpgradeProgressForm.cs` (update progress window), `ThemedMessageBox.cs` (theme-aware message boxes) |
| `src/services/` | Non-UI logic: `Settings.cs` (settings in `%APPDATA%\ChocoButler\settings-v2.json`), `IconCatalog.cs` (which icon belongs to which style/state, used by tray and preview), `TrayIconService.cs` (sets the tray icon, taskbar theme, spinner), `ThemeService.cs` (light/dark theming), `Loc.cs` (localization), `ChocoLocator.cs` (finds `choco.exe`) |
| `src/services/` (upgrade) | Per-package upgrade: `UpgradeRunner.cs` (flow, two-stage cancel), `ChocoProcess.cs` (starts `choco upgrade <package>`), `ChocoOutputParser.cs`, `ExitCodeInterpreter.cs`, `UpgradeModels.cs` (packages, results, events), `UpgradeWorker.cs` (elevated process) and `UpgradeSession.cs` (UI side) communicating via `UpgradeWire.cs` (JSON lines over a named pipe, see also `PipePeer.cs`) |
| `src/assets/translations/` | Texts: `Strings.resx` (English, original) and `Strings.<code>.resx` (de, es, fr, zh, ja, ko, pt, ru, uk, it); embedded as raw XML (`ChocoButler.translations.<file>`) and read by `Loc.cs`. Always add new texts via `Loc.T("Key")` and in all language files (`LocTests` checks keys/placeholders). Plural forms as `Key.One`/`Key.Other` (`Loc.Plural`) |
| `src/assets/icons/` | Tray icons (embedded resource, resource name `ChocoButler.icons.<file>` via `LogicalName` in the `.csproj`). `chocobutler_original.ico` = Original style, `chocobutler.ico` (readable variant) = Classic, `chocobutler_red.ico` for both, `anim_*`/`color_*` = Animated style. The exe icon `src/assets/chocobutler_app.ico` (yellow, up to 256 px) is set as `ApplicationIcon` |
| `tests/` | xUnit tests (`dotnet test tests/ChocoButler.Tests`), excluded from the main project via `Compile Remove` |
| `img/` | Icons and screenshots for the README |
| `package/` | Chocolatey package (`chocobutler.nuspec`, `tools/` with binaries and install/uninstall scripts) |
| `CHANGELOG.md`, `README.md` | Changelog and user documentation |

## Build & Run

```
dotnet build
dotnet run
dotnet test tests/ChocoButler.Tests
```

Prerequisite: .NET 8 SDK or newer (the project targets `net8.0-windows`). The app is Windows-only; running it end to end also requires Chocolatey.

## Conventions

- Write new code in the style of the surrounding code (naming, comment density, idioms).
- Respect nullable reference types; do not introduce warnings.
- Add or update tests in `tests/ChocoButler.Tests` for logic changes (parser, runner, wire protocol, localization).
- All user-visible text goes through `Loc.T("Key")`; add the key to every `Strings.*.resx`.
- Do not edit generated or binary assets (`.ico` files) by hand unless you are intentionally replacing them.
- Record user-facing changes in `CHANGELOG.md`; update `README.md` for functional changes.

## Notes

- The binaries in `package/tools/` (`ChocoButler.exe`, `.dll`, `.json`) are release artifacts for the Chocolatey package. Only update them as part of a release ("Update binaries"), not for normal code changes.
- When changing versions, keep `Version` in `ChocoButler.csproj` and the version in `package/chocobutler.nuspec` in sync.
- The install script `package/tools/chocolateyInstall.ps1` evaluates the package parameters `/NoStartMenu` and `/NoStartUp`.

## Security-sensitive: upgrade flow

Upgrades run per package as `choco upgrade <package> --yes --no-color --fail-on-not-installed` in an elevated worker process (one UAC prompt per run); the UI shows progress in `UpgradeProgressForm`.

- `choco.exe` is resolved from the Chocolatey install folder, never via PATH or the working directory.
- A failed package does not stop the run. Cancel is two-stage (soft: finish the current package, then kill).
- The worker and UI authenticate each other over the named pipe (first instance only, no network logons, worker accepts only the UI process that started it).
- Package names are validated (must start with a letter or digit); never pass unvalidated input to the worker.
- .NET startup hooks are disabled (`StartupHookSupport=false`) so the elevated worker cannot be injected via `DOTNET_STARTUP_HOOKS`.

Review changes to this logic carefully.

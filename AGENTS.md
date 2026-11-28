# Codex instructions — DisplayPilot

## Purpose
A Windows 11 display-layout manager (WPF, .NET 10): switches between multi-monitor, console (TV) and custom layouts safely, with verified apply, rollback and recovery. Screens are paired and named by the user at first run; nothing in the code is tied to specific hardware.

## Safety rules (mandatory)
- Never call `SetDisplayConfig` to change screen state in tests or experiments without the user's explicit consent. Implement no-output-loss safeguards, snapshot, validation, independent rollback watchdog and post-apply verification first.
- Never blindly deactivate all outputs. Never activate console-only mode if the console (TV) target is missing or unresolved.
- Treat physical screen power, HDMI signal presence, PnP `OK`, WMI `Active=True` and actual Windows active display paths as **different** concepts.
- Identical monitors may share the same model name: never match only by model, array order, or mutable `\\.\DISPLAYx` name; use the stored screen identity.
- Do not assume a TV supports network power or source control merely because it runs Google TV or similar.

## Working rules
- Prefer C# / .NET 10 / WPF; keep Core, Windows interop, Integrations and UI separated.
- Verify P/Invoke structure layout and virtual-mode bitfield indexes against official Windows docs before use.
- Provide a reproducible build command, tests, clearly marked untested hardware behavior, and a short changelog.
- Keep integrations offline-optional; no cloud or network communication is needed for screen management.
- All UI text goes through `Loc` (see `src/DisplayPilot.Core/Strings.*.cs`); colors come from theme brushes (`DynamicResource`), not hard-coded values.
- Personal data (device paths, profiles, logs) must never be committed; see `.gitignore`.

## Build and test
```powershell
dotnet build DisplayPilot.sln -c Release
dotnet test tests\DisplayPilot.Core.Tests
dotnet test tests\DisplayPilot.App.Tests
dotnet test tests\DisplayPilot.Integrations.Tests
```
`DisplayPilot.Windows.Tests` talks to real display hardware (read/validate only); run it deliberately.
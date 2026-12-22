English | [Русский](README.ru.md)

# Praxelyr

<img width="1528" height="663" alt="изображение" src="https://github.com/user-attachments/assets/45941ca6-cefe-49bd-969c-eedbd1405bcc" />

A small Windows tool to set CPU priority, I/O priority, core affinity and memory limits for programs you pick. It sits in the tray and keeps your settings applied while they run.

Requires Windows 10 / 11 (x64).

## Features

- CPU priority, I/O priority, Efficiency mode and CPU affinity per program
- Core presets: Physical, P-cores / E-cores, CCD
- Per-program RAM limit (auto trim) and keep-awake while running
- Suspend / Resume and manual RAM cleanup for a selected program
- Clean all RAM (standby list + background working sets), manual or at a RAM % limit
- CPU guard: lowers background programs that use too much CPU, restores them when you switch back
- Calm mode: switches to Power saver and lowers heavy background programs
- Quick power plan switch
- Tray icon, pause toggle, start with Windows, restart as admin

## Additionally

- Settings: `%APPDATA%\Praxelyr\settings.json`
- Error log: `%APPDATA%\Praxelyr\logs\error.log`
- Start with Windows as admin uses Task Scheduler (so it starts elevated). Without admin, it uses `HKCU\...\Run`.
- If a program shows "access denied", restart Praxelyr as admin.
- The binaries are unsigned, so SmartScreen or some antivirus tools may show a warning or false positive. You can build from source if you prefer.

## Build

Requires .NET 9 SDK (`net9.0-windows`).

```powershell
dotnet build -c Release
dotnet test -c Release
dotnet publish Praxelyr/Praxelyr.csproj /p:PublishProfile=SingleFile
dotnet publish Praxelyr/Praxelyr.csproj /p:PublishProfile=SingleFile-Light
```

- `SingleFile` - standalone `.exe` in `bin\Publish\Standalone\`
- `SingleFile-Light` - small `.exe` in `bin\Publish\Light\` (needs .NET 9 Desktop Runtime)

## FASM port

[Praxelyr.FASM](Praxelyr.FASM/README.md) is a separate version written in pure x86-64 Flat Assembler: one ~51 KB `.exe` with no .NET, CRT or extra DLLs. Same main features, simpler config (INI, fixed limits).

## License

PolyForm Strict License 1.0.0 - noncommercial use only, no redistribution, no modified versions. See [LICENSE.txt](LICENSE.txt).

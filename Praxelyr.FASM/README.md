English | [Русский](README.ru.md)

# Praxelyr (FASM)

Pure x86-64 Flat Assembler version of Praxelyr for Windows.
No C code, no CRT, no linker, no extra DLLs. Just one native `.exe` (~51 KB).

## What it does

- CPU priority, I/O priority, Efficiency mode and CPU affinity per program
- Core presets: All, Physical, P-cores / E-cores (or 1st / 2nd half)
- Process picker with search and duplicate grouping
- Per-app RAM limit, Suspend / Resume and manual RAM cleanup
- Clean all RAM (standby list + background working sets)
- CPU guard and Calm mode (Power saver + background throttle)
- Power plan switcher, tray icon, pause toggle, autostart and Run as admin

Settings are saved in `%APPDATA%\Praxelyr\praxelyr-asm.ini`.

## Files

- `praxelyr.asm` - main window, tray icon, dark UI, 2s loop, `SetWinEventHook`
- `dialogs.inc` - ProcessPicker and AffinityDialog
- `guard.inc` - CPU guard, Calm mode and multi-PID actions
- `interop.inc` - Win32/NT calls (priority, I/O, affinity, topology, RAM, power plans)
- `config.inc` - INI load/save
- `winapi.inc` - constants, colors, control IDs and structs
- `Assets\Praxelyr.ico` - app icon
- `Assets\praxelyr.manifest` - app manifest (`asInvoker`, Win10/11)
- `build.ps1` - build script

## Build

You need [FASM](https://flatassembler.net/) (`fasm.exe` and its `INCLUDE\` folder).

```powershell
.\build.ps1 -FasmDir C:\path\to\fasm
```

Or build directly:

```powershell
$env:INCLUDE = "C:\path\to\fasm\INCLUDE"
fasm.exe praxelyr.asm praxelyr.exe
```

The binary is unsigned, so some antivirus tools may show false positives. You can build it from source in one command.

## License

PolyForm Strict License 1.0.0 - noncommercial use only. See [LICENSE.txt](../LICENSE.txt).

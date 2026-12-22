[English](README.md) | Русский

# Praxelyr (FASM)

Версия Praxelyr для Windows на чистом x86-64 Flat Assembler.
Без C, без CRT, без линкера и сторонних DLL - один нативный `.exe` (~51 КБ).

## Что умеет

- Приоритет CPU, приоритет I/O, Efficiency mode и CPU affinity для каждой программы
- Пресеты ядер: All, Physical, P-cores / E-cores (или 1st / 2nd half)
- Выбор процесса с поиском и группировкой дубликатов
- Лимит RAM для программы, Suspend / Resume и ручная очистка памяти
- Общая очистка RAM (standby list + фоновые процессы)
- CPU guard и Calm mode (Power saver + приглушение фона)
- Переключатель планов питания, иконка в трее, пауза, автозапуск и перезапуск от администратора

Настройки хранятся в `%APPDATA%\Praxelyr\praxelyr-asm.ini`.

## Файлы

- `praxelyr.asm` - главное окно, трей, тёмная тема, цикл 2с, `SetWinEventHook`
- `dialogs.inc` - окна выбора процесса и CPU affinity
- `guard.inc` - CPU guard, Calm mode и действия над всеми PID приложения
- `interop.inc` - вызовы Win32/NT (приоритеты, I/O, affinity, топология, RAM, планы питания)
- `config.inc` - чтение и запись INI
- `winapi.inc` - константы, цвета, ID контролов и структуры
- `Assets\Praxelyr.ico` - иконка программы
- `Assets\praxelyr.manifest` - манифест приложения (`asInvoker`, Win10/11)
- `build.ps1` - скрипт сборки

## Сборка

Нужен [FASM](https://flatassembler.net/) (`fasm.exe` и папка `INCLUDE\`).

```powershell
.\build.ps1 -FasmDir C:\path\to\fasm
```

Или напрямую:

```powershell
$env:INCLUDE = "C:\path\to\fasm\INCLUDE"
fasm.exe praxelyr.asm praxelyr.exe
```

Бинарник без цифровой подписи, поэтому некоторые антивирусы могут давать ложные срабатывания. При желании его можно собрать из исходников одной командой.

## Лицензия

PolyForm Strict License 1.0.0 - только некоммерческое использование. См. [LICENSE.txt](../LICENSE.txt).

[English](README.md) | Русский

# Praxelyr

<img width="1528" height="663" alt="изображение" src="https://github.com/user-attachments/assets/45941ca6-cefe-49bd-969c-eedbd1405bcc" />

Небольшая утилита для Windows: задаёт приоритет CPU, приоритет I/O, привязку к ядрам и лимит памяти для выбранных программ. Живёт в трее и держит настройки, пока они запущены.

Нужна Windows 10 / 11 (x64).

## Что умеет

- Приоритет CPU, приоритет I/O, Efficiency mode и CPU affinity для каждой программы
- Пресеты ядер: Physical, P-cores / E-cores, CCD
- Лимит RAM для программы (автоочистка) и запрет сна ПК, пока она запущена
- Suspend / Resume и ручная очистка памяти выбранной программы
- Общая очистка RAM (standby list + фоновые процессы), вручную или по порогу %
- CPU guard: снижает приоритет фоновых программ, которые сильно грузят CPU, и возвращает при переключении на них
- Calm mode: включает Power saver и приглушает тяжёлый фон
- Быстрое переключение плана питания
- Иконка в трее, пауза, автозапуск с Windows, перезапуск от администратора

## Дополнительно

- Настройки: `%APPDATA%\Praxelyr\settings.json`
- Журнал ошибок: `%APPDATA%\Praxelyr\logs\error.log`
- Автозапуск от администратора создаёт задачу в Task Scheduler (сразу стартует с правами админа). Без админа используется `HKCU\...\Run`.
- Если у процесса пишет "access denied", перезапустите Praxelyr от администратора.
- Бинарники без цифровой подписи, поэтому SmartScreen или некоторые антивирусы могут показать предупреждение или ложное срабатывание. Можно собрать из исходников.

## Сборка

Нужен .NET 9 SDK (`net9.0-windows`).

```powershell
dotnet build -c Release
dotnet test -c Release
dotnet publish Praxelyr/Praxelyr.csproj /p:PublishProfile=SingleFile
dotnet publish Praxelyr/Praxelyr.csproj /p:PublishProfile=SingleFile-Light
```

- `SingleFile` - автономный `.exe` в `bin\Publish\Standalone\`
- `SingleFile-Light` - лёгкий `.exe` в `bin\Publish\Light\` (нужен .NET 9 Desktop Runtime)

## FASM-порт

[Praxelyr.FASM](Praxelyr.FASM/README.ru.md) - отдельная версия на чистом x86-64 Flat Assembler: один `.exe` ~51 КБ без .NET, CRT и сторонних DLL. Основные функции те же, конфиг проще (INI, фиксированные лимиты).

## Лицензия

PolyForm Strict License 1.0.0 - только некоммерческое использование, без распространения и изменённых версий. См. [LICENSE.txt](LICENSE.txt).

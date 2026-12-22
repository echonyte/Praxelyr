using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace Praxelyr;

internal static class StartupTask
{
    private const string TaskName = "Praxelyr";
    private const int SchtasksTimeoutMs = 10_000;
    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    internal static string BuildTaskXml(string exePath, string userId)
    {
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-16", null),
            new XElement(TaskNs + "Task",
                new XAttribute("version", "1.2"),
                new XElement(TaskNs + "Triggers",
                    new XElement(TaskNs + "LogonTrigger",
                        new XElement(TaskNs + "Enabled", "true"),
                        new XElement(TaskNs + "UserId", userId))),
                new XElement(TaskNs + "Principals",
                    new XElement(TaskNs + "Principal",
                        new XAttribute("id", "Author"),
                        new XElement(TaskNs + "UserId", userId),
                        new XElement(TaskNs + "LogonType", "InteractiveToken"),
                        new XElement(TaskNs + "RunLevel", "HighestAvailable"))),
                new XElement(TaskNs + "Settings",
                    new XElement(TaskNs + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(TaskNs + "DisallowStartIfOnBatteries", "false"),
                    new XElement(TaskNs + "StopIfGoingOnBatteries", "false"),
                    new XElement(TaskNs + "AllowHardTerminate", "true"),
                    new XElement(TaskNs + "StartWhenAvailable", "true"),
                    new XElement(TaskNs + "Enabled", "true"),
                    new XElement(TaskNs + "ExecutionTimeLimit", "PT0S")),
                new XElement(TaskNs + "Actions",
                    new XAttribute("Context", "Author"),
                    new XElement(TaskNs + "Exec",
                        new XElement(TaskNs + "Command", exePath),
                        new XElement(TaskNs + "Arguments", "--minimized")))));

        using var writer = new StringWriter();
        doc.Save(writer);
        return writer.ToString();
    }

    internal static string? TryParseCommand(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            return doc.Descendants(TaskNs + "Exec")
                .Elements(TaskNs + "Command")
                .FirstOrDefault()?.Value;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException)
        {
            AppLog.Warn("StartupTask.TryParseCommand", ex.Message);
            return null;
        }
    }

    public static bool Exists(string exePath)
    {
        if (!TryRunSchtasks(["/Query", "/TN", TaskName, "/XML"], out var stdout, out _, logFailure: false))
        {
            return false;
        }

        return StartupRegistry.MatchesExecutablePath(TryParseCommand(stdout), exePath);
    }

    public static bool TryCreate(string exePath)
    {
        var tempXml = Path.Combine(Path.GetTempPath(), $"praxelyr-task-{Guid.NewGuid():N}.xml");
        try
        {
            var userId = WindowsIdentity.GetCurrent().Name;
            File.WriteAllText(tempXml, BuildTaskXml(exePath, userId), Encoding.Unicode);
            return TryRunSchtasks(["/Create", "/TN", TaskName, "/XML", tempXml, "/F"], out _, out _, logFailure: true);
        }
        catch (Exception ex)
        {
            AppLog.Warn("StartupTask.TryCreate", ex.Message);
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(tempXml)) File.Delete(tempXml);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static bool TryDelete()
    {
        if (!TryRunSchtasks(["/Query", "/TN", TaskName], out _, out _, logFailure: false))
        {
            return true;
        }

        return TryRunSchtasks(["/Delete", "/TN", TaskName, "/F"], out _, out _, logFailure: true);
    }

    private static bool TryRunSchtasks(string[] args, out string stdout, out string stderr, bool logFailure)
    {
        stdout = string.Empty;
        stderr = string.Empty;

        try
        {
            var startInfo = new ProcessStartInfo("schtasks.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var arg in args) startInfo.ArgumentList.Add(arg);

            using var process = Process.Start(startInfo);
            if (process is null) return false;

            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(SchtasksTimeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                AppLog.Warn("StartupTask", $"schtasks timed out: {string.Join(' ', args)}");
                return false;
            }

            stdout = outTask.GetAwaiter().GetResult();
            stderr = errTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0 && logFailure)
            {
                var detail = string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim();
                AppLog.Warn("StartupTask", $"schtasks exit {process.ExitCode}: {detail}");
            }

            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            if (logFailure) AppLog.Warn("StartupTask", ex.Message);
            return false;
        }
    }
}

internal static class StartupManager
{
    public static bool IsEnabled(string appName, string exePath) =>
        StartupTask.Exists(exePath) || StartupRegistry.IsEnabled(appName, exePath);

    public static bool SetEnabled(string appName, string exePath, bool enabled, bool isAdmin, out bool elevated)
    {
        if (enabled)
        {
            if (isAdmin && StartupTask.TryCreate(exePath))
            {
                _ = StartupRegistry.SetEnabled(appName, exePath, false);
                elevated = true;
                return true;
            }

            elevated = false;
            return StartupRegistry.SetEnabled(appName, exePath, true);
        }

        elevated = false;
        var regOk = StartupRegistry.SetEnabled(appName, exePath, false);
        var taskOk = StartupTask.TryDelete();
        return regOk && taskOk;
    }

    public static void TryUpgradeToElevated(string appName, string exePath, bool isAdmin)
    {
        if (!isAdmin) return;
        if (!StartupRegistry.IsEnabled(appName, exePath)) return;
        if (StartupTask.Exists(exePath)) return;

        if (StartupTask.TryCreate(exePath))
        {
            _ = StartupRegistry.SetEnabled(appName, exePath, false);
        }
    }
}

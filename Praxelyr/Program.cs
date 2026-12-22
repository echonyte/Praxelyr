namespace Praxelyr;

internal static class Program
{
    private const string MutexName = @"Local\Praxelyr.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        var waitForRestart = args.Any(a => string.Equals(a, "--wait-restart", StringComparison.OrdinalIgnoreCase));
        var startMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        Mutex? mutex = null;
        var hasOwnership = false;

        try
        {
            mutex = new Mutex(false, MutexName);
            try
            {
                hasOwnership = mutex.WaitOne(waitForRestart ? 10000 : 0, false);
            }
            catch (AbandonedMutexException)
            {
                hasOwnership = true;
            }
        }
        catch (UnauthorizedAccessException)
        {
            ProcessInterop.SignalExistingInstance();
            return;
        }

        using (mutex)
        {
            if (!hasOwnership)
            {
                ProcessInterop.SignalExistingInstance();
                return;
            }

            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (_, e) => AppLog.Error("UI thread", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                {
                    if (e.ExceptionObject is Exception ex) AppLog.Error("Unhandled", ex);
                };

                ApplicationConfiguration.Initialize();
                Application.Run(new MainForm(startMinimized));
            }
            finally
            {
                try { mutex.ReleaseMutex(); }
                catch { }
            }
        }
    }
}

namespace SceneDirector;

public partial class App : System.Windows.Application
{
    public App()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            TryWriteLog(args.Exception, "DispatcherUnhandledException");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                TryWriteLog(exception, "AppDomain.UnhandledException");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            TryWriteLog(args.Exception, "TaskScheduler.UnobservedTaskException");
            args.SetObserved();
        };
    }

    private static void TryWriteLog(Exception exception, string source)
    {
        try { Services.CrashLogService.Write(exception, source); }
        catch { /* 崩溃处理不能再次阻断进程退出 */ }
    }
}

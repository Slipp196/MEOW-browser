namespace Hype;

internal static class Program
{
    internal static bool Smoke { get; private set; }
    internal static bool MeasureTabs { get; private set; }
    internal static int UiExceptionCount { get; private set; }
    static readonly object LogLock = new();

    [STAThread]
    static void Main(string[] args)
    {
        if(args.Contains("--inspect-helium"))
        {
            try
            {
                var plan=HeliumImport.Read(HeliumImport.DefaultRoot);
                Console.WriteLine($"Helium: pinned tabs={plan.Sites.Count}, extensions={plan.Extensions.Count}, warnings={plan.Warnings.Count}");
            }
            catch(Exception ex) { Console.WriteLine(ex.Message); Environment.ExitCode=1; }
            return;
        }
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => { UiExceptionCount++; LogCrash("ThreadException", e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash("UnhandledException", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogCrash("UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        bool contextSmoke = args.Contains("--context-smoke");
        bool stress = args.Contains("--stress");
        bool timing = args.Contains("--tab-timing");
        bool uiSmoke = args.Contains("--ui-smoke");
        MeasureTabs = timing;
        Smoke = args.Contains("--smoke") || contextSmoke || stress || timing || uiSmoke;
        ApplicationConfiguration.Initialize();

        try
        {
            if (contextSmoke)
            {
                using var context = new BrowserApplicationContext();
                context.StartSmokeTest();
                Application.Run(context);
            }
            else if (Smoke)
            {
                using var form = new BrowserForm();
                form.Shown += async (_, _) => { if(uiSmoke) await SmokeTest.Ui(form); else if(timing) await SmokeTest.TabTiming(form); else if(stress) await SmokeTest.Stress(form); else await SmokeTest.Run(form); };
                Application.Run(form);
            }
            else
            {
                Application.Run(new BrowserApplicationContext());
            }
        }
        catch (Exception ex)
        {
            LogCrash("Main", ex);
            throw;
        }
    }

    internal static void LogCrash(string source, Exception? ex)
    {
        try
        {
            string dir = Smoke ? Profile.Folder : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HypeBrowser");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "crash.log");
            string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {ex}\n---\n";
            lock (LogLock) File.AppendAllText(path, entry);
        }
        catch { }
    }
}

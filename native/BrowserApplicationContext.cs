namespace Hype;

public sealed partial class BrowserApplicationContext : ApplicationContext
{
    readonly List<BrowserForm> windows = [];
    internal List<Microsoft.Web.WebView2.Core.CoreWebView2DownloadOperation> DownloadOperations { get; } = [];
    readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 700 };
    public Profile Profile { get; } = Profile.Load();

    public BrowserApplicationContext()
    {
        InitializeTray();
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveWindows(); };
        var previous = Profile.RestoreSession ? Profile.Windows.Where(w => w.Tabs.Count > 0).Take(10).ToList() : [];
        if (previous.Count == 0) OpenWindow();
        else foreach (var window in previous) OpenWindow(window);
    }

    public void OpenWindow(SavedWindow? saved = null)
    {
        var form = new BrowserForm(Profile, this, saved);
        RegisterWindow(form);
        form.Show();
    }

    void RegisterWindow(BrowserForm form)
    {
        windows.Add(form);
        form.FormClosing += (_, _) =>
        {
            if(closingFromTray) return;
            saveTimer.Stop();
            if (windows.Count > 1) windows.Remove(form);
            SaveWindows(windows.Count == 0 ? [form] : null);
        };
        form.FormClosed += (_, _) =>
        {
            windows.Remove(form);
            if (windows.Count == 0) { DisposeTray(); saveTimer.Dispose(); ExitThread(); }
        };
    }

    internal void OpenDetachedWindow(BrowserForm source,BrowserTab tab,Point screen)
    {
        var form=new BrowserForm(Profile,this,empty:true);
        var area=Screen.FromPoint(screen).WorkingArea;
        form.StartPosition=FormStartPosition.Manual;
        form.Size=new Size(Math.Min(source.Width,area.Width),Math.Min(source.Height,area.Height));
        form.Location=new Point(Math.Clamp(screen.X-100,area.Left,area.Right-form.Width),
            Math.Clamp(screen.Y-22,area.Top,area.Bottom-form.Height));
        RegisterWindow(form);
        if(!source.TransferTabTo(form,tab)) { form.Close(); return; }
        form.Show();
    }

public void Changed()
    {
        if (windows.Count == 0) return;
        try
        {
            saveTimer.Stop();
            saveTimer.Start();
        }
        catch (ObjectDisposedException) { }
    }

    internal void StartSmokeTest()
    {
        var first = windows[0];
        first.BeginInvoke(new Action(async () =>
        {
            try
            {
                OpenWindow();
                if (windows.Count != 2 || windows[0].Profile != windows[1].Profile) throw new Exception("Window sharing failed");
                windows[1].NewTab("hype://settings");
                await Task.Delay(1000);
                if (Profile.Load().Windows.Count != 2) throw new Exception("Window session save failed");
                windows[1].Close();
                if (windows.Count != 1) throw new Exception("Window close failed");
                first.NewTab("hype://history");
                var tab=first.Current!;
                OpenDetachedWindow(first,tab,first.PointToScreen(new Point(130,22)));
                if(windows.Count!=2 || windows[1].Current!=tab || first.Tabs.Contains(tab))
                    throw new Exception("Detached window failed");
                windows[1].Close();
                Console.WriteLine("Hype context smoke test passed");
            }
            catch (Exception ex) { Console.WriteLine("Hype context smoke test failed: " + ex); Environment.ExitCode = 1; }
            finally { foreach (var form in windows.ToArray().Reverse()) form.Close(); }
        }));
    }

    void SaveWindows(IEnumerable<BrowserForm>? source = null)
    {
        try
        {
            Profile.Windows = (source ?? windows).Where(w => !w.IsDisposed).Select(w => w.Snapshot()).ToList();
            Profile.Save();
        }
        catch (Exception ex) { Program.LogCrash("SaveWindows", ex); }
    }

    public void PreferencesChanged(BrowserForm source)
    {
        UpdateTrayIcon();
        foreach (var form in windows.ToArray())
            if (!form.IsDisposed && form != source) form.RefreshPreferences();
    }
    public void ShortcutsChanged(BrowserForm source)
    {
        foreach(var form in windows.ToArray())
            if(!form.IsDisposed && form!=source) form.RefreshInternalPages("hype://newtab");
    }
    internal void ExtensionPreferencesChanged(BrowserForm source)
    {
        foreach(var form in windows.ToArray())
            if(form!=source) form.RefreshExtensionPreferences();
    }
}

namespace Hype;

public sealed partial class BrowserApplicationContext
{
    NotifyIcon? tray;
    ContextMenuStrip? trayMenu;
    Icon? trayIcon;
    string? trayStyle;
    bool closingFromTray;

    void InitializeTray()
    {
        if(Program.Smoke) return;
        trayMenu=BrowserMenu.Create(new Appearance(),autoDispose:false);
        trayMenu.Items.Add("Открыть MEOW",null,(_,_)=>ShowFromTray());
        trayMenu.Items.Add("Новое окно",null,(_,_)=>OpenWindow());
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Выход",null,(_,_)=>BrowserMenu.AfterCurrentEvent(ExitFromTray));
        tray=new NotifyIcon { Text="MEOW", ContextMenuStrip=trayMenu };
        tray.DoubleClick+=(_,_)=>ShowFromTray();
        UpdateTrayIcon();
        tray.Visible=true;
    }
    void UpdateTrayIcon()
    {
        if(tray==null) return;
        string id=BrandIcons.Get(Profile.LogoStyle).Id;
        if(trayStyle==id) return;
        var old=trayIcon;
        trayIcon=BrandIcons.MakeIcon(id); tray.Icon=trayIcon; trayStyle=id; old?.Dispose();
    }
    void ShowFromTray()
    {
        var form=windows.LastOrDefault();
        if(form==null) { OpenWindow(); return; }
        if(form.WindowState==FormWindowState.Minimized) form.WindowState=FormWindowState.Normal;
        form.Show(); form.Activate();
    }
    void ExitFromTray()
    {
        if(closingFromTray) return;
        saveTimer.Stop(); SaveWindows(); closingFromTray=true;
        foreach(var form in windows.ToArray()) form.Close();
        closingFromTray=false;
    }
    void DisposeTray()
    {
        if(tray!=null) { tray.Visible=false; tray.Dispose(); tray=null; }
        trayMenu?.Dispose(); trayMenu=null; trayIcon?.Dispose(); trayIcon=null;
    }
}

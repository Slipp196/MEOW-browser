namespace Hype;

public sealed partial class BrowserForm
{
    readonly System.Windows.Forms.Timer suspensionTimer=new() { Interval=15000 };
    bool checkingSuspension;
    void StartTabSuspension()
    {
        suspensionTimer.Tick+=CheckTabSuspension;
        suspensionTimer.Start();
    }
    void StopTabSuspension()
    {
        suspensionTimer.Stop(); suspensionTimer.Tick-=CheckTabSuspension; suspensionTimer.Dispose();
    }
    internal bool TabIsVisible(BrowserTab tab) => tab==Current || SplitActive && (tab==splitLeft || tab==splitRight);
    internal void ResumeTab(BrowserTab tab)
    {
        tab.LastActiveUtc=DateTime.UtcNow;
        try { if(tab.View?.CoreWebView2 is { IsSuspended:true } core) core.Resume(); }
        catch(InvalidOperationException) { }
    }
    async void CheckTabSuspension(object? sender,EventArgs e)
    {
        if(checkingSuspension || IsDisposed || Disposing) return;
        checkingSuspension=true;
        try
        {
            DateTime now=DateTime.UtcNow;
            foreach(var tab in Tabs.ToArray())
            {
                if(TabIsVisible(tab)) { tab.LastActiveUtc=now; continue; }
                if(!Profile.AutoSuspendTabs || tab.Internal || tab.Playing || tab.Loading || tab.SuspendPending ||
                    now-tab.LastActiveUtc<TimeSpan.FromMinutes(5) ||
                    tab.View?.CoreWebView2 is not { IsSuspended:false } core || tab.View.Visible) continue;
                tab.SuspendPending=true;
                try
                {
                    await core.TrySuspendAsync();
                    if(TabIsVisible(tab) && core.IsSuspended) core.Resume();
                }
                catch(InvalidOperationException) { }
                catch(System.Runtime.InteropServices.COMException) { }
                finally { tab.SuspendPending=false; }
            }
        }
        finally { checkingSuspension=false; }
    }
}

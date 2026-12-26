using Microsoft.Web.WebView2.WinForms;

namespace Hype;

public sealed partial class BrowserForm
{
    sealed record WarmTabView(WebView2 View, Task Initialization);
    readonly System.Windows.Forms.Timer prewarmTimer=new();
    WarmTabView? warmTabView;
    bool prewarmStopped;
    internal bool HasReadyPrewarmedTab => warmTabView?.Initialization.IsCompletedSuccessfully==true;

    // Prepare one view after a pause. An unused view is released after 45 seconds.
    void QueueTabPrewarm()
    {
        if(prewarmStopped || Program.Smoke && !Program.MeasureTabs || Profile.Economy || warmTabView!=null || prewarmTimer.Enabled || !Visible) return;
        prewarmTimer.Interval=1500;
        prewarmTimer.Tick-=OnPrewarmTick;
        prewarmTimer.Tick+=OnPrewarmTick;
        prewarmTimer.Start();
    }

    void OnPrewarmTick(object? sender,EventArgs e)
    {
        prewarmTimer.Stop();
        if(prewarmStopped || IsDisposed || Disposing || Profile.Economy) { ClearTabPrewarm(); return; }
        if(warmTabView!=null) { ClearTabPrewarm(); return; }
        if(Current?.Loading==true) return;
        try
        {
            var view=CreateTabView();
            var warm=new WarmTabView(view,InitializeCore(view));
            warmTabView=warm;
            _=ObservePrewarm(warm);
            prewarmTimer.Interval=45000;
            prewarmTimer.Start();
        }
        catch(Exception ex) { Program.LogCrash("Prewarm tab",ex); ClearTabPrewarm(); }
    }

    async Task ObservePrewarm(WarmTabView warm)
    {
        try { await warm.Initialization; }
        catch
        {
            if(warmTabView==warm) ClearTabPrewarm();
        }
    }

    WarmTabView? TakeTabPrewarm()
    {
        var warm=warmTabView;
        if(warm==null) return null;
        // An unfinished or failed preparation must never delay a user navigation.
        if(!warm.Initialization.IsCompletedSuccessfully) { ClearTabPrewarm(); return null; }
        warmTabView=null;
        prewarmTimer.Stop();
        return warm;
    }

    void ClearTabPrewarm()
    {
        prewarmTimer.Stop();
        var warm=warmTabView; warmTabView=null;
        if(warm!=null) DisposeViewLater(warm.View);
    }

    void StopTabPrewarm()
    {
        prewarmStopped=true;
        ClearTabPrewarm();
        prewarmTimer.Tick-=OnPrewarmTick;
        prewarmTimer.Dispose();
    }
}

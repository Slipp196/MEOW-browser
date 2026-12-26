namespace Hype;

public sealed partial class BrowserForm
{
    readonly System.Windows.Forms.Timer pinnedHideTimer=new() { Interval=1400 };
    internal bool PinnedSitesExpanded { get; private set; }
    internal void TogglePinnedSitesPanel()
    {
        if(Profile.PinnedSites.Count==0 || fullScreen) return;
        if(PinnedSitesExpanded) { HidePinnedSitesPanel(); return; }
        PinnedSitesExpanded=true;
        pinnedHideTimer.Tick-=CheckPinnedPanel;
        pinnedHideTimer.Tick+=CheckPinnedPanel;
        RefreshPinnedSites(); chrome.RefreshChrome(); pinnedHideTimer.Start();
    }
    void CheckPinnedPanel(object? sender,EventArgs e)
    {
        var point=Cursor.Position;
        if(pinnedSitesBar.Visible && pinnedSitesBar.RectangleToScreen(pinnedSitesBar.ClientRectangle).Contains(point)) return;
        if(chrome.PinnedButtonScreenBounds.Contains(point)) return;
        HidePinnedSitesPanel();
    }
    internal void HidePinnedSitesPanel()
    {
        if(!PinnedSitesExpanded) return;
        PinnedSitesExpanded=false; pinnedHideTimer.Stop();
        RefreshPinnedSites(); chrome.RefreshChrome();
    }
    void DisposePinnedPanel() { pinnedHideTimer.Stop(); pinnedHideTimer.Dispose(); }
}

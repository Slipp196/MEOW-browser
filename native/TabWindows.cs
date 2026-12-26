namespace Hype;

public sealed partial class BrowserForm
{
    internal bool CanTransferTab(BrowserTab tab) => Tabs.Contains(tab) &&
        (tab.View==null || tab.Initialization?.IsCompletedSuccessfully==true);

    internal bool TransferTabTo(BrowserForm target,BrowserTab tab)
    {
        if(target==this || target.IsDisposed || !CanTransferTab(tab)) return false;
        var selected=Current;
        if(fullScreenOwner==tab) { fullScreenOwner=null; SetFullScreen(false); }
        if(selected==tab) CloseFind();
        ReleaseInternalPage(tab);
        int index=Tabs.IndexOf(tab);
        Tabs.RemoveAt(index);
        if(Tabs.Count==0) Active=0;
        else if(selected!=tab) Active=Tabs.IndexOf(selected!);
        else Active=Math.Min(index,Tabs.Count-1);
        tab.Owner=target;
        if(tab.View is { } view)
        {
            view.Visible=false;
            target.content.Controls.Add(view);
        }
        int insert=tab.Pinned?target.Tabs.Count(t=>t.Pinned):target.Tabs.Count;
        target.Tabs.Insert(insert,tab); target.Active=insert;
        target.ShowCurrent();
        if(Tabs.Count>0) ShowCurrent();
        else if(appContext!=null) Close();
        else NewTab();
        appContext?.Changed();
        return true;
    }

    internal async void DropTabOutside(BrowserTab tab,Point screen)
    {
        // A newly opened page can still be initializing when it is dropped.
        // Wait on the UI context, then verify that the tab still belongs here.
        if(tab.Initialization is { IsCompleted:false } initialization)
        {
            try { await initialization; }
            catch { return; }
        }
        if(IsDisposed || Disposing) return;
        if(!CanTransferTab(tab) || Bounds.Contains(screen) || appContext==null) return;
        var other=Application.OpenForms.OfType<BrowserForm>()
            .LastOrDefault(f=>f!=this && !f.IsDisposed && f.Bounds.Contains(screen));
        if(other!=null) { TransferTabTo(other,tab); other.Activate(); }
        else appContext.OpenDetachedWindow(this,tab,screen);
    }
    internal void MoveTabToNewWindow(BrowserTab tab)
    {
        if(appContext!=null && CanTransferTab(tab))
            appContext.OpenDetachedWindow(this,tab,PointToScreen(new Point(130,22)));
    }
}

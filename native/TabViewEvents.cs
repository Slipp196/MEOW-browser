using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Hype;

public sealed partial class BrowserForm
{
    // The tab owns its view. Event handlers follow it when it moves between windows.
    static void BindTabView(BrowserTab tab,WebView2 view)
    {
        var core=view.CoreWebView2;
        view.Enter+=(_,_)=>{
            if(tab.Owner is { IsDisposed:false } host && host.TabIsVisible(tab) && host.Current!=tab)
                host.SelectTab(host.Tabs.IndexOf(tab));
        };
        core.WebMessageReceived+=(_,e)=>{
            if(tab.View==view) HandlePageMessage(tab,e.WebMessageAsJson);
        };
        BrowserForm? Owner() => tab.View==view && tab.Owner is { IsDisposed:false, Disposing:false } host ? host : null;
        core.ContentLoading+=(_,e)=>{
            var host=Owner();
            if(host==null || tab.NavigationId!=e.NavigationId) return;
            tab.ViewReady=true;
            if(host.TabIsVisible(tab) && !tab.Internal) { view.Visible=true; view.BringToFront(); host.LayoutSplit(); }
        };
        core.ContextMenuRequested+=(_,e)=>{
            var host=Owner();
            if(host!=null) PageMenus.Show(host,view,e);
        };
        core.ContainsFullScreenElementChanged+=(_,_)=>{
            var host=Owner();
            if(host==null) return;
            if(core.ContainsFullScreenElement && tab==host.Current && !host.fullScreen)
            { host.fullScreenOwner=tab; host.SetFullScreen(true); }
            else if(!core.ContainsFullScreenElement && host.fullScreenOwner==tab)
            { host.fullScreenOwner=null; host.SetFullScreen(false); }
        };
        core.IsMuted=tab.Muted; view.ZoomFactor=tab.Zoom;
        view.ZoomFactorChanged+=(_,_)=>{
            var host=Owner(); if(host==null) return;
            tab.Zoom=view.ZoomFactor; host.appContext?.Changed();
        };
        core.IsDocumentPlayingAudioChanged+=(_,_)=>{
            var host=Owner(); if(host==null) return;
            tab.Playing=core.IsDocumentPlayingAudio; host.RefreshTabChrome();
        };
        core.IsMutedChanged+=(_,_)=>{
            var host=Owner(); if(host==null) return;
            tab.Muted=core.IsMuted; host.RefreshTabChrome(); host.appContext?.Changed();
        };
        view.KeyDown+=(_,e)=>{
            var host=Owner(); var keys=e.KeyData;
            if(host==null || !IsBrowserShortcut(keys)) return;
            e.Handled=true; e.SuppressKeyPress=true;
            if(host.IsHandleCreated) host.BeginInvoke(new Action(()=>{ Owner()?.HandleShortcut(keys); }));
        };
        core.NavigationStarting+=(_,e)=>{
            var host=Owner();
            if(host==null || tab.Internal || !Uri.TryCreate(e.Uri,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https")) return;
            tab.NavigationId=e.NavigationId;
            string url=uri.AbsoluteUri;
            if(tab.Expected!=null || e.IsRedirected) { tab.Entries[tab.Position]=url; tab.Expected=null; }
            else if(url!=tab.Url) { tab.Push(url); tab.NativeBackDepth++; tab.NativeForwardDepth=0; }
            tab.Url=url; tab.Loading=true; host.RefreshTabChrome(); host.appContext?.Changed();
        };
        core.SourceChanged+=(_,e)=>{
            var host=Owner();
            if(host==null || tab.Internal || e.IsNewDocument || !Uri.TryCreate(core.Source,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https")) return;
            string url=uri.AbsoluteUri;
            if(tab.Expected==url)
            {
                tab.Expected=null; if(tab.NavigationId==null) tab.Loading=false;
                host.RefreshTabChrome(); host.appContext?.Changed(); return;
            }
            if(url!=tab.Url)
            {
                tab.Push(url); tab.NativeBackDepth++; tab.NativeForwardDepth=0; tab.Url=url;
                host.RefreshTabChrome(); host.appContext?.Changed();
            }
        };
        core.DocumentTitleChanged+=(_,_)=>{
            var host=Owner(); if(host==null || tab.Internal) return;
            if(!string.IsNullOrWhiteSpace(core.DocumentTitle)) { tab.Title=core.DocumentTitle; host.RefreshTabChrome(); }
        };
        core.NavigationCompleted+=async (_,e)=>{
            var host=Owner();
            if(host==null || tab.Internal || tab.NavigationId!=e.NavigationId) return;
            tab.Loading=false; tab.ViewReady=true;
            host.QueueTabPrewarm();
            if(host.TabIsVisible(tab)) { view.Visible=true; view.BringToFront(); host.LayoutSplit(); }
            if(e.IsSuccess)
            {
                if(!string.IsNullOrWhiteSpace(core.DocumentTitle)) tab.Title=core.DocumentTitle;
                if(!host.Profile.History.Any() || host.Profile.History[0].Url!=tab.Url)
                {
                    host.Profile.History.Insert(0,new(tab.Title,tab.Url,DateTime.Now));
                    if(host.Profile.History.Count>1000) host.Profile.History.RemoveRange(1000,host.Profile.History.Count-1000);
                    if(host.appContext==null) host.Profile.Save();
                }
                host.RefreshTabChrome(); host.appContext?.Changed();
                try
                {
                    using var stream=await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                    if(stream!=null && Owner() is { } currentHost && tab.NavigationId==e.NavigationId)
                    {
                        using var image=Image.FromStream(stream);
                        tab.Icon?.Dispose(); tab.Icon=Appearance.Monochrome(image); currentHost.RefreshTabChrome();
                    }
                }
                catch { }
            }
            else { host.RefreshTabChrome(); host.appContext?.Changed(); }
        };
        core.NewWindowRequested+=(_,e)=>{
            e.Handled=true;
            if(Owner() is { } host && Uri.TryCreate(e.Uri,UriKind.Absolute,out var uri) && uri.Scheme is "http" or "https") host.NewTab(uri.AbsoluteUri);
        };
        core.WindowCloseRequested+=(_,_)=>BrowserMenu.AfterCurrentEvent(()=>{
            if(Owner() is { } host) host.CloseTab(host.Tabs.IndexOf(tab));
        });
        core.DownloadStarting+=(_,e)=>{
            var host=Owner(); if(host==null) return;
            if(!host.SetDownloadDestination(e)) return;
            var operation=e.DownloadOperation; e.Handled=true; host.Downloads.Add(operation);
            bool recorded=false;
            operation.StateChanged+=(_,_)=>{
                var currentHost=Owner()??host;
                if(operation.State==CoreWebView2DownloadState.Completed && !recorded)
                {
                    recorded=true;
                    currentHost.Profile.Downloads.Insert(0,new(Path.GetFileName(operation.ResultFilePath),operation.ResultFilePath,DateTime.Now));
                    currentHost.Profile.Save();
                    if(!currentHost.IsDisposed && currentHost.Current?.Url=="hype://downloads") currentHost.ShowCurrent();
                }
            };
        };
    }
    void RefreshTabChrome()
    {
        chrome.RefreshChrome();
    }
}

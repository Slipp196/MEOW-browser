using System.Text.Json;

namespace Hype;

public sealed partial class BrowserForm
{
    // Middle-click also works on standalone images and directly linked video.
    const string PageInteractionsScript = """
        (() => {
          let video, pip, hide;
          const hidePip = () => { clearTimeout(hide); pip?.remove(); pip = null; video = null; };
          const delayHide = () => { clearTimeout(hide); hide = setTimeout(hidePip, 700); };
          document.addEventListener('pointerover', event => {
            const found = event.composedPath().find(n => n instanceof HTMLVideoElement);
            if (!found || !document.pictureInPictureEnabled || found.disablePictureInPicture) return;
            clearTimeout(hide);
            if (video === found && pip) return;
            hidePip(); video = found;
            const r = found.getBoundingClientRect();
            if (r.width < 120 || r.height < 70) { video = null; return; }
            pip = document.createElement('button');
            pip.textContent = 'PiP'; pip.title = 'Картинка в картинке';
            Object.assign(pip.style, { position:'fixed', zIndex:'2147483647',
              top: Math.max(0, r.top + 8) + 'px', left: Math.max(0, r.right - 48) + 'px',
              background:'#202020', color:'#fff', border:'1px solid #666', borderRadius:'6px',
              padding:'4px 8px', font:'12px sans-serif', cursor:'pointer' });
            pip.addEventListener('pointerenter', () => clearTimeout(hide));
            pip.addEventListener('pointerleave', delayHide);
            pip.addEventListener('click', event => {
              event.stopPropagation();
              if (document.pictureInPictureElement) document.exitPictureInPicture().catch(()=>{});
              else video?.requestPictureInPicture().catch(()=>{});
              hidePip();
            });
            (document.fullscreenElement || document.documentElement).appendChild(pip);
          }, true);
          document.addEventListener('pointerout', event => {
            if (event.composedPath().some(n => n === video)) delayHide();
          }, true);
          window.addEventListener('scroll', hidePip, true);
          window.addEventListener('resize', hidePip);
          if (window.top !== window) return;
          const destination = event => {
            const path = event.composedPath();
            const link = path.find(n => n instanceof HTMLAnchorElement && n.href);
            const media = path.find(n => n instanceof HTMLImageElement || n instanceof HTMLVideoElement);
            const value = link?.href || media?.currentSrc || media?.src;
            if (!value) return null;
            try {
              const url = new URL(value, document.baseURI);
              return /^https?:$/.test(url.protocol) ? url.href : null;
            } catch { return null; }
          };
          document.addEventListener('mousedown', event => {
            if (event.button === 1 && destination(event)) event.preventDefault();
          }, true);
          document.addEventListener('auxclick', event => {
            if (event.button !== 1) return;
            const url = destination(event);
            if (!url) return;
            event.preventDefault();
            window.chrome.webview.postMessage({ type: 'hype-open-tab', url });
          }, true);
        })();
        """;
    internal void OpenBackgroundTab(string url)
    {
        var tab=new BrowserTab { Owner=this };
        Tabs.Add(tab);
        Navigate(tab,url,true);
        chrome.RefreshChrome(); appContext?.Changed();
    }
    static void HandlePageMessage(BrowserTab tab, string json)
    {
        if(tab.Owner is not { IsDisposed:false, Disposing:false } host) return;
        try
        {
            using var doc=JsonDocument.Parse(json);
            var root=doc.RootElement;
            if(root.ValueKind==JsonValueKind.Object && root.TryGetProperty("type",out var type) &&
                type.GetString()=="hype-open-tab" && root.TryGetProperty("url",out var value) &&
                Uri.TryCreate(value.GetString(),UriKind.Absolute,out var uri) && uri.Scheme is "http" or "https")
                host.OpenBackgroundTab(uri.AbsoluteUri);
        }
        catch(JsonException) { }
        catch(InvalidOperationException) { }
    }
}

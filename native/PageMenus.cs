using Microsoft.Web.WebView2.Core;

namespace Hype;

public static class PageMenus
{
    public static void Show(BrowserForm host,Control view,CoreWebView2ContextMenuRequestedEventArgs e)
    {
        e.Handled=true;
        var deferral=e.GetDeferral();
        var menu=BrowserMenu.Create(host.Appearance,autoDispose:false);
        Action? afterClose=null;
        void AddNative(ToolStripItemCollection items,IEnumerable<CoreWebView2ContextMenuItem> native)
        {
            foreach(var entry in native)
            {
                if(entry.Name.Equals("back",StringComparison.OrdinalIgnoreCase) ||
                   entry.Name.Equals("forward",StringComparison.OrdinalIgnoreCase) ||
                   entry.Name.Equals("reload",StringComparison.OrdinalIgnoreCase)) continue;
                if(entry.Kind==CoreWebView2ContextMenuItemKind.Separator) { items.Add(new ToolStripSeparator()); continue; }
                var item=new ToolStripMenuItem(entry.Label.Replace("&","")) {
                    Enabled=entry.IsEnabled, Checked=entry.IsChecked
                };
                if(entry.Kind==CoreWebView2ContextMenuItemKind.Submenu)
                {
                    item.DropDown.Renderer=new BrowserMenuRenderer(host.Appearance);
                    AddNative(item.DropDownItems,entry.Children);
                }
                else item.Click += (_,_)=>{ e.SelectedCommandId=entry.CommandId; };
                items.Add(item);
            }
        }
        try
        {
            var target=e.ContextMenuTarget;
            if(target.Kind==CoreWebView2ContextMenuTargetKind.Page)
            {
                var back=new ToolStripMenuItem("Назад") { Enabled=host.CanBack };
                var forward=new ToolStripMenuItem("Вперёд") { Enabled=host.CanForward };
                var reload=new ToolStripMenuItem("Обновить");
                back.Click += (_,_)=>afterClose=()=>host.MoveHistory(-1);
                forward.Click += (_,_)=>afterClose=()=>host.MoveHistory(1);
                reload.Click += (_,_)=>afterClose=host.Reload;
                menu.Items.AddRange([back,forward,reload,new ToolStripSeparator()]);
            }
            if(target.HasLinkUri && Uri.TryCreate(target.LinkUri,UriKind.Absolute,out var uri) && (uri.Scheme=="http" || uri.Scheme=="https"))
            {
                menu.Items.Add("Открыть ссылку в новой вкладке",null,(_,_)=>afterClose=()=>host.NewTab(uri.AbsoluteUri));
                menu.Items.Add("Копировать адрес ссылки",null,(_,_)=>afterClose=()=>{ try { Clipboard.SetText(uri.AbsoluteUri); } catch { } });
                menu.Items.Add(new ToolStripSeparator());
            }
            if(target.Kind==CoreWebView2ContextMenuTargetKind.Image && target.HasSourceUri &&
                Uri.TryCreate(target.SourceUri,UriKind.Absolute,out var image) && (image.Scheme=="http" || image.Scheme=="https"))
            {
                menu.Items.Add("Открыть изображение в новой вкладке",null,(_,_)=>afterClose=()=>host.NewTab(image.AbsoluteUri));
                menu.Items.Add(new ToolStripSeparator());
            }
            if(target.HasSelection && !string.IsNullOrWhiteSpace(target.SelectionText))
            {
                string selection=target.SelectionText.Trim();
                if(selection.Length>2000) selection=selection[..2000];
                string label=selection.Length>28?selection[..28]+"…":selection;
                menu.Items.Add("Искать «"+label+"»",null,(_,_)=>afterClose=()=>host.NewTab(host.SearchUrl(selection)));
                menu.Items.Add(new ToolStripSeparator());
            }
            AddNative(menu.Items,e.MenuItems);
            menu.Closed += (_,_)=>BrowserMenu.AfterCurrentEvent(()=>{
                try { deferral.Complete(); } catch(Exception ex) { Program.LogCrash("Menu deferral",ex); }
                if(!menu.IsDisposed) menu.Dispose();
                if(!host.IsDisposed && !host.Disposing)
                    try { afterClose?.Invoke(); } catch(Exception ex) { Program.LogCrash("Menu action",ex); }
            });
            if(menu.Items.Count==0) { deferral.Complete(); BrowserMenu.DisposeLater(menu); return; }
            menu.Show(view,e.Location);
        }
        catch
        {
            BrowserMenu.DisposeLater(menu);
            try { deferral.Complete(); } catch(Exception ex) { Program.LogCrash("Menu deferral",ex); }
        }
    }
}

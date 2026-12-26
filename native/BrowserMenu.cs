using System.Drawing.Drawing2D;

namespace Hype;

public static class BrowserMenu
{
    public static ContextMenuStrip Create(Appearance a,bool autoDispose=true)
    {
        var menu=new ContextMenuStrip {
            BackColor=a.Surface, ForeColor=a.Text, ShowImageMargin=false,
            ShowCheckMargin=false, ShowItemToolTips=false, Renderer=new BrowserMenuRenderer(a), Padding=new Padding(6)
        };
        menu.Opening+=(_,_)=>StyleItems(menu,a);
        menu.Opened+=RoundOpenedMenu;
        if(autoDispose) menu.Closed+=(_,_)=>DisposeLater(menu);
        return menu;
    }

    static void RoundOpenedMenu(object? sender,EventArgs e)
    {
        if(sender is not ToolStrip menu || menu.Width<12 || menu.Height<12) return;
        using var path=Appearance.Round(new RectangleF(0,0,menu.Width,menu.Height),11);
        var old=menu.Region; menu.Region=new Region(path); old?.Dispose();
    }

    static void StyleItems(ToolStrip menu,Appearance a)
    {
        foreach(ToolStripItem item in menu.Items)
        {
            item.AutoToolTip=false;
            if(item is not ToolStripMenuItem row) continue;
            row.Padding=new Padding(25,7,9,7);
            if(!row.HasDropDownItems) continue;
            row.DropDown.Renderer=new BrowserMenuRenderer(a);
            row.DropDown.Padding=new Padding(6);
            if(row.DropDown is ToolStripDropDownMenu dropdown)
            { dropdown.ShowItemToolTips=false; dropdown.ShowImageMargin=false; dropdown.ShowCheckMargin=false; }
            row.DropDown.Opened-=RoundOpenedMenu; row.DropDown.Opened+=RoundOpenedMenu;
            StyleItems(row.DropDown,a);
        }
    }

    public static void AfterCurrentEvent(Action action)
    {
        var context=SynchronizationContext.Current;
        if(context!=null)
        {
            try { context.Post(_=>action(),null); return; }
            catch(InvalidOperationException) { }
        }
        EventHandler? idle=null;
        idle=(_,_)=>{ Application.Idle-=idle; action(); };
        Application.Idle+=idle;
    }
    public static void DisposeLater(ContextMenuStrip menu)
        => AfterCurrentEvent(()=>{ if(!menu.IsDisposed) menu.Dispose(); });
}

sealed class BrowserMenuRenderer(Appearance a) : ToolStripProfessionalRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=Appearance.Round(new RectangleF(0,0,e.ToolStrip.Width,e.ToolStrip.Height),11);
        using var fill=new SolidBrush(a.Surface); e.Graphics.FillPath(fill,path);
    }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=Appearance.Round(new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1),11);
        using var pen=new Pen(a.Line); e.Graphics.DrawPath(pen,path);
    }
    static string? Icon(string text) => text.ToLowerInvariant() switch
    {
        var s when s.Contains("вкладк") => "tabs",
        var s when s.Contains("заклад") => "bookmark",
        var s when s.Contains("истор") => "history",
        var s when s.Contains("загруз") || s.Contains("скачать") => "download",
        var s when s.Contains("расширен") => "extensions",
        var s when s.Contains("настрой") => "settings",
        var s when s.Contains("назад") => "back",
        var s when s.Contains("вперёд") || s.Contains("вперед") => "forward",
        var s when s.Contains("обнов") => "reload",
        var s when s.Contains("найти") || s.Contains("искать") => "search",
        var s when s.Contains("инструмент") || s.Contains("разработ") => "code",
        var s when s.Contains("закрыть") => "close",
        var s when s.Contains("закреп") => "pin",
        var s when s.Contains("открыть") || s.Contains("домой") => "globe",
        _ => null
    };
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        if(e.Item.Selected && e.Item.Enabled)
            Appearance.Box(g,new Rectangle(1,1,e.Item.Width-2,e.Item.Height-2),7,a.Raised);
        if(e.Item is not ToolStripMenuItem row) return;
        var r=new Rectangle(7,(row.Height-14)/2,14,14);
        if(row.Checked)
        {
            using var pen=new Pen(a.Text,1.5f);
            g.DrawLines(pen,[new(r.X+1,r.Y+7),new(r.X+5,r.Y+11),new(r.X+13,r.Y+2)]);
        }
        else if(Icon(row.Text??"") is { } icon) Appearance.Glyph(g,icon,r,row.Enabled?a.Muted:a.Line);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    { e.TextColor=e.Item.Enabled?a.Text:a.Muted; base.OnRenderItemText(e); }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen=new Pen(a.Line); int y=e.Item.Height/2;
        e.Graphics.DrawLine(pen,8,y,e.Item.Width-8,y);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    { e.ArrowColor=a.Muted; base.OnRenderArrow(e); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
}

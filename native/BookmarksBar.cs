using System.Drawing.Drawing2D;

namespace Hype;

public sealed class BookmarksBar : Control
{
    readonly BrowserForm host;
    readonly List<(Rectangle Rect,Link Link)> buttons=[];
    Rectangle overflow;
    int hidden,hover=-1;
    List<Link> entries=[];
    bool layoutDirty=true;
    int layoutWidth=-1;
    Link? pressed;
    Point pressPoint;
    bool dragging;
    readonly UiMotion motion;
    int painted=-1;
    public BookmarksBar(BrowserForm host)
    {
        this.host=host; motion=new(this); Height=40; Dock=DockStyle.Top; Visible=false;
        DoubleBuffered=true; SetStyle(ControlStyles.ResizeRedraw|ControlStyles.UserPaint,true);
    }
    void LayoutLinks()
    {
        if(!layoutDirty && layoutWidth==Width) return;
        layoutDirty=false; layoutWidth=Width;
        buttons.Clear(); int x=12; hidden=0;
        entries=host.Profile.BookmarkFolders.Select(f=>new Link(f,"",f))
            .Concat(host.Profile.Bookmarks.Where(l=>l.Folder.Length==0)).ToList();
        foreach(var link in entries)
        {
            int width=Math.Clamp(TextRenderer.MeasureText(link.Title,Font).Width+34,70,185);
            if(x+width>Width-42) { hidden=entries.Count-buttons.Count; break; }
            buttons.Add((new Rectangle(x,5,width,30),link)); x+=width+4;
        }
        overflow=hidden>0?new Rectangle(Width-36,5,30,30):Rectangle.Empty;
    }
    public void RefreshLinks() { layoutDirty=true; Invalidate(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); layoutDirty=true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        LayoutLinks(); var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(host.Appearance.Chrome);
        using(var line=new Pen(host.Appearance.Line)) g.DrawLine(line,0,Height-1,Width,Height-1);
        for(int i=0;i<buttons.Count;i++)
        {
            var (r,link)=buttons[i];
            if(i==painted && motion.Value>0) Appearance.PaintControl(g,r,13,true,motion.Value);
            Appearance.Glyph(g,link.Url.Length==0?"folder":"globe",new Rectangle(r.X+7,r.Y+8,14,14),host.Appearance.Muted);
            TextRenderer.DrawText(g,link.Title,Font,new Rectangle(r.X+26,r.Y,r.Width-30,r.Height),host.Appearance.Text,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        if(hidden>0) { if(painted==int.MaxValue && motion.Value>0) Appearance.PaintControl(g,overflow,13,true,motion.Value); Appearance.Glyph(g,"more",overflow,host.Appearance.Text); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int n=buttons.FindIndex(b=>b.Rect.Contains(e.Location));
        if(pressed!=null && e.Button==MouseButtons.Left &&
            (Math.Abs(e.X-pressPoint.X)>SystemInformation.DragSize.Width || Math.Abs(e.Y-pressPoint.Y)>SystemInformation.DragSize.Height))
            dragging=true;
        if(overflow.Contains(e.Location)) n=int.MaxValue;
        if(n!=hover) { hover=n; Cursor=n<0?Cursors.Default:Cursors.Hand; if(n>=0) { painted=n; motion.To(1); } else motion.To(0); Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=-1; motion.To(0); Invalidate(); }
    protected override void Dispose(bool disposing) { if(disposing) motion.Dispose(); base.Dispose(disposing); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); LayoutLinks();
        if(overflow.Contains(e.Location))
        {
            var menu=BrowserMenu.Create(host.Appearance);
            foreach(var (_,link) in buttons.Count<entries.Count
                ?entries.Skip(buttons.Count).Select(l=>(Rectangle.Empty,l)):[])
                menu.Items.Add(link.Title,null,(_,_)=>{
                    if(link.Url.Length==0) host.ShowBookmarkFolder(link.Folder,this,new Point(overflow.Left,overflow.Bottom));
                    else host.NavigateText(link.Url);
                });
            menu.Show(this,new Point(overflow.Left,overflow.Bottom)); return;
        }
        int i=buttons.FindIndex(b=>b.Rect.Contains(e.Location)); if(i<0) return;
        var item=buttons[i].Link;
        if(item.Url.Length==0)
        {
            if(e.Button==MouseButtons.Left) host.ShowBookmarkFolder(item.Folder,this,new Point(buttons[i].Rect.Left,buttons[i].Rect.Bottom));
            return;
        }
        if(e.Button==MouseButtons.Middle) host.NewTab(item.Url);
        else if(e.Button==MouseButtons.Left) { pressed=item; pressPoint=e.Location; dragging=false; Capture=true; }
        else if(e.Button==MouseButtons.Right)
        {
            var menu=BrowserMenu.Create(host.Appearance);
            menu.Items.Add("Открыть в новой вкладке",null,(_,_)=>host.NewTab(item.Url));
            menu.Items.Add("Изменить",null,(_,_)=>host.EditBookmark(item));
            menu.Items.Add("Удалить",null,(_,_)=>{host.Profile.Bookmarks.Remove(item);host.BookmarksChanged();});
            menu.Show(this,e.Location);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left && pressed is { } item)
        {
            int target=buttons.FindIndex(b=>b.Rect.Contains(e.Location));
            if(dragging && target>=0 && buttons[target].Link.Url.Length>0) host.MoveBookmark(item,buttons[target].Link);
            else if(!dragging && target>=0 && buttons[target].Link==item) host.NavigateText(item.Url);
        }
        pressed=null; dragging=false; if(Capture) Capture=false;
    }
}

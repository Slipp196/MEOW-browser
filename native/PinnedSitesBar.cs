using System.Drawing.Drawing2D;

namespace Hype;

public sealed class PinnedSitesBar : Control
{
    readonly BrowserForm host;
    readonly List<(Rectangle Bounds,Link Link)> items=[];
    readonly UiMotion motion;
    int hover=-1, painted=-1, layoutWidth=-1;
    bool dirty=true, dragging;
    Link? pressed;
    Point start;
    Rectangle add, overflow;
    int shown;
    public PinnedSitesBar(BrowserForm host)
    {
        this.host=host; motion=new(this);
        Dock=DockStyle.Top; Height=38; Visible=false; DoubleBuffered=true;
        SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
    }
    public void RefreshLinks() { dirty=true; Invalidate(); }
    void Measure()
    {
        if(!dirty && layoutWidth==Width) return;
        dirty=false; layoutWidth=Width; items.Clear();
        int x=12;
        add=new(Width-38,4,30,30);
        foreach(var link in host.Profile.PinnedSites)
        {
            int w=Math.Clamp(TextRenderer.MeasureText(link.Title,Font).Width+34,70,185);
            if(x+w>Width-74) break;
            items.Add((new(x,4,w,30),link)); x+=w+5;
        }
        shown=items.Count;
        overflow=shown<host.Profile.PinnedSites.Count?new(Width-72,4,30,30):Rectangle.Empty;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Measure();
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(host.Appearance.Chrome);
        for(int i=0;i<items.Count;i++)
        {
            var (r,link)=items[i];
            if(painted==i && motion.Value>0) Appearance.PaintControl(g,r,7,false,motion.Value);
            Appearance.Glyph(g,"globe",new(r.X+8,r.Y+8,15,15),host.Appearance.Muted);
            TextRenderer.DrawText(g,link.Title,Font,new Rectangle(r.X+28,r.Y,r.Width-33,r.Height),host.Appearance.Text,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        if(painted==-2 && motion.Value>0) Appearance.PaintControl(g,add,7,false,motion.Value);
        var a=add; a.Inflate(-7,-7); Appearance.Glyph(g,"plus",a,host.Appearance.Muted);
        if(!overflow.IsEmpty)
        {
            if(painted==-3 && motion.Value>0) Appearance.PaintControl(g,overflow,7,false,motion.Value);
            var o=overflow; o.Inflate(-7,-7); Appearance.Glyph(g,"more",o,host.Appearance.Muted);
        }
    }
    int Hit(Point p)
    {
        Measure();
        if(add.Contains(p)) return -2;
        if(overflow.Contains(p)) return -3;
        return items.FindIndex(x=>x.Bounds.Contains(p));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int hit=Hit(e.Location);
        if(pressed!=null && e.Button==MouseButtons.Left &&
            (Math.Abs(e.X-start.X)>SystemInformation.DragSize.Width || Math.Abs(e.Y-start.Y)>SystemInformation.DragSize.Height)) dragging=true;
        if(hit!=hover)
        {
            hover=hit;
            if(hit!=-1) { painted=hit; motion.To(1); } else motion.To(0);
            Invalidate();
        }
        Cursor=hit==-1?Cursors.Default:Cursors.Hand;
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=-1; motion.To(0); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); int i=Hit(e.Location);
        if(i==-2 && e.Button==MouseButtons.Left) { host.AddPinnedSite(); return; }
        if(i==-3 && e.Button==MouseButtons.Left)
        {
            var menu=BrowserMenu.Create(host.Appearance);
            foreach(var link in host.Profile.PinnedSites.Skip(shown))
                menu.Items.Add(link.Title,null,(_,_)=>host.OpenPinnedSite(link));
            menu.Show(this,new Point(overflow.Left,overflow.Bottom)); return;
        }
        if(i<0) return;
        var item=items[i].Link;
        if(e.Button==MouseButtons.Right)
        {
            var menu=BrowserMenu.Create(host.Appearance);
            menu.Items.Add("Открыть",null,(_,_)=>host.OpenPinnedSite(item));
            menu.Items.Add("Изменить",null,(_,_)=>host.EditPinnedSite(item));
            menu.Items.Add("Убрать с панели",null,(_,_)=>host.RemovePinnedSite(item));
            menu.Show(this,e.Location);
        }
        else if(e.Button==MouseButtons.Middle) host.NewTab(item.Url);
        else if(e.Button==MouseButtons.Left) { pressed=item; start=e.Location; dragging=false; Capture=true; }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left && pressed is { } item)
        {
            int i=Hit(e.Location);
            if(i>=0 && dragging) host.MovePinnedSite(item,items[i].Link);
            else if(i>=0 && items[i].Link==item) host.OpenPinnedSite(item);
        }
        pressed=null; dragging=false; if(Capture) Capture=false;
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); if(!Capture) { pressed=null; dragging=false; } }
    protected override void Dispose(bool disposing) { if(disposing) motion.Dispose(); base.Dispose(disposing); }
}

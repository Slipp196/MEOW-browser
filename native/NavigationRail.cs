using System.Drawing.Drawing2D;

namespace Hype;

// A compact navigation rail. Browser tabs live exclusively in the top bar.
public sealed class NavigationRail : Control
{
    readonly BrowserForm host;
    readonly UiMotion motion;
    static readonly (string Glyph,string Kind)[] sections=[
        ("grid","newtab"),("bookmark","bookmarks"),("history","history"),
        ("download","downloads"),("extensions","extensions")];
    int hover=-1, painted=-1;
    bool draggingWindow;
    Point down;
    Rectangle Logo => new(8,8,40,40);
    Rectangle Section(int i) => new(ShellMetrics.RailInset,62+i*40,
        ShellMetrics.RailWidth-2*ShellMetrics.RailInset,ShellMetrics.RailItemHeight);
    Rectangle Settings => new(ShellMetrics.RailInset,Math.Max(270,Height-46),
        ShellMetrics.RailWidth-2*ShellMetrics.RailInset,ShellMetrics.RailItemHeight);
    Appearance A => host.Appearance;

    public NavigationRail(BrowserForm host)
    {
        this.host=host; motion=new(this);
        Dock=DockStyle.Left; Width=ShellMetrics.RailWidth; Visible=false;
        DoubleBuffered=true; TabStop=false; BackColor=A.Chrome;
        SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
    }

    internal void RefreshSections() => Invalidate();
    int Hit(Point p)
    {
        if(Logo.Contains(p)) return -2;
        if(Settings.Contains(p)) return sections.Length;
        for(int i=0;i<sections.Length;i++) if(Section(i).Contains(p)) return i;
        return -1;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var background=new SolidBrush(A.Chrome)) g.FillRectangle(background,e.ClipRectangle);
        UiMotion.PaintBrand(g,Logo,host.Profile.LogoStyle,painted==-2?motion.Value:0);
        using(var line=new Pen(A.Line)) g.DrawLine(line,10,54,Width-10,54);
        for(int i=0;i<=sections.Length;i++)
        {
            bool settings=i==sections.Length;
            var r=settings?Settings:Section(i);
            string kind=settings?"settings":sections[i].Kind;
            bool selected=host.OpenSection==kind || host.OpenSection==null && host.Current?.Url=="hype://"+kind;
            float amount=painted==i?motion.Value:0;
            if(selected || amount>0) Appearance.Box(g,r,8,A.TabFill(selected?1:0,amount));
            if(selected)
            {
                using var indicator=new SolidBrush(A.Accent);
                g.FillRectangle(indicator,1,r.Y+9,2,r.Height-18);
            }
            var icon=new Rectangle(r.X+(r.Width-16)/2,r.Y+(r.Height-16)/2,16,16);
            UiMotion.PaintGlyph(g,settings?"settings":sections[i].Glyph,icon,selected?A.Text:A.Muted,amount);
        }
        using(var line=new Pen(A.Line)) g.DrawLine(line,10,Settings.Top-5,Width-10,Settings.Top-5);
        host.PaintSnow(g,ClientSize,2);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(draggingWindow && e.Button==MouseButtons.Left &&
            (Math.Abs(e.X-down.X)>SystemInformation.DragSize.Width || Math.Abs(e.Y-down.Y)>SystemInformation.DragSize.Height))
        { draggingWindow=false; host.BeginWindowDrag(); return; }
        int next=Hit(e.Location);
        if(next!=hover)
        {
            hover=next;
            if(next!=-1) { painted=next; motion.Restart(); } else motion.To(0);
            Invalidate();
        }
        Cursor=next!=-1?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        int hit=Hit(e.Location);
        if(hit==-2 || hit==0)
        {
            host.CloseSectionIsland();
            host.NewTab("hype://newtab");
        }
        else if(hit>=1) host.ShowSectionIsland(hit==sections.Length?"settings":sections[hit].Kind);
        else if(e.Y<54) { down=e.Location; draggingWindow=true; }
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if(e.Button==MouseButtons.Left && e.Y<54 && !Logo.Contains(e.Location))
        { draggingWindow=false; host.ToggleMaximize(); }
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); draggingWindow=false; }
    protected override void OnMouseLeave(EventArgs e)
    { base.OnMouseLeave(e); hover=-1; motion.To(0); Invalidate(); }
    protected override void Dispose(bool disposing) { if(disposing) motion.Dispose(); base.Dispose(disposing); }
}

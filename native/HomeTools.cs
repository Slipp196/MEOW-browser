using System.Drawing.Drawing2D;

namespace Hype;

sealed class HomeTools : Control
{
    readonly BrowserForm host;
    readonly Action arrange;
    readonly UiMotion motion;
    readonly System.Windows.Forms.Timer clock=new() { Interval=1000 };
    bool showTime;
    int hover=-1, painted=-1, pressed=-1, focusIndex;
    internal int PreferredWidth => showTime?170:126;
    public HomeTools(BrowserForm host,Action arrange)
    {
        this.host=host; this.arrange=arrange;
        motion=new(this); DoubleBuffered=true; TabStop=true; Cursor=Cursors.Hand;
        AccessibleName="Часы и тема";
        SetStyle(ControlStyles.UserPaint|ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
        clock.Tick+=(_,_)=>Invalidate();
    }
    Rectangle Item(int i) => new(8+i*37+(showTime && i>0?44:0),5,34,30);
    int Hit(Point p)
    {
        for(int i=0;i<3;i++) if(Item(i).Contains(p)) return i;
        return showTime && p.X>=42 && p.X<84?0:-1;
    }
    void ActivateItem(int i)
    {
        if(i==0)
        {
            showTime=!showTime;
            if(showTime && Visible) clock.Start(); else clock.Stop();
            arrange();
        }
        else if(i==1) host.SetLightTheme(true);
        else if(i==2) host.SetLightTheme(false);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        var a=host.Appearance;
        using(var background=new SolidBrush(a.Background)) g.FillRectangle(background,e.ClipRectangle);
        var frame=ClientRectangle; frame.Inflate(-1,-1);
        Appearance.Box(g,frame,11,a.Surface,a.Line);
        string[] icons=["clock","sun","moon"];
        for(int i=0;i<3;i++)
        {
            var r=Item(i);
            bool selected=i==1 && Appearance.LightMode || i==2 && !Appearance.LightMode || i==0 && showTime;
            float amount=painted==i?motion.Value:0;
            if(selected || amount>0 || Focused && focusIndex==i)
                Appearance.Box(g,r,7,a.TabFill(selected?1:0,amount),Focused && focusIndex==i?a.Line:null);
            var icon=r; icon.Inflate(-8,-6);
            UiMotion.PaintGlyph(g,icons[i],icon,selected?a.Text:a.Muted,amount);
        }
        if(showTime)
            TextRenderer.DrawText(g,DateTime.Now.ToString("HH:mm"),Typography.Ui(9),new Rectangle(42,5,42,30),
                a.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int i=Hit(e.Location);
        if(i==hover) return;
        hover=i;
        if(i>=0)
        {
            painted=i; motion.Restart();
        }
        else motion.To(0);
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    { base.OnMouseLeave(e); hover=-1; motion.To(0); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    { base.OnMouseDown(e); if(e.Button==MouseButtons.Left) { pressed=Hit(e.Location); Focus(); } }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left && pressed>=0 && pressed==Hit(e.Location)) ActivateItem(pressed);
        pressed=-1;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(e.KeyCode is Keys.Left or Keys.Right)
        { focusIndex=(focusIndex+(e.KeyCode==Keys.Right?1:2))%3; e.SuppressKeyPress=true; Invalidate(); }
        else if(e.KeyCode is Keys.Enter or Keys.Space) { e.SuppressKeyPress=true; ActivateItem(focusIndex); }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if(clock!=null) { if(Visible && showTime) clock.Start(); else clock.Stop(); }
    }
    protected override void Dispose(bool disposing)
    { if(disposing) { clock.Dispose(); motion.Dispose(); } base.Dispose(disposing); }
}

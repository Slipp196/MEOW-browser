using System.Drawing.Drawing2D;

namespace Hype;

sealed class LogoPicker : Control
{
    readonly BrowserForm host;
    int hover=-1;
    public LogoPicker(BrowserForm host)
    {
        this.host=host; DoubleBuffered=true; TabStop=true; Cursor=Cursors.Hand;
        AccessibleName="Выбор значка Hype";
        SetStyle(ControlStyles.UserPaint|ControlStyles.Selectable|ControlStyles.ResizeRedraw, true);
    }
    Rectangle Card(int i)
    {
        const int columns=3;
        int width=Math.Max(1,(ClientSize.Width-16)/columns);
        int row=i/columns, count=Math.Min(columns,BrandIcons.Styles.Length-row*columns);
        int start=Math.Max(0,(ClientSize.Width-(count*width+(count-1)*8))/2);
        return new(start+(i%columns)*(width+8),row*76,width,68);
    }
    int Hit(Point p)
    {
        for(int i=0;i<BrandIcons.Styles.Length;i++) if(Card(i).Contains(p)) return i;
        return -1;
    }
    void SelectStyle(int i)
    {
        if(i<0 || i>=BrandIcons.Styles.Length) return;
        host.SetLogoStyle(BrandIcons.Styles[i].Id); Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; var a=host.Appearance;
        for(int i=0;i<BrandIcons.Styles.Length;i++)
        {
            var r=Card(i); var style=BrandIcons.Styles[i]; bool selected=style.Id==BrandIcons.Get(host.Profile.LogoStyle).Id;
            Appearance.Box(g,r,11,selected?a.Raised:hover==i?a.Surface:a.Chrome,
                selected?a.Accent:hover==i?a.Line:a.ContentEdge);
            BrandIcons.Paint(g,new Rectangle(r.X+(r.Width-42)/2,r.Y+2,42,42),style.Id);
            TextRenderer.DrawText(g,style.Name,Typography.Ui(10,selected?FontStyle.Bold:FontStyle.Regular),
                new Rectangle(r.X+3,r.Y+43,Math.Max(1,r.Width-6),22),a.Text,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            if(selected)
            {
                using var pen=new Pen(a.Accent,2) { StartCap=LineCap.Round, EndCap=LineCap.Round };
                g.DrawLine(pen,r.Right-13,r.Top+10,r.Right-10,r.Top+13);
                g.DrawLine(pen,r.Right-10,r.Top+13,r.Right-5,r.Top+7);
            }
        }
        if(Focused)
        {
            using var pen=new Pen(a.Line) { DashStyle=DashStyle.Dot };
            g.DrawRectangle(pen,0,0,Math.Max(1,Width-1),Math.Max(1,Height-1));
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int hit=Hit(e.Location);
        if(hit!=hover) { hover=hit; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=-1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    { base.OnMouseDown(e); if(e.Button==MouseButtons.Left) { Focus(); SelectStyle(Hit(e.Location)); } }
    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int delta=e.KeyCode switch { Keys.Left=>-1,Keys.Right=>1,Keys.Up=>-3,Keys.Down=>3,_=>0 };
        if(delta==0) return;
        int index=Array.FindIndex(BrandIcons.Styles,s=>s.Id==BrandIcons.Get(host.Profile.LogoStyle).Id);
        SelectStyle((index+delta+BrandIcons.Styles.Length)%BrandIcons.Styles.Length); e.Handled=true;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

public sealed partial class BrowserForm
{
    Icon? brandIcon;
    string? appliedBrand;
    internal void RefreshBrand()
    {
        string id=BrandIcons.Get(Profile.LogoStyle).Id;
        Profile.LogoStyle=id;
        if(appliedBrand==id) return;
        var old=brandIcon;
        brandIcon=BrandIcons.MakeIcon(id); Icon=brandIcon; appliedBrand=id; old?.Dispose();
        chrome.Invalidate(); sidebar.Invalidate();
        foreach(var tab in Tabs)
            if(tab.InternalView is { } page)
                foreach(var banner in page.Controls.OfType<HomeBanner>()) banner.Invalidate();
    }
    internal void SetLogoStyle(string id)
    {
        id=BrandIcons.Get(id).Id;
        if(Profile.LogoStyle==id) return;
        Profile.LogoStyle=id; Profile.Save(); RefreshBrand(); appContext?.PreferencesChanged(this);
    }
    void DisposeBrand() { brandIcon?.Dispose(); brandIcon=null; }
}

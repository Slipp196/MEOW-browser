using System.Drawing.Drawing2D;

namespace Hype;

public record AddressSuggestion(string Title,string Value,string Detail,string Icon);

// An owned, non-activating window keeps keyboard focus in the address field.
public sealed class AddressPopup : Form
{
    readonly BrowserForm host;
    List<AddressSuggestion> items=[];
    int selected=-1;
    const int Row=48, PaddingSize=6;
    public AddressSuggestion? Selection => selected>=0 && selected<items.Count?items[selected]:null;
    public AddressPopup(BrowserForm host)
    {
        this.host=host; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual; BackColor=host.Appearance.Surface; DoubleBuffered=true;
        SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x00000080; return p; }
    }
    public void UpdateItems(List<AddressSuggestion> suggestions,Point screen,int width)
    {
        items=suggestions; selected=-1;
        if(items.Count==0) { Hide(); return; }
        var area=Screen.FromPoint(screen).WorkingArea;
        int w=Math.Min(width,area.Width),h=items.Count*Row+PaddingSize*2;
        Bounds=new Rectangle(Math.Clamp(screen.X,area.Left,Math.Max(area.Left,area.Right-w)),
            Math.Clamp(screen.Y,area.Top,Math.Max(area.Top,area.Bottom-h)),w,h);
        using var path=Appearance.Round(new RectangleF(0,0,w,h),16);
        var old=Region; Region=new Region(path); old?.Dispose();
        if(!Visible) Show(host);
        Invalidate();
    }
    public void MoveSelection(int delta)
    {
        if(items.Count==0) return;
        selected=selected<0?(delta>0?0:items.Count-1):(selected+delta+items.Count)%items.Count; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; var a=host.Appearance;
        g.Clear(a.Surface);
        for(int i=0;i<items.Count;i++)
        {
            var r=new Rectangle(6,PaddingSize+i*Row,Width-12,Row-2);
            if(i==selected) Appearance.PaintControl(g,r,11,true,true);
            Appearance.Glyph(g,items[i].Icon,new Rectangle(r.X+10,r.Y+12,21,21),a.Muted);
            TextRenderer.DrawText(g,items[i].Title,Font,new Rectangle(r.X+42,r.Y+3,r.Width-55,22),a.Text,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g,items[i].Detail,Font,new Rectangle(r.X+42,r.Y+24,r.Width-55,19),a.Muted,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        using var pen=new Pen(Color.FromArgb(80,80,80)); using var border=Appearance.Round(new RectangleF(.5f,.5f,Width-1,Height-1),16);
        g.DrawPath(pen,border);
    }
    int Hit(int y) => y<PaddingSize?-1:(y-PaddingSize)/Row;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int i=Hit(e.Y); if(i>=items.Count) i=-1;
        if(i!=selected) { selected=i; Invalidate(); }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); int i=Hit(e.Y);
        if(e.Button==MouseButtons.Left && i>=0 && i<items.Count) host.AcceptSuggestion(items[i].Value);
    }
}

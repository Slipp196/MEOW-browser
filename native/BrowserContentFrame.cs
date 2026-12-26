using System.Drawing.Drawing2D;

namespace Hype;

public sealed class BrowserContentFrame : Panel
{
    readonly Appearance appearance;
    bool framed=true;
    internal const int Corner=26;
    public BrowserContentFrame(Appearance appearance)
    {
        this.appearance=appearance;
        Dock=DockStyle.Fill; BackColor=appearance.Background;
        Padding=new Padding(1,1,0,0); DoubleBuffered=true;
        SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
    }
    internal static GraphicsPath Outline(int width,int height)
    {
        float r=Math.Min(Corner,Math.Min(width,height)/2f);
        var p=new GraphicsPath();
        p.AddArc(0,0,2*r,2*r,180,90);
        p.AddLine(r,0,width,0); p.AddLine(width,0,width,height);
        p.AddLine(width,height,0,height); p.CloseFigure();
        return p;
    }
    public void SetFramed(bool value)
    {
        if(framed==value) return;
        framed=value; Padding=value?new Padding(1,1,0,0):Padding.Empty;
        UpdateShape(); Invalidate();
    }
    void UpdateShape()
    {
        var old=Region;
        if(framed && Width>Corner*2 && Height>Corner*2)
        {
            using var path=Outline(Width,Height);
            Region=new Region(path);
        }
        else Region=null;
        old?.Dispose();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateShape(); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if(!framed || Width<2 || Height<2) { base.OnPaintBackground(e); return; }
        e.Graphics.Clear(appearance.Chrome);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=Outline(Width,Height);
        using var fill=new SolidBrush(appearance.Background); e.Graphics.FillPath(fill,path);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(!framed || Width<Corner*2 || Height<Corner*2) return;
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using var edge=new GraphicsPath();
        edge.AddLine(.5f,Height,.5f,Corner);
        edge.AddArc(.5f,.5f,Corner*2,Corner*2,180,90);
        edge.AddLine(Corner,.5f,Width,.5f);
        using var pen=new Pen(appearance.Line); g.DrawPath(pen,edge);
    }
}

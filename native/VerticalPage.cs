namespace Hype;

// A vertically scrolling page with a fixed-width viewport. Children never
// enlarge the scrollable area horizontally during window transitions.
public class VerticalPage : Panel
{
    readonly BrowserForm host;
    int contentHeight,offset,dragY,dragOffset;
    bool dragging;
    const int Gutter=12;
    public int ScrollOffset => offset;
    public int ViewportWidth => Math.Max(0,ClientSize.Width-(HasScroll?Gutter:0));
    bool HasScroll => ClientSize.Height>0 && contentHeight>ClientSize.Height;
    int MaxOffset => Math.Max(0,contentHeight-ClientSize.Height);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? ArrangeRequested { get; set; }

    public VerticalPage(BrowserForm host)
    {
        this.host=host; AutoScroll=false; DoubleBuffered=true;
        BackColor=host.Appearance.Background;
        SetStyle(ControlStyles.ResizeRedraw|ControlStyles.UserPaint,true);
    }
    public void SetContentHeight(int height)
    {
        int next=Math.Max(0,height);
        if(next==contentHeight) return;
        contentHeight=next; offset=Math.Clamp(offset,0,MaxOffset);
        Invalidate(new Rectangle(Math.Max(0,Width-Gutter),0,Gutter,Height));
    }
    protected virtual void ArrangeContents() => ArrangeRequested?.Invoke();
    public void ArrangePage() => ArrangeContents();
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        offset=Math.Clamp(offset,0,MaxOffset);
        ArrangeContents();
    }
    void ScrollTo(int value)
    {
        int next=Math.Clamp(value,0,MaxOffset);
        if(next==offset) return;
        offset=next; ArrangeContents(); Invalidate();
    }
    void Wheel(object? sender,MouseEventArgs e)
    {
        if(!HasScroll) return;
        ScrollTo(offset-(e.Delta/SystemInformation.MouseWheelScrollDelta)*72);
        if(e is HandledMouseEventArgs handled) handled.Handled=true;
    }
    public void Track(Control child)
    {
        child.MouseWheel+=Wheel;
        foreach(Control nested in child.Controls) Track(nested);
        if(child.Parent==this) child.Enter+=(_,_)=>{
            if(!HasScroll) return;
            if(child.Top<0) ScrollTo(offset+child.Top-8);
            else if(child.Bottom>ClientSize.Height) ScrollTo(offset+child.Bottom-ClientSize.Height+8);
        };
    }
    Rectangle Thumb
    {
        get
        {
            if(!HasScroll) return Rectangle.Empty;
            int h=Math.Min(ClientSize.Height,Math.Max(24,ClientSize.Height*ClientSize.Height/Math.Max(1,contentHeight)));
            int travel=Math.Max(0,ClientSize.Height-h);
            int y=MaxOffset==0?0:(int)((long)offset*travel/MaxOffset);
            return new Rectangle(ClientSize.Width-8,y+2,5,Math.Max(1,h-4));
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e) { Wheel(this,e); if(e is not HandledMouseEventArgs h || !h.Handled) base.OnMouseWheel(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(HasScroll)
        {
            using var brush=new SolidBrush(Color.FromArgb(75,75,75));
            e.Graphics.FillRectangle(brush,Thumb);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(!HasScroll || e.Button!=MouseButtons.Left || e.X<ViewportWidth) return;
        var thumb=Thumb;
        if(!thumb.Contains(e.Location))
        {
            int travel=Math.Max(1,ClientSize.Height-thumb.Height);
            ScrollTo((int)((long)Math.Clamp(e.Y-thumb.Height/2,0,travel)*MaxOffset/travel));
        }
        dragging=true; dragY=e.Y; dragOffset=offset; Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(!dragging || !HasScroll) return;
        int travel=Math.Max(1,ClientSize.Height-Thumb.Height);
        ScrollTo(dragOffset+(int)((long)(e.Y-dragY)*MaxOffset/travel));
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging=false; Capture=false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if(!Capture) dragging=false; }
}

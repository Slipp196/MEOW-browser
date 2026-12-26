namespace Hype;

// Mouse capture keeps the drag active even after the pointer leaves the window.
sealed class TabDrag : IDisposable
{
    static TabDrag? active;
    readonly BrowserForm host;
    readonly Control capture;
    BrowserTab? tab;
    Point start;
    bool dragging;
    DragPreview? preview;
    public BrowserTab? Candidate => tab;
    public TabDrag(BrowserForm host,Control capture) { this.host=host; this.capture=capture; }
    public bool Begin(BrowserTab candidate,Point screen)
    {
        // WinForms may already own capture during MouseDown. Releasing it here
        // synchronously raises MouseCaptureChanged and cancels the gesture.
        if(active!=null && active!=this) active.Cancel();
        preview?.Dispose(); preview=null; dragging=false;
        tab=candidate; start=screen; active=this;
        if(!capture.Capture) capture.Capture=true;
        return capture.Capture && tab!=null;
    }
    public bool Move(Point screen)
    {
        if(tab==null || !capture.Capture) return false;
        var threshold=SystemInformation.DragSize;
        if(!dragging && (Math.Abs(screen.X-start.X)>threshold.Width/2 || Math.Abs(screen.Y-start.Y)>threshold.Height/2))
            dragging=true;
        if(!dragging) return false;
        if(!host.Bounds.Contains(screen))
        {
            preview??=new DragPreview(tab.Title,host.Appearance);
            preview.Location=new(screen.X+12,screen.Y+12);
            if(!preview.Visible) preview.Show();
        }
        else if(preview?.Visible==true) preview.Hide();
        return true;
    }
    public void End(Point screen)
    {
        var moved=tab; bool outside=dragging && !host.Bounds.Contains(screen);
        Cancel();
        if(moved!=null && outside)
            BrowserMenu.AfterCurrentEvent(()=>{ if(!host.IsDisposed && !host.Disposing) host.DropTabOutside(moved,screen); });
    }
    public void Cancel()
    {
        tab=null; dragging=false;
        if(active==this) active=null;
        preview?.Dispose(); preview=null;
        if(capture.Capture) capture.Capture=false;
    }
    public static bool CancelActive()
    {
        if(active==null) return false;
        active.Cancel(); return true;
    }
    public void Dispose() => Cancel();

    sealed class DragPreview : Form
    {
        readonly Appearance a;
        public DragPreview(string title,Appearance appearance)
        {
            a=appearance; Text=title; FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false; StartPosition=FormStartPosition.Manual;
            Size=new(205,36); BackColor=a.Raised; TopMost=true;
            DoubleBuffered=true; SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x00000080; return p; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Appearance.Box(e.Graphics,ClientRectangle,8,a.Raised,a.Line);
            Appearance.Glyph(e.Graphics,"globe",new(10,9,17,17),a.Muted);
            TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(34,0,160,Height),a.Text,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
    }
}

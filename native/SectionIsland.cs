using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Web.WebView2.Core;

namespace Hype;

public sealed partial class BrowserForm
{
    SectionIsland? sectionIsland;
    internal string? OpenSection => sectionIsland?.Kind;

    internal void ShowSectionIsland(string kind)
    {
        if(IsDisposed || Disposing || !Visible || WindowState==FormWindowState.Minimized) return;
        if(sectionIsland?.Kind==kind) { CloseSectionIsland(); return; }
        if(sectionIsland==null) sectionIsland=new SectionIsland(this,content);
        sectionIsland.ShowSection(kind);
        chrome.RefreshChrome();
    }

    internal void CloseSectionIsland()
    {
        var island=sectionIsland;
        if(island==null) return;
        sectionIsland=null;
        island.Dispose();
        if(!IsDisposed && !Disposing) { chrome?.RefreshChrome(); }
    }
}

sealed class PageShade : Form
{
    readonly Action dismiss;
    Bitmap? picture;
    public PageShade(Action dismiss)
    {
        this.dismiss=dismiss;
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; StartPosition=FormStartPosition.Manual;
        BackColor=Color.Black; Opacity=.58; DoubleBuffered=true;
        MouseDown+=(_,_)=>dismiss();
    }
    protected override bool ShowWithoutActivation => true;
    public void SetPicture(Bitmap image)
    {
        if(IsDisposed) { image.Dispose(); return; }
        picture?.Dispose(); picture=image; Opacity=1; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(picture!=null)
        {
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(picture,ClientRectangle);
            using var dim=new SolidBrush(Color.FromArgb(125,0,0,0));
            e.Graphics.FillRectangle(dim,ClientRectangle);
        }
        base.OnPaint(e);
    }
    protected override void Dispose(bool disposing) { if(disposing) picture?.Dispose(); base.Dispose(disposing); }
}

sealed class SectionIsland : IDisposable
{
    readonly BrowserForm host;
    readonly Control content;
    readonly PageShade shade;
    readonly Form card;
    readonly System.Windows.Forms.Timer motion=new() { Interval=16 };
    readonly Stopwatch clock=new();
    readonly FlatAction close;
    Control? page;
    Rectangle destination;
    bool disposed;
    public string? Kind { get; private set; }

    public SectionIsland(BrowserForm host,Control content)
    {
        this.host=host; this.content=content;
        shade=new PageShade(host.CloseSectionIsland);
        card=new Form { FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false,
            StartPosition=FormStartPosition.Manual, BackColor=host.Appearance.Background,
            KeyPreview=true, Font=Typography.Ui(10) };
        close=new FlatAction(host,"×") { AccessibleName="Закрыть панель", TabStop=true };
        close.Click+=(_,_)=>host.CloseSectionIsland();
        card.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; host.CloseSectionIsland(); } };
        card.Controls.Add(close);
        card.Paint+=(_,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var path=Appearance.Round(new RectangleF(.5f,.5f,card.Width-1,card.Height-1),16);
            using var pen=new Pen(host.Appearance.Line); e.Graphics.DrawPath(pen,path);
        };
        motion.Tick+=(_,_)=>Animate();
        host.LocationChanged+=HostMoved; host.Resize+=HostMoved; content.SizeChanged+=HostMoved;
    }

    public void ShowSection(string kind)
    {
        if(disposed) return;
        bool first=Kind==null; Kind=kind;
        if(first) Position();
        var next=InternalPages.Create(host,"hype://"+kind);
        next.BackColor=host.Appearance.Background;
        next.Bounds=new Rectangle(8,8,Math.Max(1,card.ClientSize.Width-16),Math.Max(1,card.ClientSize.Height-16));
        next.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        card.SuspendLayout();
        try
        {
            var previous=page; page=next;
            card.Controls.Add(next); next.BringToFront(); close.BringToFront();
            previous?.Dispose();
        }
        finally { card.ResumeLayout(true); }
        if(first) { shade.Show(host); card.Show(host); _=CapturePage(); }
        card.BringToFront();
        if(SystemInformation.IsMenuAnimationEnabled) { clock.Restart(); motion.Start(); }
        else Position();
    }

    void HostMoved(object? sender,EventArgs e)
    {
        if(disposed) return;
        if(host.WindowState==FormWindowState.Minimized) { host.CloseSectionIsland(); return; }
        Position();
    }
    void Position()
    {
        if(disposed || !content.IsHandleCreated) return;
        var area=content.RectangleToScreen(content.ClientRectangle);
        if(area.Width<50 || area.Height<50) return;
        shade.Bounds=area;
        if(area.Width>52 && area.Height>52)
        {
            using var outline=BrowserContentFrame.Outline(area.Width,area.Height);
            var oldShadeRegion=shade.Region; shade.Region=new Region(outline); oldShadeRegion?.Dispose();
        }
        int width=Math.Min(900,Math.Max(1,area.Width-40));
        int height=Math.Min(640,Math.Max(1,area.Height-40));
        destination=new(area.X+(area.Width-width)/2,area.Y+(area.Height-height)/2,width,height);
        card.Bounds=destination;
        close.Bounds=new(Math.Max(0,width-45),12,32,32); close.BringToFront();
        using var path=Appearance.Round(new RectangleF(0,0,width,height),16);
        var old=card.Region; card.Region=new Region(path); old?.Dispose();
    }
    void Animate()
    {
        if(disposed) return;
        float t=Math.Clamp((float)clock.Elapsed.TotalMilliseconds/150,0,1);
        float ease=1-(1-t)*(1-t)*(1-t);
        card.Location=new Point(destination.X,destination.Y+(int)Math.Round(6*(1-ease)));
        if(t>=1) { motion.Stop(); clock.Stop(); }
    }

    async Task CapturePage()
    {
        // A transient, low-resolution snapshot softens only the page behind the panel.
        try
        {
            Bitmap? original=null;
            if(host.Current?.View?.CoreWebView2 is { } core)
            {
                using var stream=new MemoryStream();
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
                if(disposed) return;
                stream.Position=0; using var image=Image.FromStream(stream); original=new Bitmap(image);
            }
            else if(host.Current?.InternalView is { Width:>0, Height:>0 } internalPage)
            {
                original=new Bitmap(internalPage.Width,internalPage.Height);
                internalPage.DrawToBitmap(original,new Rectangle(Point.Empty,original.Size));
            }
            if(original==null) return;
            using(original)
            {
                if(disposed) return;
                var soft=new Bitmap(Math.Max(1,original.Width/18),Math.Max(1,original.Height/18));
                using(var g=Graphics.FromImage(soft))
                { g.InterpolationMode=InterpolationMode.HighQualityBilinear; g.DrawImage(original,new Rectangle(Point.Empty,soft.Size)); }
                shade.SetPicture(soft);
            }
        }
        catch(Exception) { /* The dim layer remains usable when capture is unavailable. */ }
    }

    public void Dispose()
    {
        if(disposed) return; disposed=true;
        host.LocationChanged-=HostMoved; host.Resize-=HostMoved; content.SizeChanged-=HostMoved;
        motion.Stop(); motion.Dispose();
        card.Close(); card.Dispose(); shade.Close(); shade.Dispose();
    }
}

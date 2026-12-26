using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace Hype;

public sealed class DownloadShelf : Panel
{
    readonly BrowserForm host;
    readonly List<CoreWebView2DownloadOperation> operations;
    readonly HashSet<CoreWebView2DownloadOperation> observed=[];
    readonly FlatAction pause,cancel,all,hide;
    readonly System.Windows.Forms.Timer pulse=new() { Interval=500 };
    double lastBytes=-1;
    CoreWebView2DownloadOperation? current;
    public List<CoreWebView2DownloadOperation> Active => operations.Where(o=>o.State!=CoreWebView2DownloadState.Completed).ToList();
    public DownloadShelf(BrowserForm host)
    {
        this.host=host; operations=host.DownloadOperations;
        Dock=DockStyle.Bottom; Height=61; Visible=false; DoubleBuffered=true;
        pause=new FlatAction(host,"Пауза"); cancel=new FlatAction(host,"Отмена");
        all=new FlatAction(host,"Все загрузки"); hide=new FlatAction(host,"×");
        Controls.AddRange([pause,cancel,all,hide]);
        pause.Click += (_,_)=>TogglePause();
        cancel.Click += (_,_)=>{ if(Current is { } op) CancelOperation(op); };
        all.Click += (_,_)=>host.NewTab("hype://downloads");
        hide.Click += (_,_)=>{ Visible=false; pulse.Stop(); };
        pulse.Tick += (_,_)=>
        {
            if(Current is not { } op || op.State!=CoreWebView2DownloadState.InProgress) { RefreshState(); return; }
            double bytes=op.BytesReceived;
            if(bytes==lastBytes) return;
            lastBytes=bytes; Invalidate(new Rectangle(0,0,Math.Max(0,Width-360),Height));
        };
    }
    CoreWebView2DownloadOperation? Current => current;
    public void Add(CoreWebView2DownloadOperation operation)
    {
        operations.RemoveAll(o=>o.State==CoreWebView2DownloadState.Completed);
        operations.Insert(0,operation); Observe(operation); current=operation; lastBytes=-1; Visible=true; pulse.Start(); RefreshState();
    }
    public void CancelOperation(CoreWebView2DownloadOperation operation)
    {
        try { operation.Cancel(); } catch { }
        operations.Remove(operation); if(current==operation) current=operations.FirstOrDefault(); RefreshState();
    }
    public void ShowOperation(CoreWebView2DownloadOperation operation)
    {
        if(!operations.Contains(operation)) return;
        Observe(operation); current=operation; lastBytes=-1; Visible=true; pulse.Start(); RefreshState();
    }
    void Observe(CoreWebView2DownloadOperation operation)
    {
        if(observed.Add(operation)) operation.StateChanged+=OperationChanged;
    }
    void OperationChanged(object? sender,object e) { if(sender==current && !IsDisposed) RefreshState(); }
    void TogglePause()
    {
        if(Current is not { } op) return;
        try
        {
            if(op.State==CoreWebView2DownloadState.Completed)
                Process.Start(new ProcessStartInfo(op.ResultFilePath) { UseShellExecute=true });
            else if(op.State==CoreWebView2DownloadState.InProgress) op.Pause();
            else if(op.CanResume) op.Resume();
        }
        catch { }
        RefreshState();
    }
    void RefreshState()
    {
        var op=Current;
        if(op==null) { Visible=false; pulse.Stop(); return; }
        pause.Text=op.State==CoreWebView2DownloadState.Completed?"Открыть":op.State==CoreWebView2DownloadState.InProgress?"Пауза":"Продолжить";
        pause.Enabled=op.State==CoreWebView2DownloadState.Completed || op.State==CoreWebView2DownloadState.InProgress || op.CanResume;
        cancel.Enabled=op.State!=CoreWebView2DownloadState.Completed;
        if(op.State==CoreWebView2DownloadState.InProgress && Visible) pulse.Start(); else pulse.Stop();
        Invalidate();
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e); if(pause==null) return;
        hide.Bounds=new(Width-42,13,32,34); all.Bounds=new(Width-166,13,112,34);
        cancel.Bounds=new(Width-255,13,80,34); pause.Bounds=new(Width-346,13,84,34);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if(host==null) { base.OnPaintBackground(e); return; }
        e.Graphics.Clear(host.Appearance.Chrome);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); if(Current is not { } op) return;
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        string name=Path.GetFileName(op.ResultFilePath);
        double total=op.TotalBytesToReceive.HasValue?(double)op.TotalBytesToReceive.Value:0;
        double received=op.BytesReceived;
        string progress=total>0?$"{Math.Clamp(received*100/total,0,100):0}%":$"{received/1024:0} КБ";
        if(op.State==CoreWebView2DownloadState.Completed) progress="Готово";
        TextRenderer.DrawText(g,name,Font,new Rectangle(16,5,Math.Max(20,Width-370),26),host.Appearance.Text,
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g,progress,Font,new Rectangle(16,30,Math.Max(20,Width-370),22),host.Appearance.Muted,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        if(total>0)
        {
            int w=(int)(Math.Max(0,Width-370)*Math.Clamp(received/total,0,1));
            using var pen=new Pen(host.Appearance.Muted,2); g.DrawLine(pen,16,Height-3,16+w,Height-3);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            foreach(var operation in observed) try { operation.StateChanged-=OperationChanged; } catch { }
            observed.Clear(); pulse.Dispose();
        }
        base.Dispose(disposing);
    }
}

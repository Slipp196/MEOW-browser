using Microsoft.Web.WebView2.Core;
using System.Drawing.Drawing2D;

namespace Hype;

// An owned window floats above WebView2 without changing the page layout.
public sealed class FindBar : Panel
{
    readonly BrowserForm host;
    readonly TextBox input;
    readonly Label count;
    readonly FlatAction previous,next,close;
    readonly System.Windows.Forms.Timer debounce=new() { Interval=180 };
    CoreWebView2Find? find;
    FindWindow? popup;
    int generation;
    public CoreWebView2? BoundCore { get; private set; }
    public FindBar(BrowserForm host)
    {
        this.host=host; Size=new(386,48); DoubleBuffered=true;
        BackColor=host.Appearance.Surface;
        input=new TextBox { BorderStyle=BorderStyle.None, BackColor=host.Appearance.Surface,
            ForeColor=host.Appearance.Text, Font=Typography.Ui(11), PlaceholderText="Найти на странице" };
        count=new Label { ForeColor=host.Appearance.Muted, BackColor=Color.Transparent,
            TextAlign=ContentAlignment.MiddleCenter };
        previous=new FlatAction(host,"‹"); next=new FlatAction(host,"›"); close=new FlatAction(host,"×");
        Controls.AddRange([input,count,previous,next,close]);
        previous.AccessibleName="Предыдущее совпадение"; next.AccessibleName="Следующее совпадение";
        close.AccessibleName="Закрыть поиск";
        previous.Click+=(_,_)=>Previous(); next.Click+=(_,_)=>Next(); close.Click+=(_,_)=>host.CloseFind();
        input.TextChanged+=(_,_)=>{ debounce.Stop(); debounce.Start(); };
        input.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; host.CloseFind(); }
            else if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; if(e.Shift) Previous(); else Next(); }
        };
        debounce.Tick+=async (_,_)=>{ debounce.Stop(); await Search(); };
        host.LocationChanged+=Reposition; host.Resize+=Reposition;
        ArrangeFields();
    }
    void ArrangeFields()
    {
        if(input==null) return;
        int w=ClientSize.Width;
        input.Bounds=new(13,13,Math.Max(40,w-198),23);
        count.Bounds=new(input.Right+3,7,52,34);
        previous.Bounds=new(count.Right+2,7,30,34);
        next.Bounds=new(previous.Right+2,7,30,34);
        close.Bounds=new(next.Right+4,7,30,34);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); ArrangeFields(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var pen=new Pen(host.Appearance.Line);
        using var path=Appearance.Round(new RectangleF(.5f,.5f,Width-1,Height-1),11);
        e.Graphics.DrawPath(pen,path);
    }
    void Reposition(object? sender,EventArgs e)
    {
        if(popup==null || popup.IsDisposed || !host.IsHandleCreated) return;
        var area=host.FindPopupArea();
        popup.Location=new(Math.Max(area.Left+4,area.Right-popup.Width-14),area.Top+12);
    }
    public void Open(CoreWebView2 core)
    {
        if(BoundCore!=core)
        {
            Stop(); BoundCore=core;
            try { find=core.Find; find.MatchCountChanged+=Changed; find.ActiveMatchIndexChanged+=Changed; }
            catch { find=null; }
        }
        if(popup==null || popup.IsDisposed)
        {
            popup=new FindWindow { Size=new(386,48), BackColor=host.Appearance.Surface };
            Dock=DockStyle.Fill; popup.Controls.Add(this);
        }
        Reposition(this,EventArgs.Empty);
        if(!popup.Visible) popup.Show(host);
        popup.Activate(); input.Focus(); input.SelectAll();
        if(input.Text.Length>0) { debounce.Stop(); debounce.Start(); }
    }
    public void HidePopup()
    {
        bool focused=popup?.ContainsFocus==true;
        popup?.Hide();
        if(focused && !host.IsDisposed && !host.Disposing) host.Activate();
    }
    void Changed(object? sender,object e) => UpdateCount();
    void UpdateCount()
    {
        try { count.Text=find==null || find.MatchCount==0 ? (input.Text.Length>0?"0/0":"") : $"{find.ActiveMatchIndex}/{find.MatchCount}"; }
        catch { }
    }
    async Task Search()
    {
        int version=++generation; var core=BoundCore; var current=find;
        if(core==null || current==null) { count.Text=""; return; }
        try
        {
            if(input.Text.Length==0) { current.Stop(); count.Text=""; return; }
            var options=core.Environment.CreateFindOptions();
            options.FindTerm=input.Text; options.ShouldHighlightAllMatches=true; options.SuppressDefaultFindDialog=true;
            await current.StartAsync(options);
            if(version==generation && current==find) UpdateCount();
        }
        catch(Exception ex) { Console.Error.WriteLine("Find: "+ex); if(version==generation) count.Text="—"; }
    }
    public void Next() { try { find?.FindNext(); UpdateCount(); } catch { } }
    public void Previous() { try { find?.FindPrevious(); UpdateCount(); } catch { } }
    public void Stop()
    {
        generation++; debounce.Stop();
        if(find!=null)
        {
            try { find.MatchCountChanged-=Changed; find.ActiveMatchIndexChanged-=Changed; find.Stop(); } catch { }
        }
        find=null; BoundCore=null; count.Text="";
    }
    internal void DisposePopup()
    {
        host.LocationChanged-=Reposition; host.Resize-=Reposition;
        if(popup!=null) { popup.Dispose(); popup=null; } else Dispose();
    }
    protected override void Dispose(bool disposing) { if(disposing) { Stop(); debounce.Dispose(); } base.Dispose(disposing); }

    sealed class FindWindow : Form
    {
        public FindWindow()
        {
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; StartPosition=FormStartPosition.Manual;
            SetStyle(ControlStyles.ResizeRedraw,true);
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if(Width<2 || Height<2) return;
            using var path=Appearance.Round(new RectangleF(0,0,Width,Height),11);
            var old=Region; Region=new Region(path); old?.Dispose();
        }
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Web.WebView2.Core;

namespace Hype;

public class SurfacePanel : Panel
{
    protected readonly BrowserForm Host;
    public SurfacePanel(BrowserForm host) { Host=host; DoubleBuffered=true; BackColor=host.Appearance.Background; }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if(Host==null) { base.OnPaintBackground(e); return; }
        e.Graphics.Clear(Host.Appearance.Background);
    }
}

sealed class CollectionPage : SurfacePanel
{
    readonly string kind;
    readonly Label title,subtitle;
    readonly TextBox search;
    readonly ListBox list;
    readonly EmptyCollectionHint empty;
    readonly List<(Link Link,int Index)> visible=[];
    readonly List<FlatAction> buttons=[];
    List<CoreWebView2DownloadOperation> activeDownloads=[];
    Rectangle searchBox;
    string? folderFilter;
    readonly System.Windows.Forms.Timer refreshDownloads=new() { Interval=700 };
    public CollectionPage(BrowserForm host,string kind) : base(host)
    {
        this.kind=kind;
        string name=kind=="history"?"История":kind=="bookmarks"?"Закладки":kind=="tabs"?"Поиск вкладок":"Загрузки";
        title=new Label { Text=name, Font=Typography.Ui(27), ForeColor=host.Appearance.Text,
            BackColor=Color.Transparent, TextAlign=ContentAlignment.MiddleLeft };
        subtitle=new Label { Text=kind=="history"?"Посещённые страницы":kind=="bookmarks"?"Сохранённые страницы":kind=="tabs"?"Открытые вкладки":"Сохранённые файлы",
            ForeColor=host.Appearance.Muted, BackColor=Color.Transparent, TextAlign=ContentAlignment.MiddleLeft };
        search=new TextBox { BorderStyle=BorderStyle.None, BackColor=host.Appearance.Raised, ForeColor=host.Appearance.Text,
            Font=Typography.Ui(11), PlaceholderText="Поиск" };
        list=new ListBox { BorderStyle=BorderStyle.None, BackColor=host.Appearance.Background, ForeColor=host.Appearance.Text,
            DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=55, IntegralHeight=false, Font=Typography.Ui(10) };
        empty=new EmptyCollectionHint(host,kind);
        list.DrawItem += DrawRow; list.DoubleClick += (_,_)=>OpenSelected(false);
        search.TextChanged += (_,_)=>RefreshList();
        void Button(string text,Action action)
        {
            var b=new FlatAction(host,text); b.Click += (_,_)=>action(); buttons.Add(b); Controls.Add(b);
        }
        Button(kind=="tabs"?"Перейти":"Открыть",()=>OpenSelected(false));
        if(kind is "history" or "bookmarks") Button("В новой вкладке",()=>OpenSelected(true));
        if(kind=="bookmarks")
        {
            Button("Изменить",EditSelected);
            Button("Добавить",AddBookmark);
            Button("Папки",BookmarkFolders);
            Button("В папку",MoveToFolder);
            Button("Ещё",()=>{
                var menu=BrowserMenu.Create(host.Appearance);
                menu.Items.Add("Импорт из HTML",null,(_,_)=>{BookmarkFiles.Import(host);RefreshList();});
                menu.Items.Add("Экспорт в HTML",null,(_,_)=>BookmarkFiles.Export(host));
                var button=buttons[^1]; menu.Show(button,new Point(0,button.Height));
            });
        }
        if(kind=="downloads")
        {
            Button("Показать в папке",OpenFolder);
            Button("Пауза / далее",ToggleDownload);
            refreshDownloads.Tick+=(_,_)=>{ if(Visible && activeDownloads.Count>0) RefreshList(); };
            VisibleChanged+=(_,_)=>{ if(Visible) refreshDownloads.Start(); else refreshDownloads.Stop(); };
            if(Visible) refreshDownloads.Start();
        }
        Button(kind=="tabs"?"Закрыть":"Удалить",RemoveSelected);
        if(kind is "history" or "downloads") Button("Очистить",Clear);
        Controls.AddRange([title,subtitle,search,list,empty]);
        RefreshList(); LayoutPage();
    }
    void LayoutPage()
    {
        if(list==null) return;
        int w=Math.Min(900,Math.Max(1,ClientSize.Width-48)), x=(ClientSize.Width-w)/2;
        title.Bounds=new(x,25,w,48); subtitle.Bounds=new(x,74,w,24);
        searchBox=new(x,109,w,39); search.Bounds=new(x+37,118,Math.Max(1,w-52),24);
        const int gap=8, buttonHeight=36;
        var positions=new List<(int X,int Row,int Width)>();
        int used=0, row=0;
        foreach(var button in buttons)
        {
            int bw=Math.Min(w,Math.Max(76,TextRenderer.MeasureText(button.Text,button.Font).Width+22));
            if(used>0 && used+bw>w) { row++; used=0; }
            positions.Add((used,row,bw)); used+=bw+gap;
        }
        int rows=positions.Count==0?0:row+1;
        int top=Math.Max(160,ClientSize.Height-18-rows*(buttonHeight+gap));
        list.Bounds=new(x,160,w,Math.Max(1,top-168));
        empty.Bounds=list.Bounds;
        for(int i=0;i<buttons.Count;i++)
        {
            var p=positions[i]; buttons[i].Bounds=new(x+p.X,top+p.Row*(buttonHeight+gap),p.Width,buttonHeight);
        }
        Invalidate();
    }
    internal void RefreshContent()
    {
        if(!IsDisposed && !Disposing) RefreshList();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutPage(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Appearance.PaintControl(e.Graphics,searchBox,11,true);
        Appearance.Glyph(e.Graphics,"search",new Rectangle(searchBox.X+12,searchBox.Y+11,16,16),Host.Appearance.Muted);
    }
    void RefreshList()
    {
        int selectedIndex=list.SelectedIndex>=0 && list.SelectedIndex<visible.Count?visible[list.SelectedIndex].Index:-1;
        if(kind=="downloads") activeDownloads=Host.Downloads.Active;
        IEnumerable<Link> source=kind switch {
            "history"=>Host.Profile.History.Select(v=>new Link(v.Title,v.Url)),
            "bookmarks"=>Host.Profile.Bookmarks,
            "tabs"=>Host.Tabs.Select(t=>new Link(t.Title,t.Url)),
            _=>activeDownloads.Select(v=>new Link(Path.GetFileName(v.ResultFilePath)+"  ·  "+DownloadProgress(v),v.ResultFilePath))
                .Concat(Host.Profile.Downloads.Select(v=>new Link(v.Title,v.Path)))
        };
        string query=search.Text.Trim();
        list.BeginUpdate(); list.Items.Clear(); visible.Clear();
        int index=0;
        foreach(var link in source)
        {
            if((kind!="bookmarks" || folderFilter==null || link.Folder==folderFilter) &&
                (query.Length==0 || (link.Title+" "+link.Url).Contains(query,StringComparison.OrdinalIgnoreCase)))
            { visible.Add((link,index)); list.Items.Add(link.Title); }
            index++;
        }
        list.EndUpdate();
        empty.SetFiltered(query.Length>0); empty.Visible=visible.Count==0;
        if(empty.Visible) empty.BringToFront();
        if(selectedIndex>=0) list.SelectedIndex=visible.FindIndex(v=>v.Index==selectedIndex);
        subtitle.Text=visible.Count==0?"Нет записей":$"Записей  ·  {visible.Count}";
    }
    void DrawRow(object? sender,DrawItemEventArgs e)
    {
        if(e.Index<0 || e.Index>=visible.Count) return;
        var a=Host.Appearance; var g=e.Graphics;
        using(var surface=new SolidBrush(a.Background)) g.FillRectangle(surface,e.Bounds);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var row=e.Bounds; row.Inflate(-3,-3);
        bool selected=(e.State&DrawItemState.Selected)!=0;
        Appearance.Box(g,row,10,selected?a.Raised:a.Surface,selected?a.Line:null);
        var tile=new Rectangle(row.X+9,row.Y+(row.Height-32)/2,32,32);
        Appearance.Box(g,tile,8,a.TabFill(.55f,0));
        var glyph=new Rectangle(tile.X+8,tile.Y+8,16,16);
        Appearance.Glyph(g,kind switch { "tabs"=>"tabs","history"=>"history","bookmarks"=>"bookmark",_=>"download" },glyph,a.Muted);
        var item=visible[e.Index].Link;
        TextRenderer.DrawText(g,item.Title,Font,new Rectangle(e.Bounds.X+53,e.Bounds.Y+5,Math.Max(1,e.Bounds.Width-65),22),a.Text,
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g,item.Url,Font,new Rectangle(e.Bounds.X+53,e.Bounds.Y+28,Math.Max(1,e.Bounds.Width-65),20),a.Muted,
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
    }
    (Link Link,int Index)? Selected => list.SelectedIndex>=0 && list.SelectedIndex<visible.Count?visible[list.SelectedIndex]:null;
    void OpenSelected(bool newTab)
    {
        if(Selected is not { } item) return;
        if(kind=="tabs") { Host.CloseSectionIsland(); Host.SelectTab(item.Index); return; }
        if(kind=="downloads")
        {
            if(item.Index<activeDownloads.Count) { Host.Downloads.ShowOperation(activeDownloads[item.Index]); return; }
            try { Process.Start(new ProcessStartInfo(item.Link.Url) { UseShellExecute=true }); }
            catch { LinkDialog.Notify(Host,"Загрузка","Файл недоступен."); }
        }
        else if(newTab) Host.NewTab(item.Link.Url); else Host.NavigateText(item.Link.Url);
    }
    void EditSelected()
    {
        if(Selected is not { } item) return;
        using var dialog=new LinkDialog(Host,"Изменить закладку",item.Link);
        if(dialog.ShowDialog(Host)==DialogResult.OK)
        { Host.Profile.Bookmarks[item.Index]=dialog.Result with { Folder=item.Link.Folder }; Host.BookmarksChanged(); RefreshList(); }
    }
    void AddBookmark()
    {
        using var dialog=new LinkDialog(Host,"Новая закладка",new("",""));
        if(dialog.ShowDialog(Host)==DialogResult.OK)
        { Host.Profile.Bookmarks.Insert(0,dialog.Result); Host.BookmarksChanged(); RefreshList(); }
    }
    void OpenFolder()
    {
        if(Selected is not { } item) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe",$"/select,\"{item.Link.Url}\"") { UseShellExecute=true }); }
        catch { }
    }
    static string DownloadProgress(CoreWebView2DownloadOperation op) =>
        op.TotalBytesToReceive is >0 ? $"{Math.Clamp(100.0*op.BytesReceived/op.TotalBytesToReceive.Value,0,100):0}%" : "в процессе";
    void ToggleDownload()
    {
        if(Selected is not { } item || item.Index>=activeDownloads.Count) return;
        var op=activeDownloads[item.Index];
        try { if(op.State==CoreWebView2DownloadState.InProgress) op.Pause(); else if(op.CanResume) op.Resume(); }
        catch(Exception ex) { LinkDialog.Notify(Host,"Загрузка",ex.Message); }
        RefreshList();
    }
    void BookmarkFolders()
    {
        var menu=BrowserMenu.Create(Host.Appearance);
        menu.Items.Add("Все закладки",null,(_,_)=>{ folderFilter=null; RefreshList(); });
        menu.Items.Add("Без папки",null,(_,_)=>{ folderFilter=""; RefreshList(); });
        foreach(string folder in Host.Profile.BookmarkFolders)
            menu.Items.Add(folder,null,(_,_)=>{ folderFilter=folder; RefreshList(); });
        menu.Items.Add("Новая папка",null,(_,_)=>{ Host.CreateBookmarkFolder(); RefreshList(); });
        menu.Show(this,new Point(Width/2,Height-50));
    }
    void MoveToFolder()
    {
        if(Selected is not { } item) return;
        var menu=BrowserMenu.Create(Host.Appearance);
        void Move(string folder) { Host.MoveBookmarkToFolder(item.Link,folder); RefreshList(); }
        menu.Items.Add("Без папки",null,(_,_)=>Move(""));
        foreach(string folder in Host.Profile.BookmarkFolders)
            menu.Items.Add(folder,null,(_,_)=>Move(folder));
        menu.Items.Add("Новая папка",null,(_,_)=>{ Host.CreateBookmarkFolder(); RefreshList(); });
        menu.Show(this,new Point(Width/2,Height-50));
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) refreshDownloads.Dispose();
        base.Dispose(disposing);
    }
    void RemoveSelected()
    {
        if(Selected is not { } item) return;
        if(kind=="tabs") { Host.CloseTab(item.Index); if(!IsDisposed) RefreshList(); return; }
        if(kind=="downloads" && item.Index<activeDownloads.Count) { Host.Downloads.CancelOperation(activeDownloads[item.Index]); RefreshList(); return; }
        if(kind=="history") Host.Profile.History.RemoveAt(item.Index);
        else if(kind=="bookmarks") Host.Profile.Bookmarks.RemoveAt(item.Index);
        else Host.Profile.Downloads.RemoveAt(item.Index-activeDownloads.Count);
        if(kind=="bookmarks") Host.BookmarksChanged(); else Host.Profile.Save();
        RefreshList();
    }
    void Clear()
    {
        if(!LinkDialog.Confirm(Host,"Очистить список?","Все записи этого списка будут удалены.")) return;
        if(kind=="history") Host.Profile.History.Clear(); else if(kind=="downloads") Host.Profile.Downloads.Clear();
        Host.Profile.Save(); RefreshList();
    }
}

sealed class EmptyCollectionHint(BrowserForm host,string kind) : Control
{
    bool filtered;
    public void SetFiltered(bool value) { if(filtered!=value) { filtered=value; Invalidate(); } }
    protected override void OnPaintBackground(PaintEventArgs e)
    { using var fill=new SolidBrush(host.Appearance.Background); e.Graphics.FillRectangle(fill,e.ClipRectangle); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<80 || Height<60) return;
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        int cy=Height/2-20;
        var tile=new Rectangle(Width/2-23,cy-23,46,46);
        Appearance.Box(g,tile,13,host.Appearance.Surface,host.Appearance.Line);
        Appearance.Glyph(g,filtered?"search":kind switch {
            "tabs"=>"tabs","history"=>"history","bookmarks"=>"bookmark",_=>"download" },
            new Rectangle(tile.X+13,tile.Y+13,20,20),host.Appearance.Muted);
        TextRenderer.DrawText(g,filtered?"Ничего не найдено":"Здесь пока пусто",Typography.Ui(11),
            new Rectangle(0,cy+31,Width,26),host.Appearance.Muted,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
}

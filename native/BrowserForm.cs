using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Runtime.InteropServices;

namespace Hype;

public sealed partial class BrowserForm : Form
{
    public Profile Profile { get; }
    public Appearance Appearance { get; }
    public List<BrowserTab> Tabs { get; } = [];
    public int Active { get; private set; }
    public BrowserTab? Current => Active >= 0 && Active < Tabs.Count ? Tabs[Active] : null;
    public bool CanBack => Current?.Position > 0;
    public bool CanForward => Current is { } t && t.Position < t.Entries.Count - 1;
    readonly BrowserContentFrame content;
    readonly ChromeBar chrome;
    readonly NavigationRail sidebar;
    readonly FindBar findBar;
    readonly BookmarksBar bookmarksBar;
    readonly PinnedSitesBar pinnedSitesBar;
    public DownloadShelf Downloads { get; }
    readonly BrowserApplicationContext? appContext;
    readonly List<CoreWebView2DownloadOperation> localDownloads = [];
    internal List<CoreWebView2DownloadOperation> DownloadOperations => appContext?.DownloadOperations ?? localDownloads;
    static Task<CoreWebView2Environment>? sharedEnvironment;
    sealed record ClosedTab(string[] Entries,int Position,bool Pinned,bool Muted,double Zoom,int Index);
    readonly Stack<ClosedTab> closed = new();
    long internalUse;
    bool fullScreen, shelfBeforeFullScreen;
    bool appliedLightTheme;
    FormWindowState? chromeWindowState;
    bool? chromeFullScreen;
    BrowserTab? fullScreenOwner;
    Rectangle previousBounds;
    FormWindowState previousState;
    readonly Task<CoreWebView2Environment> environment;

    public BrowserForm(Profile? profile = null, BrowserApplicationContext? context = null, SavedWindow? saved = null, bool empty = false)
    {
        Profile = profile ?? Profile.Load();
        appContext = context;
        appliedLightTheme=Profile.LightTheme;
        Hype.Appearance.LightMode=appliedLightTheme;
        Appearance = new();
        content = new BrowserContentFrame(Appearance);
        Text = "MEOW";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1280, 820);
        MinimumSize = new Size(740, 480);
        BackColor = Appearance.Background;
        Padding = Padding.Empty;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Typography.Ui(10);

        content.BackColor = Appearance.Background;
        typeof(Panel).InvokeMember("DoubleBuffered",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.SetProperty,
            null, content, [true]);

        chrome = new ChromeBar(this);
        sidebar = new NavigationRail(this);
        findBar = new FindBar(this);
        bookmarksBar = new BookmarksBar(this);
        pinnedSitesBar = new PinnedSitesBar(this);
        RefreshBrand();
        Downloads = new DownloadShelf(this);
        Controls.Add(content);
        Controls.Add(Downloads);
        Controls.Add(bookmarksBar);
        Controls.Add(pinnedSitesBar);
        Controls.Add(chrome);
        Controls.Add(sidebar);
        Controls.SetChildIndex(sidebar, Controls.Count - 1);
        Controls.SetChildIndex(chrome, Controls.Count - 2);
        Controls.SetChildIndex(pinnedSitesBar, Controls.Count - 3);
        Controls.SetChildIndex(bookmarksBar, Controls.Count - 4);
        ApplyLayoutMode();
        RefreshBookmarksBar();
        RefreshPinnedSites();

        string dataFolder = Path.Combine(Profile.Folder, "WebView2");
        Directory.CreateDirectory(dataFolder);
        environment = sharedEnvironment ??= CoreWebView2Environment.CreateAsync(null, dataFolder,
            new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled=true });
        Shown+=(_,_)=>{ UpdateWindowShape(); QueueTabPrewarm(); UpdateSnow(); if(Profile.PinnedExtensions.Count>0) RefreshExtensionPreferences(); };

        HandleCreated += (_, _) => ApplyWindowChrome(true);
        Activated += (_, _) => ApplyWindowChrome(true);
        Deactivate += (_, _) => { ApplyWindowChrome(false); HidePinnedSitesPanel(); };

        if (saved is { Tabs.Count: > 0 })
        {
            foreach (var item in saved.Tabs.Take(200))
            {
                string url = Normalize(item.Url);
                var tab = new BrowserTab
                {
                    Owner = this,
                    Url = url,
                    Title = item.Title,
                    Pinned = item.Pinned,
                    Muted = item.Muted,
                    Zoom = Math.Clamp(item.Zoom, .25, 5),
                    Dormant = !url.StartsWith("hype://")
                };
                tab.Entries[0] = url;
                Tabs.Add(tab);
            }
            Active = Math.Clamp(saved.Active, 0, Tabs.Count - 1);
            ShowCurrent();
        }
        else if(!empty) NewTab();

        Resize += (_, _) => UpdateWindowInsets();
        FormClosed += (_, _) =>
        {
            StopTabSuspension();
            StopTabPrewarm();
            DisposeSnow();
            CloseSectionIsland();
            DisposePinnedPanel();
            DisposeBrand();
            findBar.DisposePopup();
            foreach (var t in Tabs)
            {
                t.Owner=null;
                try { t.Icon?.Dispose(); } catch { }
                try { t.View?.Dispose(); } catch { }
            }
        };
        StartTabSuspension();
        content.Resize+=(_,_)=>LayoutSplit();
    }

    public void NewTab(string? url = null)
    {
        HidePinnedSitesPanel();
        if (fullScreenOwner != null) { fullScreenOwner = null; SetFullScreen(false); }
        var tab = new BrowserTab { Owner=this };
        Tabs.Add(tab);
        Active = Tabs.Count - 1;
        if (url != null) Navigate(tab, url, true);
        else { ShowCurrent(); QueueTabPrewarm(); }
    }

    public SavedWindow Snapshot() => new(Tabs.Select(t => new SavedTab(t.Url, t.Title, t.Pinned, t.Muted, t.Zoom)).ToList(), Active);
    public void NewWindow() { if (appContext != null) appContext.OpenWindow(); }

    public void RefreshPreferences()
    {
        if (IsDisposed) return;
        UpdateSnow();
        if(appliedLightTheme!=Profile.LightTheme) ApplyThemeVisuals();
        RefreshBrand();
        RefreshBookmarksBar();
        bookmarksBar.RefreshLinks();
        RefreshPinnedSites();
        ApplyLayoutMode();
        ApplyMemory();
        RefreshInternalPages("hype://settings");
        chrome.RefreshChrome();
    }

    internal void SetLightTheme(bool light)
    {
        if(Profile.LightTheme==light) return;
        Profile.LightTheme=light; Profile.Save();
        ApplyThemeVisuals();
        appContext?.PreferencesChanged(this);
    }
    void ApplyThemeVisuals()
    {
        appliedLightTheme=Profile.LightTheme;
        Hype.Appearance.LightMode=appliedLightTheme;
        content.BackColor=Appearance.Background;
        sidebar.BackColor=Appearance.Chrome;
        ApplyLayoutMode();
        chrome.RefreshChrome();
        ApplyWindowChrome(ContainsFocus);
        Invalidate(true);
        BrowserMenu.AfterCurrentEvent(()=>{
            if(IsDisposed || Disposing) return;
            foreach(var tab in Tabs.Where(t=>t.InternalView!=null).ToArray()) ReleaseInternalPage(tab);
            ShowCurrent();
        });
    }

    public void RefreshNavigationRail() => sidebar?.RefreshSections();

    void ApplyLayoutMode()
    {
        SuspendLayout();
        try
        {
            sidebar.Visible=!fullScreen;
            content.SetFramed(!fullScreen);
            BackColor=!fullScreen?Appearance.Chrome:Appearance.Background;
        }
        finally { ResumeLayout(true); }
        sidebar.RefreshSections();
    }

    public void SelectTab(int index)
    {
        if (index < 0 || index >= Tabs.Count || index == Active) return;
        HidePinnedSitesPanel();
        if (fullScreenOwner != null && fullScreenOwner != Tabs[index]) { fullScreenOwner = null; SetFullScreen(false); }
        Active = index;
        ShowCurrent();
    }

    public void CloseTab(int index)
    {
        if (index < 0 || index >= Tabs.Count) return;
        if (Tabs.Count == 1 && appContext != null) { Close(); return; }
        var tab = Tabs[index];
        closed.Push(new(tab.Entries.ToArray(),tab.Position,tab.Pinned,tab.Muted,tab.Zoom,index));
        if (fullScreenOwner == tab) { fullScreenOwner = null; SetFullScreen(false); }
        if (closed.Count > 20)
        {
            var keep = closed.Take(20).Reverse().ToArray();
            closed.Clear();
            foreach (var s in keep) closed.Push(s);
        }
        if(tab==Current) CloseFind();
        var view=tab.View; tab.Owner=null; tab.View=null; tab.Initialization=null; tab.NavigationId=null;
        ReleaseInternalPage(tab);
        try { tab.Icon?.Dispose(); } catch { }
        Tabs.RemoveAt(index);
        if (Tabs.Count == 0)
        {
            Active=0;
            DisposeViewLater(view);
            NewTab(); return;
        }
        if (index < Active) Active--;
        else if (index == Active) Active = Math.Min(Active, Tabs.Count - 1);
        DisposeViewLater(view);
        ShowCurrent();
    }

    public bool CanReopenTab => closed.Count>0;
    public void ReopenTab()
    {
        if(!closed.TryPop(out var saved) || saved.Entries.Length==0) return;
        var tab=new BrowserTab { Owner=this, Pinned=saved.Pinned, Muted=saved.Muted, Zoom=saved.Zoom };
        tab.Entries.Clear(); tab.Entries.AddRange(saved.Entries);
        tab.Position=Math.Clamp(saved.Position,0,tab.Entries.Count-1);
        int pins=Tabs.Count(t=>t.Pinned);
        int index=saved.Pinned?Math.Clamp(saved.Index,0,pins):Math.Clamp(saved.Index,pins,Tabs.Count);
        Tabs.Insert(index,tab); Active=index;
        Navigate(tab,tab.Entries[tab.Position],false);
        ShowCurrent();
    }

    public void MoveTab(int from, int to)
    {
        if (from < 0 || to < 0 || from >= Tabs.Count || to >= Tabs.Count || from == to || Tabs[from].Pinned != Tabs[to].Pinned) return;
        var selected = Current;
        var tab = Tabs[from];
        Tabs.RemoveAt(from);
        Tabs.Insert(to, tab);
        Active = selected == null ? 0 : Tabs.IndexOf(selected);
        chrome.RefreshChrome();
        appContext?.Changed();
    }

    public void PinTab(int index)
    {
        if (index < 0 || index >= Tabs.Count) return;
        var selected = Current;
        var tab = Tabs[index];
        Tabs.RemoveAt(index);
        tab.Pinned = !tab.Pinned;
        Tabs.Insert(Tabs.Count(t => t.Pinned), tab);
        Active = selected == null ? 0 : Tabs.IndexOf(selected);
        chrome.RefreshChrome();
        appContext?.Changed();
    }

    public void MuteTab(int index)
    {
        if (index < 0 || index >= Tabs.Count) return;
        var tab = Tabs[index];
        tab.Muted = !tab.Muted;
        if (tab.View?.CoreWebView2 is { } core) core.IsMuted = tab.Muted;
        chrome.RefreshChrome();
        appContext?.Changed();
    }

    public void ShowTabMenu(int index, Point location) => ShowTabMenu(index,chrome,location);
    public void ShowTabMenu(int index, Control anchor, Point location)
    {
        if (index < 0 || index >= Tabs.Count) return;
        var tab = Tabs[index];
        var menu = BrowserMenu.Create(Appearance);
        void Add(string text, Action action, bool enabled = true)
        {
            var item = menu.Items.Add(text, null, (_, _) => action());
            item.Enabled = enabled;
        }
        Add(tab.Pinned ? "Открепить вкладку" : "Закрепить вкладку", () => PinTab(Tabs.IndexOf(tab)));
        if(!tab.Internal) Add(IsSitePinned(tab.Url)?"Убрать сайт с панели":"Закрепить сайт сверху",()=>TogglePinnedSite(tab));
        Add(tab.Muted ? "Включить звук" : "Выключить звук", () => MuteTab(Tabs.IndexOf(tab)), !tab.Internal);
        Add("Дублировать", () => NewTab(tab.Url));
        Add("Показать рядом с активной",()=>ShowBeside(tab),tab!=Current);
        Add("Переместить в новое окно", () =>
        {
            BrowserMenu.AfterCurrentEvent(()=>MoveTabToNewWindow(tab));
        }, appContext != null);
        menu.Items.Add(new ToolStripSeparator());
        Add("Закрыть вкладку", () => CloseTab(Tabs.IndexOf(tab)));
        Add("Закрыть остальные", () =>
        {
            if(!Tabs.Contains(tab)) return;
            for (int i = Tabs.Count - 1; i >= 0; i--) if (Tabs[i] != tab && !Tabs[i].Pinned) CloseTab(i);
        });
        Add("Закрыть справа", () =>
        {
            int n = Tabs.IndexOf(tab);
            if(n<0) return;
            for (int i = Tabs.Count - 1; i > n; i--) if (!Tabs[i].Pinned) CloseTab(i);
        });
        menu.Show(anchor, location);
    }

    public void Zoom(int direction)
    {
        if (Current is not { Internal: false } tab) return;
        tab.Zoom = direction == 0 ? 1 : Math.Clamp(Math.Round(tab.Zoom + direction * .1, 2), .25, 5);
        if (tab.View?.CoreWebView2 != null) tab.View.ZoomFactor = tab.Zoom;
        appContext?.Changed();
    }

    public void PrintPage()
    {
        if (Current is { Internal: false } tab && tab.View?.CoreWebView2 is { } core)
            core.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
    }
    public void OpenDevTools()
    {
        try { Current?.View?.CoreWebView2?.OpenDevToolsWindow(); }
        catch(Exception ex) { if(!IsDisposed) LinkDialog.Notify(this,"Инструменты разработчика",ex.Message); }
    }

    public async void SavePage()
    {
        if (Current is not { Internal: false } tab || tab.View?.CoreWebView2 is not { } core) return;
        try
        {
            await core.ShowSaveAsUIAsync();
        }
        catch (Exception ex)
        {
            Program.LogCrash("SavePage", ex);
            if (!IsDisposed && !Disposing)
                LinkDialog.Notify(this, "Сохранение страницы", ex.Message);
        }
    }

    public static string Normalize(string input)
    {
        string s = input.Trim();
        if (s.Length == 0) return "hype://newtab";
        if (s is "hype://newtab" or "hype://settings" or "hype://history" or "hype://bookmarks" or "hype://downloads" or "hype://tabs" or "hype://extensions") return s;
        if (Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) return u.AbsoluteUri;
        if (!s.Any(char.IsWhiteSpace) && (s.Contains('.') || s.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)))
            if (Uri.TryCreate("https://" + s, UriKind.Absolute, out u)) return u.AbsoluteUri;
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(s);
    }

    public void NavigateText(string text)
    {
        HidePinnedSitesPanel();
        string url = Normalize(text);
        if (url.StartsWith("https://www.google.com/search?q=") && !text.Trim().StartsWith("http", StringComparison.OrdinalIgnoreCase))
            url = SearchUrl(text);
        if (Current is { } tab) Navigate(tab, url, true);
    }

    public string SearchUrl(string text)
    {
        string query = Uri.EscapeDataString(text.Trim());
        return Profile.SearchEngine switch
        {
            "Bing" => "https://www.bing.com/search?q=" + query,
            "DuckDuckGo" => "https://duckduckgo.com/?q=" + query,
            _ => "https://www.google.com/search?q=" + query
        };
    }

    public void Open(string url) => NavigateText(url);

    async void Navigate(BrowserTab tab, string input, bool push)
    {
        if (IsDisposed || Disposing) return;
        if(tab==Current) HidePinnedSitesPanel();
        if (tab == Current) CloseFind();
        if (fullScreenOwner == tab) { fullScreenOwner = null; SetFullScreen(false); }
        string url = Normalize(input);
        ReleaseInternalPage(tab);
        bool externalBefore = !tab.Internal && tab.View?.CoreWebView2 != null;
        if (push && externalBefore && !url.StartsWith("hype://") && url != tab.Url)
            tab.NativeBackDepth++;
        else if (!push || !externalBefore || url.StartsWith("hype://")) tab.NativeBackDepth = 0;
        tab.NativeForwardDepth = 0;
        if (push) tab.Push(url);
        tab.Url = url;
        tab.Loading = false;
        tab.Expected = null;
        tab.Dormant = false;
        tab.NavigationId = null;
        tab.Title = url switch
        {
            "hype://newtab" => "Новая вкладка",
            "hype://settings" => "Настройки",
            "hype://history" => "История",
            "hype://bookmarks" => "Закладки",
            "hype://downloads" => "Загрузки",
            "hype://tabs" => "Поиск вкладок",
            "hype://extensions" => "Расширения",
            _ => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url
        };
        if (tab.Internal)
        {
            tab.Icon?.Dispose(); tab.Icon = null;
            var old = tab.View; tab.View = null; tab.Initialization = null; tab.LowMemoryTarget = null; tab.Playing = false; tab.ViewReady=false;
            DisposeViewLater(old);
            if (tab == Current) ShowCurrent(); else ApplyMemory();
            return;
        }
        tab.Icon?.Dispose(); tab.Icon = null;
        tab.Expected = url;
        tab.Loading = true;
        if (tab == Current) ShowCurrent();
        try
        {
            var initialization = EnsureView(tab);
            var view = tab.View;
            await initialization;
            var owner=tab.Owner;
            if (owner==null || owner.IsDisposed || owner.Disposing || !owner.Tabs.Contains(tab) || tab.Internal || tab.Url != url || tab.View != view || view?.CoreWebView2 == null) return;
            view.CoreWebView2.Navigate(url);
            owner.ApplyMemory();
            if (tab == owner.Current) owner.ShowCurrent();
        }
        catch (Exception ex)
        {
            Program.LogCrash("Navigate", ex);
            if (IsDisposed || Disposing || !Tabs.Contains(tab) || tab.Url != url) return;
            tab.Loading = false;
            if (tab == Current && !Program.Smoke)
            {
                LinkDialog.Notify(this, "Ошибка WebView2", "Не удалось открыть страницу. Проверьте установку WebView2 Runtime.");
                Navigate(tab, "hype://newtab", false);
            }
        }
    }

    Task EnsureView(BrowserTab tab)
    {
        if (tab.Initialization != null) return tab.Initialization;
        var warm = TakeTabPrewarm();
        var view = warm?.View ?? CreateTabView();
        tab.View = view;
        tab.Owner=this;
        tab.ViewReady=false;
        tab.Initialization = InitializeView(tab, view, warm?.Initialization);
        return tab.Initialization;
    }

    WebView2 CreateTabView()
    {
        var view = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = false,
            DefaultBackgroundColor = Appearance.Background
        };
        content.Controls.Add(view);
        view.Bounds=content.DisplayRectangle;
        return view;
    }

    async Task InitializeCore(WebView2 view)
    {
        var env = await environment;
        if (view.IsDisposed) return;
        await view.EnsureCoreWebView2Async(env);
        if (view.IsDisposed) return;
        await view.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(PageInteractionsScript);
    }

    async Task InitializeView(BrowserTab tab, WebView2 view, Task? initialization)
    {
        await (initialization ?? InitializeCore(view));
        if (view.IsDisposed || tab.View != view) return;
        BindTabView(tab,view);
        ApplyMemory();
    }


    public void MoveHistory(int delta)
    {
        if (Current is not { } tab) return;
        int p = tab.Position + delta;
        if (p < 0 || p >= tab.Entries.Count) return;
        string target = tab.Entries[p];
        var core = tab.View?.CoreWebView2;
        bool native = core != null && !tab.Internal && !target.StartsWith("hype://") &&
            (delta < 0 ? tab.NativeBackDepth > 0 && core.CanGoBack : tab.NativeForwardDepth > 0 && core.CanGoForward);
        tab.Position = p;
        if (native)
        {
            CloseFind(); tab.Url = target; tab.Expected = target; tab.Loading = true; tab.NavigationId = null;
            if (delta < 0) { tab.NativeBackDepth--; tab.NativeForwardDepth++; core!.GoBack(); }
            else { tab.NativeForwardDepth--; tab.NativeBackDepth++; core!.GoForward(); }
            ShowCurrent();
        }
        else Navigate(tab, target, false);
    }

    public void Reload()
    {
        if (Current is not { } tab) return;
        if (tab.Internal) { ShowCurrent(); return; }
        if (tab.Loading) { tab.NavigationId = null; tab.View?.CoreWebView2?.Stop(); tab.Loading = false; chrome.RefreshChrome(); }
        else if (tab.View?.CoreWebView2 != null) { tab.Expected = tab.Url; tab.NavigationId = null; tab.View.CoreWebView2.Reload(); }
    }

    public void ToggleBookmark()
    {
        if (Current is not { Internal: false } tab) return;
        int i = Profile.Bookmarks.FindIndex(b => b.Url == tab.Url);
        if (i >= 0) Profile.Bookmarks.RemoveAt(i); else Profile.Bookmarks.Insert(0, new(tab.Title, tab.Url));
        BookmarksChanged();
    }

    public void BookmarksChanged()
    {
        Profile.Save(); chrome.RefreshChrome(); bookmarksBar.RefreshLinks(); RefreshBookmarksBar(); appContext?.PreferencesChanged(this);
    }

    public void MoveBookmark(Link link, Link target)
    {
        int from = Profile.Bookmarks.IndexOf(link), to = Profile.Bookmarks.IndexOf(target);
        if (from < 0 || to < 0 || from == to) return;
        Profile.Bookmarks.RemoveAt(from); Profile.Bookmarks.Insert(to, link); BookmarksChanged();
    }

    public void EditBookmark(Link link)
    {
        using var dialog = new LinkDialog(this, "Изменить закладку", link);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        int index = Profile.Bookmarks.IndexOf(link);
        if (index >= 0) Profile.Bookmarks[index] = dialog.Result with { Folder=link.Folder };
        BookmarksChanged();
    }

    internal void CreateBookmarkFolder()
    {
        using var prompt=new TextPrompt(this,"Новая папка закладок");
        if(prompt.ShowDialog(this)!=DialogResult.OK) return;
        if(!Profile.BookmarkFolders.Contains(prompt.Value,StringComparer.OrdinalIgnoreCase))
            Profile.BookmarkFolders.Add(prompt.Value);
        BookmarksChanged();
    }
    internal void MoveBookmarkToFolder(Link link,string folder)
    {
        int index=Profile.Bookmarks.IndexOf(link);
        if(index<0) return;
        Profile.Bookmarks[index]=link with { Folder=folder };
        BookmarksChanged();
    }
    internal void ShowBookmarkFolder(string folder,Control anchor,Point point)
    {
        var menu=BrowserMenu.Create(Appearance);
        foreach(var link in Profile.Bookmarks.Where(l=>l.Folder==folder))
            menu.Items.Add(link.Title,null,(_,_)=>NewTab(link.Url));
        if(menu.Items.Count==0) menu.Items.Add("Папка пуста").Enabled=false;
        menu.Show(anchor,point);
    }

    void RefreshBookmarksBar()
    {
        bookmarksBar.Visible=Profile.ShowBookmarksBar && !fullScreen &&
            (Profile.BookmarkFolders.Count>0 || Profile.Bookmarks.Any(b=>b.Folder.Length==0));
    }
    public void ToggleBookmarksBar()
    {
        Profile.ShowBookmarksBar = !Profile.ShowBookmarksBar;
        RefreshBookmarksBar();
        Profile.Save(); appContext?.PreferencesChanged(this);
    }

    bool IsSitePinned(string url) => Profile.PinnedSites.Any(s=>s.Url==url);
    public void RefreshPinnedSites()
    {
        if(Profile.PinnedSites.Count==0) { PinnedSitesExpanded=false; pinnedHideTimer.Stop(); }
        pinnedSitesBar.Visible=!fullScreen && PinnedSitesExpanded && Profile.PinnedSites.Count>0;
        pinnedSitesBar.RefreshLinks();
    }
    void PinnedSitesChanged()
    {
        Profile.Save(); RefreshPinnedSites(); chrome.RefreshChrome(); appContext?.PreferencesChanged(this);
    }
    void TogglePinnedSite(BrowserTab tab)
    {
        if(tab.Internal) return;
        var existing=Profile.PinnedSites.FirstOrDefault(s=>s.Url==tab.Url);
        if(existing!=null) Profile.PinnedSites.Remove(existing);
        else Profile.PinnedSites.Add(new(tab.Title,tab.Url));
        PinnedSitesChanged();
    }
    public void AddPinnedSite()
    {
        using var dialog=new LinkDialog(this,"Закрепить сайт сверху",new("",""),true);
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        if(!IsSitePinned(dialog.Result.Url)) Profile.PinnedSites.Add(dialog.Result);
        PinnedSitesChanged();
    }
    public void EditPinnedSite(Link link)
    {
        using var dialog=new LinkDialog(this,"Изменить закреплённый сайт",link);
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        int i=Profile.PinnedSites.IndexOf(link);
        if(i>=0 && !Profile.PinnedSites.Any(s=>s!=link && s.Url==dialog.Result.Url))
            Profile.PinnedSites[i]=dialog.Result;
        PinnedSitesChanged();
    }
    public void RemovePinnedSite(Link link) { Profile.PinnedSites.Remove(link); PinnedSitesChanged(); }
    public void MovePinnedSite(Link link,Link target)
    {
        int from=Profile.PinnedSites.IndexOf(link), to=Profile.PinnedSites.IndexOf(target);
        if(from<0 || to<0 || from==to) return;
        Profile.PinnedSites.RemoveAt(from); Profile.PinnedSites.Insert(to,link); PinnedSitesChanged();
    }
    public void OpenPinnedSite(Link link)
    {
        HidePinnedSitesPanel();
        int i=Tabs.FindIndex(t=>t.Pinned && t.Url==link.Url);
        if(i>=0) { SelectTab(i); return; }
        NewTab(link.Url); PinTab(Active);
    }

    public bool IsBookmarked => Current is { Internal: false } t && Profile.Bookmarks.Any(b => b.Url == t.Url);

    public void ApplyMemory()
    {
        if(Profile.Economy) ClearTabPrewarm();
        else QueueTabPrewarm();
        foreach (var tab in Tabs)
        {
            var core = tab.View?.CoreWebView2;
            if (core == null) continue;
            bool visible = TabIsVisible(tab) && !tab.Internal;
            bool low = Profile.Economy && !visible;
            if (tab.LowMemoryTarget == low) continue;
            try
            {
                core.MemoryUsageTargetLevel = low ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
                tab.LowMemoryTarget = low;
            }
            catch { }
        }
    }

    public void ShowCurrent()
    {
        if (IsDisposed || Disposing) return;
        CloseSectionIsland();
        PrepareSplit();
        if(Current is { } foreground) ResumeTab(foreground);
        if(SplitActive) { ResumeTab(splitLeft!); ResumeTab(splitRight!); }
        if (Current is { Dormant: true } sleeping) { sleeping.Dormant = false; Navigate(sleeping, sleeping.Url, false); return; }
        if (findBar.BoundCore != null && findBar.BoundCore != Current?.View?.CoreWebView2) CloseFind();
        foreach (var tab in Tabs)
        {
            if(tab.InternalView!=null)
            {
                bool visible=TabIsVisible(tab) && tab.Internal;
                if(tab.InternalView.Visible!=visible) tab.InternalView.Visible=visible;
            }
            if(tab.View!=null)
            {
                bool visible=TabIsVisible(tab) && !tab.Internal && tab.ViewReady;
                if(tab.View.Visible!=visible) tab.View.Visible=visible;
            }
        }
        foreach(var tab in Tabs.Where(t=>TabIsVisible(t) && t.Internal).ToArray())
        {
            if(tab.InternalView==null)
            {
                tab.InternalView=InternalPages.Create(this,tab.Url);
                tab.InternalView.Dock=DockStyle.Fill;
                tab.InternalView.Enter+=(_,_)=>{
                    if(TabIsVisible(tab) && Current!=tab) SelectTab(Tabs.IndexOf(tab));
                };
                content.Controls.Add(tab.InternalView);
            }
            tab.InternalView.Visible=true;
            tab.InternalView.BringToFront();
            tab.InternalLastUse=++internalUse;
            if(tab.InternalView is CollectionPage collection) collection.RefreshContent();
            // Keep recent internal pages responsive without retaining controls for every tab.
            foreach(var old in Tabs.Where(t=>!TabIsVisible(t) && t.InternalView!=null)
                .OrderByDescending(t=>t.InternalLastUse).Skip(5).ToArray())
                ReleaseInternalPage(old);
        }
        foreach(var tab in Tabs.Where(t=>TabIsVisible(t) && !t.Internal && t.ViewReady))
            tab.View?.BringToFront();
        LayoutSplit();
        content.BackColor = Appearance.Background;
        BackColor = !fullScreen ? Appearance.Chrome : Appearance.Background;
        ApplyMemory();
        chrome.RefreshChrome();
        appContext?.Changed();
    }

    void ReleaseInternalPage(BrowserTab tab)
    {
        var page=tab.InternalView; tab.InternalView=null;
        if(page==null) return;
        page.Visible=false;
        BrowserMenu.AfterCurrentEvent(()=>{ if(!page.IsDisposed) page.Dispose(); });
    }
    static void DisposeViewLater(Control? view)
    {
        if(view==null || view.IsDisposed) return;
        view.Visible=false;
        BrowserMenu.AfterCurrentEvent(()=>{
            try { if(!view.IsDisposed) view.Dispose(); }
            catch(Exception ex) { Program.LogCrash("Dispose tab view",ex); }
        });
    }
    public void RefreshInternalPages(string url)
    {
        BrowserMenu.AfterCurrentEvent(()=>{
            if(IsDisposed || Disposing) return;
            foreach(var tab in Tabs.Where(t=>t.Url==url).ToArray()) ReleaseInternalPage(tab);
            if(Current?.Url==url) ShowCurrent();
        });
    }
    public void ShortcutsChanged()
    {
        Profile.Save(); RefreshInternalPages("hype://newtab"); appContext?.ShortcutsChanged(this);
    }
    public void SaveAppearance() { Profile.Save(); RefreshInternalPages("hype://settings"); appContext?.PreferencesChanged(this); }
    public void NotifyPreferencesChanged() { ApplyLayoutMode(); ApplyMemory(); UpdateSnow(); appContext?.PreferencesChanged(this); }
    public void FocusAddress() => chrome.FocusAddress();
    public void AcceptSuggestion(string value) => chrome.AcceptSuggestion(value);

    public void OpenFind()
    {
        if (Current?.View?.CoreWebView2 is { } core && Current.Internal == false) findBar.Open(core);
    }

    internal FindBar FindPanel => findBar;
    internal Rectangle FindPopupArea() => content.RectangleToScreen(content.ClientRectangle);
    public void CloseFind() { if (findBar == null) return; findBar.Stop(); findBar.HidePopup(); }

    public void ShowBrowserMenu(Point point)
    {
        var menu = BrowserMenu.Create(Appearance);
        void Add(string label, Action action) { menu.Items.Add(label, null, (_, _) => action()); }
        Add("Новая вкладка", () => NewTab()); Add("Новое окно", NewWindow); Add("Домой", () => NewTab("hype://newtab"));
        var reopen=menu.Items.Add("Вернуть закрытую вкладку",null,(_,_)=>ReopenTab());
        reopen.Enabled=CanReopenTab;
        menu.Items.Add(new ToolStripSeparator());
        Add("История", () => ShowSectionIsland("history")); Add("Закладки", () => ShowSectionIsland("bookmarks"));
        Add("Загрузки", () => ShowSectionIsland("downloads"));
        Add("Расширения", () => ShowSectionIsland("extensions"));
        menu.Items.Add(new ToolStripSeparator());
        Add("Добавить закреплённый сайт…", AddPinnedSite);
        if(Current is { Internal:false } tab)
            Add(IsSitePinned(tab.Url)?"Убрать сайт с панели":"Закрепить сайт сверху",()=>TogglePinnedSite(tab));
        var bar = menu.Items.Add("Панель закладок", null, (_, _) => ToggleBookmarksBar());
        if (bar is ToolStripMenuItem barItem) barItem.Checked = Profile.ShowBookmarksBar;
        Add("Поиск вкладок", () => ShowSectionIsland("tabs"));
        Add("Найти на странице", OpenFind);
        var zoom = new ToolStripMenuItem($"Масштаб  {Math.Round((Current?.Zoom ?? 1) * 100)}%");
        zoom.DropDownItems.Add("Уменьшить", null, (_, _) => Zoom(-1));
        zoom.DropDownItems.Add("По умолчанию", null, (_, _) => Zoom(0));
        zoom.DropDownItems.Add("Увеличить", null, (_, _) => Zoom(1));
        zoom.DropDown.Renderer = new BrowserMenuRenderer(Appearance); menu.Items.Add(zoom);
        var tools=new ToolStripMenuItem("Инструменты");
        void Tool(string label,Action action) => tools.DropDownItems.Add(label,null,(_,_)=>action());
        Tool("Печать",PrintPage); Tool("Сохранить страницу",SavePage);
        Tool("Инструменты разработчика",OpenDevTools);
        Tool(SplitActive?"Закрыть разделённый экран":"Разделённый экран",ToggleSplitView);
        menu.Items.Add(tools);
        menu.Items.Add(new ToolStripSeparator());
        Add("Настройки", () => ShowSectionIsland("settings"));
        Add("Лицензии", () => LicenseViewer.Show(this));
        var window=new ToolStripMenuItem("Окно");
        window.DropDownItems.Add("Полноэкранный режим",null,(_,_)=>ToggleFullScreen());
        window.DropDownItems.Add("Свернуть окно",null,(_,_)=>WindowState=FormWindowState.Minimized);
        window.DropDownItems.Add("Развернуть / восстановить",null,(_,_)=>ToggleMaximize());
        window.DropDownItems.Add("Закрыть окно",null,(_,_)=>Close());
        menu.Items.Add(window);
        menu.Show(chrome, new Point(Math.Max(0, chrome.Width - 220), chrome.Height-3));
    }

    void UpdateWindowInsets()
    {
        UpdateWindowShape();
        UpdateSnow();
        if (Padding != Padding.Empty) Padding = Padding.Empty;
        if(chromeWindowState!=WindowState || chromeFullScreen!=fullScreen) ApplyWindowChrome(ContainsFocus);
        chrome?.Invalidate();
    }

    public void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        UpdateWindowInsets();
    }

    public void ToggleFullScreen()
    {
        fullScreenOwner = null; SetFullScreen(!fullScreen);
    }

    void SetFullScreen(bool enabled)
    {
        if (fullScreen == enabled) return;
        if (enabled)
        {
            HidePinnedSitesPanel();
            previousState = WindowState;
            previousBounds = WindowState == FormWindowState.Maximized ? RestoreBounds : Bounds;
            shelfBeforeFullScreen = Downloads.Visible;
            CloseFind();
            fullScreen = true;
            WindowState = FormWindowState.Normal;
            chrome.Visible = false;
            bookmarksBar.Visible = false;
            pinnedSitesBar.Visible = false;
            Downloads.Visible = false;
            Bounds = Screen.FromHandle(Handle).Bounds;
        }
        else
        {
            fullScreen = false;
            WindowState = FormWindowState.Normal;
            Bounds = previousBounds;
            chrome.Visible = true;
            RefreshBookmarksBar();
            RefreshPinnedSites();
            Downloads.Visible = shelfBeforeFullScreen;
            if (previousState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
        }
        ApplyLayoutMode();
        ShowCurrent();
        UpdateWindowInsets();
        Invalidate(true);
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public void BeginWindowDrag() { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }

    void ApplyWindowChrome(bool active)
    {
        if (!IsHandleCreated || IsDisposed) return;
        chromeWindowState=WindowState; chromeFullScreen=fullScreen;

        int dark = Hype.Appearance.LightMode?0:1;
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));

        int corner = fullScreen || WindowState == FormWindowState.Maximized ? 0 : 2;
        _ = DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));

        int borderColor = active && WindowState==FormWindowState.Normal && !fullScreen
            ? ColorTranslator.ToWin32(Appearance.WindowBorderActive)
            : unchecked((int)0xFFFFFFFE);
        _ = DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
    }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.Style |= 0x00040000 | 0x00080000 | 0x00010000 | 0x00020000; return p; }
    }

    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MinMaxInfo
    { public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo
    { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x83 && m.WParam != IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
        if (m.Msg == 0x24)
        {
            base.WndProc(ref m);
            var monitor = MonitorFromWindow(Handle, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                var limits = Marshal.PtrToStructure<MinMaxInfo>(m.LParam);
                limits.MaxPosition = new() { X = info.Work.Left - info.Monitor.Left, Y = info.Work.Top - info.Monitor.Top };
                limits.MaxSize = new() { X = info.Work.Right - info.Work.Left, Y = info.Work.Bottom - info.Work.Top };
                Marshal.StructureToPtr(limits, m.LParam, false);
            }
            return;
        }
        if (m.Msg == 0x84 && WindowState == FormWindowState.Normal && !fullScreen)
        {
            base.WndProc(ref m);
            if ((int)m.Result == 1)
            {
                var p = PointToClient(Cursor.Position);
                const int edge = 5;
                bool l = p.X < edge, r = p.X >= Width - edge, t = p.Y < edge, b = p.Y >= Height - edge;
                int hit = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 1;
                m.Result = (IntPtr)hit;
            }
            return;
        }
        if (m.Msg == 0x86)
        {
            bool active = m.WParam != IntPtr.Zero;
            ApplyWindowChrome(active);
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg is 0x031E or 0x031A)
            ApplyWindowChrome(ContainsFocus);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if(keyData==Keys.Escape && TabDrag.CancelActive()) return true;
        if (HandleShortcut(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static bool IsBrowserShortcut(Keys keys)
    {
        if ((keys & Keys.Modifiers) == Keys.Control && (int)(keys & Keys.KeyCode) >= (int)Keys.D1 && (int)(keys & Keys.KeyCode) <= (int)Keys.D9) return true;
        return keys is
            (Keys.Control | Keys.T) or (Keys.Control | Keys.Shift | Keys.T) or (Keys.Control | Keys.W) or (Keys.Control | Keys.N) or
            (Keys.Control | Keys.Shift | Keys.W) or (Keys.Control | Keys.PageUp) or (Keys.Control | Keys.PageDown) or
            (Keys.Control | Keys.L) or (Keys.Control | Keys.K) or (Keys.Control | Keys.R) or Keys.F5 or
            (Keys.Alt | Keys.Left) or (Keys.Alt | Keys.Right) or (Keys.Alt | Keys.Home) or (Keys.Alt | Keys.D) or
            (Keys.Control | Keys.D) or (Keys.Control | Keys.H) or (Keys.Control | Keys.J) or
            (Keys.Control | Keys.F) or (Keys.Control | Keys.G) or (Keys.Control | Keys.Shift | Keys.G) or
            (Keys.Control | Keys.P) or (Keys.Control | Keys.S) or (Keys.Control | Keys.D0) or
            (Keys.Control | Keys.Shift | Keys.B) or (Keys.Control | Keys.Shift | Keys.A) or
            (Keys.Control | Keys.Shift | Keys.O) or
            (Keys.Control | Keys.Oemplus) or (Keys.Control | Keys.OemMinus) or (Keys.Control | Keys.Add) or
            (Keys.Control | Keys.Subtract) or (Keys.Control | Keys.Shift | Keys.Oemplus) or
            (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab) or Keys.F11 or Keys.F12 or
            (Keys.Control | Keys.Shift | Keys.I);
    }

    bool HandleShortcut(Keys keyData)
    {
        if ((keyData & Keys.Modifiers) == Keys.Control)
        {
            int n = (int)(keyData & Keys.KeyCode) - (int)Keys.D0;
            if (n >= 1 && n <= 9) { SelectTab(n == 9 ? Tabs.Count - 1 : n - 1); return true; }
        }
        switch (keyData)
        {
            case Keys.Control | Keys.T: NewTab(); return true;
            case Keys.Control | Keys.N: NewWindow(); return true;
            case Keys.Control | Keys.Shift | Keys.W: Close(); return true;
            case Keys.Control | Keys.Shift | Keys.T: ReopenTab(); return true;
            case Keys.Control | Keys.W: CloseTab(Active); return true;
            case Keys.Control | Keys.L: case Keys.Control | Keys.K: case Keys.Alt | Keys.D: FocusAddress(); return true;
            case Keys.Control | Keys.R: case Keys.F5: Reload(); return true;
            case Keys.Alt | Keys.Left: MoveHistory(-1); return true;
            case Keys.Alt | Keys.Right: MoveHistory(1); return true;
            case Keys.Alt | Keys.Home: NewTab("hype://newtab"); return true;
            case Keys.Control | Keys.D: ToggleBookmark(); return true;
            case Keys.Control | Keys.H: NewTab("hype://history"); return true;
            case Keys.Control | Keys.J: NewTab("hype://downloads"); return true;
            case Keys.Control | Keys.Shift | Keys.B: ToggleBookmarksBar(); return true;
            case Keys.Control | Keys.Shift | Keys.A: NewTab("hype://tabs"); return true;
            case Keys.Control | Keys.Shift | Keys.O: NewTab("hype://bookmarks"); return true;
            case Keys.Control | Keys.PageDown: SelectTab((Active + 1) % Tabs.Count); return true;
            case Keys.Control | Keys.PageUp: SelectTab((Active + Tabs.Count - 1) % Tabs.Count); return true;
            case Keys.Control | Keys.F: OpenFind(); return true;
            case Keys.Control | Keys.G: if (findBar.BoundCore != null) findBar.Next(); else OpenFind(); return true;
            case Keys.Control | Keys.Shift | Keys.G: if (findBar.BoundCore != null) findBar.Previous(); else OpenFind(); return true;
            case Keys.Control | Keys.P: PrintPage(); return true;
            case Keys.Control | Keys.S: SavePage(); return true;
            case Keys.Control | Keys.D0: Zoom(0); return true;
            case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: case Keys.Control | Keys.Shift | Keys.Oemplus: Zoom(1); return true;
            case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: Zoom(-1); return true;
            case Keys.Control | Keys.Tab: SelectTab((Active + 1) % Tabs.Count); return true;
            case Keys.Control | Keys.Shift | Keys.Tab: SelectTab((Active + Tabs.Count - 1) % Tabs.Count); return true;
            case Keys.F11: ToggleFullScreen(); return true;
            case Keys.F12: case Keys.Control | Keys.Shift | Keys.I: OpenDevTools(); return true;
        }
        return false;
    }
}

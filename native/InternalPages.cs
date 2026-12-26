using System.Drawing.Drawing2D;

namespace Hype;

public class FlatAction : Control
{
    protected readonly BrowserForm host;
    readonly UiMotion motion;
    public FlatAction(BrowserForm host, string text)
    {
        this.host = host; Text = text; Cursor = Cursors.Hand; TabStop = true; DoubleBuffered = true;
        motion = new UiMotion(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected float HoverAmount => motion.Value;
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); motion.To(1); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); motion.To(0); }
    protected override void Dispose(bool disposing) { if (disposing) motion.Dispose(); base.Dispose(disposing); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (e.KeyCode is Keys.Enter or Keys.Space) { e.SuppressKeyPress = true; OnClick(EventArgs.Empty); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var a = host.Appearance;
        Appearance.PaintControl(g, ClientRectangle, 7, Focused, HoverAmount);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, a.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }
}

sealed class ShortcutAction(BrowserForm host, string title, string? glyph=null) : FlatAction(host, title)
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var a = host.Appearance;
        if(Width<2 || Height<2) return;
        Color Mix(Color from,Color to,float t) => Color.FromArgb(
            (int)(from.R+(to.R-from.R)*t),(int)(from.G+(to.G-from.G)*t),(int)(from.B+(to.B-from.B)*t));
        var bottom=Mix(a.NtpCard,a.NtpCardHover,HoverAmount);
        using var shape=Appearance.Round(new RectangleF(.5f,.5f,Width-1,Height-1),NtpMetrics.CardRadius);
        using(var fill=new LinearGradientBrush(ClientRectangle,Mix(bottom,a.NtpCardHover,.42f),bottom,90f))
            g.FillPath(fill,shape);
        using(var border=new Pen(Focused?a.Accent:a.NtpCardBorder)) g.DrawPath(border,shape);
        var icon = new Rectangle((Width-26)/2, (Height-52)/2, 26, 26);
        string markGlyph=glyph??(Text switch { "+ Добавить"=>"plus","YouTube"=>"play","GitHub"=>"code",_=>"globe" });
        UiMotion.PaintGlyph(g,markGlyph,icon,a.Text,HoverAmount);
        TextRenderer.DrawText(g,Text=="+ Добавить"?"Добавить":Text,Font,new Rectangle(5,icon.Bottom+2,Math.Max(1,Width-10),24),a.Text,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
}

public sealed class PreferenceSwitch : Control
{
    readonly BrowserForm host;
    readonly string label;
    readonly Func<bool> get;
    readonly Action<bool> set;
    readonly UiMotion motion;
    public PreferenceSwitch(BrowserForm host, string label, Func<bool> get, Action<bool> set)
    {
        this.host = host; this.label = label; this.get = get; this.set = set;
        motion = new UiMotion(this, get() ? 1 : 0);
        DoubleBuffered = true; Cursor = Cursors.Hand; TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e); set(!get()); motion.To(get() ? 1 : 0); host.Profile.Save(); host.NotifyPreferencesChanged(); Invalidate();
    }
    protected override void Dispose(bool disposing) { if (disposing) motion.Dispose(); base.Dispose(disposing); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (e.KeyCode is Keys.Space or Keys.Enter) { e.SuppressKeyPress = true; OnClick(EventArgs.Empty); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var a = host.Appearance;
        Appearance.PaintControl(g, ClientRectangle, 16, Focused);
        TextRenderer.DrawText(g, label, Font, new Rectangle(16, 0, Width - 80, Height), a.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        var r = new Rectangle(Width - 59, (Height - 24) / 2, 42, 24);
        float position = motion.Value; int shade = (int)(43 + 162 * position);
        Appearance.Box(g, r, 12, Color.FromArgb(shade, shade, shade), a.Line);
        using var brush = new SolidBrush(Color.FromArgb((int)(160 - 146 * position), (int)(160 - 146 * position), (int)(160 - 146 * position)));
        g.FillEllipse(brush, r.X + 4 + (int)(17 * position), r.Y + 4, 16, 16);
    }
}

sealed class SearchEntry : Panel
{
    readonly BrowserForm host;
    public readonly TextBox Input;
    public SearchEntry(BrowserForm host)
    {
        this.host = host; DoubleBuffered = true; TabStop = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true); BackColor = Color.Transparent;
        Input = new TextBox
        {
            BorderStyle = BorderStyle.None, BackColor = host.Appearance.Raised,
            ForeColor = host.Appearance.Text, Font = Typography.Ui(13), Visible = false
        };
        Controls.Add(Input);
        Input.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; host.NavigateText(Input.Text); } };
        Input.GotFocus += (_, _) => Invalidate();
        Input.LostFocus += (_, _) => { Input.Visible = false; Invalidate(); };
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Input != null) Input.Bounds = new Rectangle(44, (Height - 26) / 2, Math.Max(20, Width - 60), 26);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        Appearance.PaintControl(g, ClientRectangle, 9, true);
        if (Input.Focused || Focused)
        {
            using var border = new Pen(Color.FromArgb(105, 105, 105));
            using var path = Appearance.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 9);
            g.DrawPath(border, path);
        }
        Appearance.Glyph(g, "search", new Rectangle(14, (Height - 20) / 2, 20, 20), host.Appearance.Muted);
        if (!Input.Visible)
            TextRenderer.DrawText(g, Input.Text.Length == 0 ? "Поиск в интернете..." : Input.Text, Input.Font,
                new Rectangle(44, 0, Width - 60, Height), Input.Text.Length == 0 ? host.Appearance.Muted : host.Appearance.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
    public void FocusInput() { Input.Visible = true; Input.Focus(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); FocusInput(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space) { e.SuppressKeyPress = true; FocusInput(); }
    }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!char.IsControl(e.KeyChar)) { FocusInput(); Input.SelectedText = e.KeyChar.ToString(); e.Handled = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

sealed class HomePage : VerticalPage
{
    readonly BrowserForm host;
    readonly Label quick, footer;
    readonly HomeBanner banner;
    readonly SearchEntry search;
    readonly HomeTools tools;
    readonly List<FlatAction> shortcuts = [];
    string FooterText => $"MEOW v1  ·  Вкладок: {host.Tabs.Count}";

    public HomePage(BrowserForm host) : base(host)
    {
        this.host = host;
        banner=new HomeBanner(host);
        quick = new Label
        {
            Text = "Быстрый доступ", Font = Typography.Ui(10),
            ForeColor = host.Appearance.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft
        };
        search = new SearchEntry(host);
        footer=new Label {
            Text=FooterText,
            Font=Typography.Ui(8), ForeColor=host.Appearance.Muted, BackColor=Color.Transparent,
            TextAlign=ContentAlignment.MiddleCenter };
        tools=new HomeTools(host,ArrangePage);
        Controls.AddRange([banner, quick, search, footer, tools]);
        var quickMenu=BrowserMenu.Create(host.Appearance,autoDispose:false);
        quickMenu.Items.Add("Очистить свои ярлыки",null,(_,_)=>{ host.Profile.Shortcuts.Clear(); host.ShortcutsChanged(); });
        quick.ContextMenuStrip=quickMenu; Disposed+=(_,_)=>BrowserMenu.DisposeLater(quickMenu);
        foreach (var link in host.Profile.Shortcuts.ToList())
        {
            var button = new ShortcutAction(host, link.Title);
            button.Click += (_, _) => host.NavigateText(link.Url);
            var menu = BrowserMenu.Create(host.Appearance,autoDispose:false);
            menu.Items.Add("Удалить ярлык", null, (_, _) =>
            {
                host.Profile.Shortcuts.Remove(link); host.ShortcutsChanged();
            });
            button.ContextMenuStrip = menu; button.Disposed += (_, _) => BrowserMenu.DisposeLater(menu);
            shortcuts.Add(button); Controls.Add(button);
        }
        var add = new ShortcutAction(host, "+ Добавить");
        add.Click += (_, _) => InternalPages.AddShortcut(host);
        shortcuts.Insert(0,add); Controls.Add(add);
        // Built-in destinations remain available when the user's links are empty.
        foreach(var (title,glyph,url) in new[] {
            ("Закладки","bookmark","hype://bookmarks"),
            ("История","history","hype://history"),
            ("Настройки","settings","hype://settings") })
        {
            var button=new ShortcutAction(host,title,glyph);
            button.Click+=(_,_)=>host.NewTab(url);
            shortcuts.Add(button); Controls.Add(button);
        }
        foreach(Control child in Controls) Track(child);
        ArrangePage();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if(footer!=null && host!=null) footer.Text=FooterText;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(host!=null) host.PaintSnow(e.Graphics,ClientSize,0);
    }

    protected override void ArrangeContents()
    {
        if (banner == null || search == null || ClientSize.Width<32 || ClientSize.Height<32) return;
        int width=Math.Min(NtpMetrics.HeroMaxWidth,Math.Max(1,ViewportWidth-2*NtpMetrics.Margin));
        int bannerHeight=Math.Clamp((int)Math.Min(width*.27f,ClientSize.Height*.37f),160,NtpMetrics.HeroMaxHeight);
        int quickWidth=Math.Min(NtpMetrics.ContentWidth,width);
        int columns=Math.Min(NtpMetrics.Columns,Math.Max(1,(quickWidth+NtpMetrics.CardGap)/135));
        int rows=(shortcuts.Count+columns-1)/columns;
        int total=bannerHeight+24+44+20+24+8+rows*NtpMetrics.CardHeight+Math.Max(0,rows-1)*NtpMetrics.CardGap;
        int top=NtpMetrics.Margin;
        int footerY=Math.Max(top+total+20,ClientSize.Height-52);
        SetContentHeight(footerY+52);
        width=Math.Min(NtpMetrics.HeroMaxWidth,Math.Max(1,ViewportWidth-2*NtpMetrics.Margin));
        quickWidth=Math.Min(NtpMetrics.ContentWidth,width);
        columns=Math.Min(NtpMetrics.Columns,Math.Max(1,(quickWidth+NtpMetrics.CardGap)/135));
        int x=(ViewportWidth-width)/2, y=top-ScrollOffset;
        banner.Bounds=new(x,y,width,bannerHeight);
        int toolWidth=tools.PreferredWidth;
        int footerWidth=Math.Max(0,ViewportWidth-2*(toolWidth+20));
        footer.Bounds=new((ViewportWidth-footerWidth)/2,footerY-ScrollOffset,footerWidth,28);
        tools.Bounds=new(Math.Max(0,ViewportWidth-toolWidth-32),Math.Max(0,ClientSize.Height-68),toolWidth,40);
        int searchY=y+bannerHeight+24, qx=(ViewportWidth-quickWidth)/2;
        search.Bounds=new(qx,searchY,quickWidth,44);
        quick.Bounds=new(qx,searchY+64,quickWidth,24);
        int gap=NtpMetrics.CardGap, bw=Math.Max(1,(quickWidth-(columns-1)*gap)/columns);
        for (int i = 0; i < shortcuts.Count; i++)
            shortcuts[i].Bounds=new(qx+(i%columns)*(bw+gap),searchY+96+(i/columns)*(NtpMetrics.CardHeight+gap),bw,NtpMetrics.CardHeight);
    }
}

public static class InternalPages
{
    static Label LabelFor(BrowserForm host, string text, int size, bool muted = false) => new()
    {
        Text = text, Font = Typography.Ui(size), ForeColor = muted ? host.Appearance.Muted : host.Appearance.Text,
        BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft
    };
    public static Control Create(BrowserForm host, string url) => url switch
    {
        "hype://newtab" => new HomePage(host),
        "hype://settings" => Settings(host),
        "hype://history" => new CollectionPage(host, "history"),
        "hype://bookmarks" => new CollectionPage(host, "bookmarks"),
        "hype://downloads" => new CollectionPage(host, "downloads"),
        "hype://tabs" => new CollectionPage(host, "tabs"),
        "hype://extensions" => new ExtensionsPage(host),
        _ => new Panel { BackColor = host.Appearance.Background }
    };
    static Panel Settings(BrowserForm host)
    {
        var outer = new VerticalPage(host);
        var items = new List<(Control Control,int Height)>();
        void Add(Control c,int height) { items.Add((c,height)); outer.Controls.Add(c); outer.Track(c); }
        Add(LabelFor(host, "Настройки", 27), 48);
        Add(LabelFor(host, "Производительность", 15), 32);
          Add(new PreferenceSwitch(host, "Снег в интерфейсе", () => host.Profile.SnowEnabled, v => host.Profile.SnowEnabled = v), 56);
        Add(new PreferenceSwitch(host, "Экономный режим", () => host.Profile.Economy, v => host.Profile.Economy = v), 56);
        Add(new PreferenceSwitch(host, "Приостанавливать вкладки через 5 минут", () => host.Profile.AutoSuspendTabs,
            v => host.Profile.AutoSuspendTabs = v), 56);
        Add(LabelFor(host, "Снижает целевое потребление памяти фоновыми вкладками. Активная вкладка работает в обычном режиме.", 10, true), 50);
        Add(LabelFor(host, "При запуске", 15), 32);
        Add(new PreferenceSwitch(host, "Восстанавливать предыдущие окна и вкладки", () => host.Profile.RestoreSession, v => host.Profile.RestoreSession = v), 56);
        var search = new FlatAction(host, "Поисковая система  ·  " + host.Profile.SearchEngine);
        search.Click += (_, _) =>
        {
            var menu = BrowserMenu.Create(host.Appearance);
            foreach (string name in new[] { "Google", "Bing", "DuckDuckGo" })
                menu.Items.Add(name, null, (_, _) => { host.Profile.SearchEngine = name; host.SaveAppearance(); });
            menu.Show(search, new Point(0, search.Height));
        }; Add(search, 44);
        Add(LabelFor(host, "Внешний вид", 15), 32);
        Add(LabelFor(host, "Значок Hype", 11), 28);
        Add(new LogoPicker(host),((BrandIcons.Styles.Length+2)/3)*76);
        Add(LabelFor(host, "Тёмная тема", 10, true), 30);
        Add(LabelFor(host, "Загрузки", 15), 32);
        var downloadFolder=new FlatAction(host,"Выбрать папку загрузок");
        downloadFolder.Click+=(_,_)=>host.ChooseDownloadFolder();
        Add(downloadFolder,44);
        Add(new PreferenceSwitch(host,"Спрашивать место сохранения",()=>host.Profile.AskDownloadFolder,
            v=>host.Profile.AskDownloadFolder=v),56);
        Add(LabelFor(host, "Перенос данных", 15), 32);
        var import = new FlatAction(host,"Импорт из Helium");
        import.Click += async (_,_) =>
        {
            if(!import.Enabled) return;
            import.Enabled=false;
            try { await host.ImportHeliumAsync(); }
            finally { if(!import.IsDisposed) import.Enabled=true; }
        };
        Add(import,44);
        Add(LabelFor(host, "Переносит закреплённые вкладки, расширения и доступные настройки.", 10, true), 38);
        void LayoutFlow()
        {
            int total=64+items.Sum(item=>item.Height+12);
            outer.SetContentHeight(total);
            int w=Math.Min(700,Math.Max(1,outer.ViewportWidth-48));
            int x=(outer.ViewportWidth-w)/2, y=32-outer.ScrollOffset;
            foreach(var (c,height) in items) { c.Bounds=new(x,y,w,height); y+=height+12; }
        }
        outer.ArrangeRequested=LayoutFlow; outer.ArrangePage();
        return outer;
    }
    public static void AddShortcut(BrowserForm host)
    {
        using var dialog = new LinkDialog(host, "Добавить в быстрый доступ", new("", ""), true);
        if (dialog.ShowDialog(host) != DialogResult.OK) return;
        host.Profile.Shortcuts.Add(dialog.Result); host.ShortcutsChanged();
    }
}

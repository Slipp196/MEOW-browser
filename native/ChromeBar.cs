using System.Drawing.Drawing2D;

namespace Hype;

public sealed class ChromeBar : Control
{
    const int ControlTop=ShellMetrics.ControlTop, ControlHeight=ShellMetrics.ControlHeight;
    readonly BrowserForm host;
    readonly TextBox address = new() { BorderStyle = BorderStyle.None, Visible = false, TextAlign = HorizontalAlignment.Left };
    readonly List<Rectangle> tabRects = [];
    Rectangle plus, back, forward, reload, field, star, pinnedToggle, extensions, menu, minimize, maximize, closeWindow;
    readonly List<(Rectangle Rect,ExtensionInfo Info)> extensionButtons=[];
    readonly Dictionary<string,Bitmap?> extensionIcons=[];
    bool pendingWindowDrag;
    string hover = "";
    int hoverTab = -1, firstTab, lastActive=-1, capacity=1;
    string paintedHover="";
    int paintedTab=-1;
    readonly UiMotion hoverMotion;
    readonly TabDrag tabDrag;
    readonly TabStripMotion tabMotion;
    Point dragStart;
    readonly System.Windows.Forms.Timer suggestionTimer=new() { Interval=120 };
    AddressPopup? suggestions;
    bool updatingAddress;
    Appearance A => host.Appearance;
    public ChromeBar(BrowserForm host)
    {
        this.host=host;
        hoverMotion=new(this);
        tabDrag=new(host,this);
        tabMotion=new(this,t=>host.Tabs.Contains(t));
        Height=ShellMetrics.TopBarHeight; Dock=DockStyle.Top; DoubleBuffered=true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Controls.Add(address);
        address.Font=Typography.Ui(11);
        address.KeyDown += (_,e) => {
            if(e.KeyCode is Keys.Down or Keys.Up && suggestions?.Visible==true)
            { e.SuppressKeyPress=true; suggestions.MoveSelection(e.KeyCode==Keys.Down?1:-1); return; }
            if (e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; host.NavigateText(suggestions?.Visible==true? suggestions.Selection?.Value??address.Text:address.Text); EndAddress(); }
            if (e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; EndAddress(); }
        };
        address.TextChanged += (_,_)=>{ if(!updatingAddress && address.Focused) { suggestionTimer.Stop(); suggestionTimer.Start(); } };
        suggestionTimer.Tick += (_,_)=>{ suggestionTimer.Stop(); ShowSuggestions(); };
        address.LostFocus += (_,_) => { address.Visible=false; HideSuggestions(); Invalidate(); };
        host.Deactivate += (_,_)=>HideSuggestions();
        host.LocationChanged += (_,_)=>HideSuggestions();
    }
    void Measure()
    {
        extensionButtons.Clear();
        int slots=Math.Min(5,Math.Max(0,(Width-620)/32));
        var pinned=host.ToolbarExtensions.Take(slots).ToArray();
        int pinSpace=host.Profile.PinnedSites.Count>0?32:0;
        int tools=112+32*3+pinSpace+pinned.Length*32;
        int count=host.Tabs.Count, available=Math.Max(42,Math.Min((int)(Width*.32),Width-tools-90-165-42));
        int pinnedCount=host.Tabs.Count(t=>t.Pinned);
        int normalWidth=Math.Clamp((available-pinnedCount*45-Math.Max(0,count-1)*3)/
            Math.Max(1,count-pinnedCount),66,170);
        int TabWidth(int i) => host.Tabs[i].Pinned?42:normalWidth;
        int Fits(int start)
        {
            int used=0, n=0;
            for(int i=start;i<count;i++)
            {
                int w=TabWidth(i);
                if(used+w>available && n>0) break;
                used+=w+3; n++;
            }
            return n;
        }
        firstTab=Math.Clamp(firstTab,0,Math.Max(0,count-1));
        if(lastActive!=host.Active)
        {
            if(host.Active<firstTab) firstTab=host.Active;
            while(firstTab<host.Active && host.Active>=firstTab+Fits(firstTab)) firstTab++;
            lastActive=host.Active;
        }
        tabRects.Clear();
        capacity=Fits(firstTab);
        int x=92;
        for(int i=firstTab;i<firstTab+capacity;i++)
        {
            int w=TabWidth(i); tabRects.Add(new Rectangle(x,11,w,32)); x+=w+3;
        }
        plus=new Rectangle(x+2,12,28,30);
        tabMotion?.Update(tabRects.Select((r,i)=>(host.Tabs[firstTab+i],r,firstTab+i==host.Active)));
        back=new(4,ControlTop,28,ControlHeight); forward=new(32,ControlTop,28,ControlHeight); reload=new(60,ControlTop,28,ControlHeight);
        extensions=new(Width-180,11,32,32); menu=new(Width-144,11,28,32);
        star=new(Width-216-pinned.Length*32-pinSpace,11,32,32);
        pinnedToggle=pinSpace>0?new(star.Right,11,32,32):Rectangle.Empty;
        int left=plus.Right+8, right=star.Left-8;
        int fw=Math.Max(40,Math.Min(240,right-left));
        field=new(right-fw,ControlTop,fw,ControlHeight);
        for(int i=0;i<pinned.Length;i++) extensionButtons.Add((new(star.Right+pinSpace+i*32,11,32,32),pinned[i]));
        minimize=new(Width-112,9,34,35); maximize=new(Width-77,9,34,35); closeWindow=new(Width-42,9,34,35);
        address.Bounds=new Rectangle(field.X+36,field.Y+7,Math.Max(20,field.Width-68),21);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Measure(); Invalidate(); }
    public void RefreshChrome()
    {
        Measure();
        address.BackColor=A.Raised; address.ForeColor=A.Text;
        host.RefreshNavigationRail();
        Invalidate();
    }
    public void FocusAddress()
    {
        Measure(); address.BackColor=A.Raised; address.ForeColor=A.Text;
        updatingAddress=true; address.Text=host.Current?.Internal==false ? host.Current.Url : ""; updatingAddress=false;
        address.Visible=true; address.BringToFront(); address.Focus(); address.SelectAll();
    }
    void EndAddress() { HideSuggestions(); host.Focus(); address.Visible=false; Invalidate(); }
    public void AcceptSuggestion(string value) { host.NavigateText(value); EndAddress(); }
    void HideSuggestions() { suggestionTimer.Stop(); suggestions?.Hide(); }
    void ShowSuggestions()
    {
        string q=address.Text.Trim();
        if(!address.Focused || q.Length<1) { HideSuggestions(); return; }
        var list=new List<AddressSuggestion>();
        string normalized=BrowserForm.Normalize(q);
        bool url=!normalized.StartsWith("https://www.google.com/search?q=") || q.StartsWith("http",StringComparison.OrdinalIgnoreCase);
        list.Add(new(url?"Перейти по адресу":$"Искать «{q}»",q,url?normalized:"Поиск в интернете",url?"globe":"search"));
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var link in host.Profile.Bookmarks.Concat(host.Profile.History.Select(v=>new Link(v.Title,v.Url))))
        {
            if(list.Count>=8) break;
            if((link.Title+" "+link.Url).Contains(q,StringComparison.OrdinalIgnoreCase) && seen.Add(link.Url))
                list.Add(new(link.Title,link.Url,link.Url,"globe"));
        }
        suggestions??=new AddressPopup(host);
        suggestions.UpdateItems(list,PointToScreen(new Point(field.X,field.Bottom+6)),field.Width);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            tabDrag.Dispose(); tabMotion.Dispose(); hoverMotion.Dispose(); suggestionTimer.Dispose(); suggestions?.Dispose();
            foreach(var icon in extensionIcons.Values) icon?.Dispose();
            extensionIcons.Clear();
        }
        base.Dispose(disposing);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var background=new SolidBrush(A.Chrome)) g.FillRectangle(background,e.ClipRectangle);
        {
        var clip=g.Save(); g.SetClip(new Rectangle(90,0,Math.Max(0,field.Left-90),Height-1));
        tabMotion.PaintClosing(g,A,Font);
        for(int i=0;i<tabRects.Count;i++)
        {
            if(firstTab+i>=host.Tabs.Count) break;
            var tab=host.Tabs[firstTab+i]; bool active=firstTab+i==host.Active;
            var frame=tabMotion.Get(tab); var r=frame.Bounds;
            float amount=paintedTab==i?hoverMotion.Value:0;
            if(frame.Selected>0 || amount>0)
            {
                Appearance.Box(g,r,7,A.TabFill(frame.Selected,amount));
            }
            var icon=new Rectangle(r.X+(tab.Pinned?10:7),r.Y+5,22,22);
            if(tab.Url=="hype://newtab") UiMotion.PaintBrand(g,icon,host.Profile.LogoStyle,amount);
            else if(tab.Pinned && tab.Icon!=null) { try { UiMotion.PaintImage(g,tab.Icon,icon,amount); } catch { } }
            else if(tab.Pinned) Appearance.Glyph(g,"pin",icon,A.Muted);
            else if(tab.Icon!=null) { try { UiMotion.PaintImage(g,tab.Icon,icon,amount); } catch { } }
            else UiMotion.PaintGlyph(g,"globe",icon,A.Muted,amount);
            bool audio=tab.Playing || tab.Muted;
            var title=new Rectangle(r.X+35,r.Y,r.Width-(audio?80:62),r.Height);
            if(!tab.Pinned) TextRenderer.DrawText(g,tab.Title,Font,title,active?A.Text:A.Muted,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            var close=CloseRect(r);
            if(!tab.Pinned && (active || hoverTab==i)) UiMotion.PaintGlyph(g,"close",close,A.Muted,amount);
            if(audio && !tab.Pinned) Appearance.Glyph(g,tab.Muted?"muted":"audio",new Rectangle(r.Right-43,r.Y+9,14,14),A.Muted);
        }
        g.Restore(clip);
        if(paintedHover=="plus" && hoverMotion.Value>0) Appearance.PaintControl(g,plus,7,false,hoverMotion.Value);
        UiMotion.PaintGlyph(g,"plus",Inset(plus,5),A.Muted,paintedHover=="plus"?hoverMotion.Value:0);
        }
        DrawWindowButton(g,minimize,"minimize","minimize");
        DrawWindowButton(g,maximize,host.WindowState==FormWindowState.Maximized?"restore":"maximize","maximize");
        DrawWindowButton(g,closeWindow,"close","closeWindow");
        DrawButton(g,back,"back",host.CanBack,"back");
        DrawButton(g,forward,"forward",host.CanForward,"forward");
        DrawButton(g,reload,host.Current?.Loading==true?"stop":"reload",true,"reload");
        Appearance.PaintControl(g,field,8,true,!address.Visible && paintedHover=="address"?hoverMotion.Value:0);
        Appearance.Glyph(g,host.Current?.Internal==false?"globe":"search",new Rectangle(field.X+11,field.Y+7,18,18),A.Muted);
        if(!address.Visible)
        {
            string text="";
            if(host.Current?.Internal==false && Uri.TryCreate(host.Current.Url,UriKind.Absolute,out var uri)) text=uri.AbsoluteUri;
            else text="Поиск или адрес сайта";
            var textBounds=new Rectangle(field.X+36,field.Y,Math.Max(1,field.Width-68),field.Height);
            TextRenderer.DrawText(g,text,Font,textBounds,text=="Поиск или адрес сайта"?A.Muted:A.Text,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            if(host.Current?.Url=="hype://newtab" && field.Width>=200)
                UiMotion.PaintBrand(g,new Rectangle(field.Right-25,field.Y+7,18,18),host.Profile.LogoStyle,
                    paintedHover=="address"?hoverMotion.Value:0);
        }
        DrawTool(g,star,host.IsBookmarked?"saved":"star","star",host.Current?.Internal==false);
        if(!pinnedToggle.IsEmpty)
        {
            if(host.PinnedSitesExpanded) Appearance.PaintControl(g,pinnedToggle,7,true);
            DrawTool(g,pinnedToggle,"pin","pinnedSites",true);
        }
        DrawTool(g,extensions,"extensions","extensions",true);
        foreach(var (rect,info) in extensionButtons)
        {
            string key="extension:"+info.Id;
            if(paintedHover==key && hoverMotion.Value>0) Appearance.PaintControl(g,rect,7,false,hoverMotion.Value);
            var icon=ExtensionIcon(info);
            if(icon!=null) UiMotion.PaintImage(g,icon,new Rectangle(rect.X+7,rect.Y+7,18,18),
                paintedHover==key?hoverMotion.Value:0);
            else TextRenderer.DrawText(g,info.Name.Length>0?info.Name[..1].ToUpperInvariant():"E",Font,rect,A.Text,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
        DrawTool(g,menu,"more","menu",true);
        if(host.Current?.Loading==true)
        {
            using var brush=new SolidBrush(A.Muted);
            int start=0;
            g.FillRectangle(brush,start,Height-2,Math.Max(0,Width-start),1);
        }
        host.PaintSnow(g,ClientSize,1);
    }
    Bitmap? ExtensionIcon(ExtensionInfo info)
    {
        if(extensionIcons.TryGetValue(info.Id,out var cached)) return cached;
        Bitmap? icon=null;
        try
        {
            if(!string.IsNullOrEmpty(info.Icon) && !string.IsNullOrEmpty(info.Folder))
            {
                string path=Path.GetFullPath(Path.Combine(info.Folder,info.Icon));
                if(path.StartsWith(Path.GetFullPath(info.Folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                {
                    using var image=Image.FromFile(path);
                    icon=Appearance.Monochrome(image);
                }
            }
        }
        catch { }
        extensionIcons[info.Id]=icon;
        return icon;
    }
    static Rectangle Inset(Rectangle r,int n) { r.Inflate(-n,-n); return r; }
    static Rectangle CloseRect(Rectangle r) => new(r.Right-23,r.Y+9,14,14);
    int HitTab(Point p)
    {
        if(p.Y<0 || p.Y>=Height || p.X<92 || p.X>=field.Left) return -1;
        // Paint order determines which moving tab is on top.
        for(int i=tabRects.Count-1;i>=0;i--)
            if(firstTab+i<host.Tabs.Count && tabMotion.Get(host.Tabs[firstTab+i]).Bounds.Contains(p)) return i;
        return -1;
    }
    void DrawButton(Graphics g,Rectangle r,string glyph,bool enabled,string key)
    {
        if(paintedHover==key && enabled && hoverMotion.Value>0) Appearance.PaintControl(g,r,7,false,hoverMotion.Value);
        UiMotion.PaintGlyph(g,glyph,new Rectangle(r.X+6,r.Y+8,16,16),enabled?A.Text:A.Muted,
            paintedHover==key && enabled?hoverMotion.Value:0);
    }
    void DrawTool(Graphics g,Rectangle r,string glyph,string key,bool enabled)
    {
        if(paintedHover==key && hoverMotion.Value>0) Appearance.PaintControl(g,r,7,false,hoverMotion.Value);
        UiMotion.PaintGlyph(g,glyph,Inset(r,8),enabled?A.Text:A.Muted,paintedHover==key?hoverMotion.Value:0);
    }
    void DrawWindowButton(Graphics g,Rectangle r,string glyph,string key)
    {
        if(paintedHover==key && hoverMotion.Value>0) Appearance.PaintControl(g,r,7,false,hoverMotion.Value);
        UiMotion.PaintGlyph(g,glyph,new Rectangle(r.X+9,r.Y+10,16,16),hover==key?A.Text:A.Muted,
            paintedHover==key?hoverMotion.Value:0);
    }
    string Hit(Point p)
    {
        if(plus.Contains(p)) return "plus";
        if(back.Contains(p)) return "back";
        if(forward.Contains(p)) return "forward";
        if(reload.Contains(p)) return "reload";
        if(field.Contains(p)) return "address";
        if(star.Contains(p)) return "star";
        if(pinnedToggle.Contains(p)) return "pinnedSites";
        if(extensions.Contains(p)) return "extensions";
        foreach(var (rect,info) in extensionButtons) if(rect.Contains(p)) return "extension:"+info.Id;
        if(menu.Contains(p)) return "menu";
        if(minimize.Contains(p)) return "minimize";
        if(maximize.Contains(p)) return "maximize";
        if(closeWindow.Contains(p)) return "closeWindow";
        return "";
    }
    void SetHover(string h,int t)
    {
        hover=h; hoverTab=t;
        if(h.Length>0 || t>=0) { paintedHover=h; paintedTab=t; hoverMotion.To(1); }
        else hoverMotion.To(0);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); string h=Hit(e.Location); int t=HitTab(e.Location);
        if(pendingWindowDrag && e.Button==MouseButtons.Left &&
            (Math.Abs(e.X-dragStart.X)>SystemInformation.DragSize.Width || Math.Abs(e.Y-dragStart.Y)>SystemInformation.DragSize.Height))
        { pendingWindowDrag=false; host.BeginWindowDrag(); return; }
        bool moving=tabDrag.Move(PointToScreen(e.Location));
        int from=tabDrag.Candidate is { } candidate?host.Tabs.IndexOf(candidate):-1;
        int targetSlot=tabRects.FindIndex(r=>r.Contains(e.Location));
        if(moving && from>=0 && Capture && targetSlot>=0 && firstTab+targetSlot<host.Tabs.Count)
        {
            int target=firstTab+targetSlot;
            if(from!=target && host.Tabs[from].Pinned==host.Tabs[target].Pinned) host.MoveTab(from,target);
        }
        if(h!=hover || t!=hoverTab) { SetHover(h,t); Invalidate(); }
        Cursor=h=="address"?Cursors.IBeam:h!="" || t>=0?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover("",-1); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int i=HitTab(e.Location);
        if(i>=0)
        {
            if(e.Button==MouseButtons.Right) { host.ShowTabMenu(firstTab+i,e.Location); return; }
            var tab=host.Tabs[firstTab+i];
            if(e.Button==MouseButtons.Middle || e.Button==MouseButtons.Left && !tab.Pinned &&
                (firstTab+i==host.Active || hoverTab==i) && CloseRect(tabMotion.Get(tab).Bounds).Contains(e.Location)) host.CloseTab(firstTab+i);
            else if(e.Button==MouseButtons.Left)
            {
                dragStart=e.Location; host.SelectTab(host.Tabs.IndexOf(tab)); tabDrag.Begin(tab,PointToScreen(e.Location));
            }
            return;
        }
        if(e.Button!=MouseButtons.Left) return;
        switch(Hit(e.Location))
        {
            case "plus": host.NewTab(); break;
            case "back": host.MoveHistory(-1); break;
            case "forward": host.MoveHistory(1); break;
            case "reload": host.Reload(); break;
            case "address": FocusAddress(); break;
            case "star": host.ToggleBookmark(); break;
            case "pinnedSites": host.TogglePinnedSitesPanel(); break;
            case "extensions": host.ShowExtensionsMenu(this,extensions); break;
            case "menu": host.ShowBrowserMenu(new Point(menu.Right,menu.Bottom)); break;
            case "minimize": host.WindowState=FormWindowState.Minimized; break;
            case "maximize": host.ToggleMaximize(); break;
            case "closeWindow": host.Close(); break;
            default:
                string hit=Hit(e.Location);
                if(hit.StartsWith("extension:",StringComparison.Ordinal))
                    host.OpenExtension(hit[10..],PointToScreen(new Point(e.X,e.Y+18)));
                else if(e.Y<Height) { pendingWindowDrag=true; dragStart=e.Location; }
                break;
        }
    }
    internal Rectangle PinnedButtonScreenBounds => pinnedToggle.IsEmpty?Rectangle.Empty:RectangleToScreen(pinnedToggle);
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left) return;
        tabDrag.End(PointToScreen(e.Location)); pendingWindowDrag=false;
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(!Capture) { tabDrag?.Cancel(); pendingWindowDrag=false; }
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if(e.Y>=Height || e.X<92 || e.X>=field.Left) return;
        firstTab=Math.Clamp(firstTab+(e.Delta<0?1:-1),0,Math.Max(0,host.Tabs.Count-capacity));
        Measure(); Invalidate();
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if(e.Button==MouseButtons.Left && e.Y<Height && Hit(e.Location)=="" && HitTab(e.Location)<0)
        { pendingWindowDrag=false; host.ToggleMaximize(); }
    }
}

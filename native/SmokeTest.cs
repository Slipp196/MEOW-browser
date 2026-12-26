using Microsoft.Web.WebView2.Core;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;

namespace Hype;

internal static class SmokeTest
{
    internal static async Task Ui(BrowserForm form)
    {
        try
        {
            await Task.Delay(250);
            int tabs=form.Tabs.Count;
            var field=typeof(BrowserForm).GetField("sectionIsland",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            object? island=null;
            foreach(string kind in new[]{"tabs","bookmarks","history","downloads","extensions","settings"})
            {
                form.ShowSectionIsland(kind); await Task.Delay(180);
                island??=field.GetValue(form);
                if(island==null || field.GetValue(form)!=island || form.OpenSection!=kind || form.Tabs.Count!=tabs)
                    throw new Exception("Section switching failed: "+kind);
            }
            form.CloseSectionIsland();
            if(form.OpenSection!=null) throw new Exception("Section did not close");
            form.Profile.SnowEnabled=true; form.NotifyPreferencesChanged(); await Task.Delay(250);
            form.Profile.SnowEnabled=false; form.NotifyPreferencesChanged();
            if(Program.UiExceptionCount!=0) throw new Exception("UI exceptions: "+Program.UiExceptionCount);
        }
        catch(Exception ex) { Console.WriteLine(ex); Environment.ExitCode=1; Program.LogCrash("UI smoke",ex); }
        finally { form.Close(); }
    }
    internal static async Task TabTiming(BrowserForm form)
    {
        using var server=new TcpListener(IPAddress.Loopback,0);
        var lines=new List<string>();
        try
        {
            server.Start(); _=Serve(server);
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            for(int n=0;n<100 && !form.HasReadyPrewarmedTab;n++) await Task.Delay(100);
            if(!form.HasReadyPrewarmedTab) throw new Exception("Tab prewarm did not finish");
            for(int i=0;i<5;i++)
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                form.NewTab($"http://127.0.0.1:{port}/timing-{i}");
                var tab=form.Current!;
                long created=clock.ElapsedMilliseconds;
                while(tab.Loading || tab.View?.CoreWebView2==null)
                {
                    if(clock.ElapsedMilliseconds>20000) throw new TimeoutException("Tab navigation timed out");
                    await Task.Delay(10);
                }
                lines.Add($"tab {i+1}: UI {created} ms, loaded {clock.ElapsedMilliseconds} ms");
            }
        }
        catch(Exception ex) { lines.Add(ex.ToString()); Environment.ExitCode=1; }
        finally
        {
            File.WriteAllLines(Path.Combine(Path.GetTempPath(),"HypeBrowser-tab-timing.txt"),lines);
            form.Close();
        }
    }
    [DllImport("user32.dll",CharSet=CharSet.Auto)]
    static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    static void Mouse(Control control,int message,Point p,int buttons)
    {
        int coordinates=(p.Y<<16)|(p.X&0xffff);
        SendMessage(control.Handle,message,(IntPtr)buttons,(IntPtr)coordinates);
    }
    static async Task CheckTabInput(BrowserForm form)
    {
        var chrome=form.Controls.OfType<ChromeBar>().Single();
        form.NewTab(); var second=form.Current!;
        form.NewTab(); var third=form.Current!;
        await Task.Delay(250);
        var rects=(List<Rectangle>)typeof(ChromeBar).GetField("tabRects",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(chrome)!;
        Point Center(Rectangle r) => new(r.Left+Math.Min(25,r.Width/2),r.Top+r.Height/2);
        var firstPoint=Center(rects[0]);
        Mouse(chrome,0x201,firstPoint,1);
        bool captured=chrome.Capture;
        Mouse(chrome,0x202,firstPoint,0);
        if(form.Active!=0) throw new Exception("Tab click failed");
        for(int n=0;n<16;n++)
        {
            int index=n%3;
            var point=Center(rects[index]);
            Mouse(chrome,0x201,point,1); Mouse(chrome,0x202,point,0);
            if(form.Active!=index) throw new Exception($"Rapid tab click failed at {n}");
            await Task.Delay(8);
        }
        var from=Center(rects[1]); var to=Center(rects[2]);
        Mouse(chrome,0x201,from,1);
        Mouse(chrome,0x200,to,1);
        Mouse(chrome,0x202,to,0);
        if(form.Tabs.IndexOf(second)<form.Tabs.IndexOf(third))
            throw new Exception($"Tab drag failed. Capture after click={captured}");
        // Click the tab actually painted at this point while the reorder is animating.
        var hit=typeof(ChromeBar).GetMethod("HitTab",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
        var first=(int)typeof(ChromeBar).GetField("firstTab",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(chrome)!;
        int visible=(int)hit.Invoke(chrome,[to])!;
        if(visible>=0)
        {
            Mouse(chrome,0x201,to,1); Mouse(chrome,0x202,to,0);
            if(form.Active!=first+visible) throw new Exception("Animated tab click failed");
        }
        while(form.Tabs.Count>1) form.CloseTab(form.Active);
    }
    static void CheckHeliumImport()
    {
        string root=Path.Combine(Profile.Folder,"test-helium");
        string profile=Path.Combine(root,"Default");
        string sessions=Path.Combine(profile,"Sessions");
        Directory.CreateDirectory(sessions);
        string id=new('a',32);
        string ext=Path.Combine(profile,"Extensions",id,"1.0");
        Directory.CreateDirectory(ext);
        File.WriteAllText(Path.Combine(ext,"manifest.json"),"""{"manifest_version":3,"name":"Test","version":"1.0"}""");
        File.WriteAllText(Path.Combine(profile,"Preferences"),"""{"extensions":{"pinned_extensions":["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"]}}""");
        using var file=new BinaryWriter(File.Create(Path.Combine(sessions,"Session_123")));
        file.Write(0x53534E53); file.Write(3);
        void Command(byte id,byte[] data) { file.Write((ushort)(data.Length+1)); file.Write(id); file.Write(data); }
        byte[] Pair(int a,int b) { using var m=new MemoryStream(); using var w=new BinaryWriter(m); w.Write(a); w.Write(b); return m.ToArray(); }
        Command(0,Pair(10,20)); Command(2,Pair(20,0));
        Command(12,[20,0,0,0,1,0,0,0]);
        using(var payload=new MemoryStream())
        {
            using(var w=new BinaryWriter(payload,Encoding.UTF8,true))
            {
                w.Write(0); w.Write(20); w.Write(0);
                byte[] url=Encoding.UTF8.GetBytes("https://example.com/");
                w.Write(url.Length); w.Write(url); while(payload.Length%4!=0) w.Write((byte)0);
                w.Write(4); w.Write(Encoding.Unicode.GetBytes("Test"));
                w.Write(0); w.Write(0);
                payload.Position=0; w.Write((int)payload.Length-4);
            }
            Command(6,payload.ToArray());
        }
        Command(255,[]); file.Dispose();
        var plan=HeliumImport.Read(root);
        if(plan.Sites.Count!=1 || plan.Sites[0].Url!="https://example.com/" ||
            plan.Extensions.Count!=1 || !plan.Extensions[0].Pinned || !plan.Extensions[0].Enabled)
            throw new Exception("Helium import parsing failed");
    }
    static void CheckSplitAndFolders(BrowserForm form)
    {
        var original=form.Current!;
        form.NewTab("hype://settings"); var other=form.Current!;
        form.SelectTab(form.Tabs.IndexOf(original));
        form.ShowBeside(other);
        if(original.InternalView is not { Visible:true } a || other.InternalView is not { Visible:true } b ||
            a.Bounds.Right>b.Bounds.Left || a.Width<1 || b.Width<1)
            throw new Exception("Split view layout failed");
        form.SelectTab(form.Tabs.IndexOf(other));
        if(!form.TabIsVisible(original) || !form.TabIsVisible(other)) throw new Exception("Split selection failed");
        form.ToggleSplitView();
        if(form.TabIsVisible(original) || original.InternalView!.Visible) throw new Exception("Split close failed");
        form.CloseTab(form.Active);
        var link=new Link("Test","https://example.com/");
        form.Profile.Bookmarks.Add(link);
        form.Profile.BookmarkFolders.Add("Test folder");
        form.MoveBookmarkToFolder(link,"Test folder");
        if(form.Profile.Bookmarks[^1].Folder!="Test folder") throw new Exception("Bookmark folder failed");
        form.Profile.Bookmarks.RemoveAt(form.Profile.Bookmarks.Count-1);
        form.Profile.BookmarkFolders.Remove("Test folder");
        form.BookmarksChanged();
    }
    static void CheckLogos(BrowserForm form)
    {
        string original=form.Profile.LogoStyle;
        foreach(var style in BrandIcons.Styles)
        {
            using var resource=typeof(BrandIcons).Assembly.GetManifestResourceStream("Hype.Brand."+style.Id+".ico");
            if(resource==null) throw new Exception("Missing logo resource: "+style.Id);
            form.SetLogoStyle(style.Id);
            if(form.Icon==null || Profile.Load().LogoStyle!=style.Id) throw new Exception("Logo selection failed");
        }
        form.SetLogoStyle(original);
    }
    internal static async Task Stress(BrowserForm form)
    {
        using var server=new TcpListener(IPAddress.Loopback,0);
        try
        {
            await Task.Delay(300);
            var chrome=form.Controls.OfType<ChromeBar>().Single();
            var sidebar=form.Controls.OfType<NavigationRail>().Single();
            for(int round=0;round<4;round++)
            {
                for(int i=0;i<30;i++)
                {
                    form.NewTab();
                    if(i%3==0) form.PinTab(form.Active);
                    if(form.Tabs.Count>2) form.MoveTab(form.Active,Math.Max(0,form.Active-1));
                    if(i%2==0) form.SelectTab(0);
                    form.CloseTab(form.Active);
                    if(i%5==0) await Task.Delay(1);
                }
                for(int i=0;i<8;i++)
                {
                    var menu=BrowserMenu.Create(form.Appearance);
                    menu.Items.Add("Проверка");
                    menu.Show(chrome,new Point(12,12));
                    menu.Close();
                    await Task.Delay(30);
                    if(!menu.IsDisposed) throw new Exception("Menu was not released");
                }
                form.ToggleMaximize(); await Task.Delay(40);
                form.WindowState=FormWindowState.Minimized; await Task.Delay(40);
                form.WindowState=FormWindowState.Normal; await Task.Delay(40);
            }
            server.Start(); _=Serve(server);
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            for(int i=0;i<4;i++) form.NewTab("http://127.0.0.1:"+port+"/");
            for(int i=0;i<100 && form.Current?.Loading==true;i++) await Task.Delay(50);
            while(form.Tabs.Count>1) form.CloseTab(form.Active);
            await Task.Delay(700);
            if(Program.UiExceptionCount!=0) throw new Exception("UI exceptions: "+Program.UiExceptionCount);
            Console.WriteLine("Hype tab and menu stress test passed");
        }
        catch(Exception ex) { Console.WriteLine("Hype stress test failed: "+ex); Environment.ExitCode=1; }
        finally { server.Stop(); form.Close(); }
    }
    internal static async Task Run(BrowserForm form)
    {
        using var server=new TcpListener(IPAddress.Loopback,0);
        try
        {
            await Task.Delay(500);
            await CheckTabInput(form);
            CheckSplitAndFolders(form);
            CheckLogos(form);
            CheckHeliumImport();
            var chrome=form.Controls.OfType<ChromeBar>().Single();
            using(var motion=new UiMotion(chrome))
            {
                motion.To(1); await Task.Delay(250);
                if(motion.Value!=1) throw new Exception("UI transition did not finish");
            }
            form.ToggleMaximize(); await Task.Delay(180);
            if(form.WindowState!=FormWindowState.Maximized || form.Padding!=Padding.Empty)
                throw new Exception("Maximize failed");
            var work=Screen.FromHandle(form.Handle).WorkingArea;
            if(Math.Abs(form.Width-work.Width)>20 || Math.Abs(form.Height-work.Height)>20)
                throw new Exception($"Maximize bounds failed: {form.Bounds}, work area {work}");
            form.ToggleMaximize(); await Task.Delay(180);
            if(form.WindowState!=FormWindowState.Normal || form.Padding!=Padding.Empty)
                throw new Exception("Restore failed");
            form.ToggleFullScreen(); await Task.Delay(100);
            if(chrome.Visible) throw new Exception("Full screen failed");
            form.ToggleFullScreen(); await Task.Delay(100);
            if(!chrome.Visible) throw new Exception("Full screen restore failed");
            using(var menu=BrowserMenu.Create(form.Appearance))
            {
                menu.Items.Add("Проверка");
                menu.Show(chrome,new Point(100,40)); await Task.Delay(220);
                if(!menu.Visible) throw new Exception("Menu animation failed");
                menu.Close();
            }
            var home=form.Current?.InternalView as HomePage ?? throw new Exception("Home page missing");
            var resources=typeof(LucideIcons).Assembly.GetManifestResourceNames().ToHashSet();
            if(LucideIcons.ResourceNames.Any(n=>!resources.Contains("Hype.Lucide."+n+".png")))
                throw new Exception("A bundled Lucide icon is missing");
            if(!Typography.Display(24).FontFamily.Name.StartsWith("Space Grotesk",StringComparison.Ordinal))
                throw new Exception("Bundled title font was not loaded");
            if(home.AutoScroll) throw new Exception("Unexpected horizontal scrolling");
            var homeSearch=home.Controls.OfType<SearchEntry>().Single();
            var homeBanner=home.Controls.OfType<HomeBanner>().Single();
            var island=home.Controls.OfType<HomeTools>().Single();
            if(island.Right>home.ViewportWidth-24 || island.Bottom>home.ClientSize.Height-20)
                throw new Exception("Home tools are outside the safe viewport");
            using(var before=new Bitmap(homeBanner.Width,homeBanner.Height))
            using(var after=new Bitmap(homeBanner.Width,homeBanner.Height))
            {
                homeBanner.DrawToBitmap(before,new Rectangle(Point.Empty,before.Size));
                var logo=homeBanner.LogoBounds;
                typeof(HomeBanner).GetMethod("OnMouseMove",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(homeBanner,[new MouseEventArgs(MouseButtons.None,0,logo.Left+logo.Width*3/4,logo.Top+logo.Height/2,0)]);
                await Task.Delay(230);
                homeBanner.DrawToBitmap(after,new Rectangle(Point.Empty,after.Size));
                int changed=0;
                for(int y=20;y<before.Height-20;y+=7)
                    for(int x=before.Width/3;x<before.Width/2;x+=7)
                        if(before.GetPixel(x,y)!=after.GetPixel(x,y)) changed++;
                if(changed<5) throw new Exception($"Banner logo did not respond to pointer: {homeBanner.PointerOffset}, pixels={changed}");
                typeof(HomeBanner).GetMethod("OnMouseLeave",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(homeBanner,[EventArgs.Empty]);
            }
            if(homeBanner.Height<120 || homeBanner.Width<homeSearch.Width || homeBanner.Bottom>=homeSearch.Top)
                throw new Exception("Home banner layout failed");
            var tiles=home.Controls.OfType<ShortcutAction>().ToArray();
            if(tiles.Length<4 || tiles.Any(t=>t.Height!=NtpMetrics.CardHeight || t.Width!=tiles[0].Width) ||
                tiles.Any(t=>t.Top<homeSearch.Bottom))
                throw new Exception("Quick access grid layout failed");
            using(var checker=new Bitmap(32,32))
            {
                for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                    checker.SetPixel(x,y,(x+y)%2==0?Color.Black:Color.White);
                using var blurred=BannerBlur.Create(checker);
                var sample=blurred.GetPixel(16,16);
                if(sample.R<80 || sample.R>175) throw new Exception("Banner blur failed");
            }
            homeSearch.FocusInput(); homeSearch.Input.Text="Проверка";
            if(!homeSearch.Input.Visible || homeSearch.Input.Text!="Проверка") throw new Exception("Home search input failed");
            homeSearch.Input.Clear();
            form.SetLightTheme(true); await Task.Delay(150);
            if(form.Appearance.Background.R<200) throw new Exception("Light theme failed");
            form.SetLightTheme(false); await Task.Delay(150);
            if(form.Appearance.Background.R>40) throw new Exception("Dark theme failed");
            form.NewTab("hype://settings");
            var settingsPage=form.Current?.InternalView as VerticalPage ?? throw new Exception("Settings page missing");
            form.SelectTab(form.Active);
            if(settingsPage.IsDisposed) throw new Exception("Selecting the active tab rebuilt the page");
            await Task.Delay(250);
            var sidebar=form.Controls.OfType<NavigationRail>().Single();
            var frame=form.Controls.OfType<BrowserContentFrame>().Single();
            if(!sidebar.Visible || chrome.Height!=54 || settingsPage.Parent==null) throw new Exception("Navigation rail failed");
            var originalSize=form.Size;
            form.Size=new Size(800,530); await Task.Delay(100);
            if(sidebar.Right!=chrome.Left || chrome.Bottom!=frame.Top || frame.Left!=sidebar.Right ||
                frame.Padding!=new Padding(1,1,0,0) ||
                frame.Region==null || frame.Region.IsVisible(1,1))
                throw new Exception($"Sidebar layout failed. Sidebar={sidebar.Bounds}, chrome={chrome.Bounds}, content={frame.Bounds}");
            form.NewTab("hype://bookmarks");
            var collection=form.Current?.InternalView as CollectionPage ?? throw new Exception("Bookmarks page missing");
            foreach(var button in collection.Controls.OfType<FlatAction>())
                if(!collection.ClientRectangle.Contains(button.Bounds)) throw new Exception("Collection button clipped");
            form.CloseTab(form.Active);
            form.Size=originalSize; await Task.Delay(100);
            form.ToggleFullScreen(); await Task.Delay(100);
            if(sidebar.Visible) throw new Exception("Sidebar visible in full screen");
            form.ToggleFullScreen(); await Task.Delay(100);
            if(!sidebar.Visible) throw new Exception("Sidebar did not return");
            form.Profile.PinnedSites.Add(new("Example","https://example.com/"));
            form.RefreshPinnedSites();
            var pinnedBar=form.Controls.OfType<PinnedSitesBar>().Single();
            if(pinnedBar.Visible) throw new Exception("Pinned sites bar should be collapsed");
            form.TogglePinnedSitesPanel();
            if(!pinnedBar.Visible) throw new Exception("Pinned sites bar did not open");
            form.RemovePinnedSite(form.Profile.PinnedSites[0]);
            if(pinnedBar.Visible) throw new Exception("Empty pinned sites bar visible");
            string fixture=Path.Combine(Profile.Folder,"test-extension");
            Directory.CreateDirectory(fixture);
            File.WriteAllText(Path.Combine(fixture,"manifest.json"),
                """{"manifest_version":3,"name":"Hype test","version":"1.0","action":{"default_popup":"popup.html"}}""");
            File.WriteAllText(Path.Combine(fixture,"popup.html"),"<!doctype html><title>Test</title>Test");
            var extension=await form.InstallExtensionAsync(fixture);
            var extensions=await form.ListExtensionsAsync();
            if(!extensions.Any(e=>e.Id==extension.Id && e.IsEnabled)) throw new Exception("Extension install failed");
            form.ToggleExtensionPin(extension.Id);
            if(!form.ToolbarExtensions.Any(e=>e.Id==extension.Id)) throw new Exception("Extension pin failed");
            await form.SetExtensionEnabledAsync(extension.Id,false);
            await form.ListExtensionsAsync();
            if(form.ToolbarExtensions.Count!=0) throw new Exception("Disabled extension visible");
            await form.RemoveExtensionAsync(extension.Id);
            bool removed=false;
            for(int i=0;i<30;i++)
            {
                if(!(await form.ListExtensionsAsync()).Any(e=>e.Id==extension.Id)) { removed=true; break; }
                await Task.Delay(100);
            }
            if(!removed) throw new Exception("Extension removal failed");
            string zip=Path.Combine(Profile.Folder,"fixture.zip"), crx=Path.Combine(Profile.Folder,"fixture.crx");
            System.IO.Compression.ZipFile.CreateFromDirectory(fixture,zip);
            using(var output=new BinaryWriter(File.Create(crx)))
            {
                output.Write(0x34327243); output.Write(3); output.Write(0);
                using var input=File.OpenRead(zip); input.CopyTo(output.BaseStream);
            }
            await form.InstallCrxAsync(crx);
            var crxExtension=form.Profile.Extensions.LastOrDefault(x=>x.Name=="Hype test");
            if(crxExtension==null) throw new Exception("CRX import failed");
            await form.RemoveExtensionAsync(crxExtension.Id);
            form.NewTab("hype://history");
            var pinnedTab=form.Current!;
            form.PinTab(form.Active);
            form.CloseTab(form.Tabs.IndexOf(pinnedTab));
            if(!form.CanReopenTab) throw new Exception("Closed tab missing");
            form.ReopenTab();
            if(form.Current is not { Pinned:true, Url:"hype://history" }) throw new Exception("Pinned tab restore failed");
            form.CloseTab(form.Active);
            using(var dialog=new LinkDialog(form,"Добавить в быстрый доступ",new("",""),true))
            {
                if(dialog.TryAccept()) throw new Exception("Empty shortcut accepted");
                dialog.NameInput!.Text="Example"; dialog.AddressInput!.Text="example.com";
                if(!dialog.TryAccept() || dialog.Result.Url!="https://example.com/") throw new Exception("Shortcut validation failed");
            }
            form.CloseTab(form.Active);
            form.FocusAddress();
            var address=form.Controls.OfType<ChromeBar>().Single().Controls.OfType<TextBox>().Single();
            await WaitUntil(()=>address.Focused);
            address.Text="Google";
            await WaitUntil(()=>Application.OpenForms.OfType<AddressPopup>().Any(p=>p.Visible));
            form.Focus(); await Task.Delay(100);
            form.NewTab("hype://bookmarks");
            if(!form.Current!.Internal) throw new Exception("Internal page failed");
            form.CloseTab(form.Active);
            server.Start();
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            _=Serve(server);
            form.NewTab("http://127.0.0.1:"+port+"/");
            var tab=form.Current!;
            for(int i=0;i<200 && (tab.Loading || tab.View?.CoreWebView2==null);i++) await Task.Delay(100);
            if(tab.View?.CoreWebView2==null || tab.Loading) throw new Exception(
                $"WebView2 navigation failed. URL={tab.Url}, loading={tab.Loading}, init={tab.Initialization?.Status}, source={tab.View?.CoreWebView2?.Source}");
            var body=await tab.View.CoreWebView2.ExecuteScriptAsync("document.body.innerText");
            if(!body.Contains("Test")) throw new Exception("Test page did not load: "+body);
            foreach(string tag in new[]{"a","img","video"})
            {
                int count=form.Tabs.Count;
                await tab.View.CoreWebView2.ExecuteScriptAsync(
                    $"(()=>{{const n=document.createElement('{tag}');n.{(tag=="a"?"href":"src")}='/second';document.body.append(n);n.dispatchEvent(new MouseEvent('auxclick',{{button:1,bubbles:true,composed:true,cancelable:true}}));}})()");
                await WaitUntil(()=>form.Tabs.Count==count+1);
                var opened=form.Tabs[^1];
                if(form.Current!=tab || !opened.Url.EndsWith("/second")) throw new Exception("Middle-click failed: "+tag);
                await WaitUntil(()=>!opened.Loading);
                form.CloseTab(form.Tabs.IndexOf(opened));
            }
            form.NewTab("http://127.0.0.1:"+port+"/second");
            var secondPane=form.Current!;
            await WaitUntil(()=>!secondPane.Loading && secondPane.ViewReady);
            form.SelectTab(form.Tabs.IndexOf(tab)); form.ShowBeside(secondPane);
            if(secondPane.View is not { Visible:true } pane || !tab.View.Visible ||
                tab.View.Bounds.Right>pane.Bounds.Left) throw new Exception("WebView split layout failed");
            form.ToggleSplitView(); form.CloseTab(form.Tabs.IndexOf(secondPane));
            var liveView=tab.View;
            await liveView.CoreWebView2.ExecuteScriptAsync("window.hypeTransferMarker = 42");
            using(var destination=new BrowserForm(form.Profile,null,empty:true))
            {
                destination.Show(form);
                if(!form.TransferTabTo(destination,tab) || destination.Current!=tab || tab.View!=liveView)
                    throw new Exception("Live tab transfer failed");
                await Task.Delay(200);
                var marker=await liveView.CoreWebView2.ExecuteScriptAsync("window.hypeTransferMarker");
                if(marker!="42") throw new Exception("Transferred page state was lost");
                await liveView.CoreWebView2.ExecuteScriptAsync("document.title = 'Moved tab'");
                await WaitUntil(()=>tab.Title=="Moved tab");
                if(!destination.TransferTabTo(form,tab) || form.Current!=tab) throw new Exception("Return transfer failed");
                destination.Close();
            }
            form.ToggleBookmark();
            if(!form.IsBookmarked) throw new Exception("Bookmark failed");
            form.ToggleBookmarksBar();
            if(!form.Profile.ShowBookmarksBar) throw new Exception("Bookmarks bar failed");
            form.ToggleBookmarksBar();
            form.Zoom(1);
            if(tab.Zoom<=1) throw new Exception("Zoom failed");
            form.OpenFind();
            var find=form.FindPanel;
            if(find.BoundCore==null) throw new Exception("Find did not open");
            find.Controls.OfType<TextBox>().Single().Text="Test";
            for(int i=0;i<50 && tab.View.CoreWebView2.Find.MatchCount<1;i++) await Task.Delay(100);
            if(tab.View.CoreWebView2.Find.MatchCount<1) throw new Exception("Find did not match");
            form.CloseFind();
            var original=tab.Url;
            await tab.View.CoreWebView2.ExecuteScriptAsync("location.href='/second'");
            await WaitUntil(()=>tab.Url.EndsWith("/second") && !tab.Loading);
            form.MoveHistory(-1);
            await WaitUntil(()=>tab.Url==original && !tab.Loading);
            form.MoveHistory(1);
            await WaitUntil(()=>tab.Url.EndsWith("/second") && !tab.Loading);
            form.MoveHistory(-1);
            await WaitUntil(()=>tab.Url==original && !tab.Loading);
            var downloadDone=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            tab.View.CoreWebView2.DownloadStarting += (_,e)=>{
                e.ResultFilePath=Path.Combine(Profile.Folder,"sample.txt");
                e.DownloadOperation.StateChanged += (_,_)=>{
                    if(e.DownloadOperation.State==CoreWebView2DownloadState.Completed) downloadDone.TrySetResult(true);
                };
            };
            await tab.View.CoreWebView2.ExecuteScriptAsync(
                "(()=>{const a=document.createElement('a');a.href='/sample.txt';document.body.appendChild(a);a.click();})()");
            if(await Task.WhenAny(downloadDone.Task,Task.Delay(10000))!=downloadDone.Task) throw new Exception("Download failed");
            if(!File.Exists(Path.Combine(Profile.Folder,"sample.txt"))) throw new Exception("Downloaded file missing");
            form.PinTab(form.Active);
            if(!tab.Pinned || form.Tabs[0]!=tab) throw new Exception("Pin failed");
            form.NewTab("hype://settings");
            form.Profile.Economy=true; form.ApplyMemory();
            form.Profile.Save();
            if(!Profile.Load().Economy) throw new Exception("Settings persistence failed");
            if(tab.View.CoreWebView2.MemoryUsageTargetLevel!=CoreWebView2MemoryUsageTargetLevel.Low)
                throw new Exception("Inactive memory target failed");
            form.SelectTab(form.Tabs.IndexOf(tab));
            if(tab.View.CoreWebView2.MemoryUsageTargetLevel!=CoreWebView2MemoryUsageTargetLevel.Normal)
                throw new Exception("Active memory target failed");
            var snapshot=form.Snapshot();
            form.Profile.Windows=[snapshot]; form.Profile.Save();
            if(Profile.Load().Windows.Count!=1) throw new Exception("Session persistence failed");
            var lazy=new SavedTab("https://example.com","Example",false,false,1);
            using(var restored=new BrowserForm(form.Profile,null,new SavedWindow(
                [new("hype://newtab","Новая вкладка",false,false,1),lazy],0)))
            {
                restored.Show(form); await Task.Delay(150);
                if(!restored.Tabs[1].Dormant || restored.Tabs[1].View!=null) throw new Exception("Lazy restore failed");
                restored.Close();
            }
            form.NewTab(original);
            var recycled=form.Current!;
            await WaitUntil(()=>recycled.View?.CoreWebView2!=null && !recycled.Loading);
            form.NavigateText("hype://newtab");
            if(recycled.View!=null || !recycled.Internal) throw new Exception("Internal page retained WebView");
            form.MoveHistory(-1);
            await WaitUntil(()=>recycled.View?.CoreWebView2!=null && !recycled.Loading);
            await recycled.View!.CoreWebView2.ExecuteScriptAsync("location.hash='section'");
            await WaitUntil(()=>recycled.Url.EndsWith("#section"));
            form.MoveHistory(-1);
            await WaitUntil(()=>recycled.Url==original && !recycled.Loading);
            form.CloseTab(form.Active);
            if(Program.UiExceptionCount!=0) throw new Exception("UI exceptions: "+Program.UiExceptionCount);
            Console.WriteLine("Hype smoke test passed");
        }
        catch(Exception ex) { Console.WriteLine("Hype smoke test failed: "+ex); Environment.ExitCode=1; }
        finally { server.Stop(); form.Close(); }
    }
    static async Task WaitUntil(Func<bool> condition)
    {
        for(int i=0;i<100;i++) { if(condition()) return; await Task.Delay(100); }
        throw new Exception("Navigation timed out");
    }
    static async Task Serve(TcpListener server)
    {
        try
        {
            while(true)
            {
                var client=await server.AcceptTcpClientAsync();
                _=Respond(client);
            }
        }
        catch(SocketException) { }
        catch(ObjectDisposedException) { }
    }
    static async Task Respond(TcpClient client)
    {
        using(client)
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var stream=client.GetStream();
            var buffer=new byte[8192]; int used=0;
            while(used<buffer.Length)
            {
                int n=await stream.ReadAsync(buffer.AsMemory(used),timeout.Token);
                if(n==0) return;
                used+=n;
                if(Encoding.ASCII.GetString(buffer,0,used).Contains("\r\n\r\n")) break;
            }
            string request=Encoding.ASCII.GetString(buffer,0,used);
            bool download=request.StartsWith("GET /sample.txt ",StringComparison.Ordinal);
            bool second=request.StartsWith("GET /second ",StringComparison.Ordinal);
            var body=Encoding.UTF8.GetBytes(download?"Hype download test":second?"<!doctype html><title>Second</title><h1>Second</h1>":"<!doctype html><title>Hype test</title><h1>Test</h1>");
            string headers=download?"Content-Type: text/plain\r\nContent-Disposition: attachment; filename=sample.txt\r\n":"Content-Type: text/html; charset=utf-8\r\n";
            var header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n"+headers+"Content-Length: "+body.Length+"\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(header,timeout.Token); await stream.WriteAsync(body,timeout.Token);
        }
        catch(IOException) { }
        catch(OperationCanceledException) { }
    }
}

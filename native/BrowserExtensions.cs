using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;

namespace Hype;

public sealed partial class BrowserForm
{
    static readonly SemaphoreSlim extensionGate=new(1,1);
    WebView2? extensionHost;
    Task<CoreWebView2Profile>? extensionProfile;
    readonly HashSet<string> enabledExtensions=[];
    bool extensionListLoaded;

    internal Task<CoreWebView2Profile> GetExtensionProfileAsync()
        => extensionProfile ??= InitializeExtensionProfile();

    async Task<CoreWebView2Profile> InitializeExtensionProfile()
    {
        try
        {
            extensionHost=new WebView2 { Visible=false, Bounds=new Rectangle(0,0,1,1) };
            content.Controls.Add(extensionHost);
            await extensionHost.EnsureCoreWebView2Async(await environment);
            return extensionHost.CoreWebView2.Profile;
        }
        catch { extensionProfile=null; throw; }
    }

    internal async Task<IReadOnlyList<CoreWebView2BrowserExtension>> ListExtensionsAsync()
    {
        var profile=await GetExtensionProfileAsync();
        var list=await profile.GetBrowserExtensionsAsync();
        enabledExtensions.Clear();
        foreach(var ext in list)
        {
            if(ext.IsEnabled) enabledExtensions.Add(ext.Id);
            if(!Profile.Extensions.Any(e=>e.Id==ext.Id))
                Profile.Extensions.Add(new(ext.Id,ext.Name,"",null,null));
        }
        extensionListLoaded=true;
        if(!IsDisposed && !Disposing) chrome.RefreshChrome();
        return list;
    }

    internal IReadOnlyList<ExtensionInfo> ToolbarExtensions =>
        Profile.PinnedExtensions.Select(id=>Profile.Extensions.FirstOrDefault(e=>e.Id==id))
            .Where(e=>e!=null && (!extensionListLoaded || enabledExtensions.Contains(e.Id))).Cast<ExtensionInfo>().ToList();

    internal async Task<ExtensionInfo> InstallExtensionAsync(string folder,string? sourceId=null,bool notify=true)
    {
        await extensionGate.WaitAsync();
        string? staged=null;
        try
        {
            var profile=await GetExtensionProfileAsync();
            var installed=await profile.GetBrowserExtensionsAsync();
            var previous=Profile.Extensions.FirstOrDefault(e=>sourceId!=null && e.SourceId==sourceId);
            if(previous!=null && installed.Any(e=>e.Id==previous.Id)) return previous;
            var prepared=await Task.Run(()=>ExtensionFiles.Stage(folder));
            staged=prepared.Folder;
            var added=await profile.AddBrowserExtensionAsync(staged);
            var info=new ExtensionInfo(added.Id,added.Name,staged,prepared.Popup,sourceId,prepared.Icon);
            Profile.Extensions.RemoveAll(e=>e.Id==info.Id);
            Profile.Extensions.Add(info);
            staged=null;
            if(notify) ExtensionPreferencesChanged(); else Profile.Save();
            return info;
        }
        finally
        {
            if(staged!=null) ExtensionFiles.RemoveOwned(staged);
            extensionGate.Release();
        }
    }

    internal async Task SetExtensionEnabledAsync(string id,bool enabled,bool notify=true)
    {
        await extensionGate.WaitAsync();
        try
        {
            var profile=await GetExtensionProfileAsync();
            var ext=(await profile.GetBrowserExtensionsAsync()).FirstOrDefault(e=>e.Id==id);
            if(ext!=null) await ext.EnableAsync(enabled);
            if(notify) ExtensionPreferencesChanged();
        }
        finally { extensionGate.Release(); }
    }

    internal async Task RemoveExtensionAsync(string id)
    {
        await extensionGate.WaitAsync();
        try
        {
            var profile=await GetExtensionProfileAsync();
            var ext=(await profile.GetBrowserExtensionsAsync()).FirstOrDefault(e=>e.Id==id);
            if(ext!=null) await ext.RemoveAsync();
            var info=Profile.Extensions.FirstOrDefault(e=>e.Id==id);
            Profile.Extensions.RemoveAll(e=>e.Id==id);
            Profile.PinnedExtensions.RemoveAll(s=>s==id);
            if(info!=null) await Task.Run(()=>ExtensionFiles.RemoveOwned(info.Folder));
            ExtensionPreferencesChanged();
        }
        finally { extensionGate.Release(); }
    }

    internal void ToggleExtensionPin(string id)
    {
        if(!Profile.PinnedExtensions.Remove(id)) Profile.PinnedExtensions.Add(id);
        ExtensionPreferencesChanged();
    }
    internal void ExtensionPreferencesChanged()
    {
        Profile.Save();
        if(!IsDisposed && !Disposing)
        {
            chrome.RefreshChrome();
            RefreshInternalPages("hype://extensions");
            _=RefreshExtensionListSafely();
        }
        appContext?.ExtensionPreferencesChanged(this);
    }
    internal void RefreshExtensionPreferences()
    {
        if(IsDisposed || Disposing) return;
        chrome.RefreshChrome(); RefreshInternalPages("hype://extensions");
        if(extensionProfile!=null || Profile.PinnedExtensions.Count>0) _=RefreshExtensionListSafely();
    }
    async Task RefreshExtensionListSafely()
    {
        try { await ListExtensionsAsync(); }
        catch(Exception ex) { Program.LogCrash("Extension list",ex); }
    }
    internal void OpenExtension(string id,Point screenLocation)
    {
        var info=Profile.Extensions.FirstOrDefault(e=>e.Id==id);
        if(info?.Popup is not { Length:>0 } popup)
        {
            NewTab("hype://extensions");
            return;
        }
        var window=new ExtensionPopup(info,environment,screenLocation);
        window.Show(this);
    }
    internal async void ShowExtensionsMenu(Control anchor,Rectangle button)
    {
        IReadOnlyList<CoreWebView2BrowserExtension> list;
        try { list=await ListExtensionsAsync(); }
        catch(Exception ex)
        {
            if(!IsDisposed && !Disposing) LinkDialog.Notify(this,"Расширения",ex.Message);
            return;
        }
        if(IsDisposed || Disposing || anchor.IsDisposed || !anchor.Visible) return;
        var menu=BrowserMenu.Create(Appearance);
        Point screen=anchor.PointToScreen(new Point(button.Right,button.Bottom+4));
        foreach(var ext in list)
        {
            string id=ext.Id;
            var item=new ToolStripMenuItem(ext.Name) { Enabled=ext.IsEnabled };
            item.DropDown.Renderer=new BrowserMenuRenderer(Appearance);
            item.DropDownItems.Add("Открыть",null,(_,_)=>BrowserMenu.AfterCurrentEvent(()=>{
                if(!IsDisposed && !Disposing) OpenExtension(id,screen);
            }));
            item.DropDownItems.Add(Profile.PinnedExtensions.Contains(id)?"Открепить от панели":"Закрепить на панели",
                null,(_,_)=>ToggleExtensionPin(id));
            menu.Items.Add(item);
        }
        if(list.Count>0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Управление расширениями",null,(_,_)=>ShowSectionIsland("extensions"));
        menu.Show(anchor,new Point(Math.Max(0,button.Right-200),button.Bottom+4));
    }
}

static class ExtensionFiles
{
    internal record Prepared(string Folder,string? Popup,string? Icon);
    static string Root => Path.Combine(Profile.Folder,"Extensions");
    internal static Prepared Stage(string source)
    {
        source=Path.GetFullPath(source);
        if(!File.Exists(Path.Combine(source,"manifest.json"))) throw new IOException("В папке отсутствует manifest.json.");
        string target=Path.Combine(Root,Guid.NewGuid().ToString("N"));
        if(target.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Выберите отдельную папку расширения.");
        Directory.CreateDirectory(target);
        try
        {
            CopyFolder(source,target);
            using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(target,"manifest.json")));
            var root=doc.RootElement;
            if(!root.TryGetProperty("manifest_version",out var version) || version.GetInt32() is not (2 or 3))
                throw new IOException("Поддерживаются расширения Chromium с manifest_version 2 или 3.");
            string? popup=null;
            foreach(string key in new[]{"action","browser_action","page_action"})
                if(root.TryGetProperty(key,out var action) && action.ValueKind==JsonValueKind.Object &&
                    action.TryGetProperty("default_popup",out var p) && p.ValueKind==JsonValueKind.String)
                { popup=p.GetString(); break; }
            if(string.IsNullOrWhiteSpace(popup) || popup.Contains("..") || popup.Contains(':') || popup.StartsWith('/')) popup=null;
            string? icon=null;
            if(root.TryGetProperty("icons",out var icons) && icons.ValueKind==JsonValueKind.Object)
                icon=icons.EnumerateObject().Where(p=>p.Value.ValueKind==JsonValueKind.String)
                    .OrderBy(p=>int.TryParse(p.Name,out int n)?Math.Abs(n-32):int.MaxValue)
                    .Select(p=>p.Value.GetString()).FirstOrDefault();
            if(icon!=null)
            {
                string candidate=Path.GetFullPath(Path.Combine(target,icon));
                if(!candidate.StartsWith(target+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || !File.Exists(candidate))
                    icon=null;
            }
            return new(target,popup,icon);
        }
        catch { RemoveOwned(target); throw; }
    }
    static void CopyFolder(string source,string target)
    {
        foreach(var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            if(entry.Name=="_metadata" || (entry.Attributes & FileAttributes.ReparsePoint)!=0) continue;
            string dest=Path.Combine(target,entry.Name);
            if(entry is DirectoryInfo)
            { Directory.CreateDirectory(dest); CopyFolder(entry.FullName,dest); }
            else File.Copy(entry.FullName,dest);
        }
    }
    internal static void RemoveOwned(string folder)
    {
        if(string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            string full=Path.GetFullPath(folder);
            if(string.Equals(Path.GetDirectoryName(full),Path.GetFullPath(Root),StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(Path.GetFileName(full),"N",out _) && Directory.Exists(full))
                Directory.Delete(full,true);
        }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
    }
}

sealed class ExtensionPopup : Form
{
    readonly ExtensionInfo info;
    readonly Task<CoreWebView2Environment> environment;
    readonly WebView2 view=new() { Dock=DockStyle.Fill, Visible=false };
    readonly Label status;
    public ExtensionPopup(ExtensionInfo info,Task<CoreWebView2Environment> environment,Point location)
    {
        this.info=info; this.environment=environment;
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; Size=new(380,480);
        BackColor=Color.FromArgb(23,23,23); StartPosition=FormStartPosition.Manual;
        var area=Screen.FromPoint(location).WorkingArea;
        Location=new(Math.Clamp(location.X-Width,area.Left,Math.Max(area.Left,area.Right-Width)),
            Math.Clamp(location.Y,area.Top,Math.Max(area.Top,area.Bottom-Height)));
        var title=new Label { Text=info.Name+"     ×", Dock=DockStyle.Top, Height=30,
            ForeColor=Color.Gainsboro, BackColor=Color.FromArgb(30,30,30), TextAlign=ContentAlignment.MiddleCenter, Cursor=Cursors.Hand };
        title.Click+=(_,_)=>Close();
        status=new Label { Text="Загрузка расширения…", Dock=DockStyle.Fill, ForeColor=Color.Gainsboro, TextAlign=ContentAlignment.MiddleCenter };
        Controls.Add(status); Controls.Add(view); Controls.Add(title);
        Shown+=async (_,_)=>await LoadPopup();
        Deactivate+=(_,_)=>Close();
    }
    async Task LoadPopup()
    {
        try
        {
            await view.EnsureCoreWebView2Async(await environment);
            if(IsDisposed || view.IsDisposed) return;
            view.CoreWebView2.NavigationCompleted+=(_,e)=>{
                if(IsDisposed) return;
                if(e.IsSuccess) { view.Visible=true; view.BringToFront(); }
                else status.Text="Не удалось открыть окно расширения.";
            };
            view.CoreWebView2.Navigate("chrome-extension://"+info.Id+"/"+info.Popup);
        }
        catch(Exception ex) { if(!IsDisposed) status.Text=ex.Message; }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    { if(keyData==Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref msg,keyData); }
}

using System.Text.Json;

namespace Hype;

public record Link(string Title, string Url, string Folder="");
public record Visit(string Title, string Url, DateTime Time);
public record Download(string Title, string Path, DateTime Time);
public record SavedTab(string Url,string Title,bool Pinned,bool Muted,double Zoom);
public record SavedWindow(List<SavedTab> Tabs,int Active);
public record ExtensionInfo(string Id,string Name,string Folder,string? Popup,string? SourceId,string? Icon=null);

public sealed class Profile
{
    public bool Economy { get; set; }
    public bool RestoreSession { get; set; } = true;
    public bool ShowBookmarksBar { get; set; }
    public bool LightTheme { get; set; }
    public string LogoStyle { get; set; } = BrandIcons.DefaultId;
    public bool AutoSuspendTabs { get; set; } = true;
    public bool SnowEnabled { get; set; }
    public string DownloadFolder { get; set; } = "";
    public bool AskDownloadFolder { get; set; }
    public List<string> BookmarkFolders { get; set; } = [];
    public string SearchEngine { get; set; } = "Google";
    public List<SavedWindow> Windows { get; set; } = [];
    public List<Link> Bookmarks { get; set; } = [];
    public List<Link> PinnedSites { get; set; } = [];
    public List<ExtensionInfo> Extensions { get; set; } = [];
    public List<string> PinnedExtensions { get; set; } = [];
    public List<Visit> History { get; set; } = [];
    public List<Download> Downloads { get; set; } = [];
    public List<Link> Shortcuts { get; set; } = [
        new("Google", "https://www.google.com"),
        new("YouTube", "https://www.youtube.com"),
        new("Википедия", "https://ru.wikipedia.org"),
        new("GitHub", "https://github.com")
    ];

    static readonly string SmokeFolder=Path.Combine(Path.GetTempPath(),"HypeSmoke-"+Guid.NewGuid().ToString("N"));
    public static string Folder => Program.Smoke ? SmokeFolder : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HypeBrowser");
    static string FilePath => Path.Combine(Folder, "profile-v3.json");
    public static Profile Load()
    {
        try { if(File.Exists(FilePath)) return JsonSerializer.Deserialize<Profile>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
        try
        {
            string previous=Path.Combine(Folder,"profile.json");
            if(File.Exists(previous))
            {
                var migrated=JsonSerializer.Deserialize<Profile>(File.ReadAllText(previous)) ?? new();
                migrated.Save(); return migrated;
            }
        }
        catch(IOException) { }
        catch(JsonException) { }
        var profile=new Profile();
        if(Program.Smoke) return profile;
        try
        {
            string oldFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"hype-browser","profile.json");
            using var doc=JsonDocument.Parse(File.ReadAllText(oldFile));
            var root=doc.RootElement;
            List<Link> ReadLinks(string key)
            {
                if(!root.TryGetProperty(key,out var list) || list.ValueKind!=JsonValueKind.Array) return [];
                return list.EnumerateArray().Where(v=>v.TryGetProperty("url",out _) && v.TryGetProperty("title",out _))
                    .Select(v=>new Link(v.GetProperty("title").GetString()??"",v.GetProperty("url").GetString()??"")).ToList();
            }
            if(root.TryGetProperty("bookmarks",out _)) profile.Bookmarks=ReadLinks("bookmarks");
            if(root.TryGetProperty("shortcuts",out _)) profile.Shortcuts=ReadLinks("shortcuts");
            if(root.TryGetProperty("history",out var history) && history.ValueKind==JsonValueKind.Array)
                foreach(var v in history.EnumerateArray())
                    if(v.TryGetProperty("url",out var url) && v.TryGetProperty("title",out var title))
                    {
                        var time=DateTime.Now;
                        if(v.TryGetProperty("time",out var stamp) && stamp.TryGetInt64(out long ms))
                            try { time=DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime; } catch(ArgumentOutOfRangeException) { }
                        profile.History.Add(new(title.GetString()??"",url.GetString()??"",time));
                    }
            profile.Save();
        }
        catch(IOException) { }
        catch(JsonException) { }
        catch(InvalidOperationException) { }
        return profile;
    }
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temporary=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temporary,JsonSerializer.Serialize(this));
                File.Move(temporary,FilePath,true);
            }
            finally { if(File.Exists(temporary)) File.Delete(temporary); }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public sealed class BrowserTab
{
    internal BrowserForm? Owner;
    public string Url = "hype://newtab";
    public string Title = "Новая вкладка";
    public readonly List<string> Entries = ["hype://newtab"];
    public int Position;
    public string? Expected;
    public bool Loading;
    public bool Pinned, Muted, Playing, Dormant;
    public DateTime LastActiveUtc=DateTime.UtcNow;
    public bool SuspendPending;
    public double Zoom=1;
    public bool? LowMemoryTarget;
    public ulong? NavigationId;
    public int NativeBackDepth, NativeForwardDepth;
    public Microsoft.Web.WebView2.WinForms.WebView2? View;
    public Control? InternalView;
    public long InternalLastUse;
    public bool ViewReady;
    public Task? Initialization;
    public Bitmap? Icon;
    public bool Internal => Url.StartsWith("hype://", StringComparison.OrdinalIgnoreCase);
    public void Push(string url)
    {
        if (Entries[Position] == url) return;
        Entries.RemoveRange(Position + 1, Entries.Count - Position - 1);
        Entries.Add(url);
        Position = Entries.Count - 1;
    }
}

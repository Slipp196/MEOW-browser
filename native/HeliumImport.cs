using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Hype;

internal record HeliumExtension(string Id,string Folder,bool Enabled,bool Pinned);
internal record HeliumImportPlan(List<Link> Sites,List<HeliumExtension> Extensions,
    bool? BookmarksBar,string? SearchEngine,List<string> Warnings);

// Reads only the session fields and extension folders needed for the import.
internal static class HeliumImport
{
    internal static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"imput","Helium","User Data");
    static bool ProfileName(string name) => name=="Default" ||
        (name.StartsWith("Profile ",StringComparison.Ordinal) && int.TryParse(name[8..],out _));
    internal static bool IsRoot(string root) => Directory.Exists(root) &&
        Directory.EnumerateDirectories(root).Any(p=>ProfileName(Path.GetFileName(p)));

    internal static HeliumImportPlan Read(string root)
    {
        if(!IsRoot(root)) throw new IOException("Выберите папку User Data браузера Helium.");
        var sites=new List<Link>();
        var extensions=new List<HeliumExtension>();
        var warnings=new List<string>();
        bool? bookmarks=null; string? search=null;
        foreach(string profile in Directory.EnumerateDirectories(root).Where(p=>ProfileName(Path.GetFileName(p))).OrderBy(p=>p,StringComparer.Ordinal))
        {
            string sessionDir=Path.Combine(profile,"Sessions");
            bool readSession=false;
            if(Directory.Exists(sessionDir))
            {
                foreach(string file in Directory.EnumerateFiles(sessionDir,"Session_*").OrderByDescending(p=>Path.GetFileName(p),StringComparer.Ordinal))
                {
                    try
                    {
                        var result=ReadSession(file);
                        if(result==null) continue;
                        foreach(var link in result)
                            if(!sites.Any(s=>s.Url==link.Url)) sites.Add(link);
                        readSession=true; break;
                    }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
            if(!readSession) warnings.Add("Не удалось прочитать сохранённые вкладки профиля "+Path.GetFileName(profile)+".");
            string extRoot=Path.Combine(profile,"Extensions");
            var (pinnedIds,states)=ReadExtensionPreferences(profile);
            if(Directory.Exists(extRoot))
            {
                foreach(string dir in Directory.EnumerateDirectories(extRoot))
                {
                    string id=Path.GetFileName(dir);
                    if(id.Length!=32 || id.Any(c=>c<'a' || c>'p') || extensions.Any(e=>e.Id==id)) continue;
                    string? version=Directory.EnumerateDirectories(dir)
                        .Where(p=>File.Exists(Path.Combine(p,"manifest.json")))
                        .OrderByDescending(p=>ParseVersion(Path.GetFileName(p))).FirstOrDefault();
                    if(version!=null) extensions.Add(new(id,version,!states.TryGetValue(id,out bool enabled) || enabled,pinnedIds.Contains(id)));
                }
            }
            if(bookmarks==null || search==null) ReadPreferences(profile,ref bookmarks,ref search);
        }
        return new(sites,extensions,bookmarks,search,warnings);
    }
    static Version ParseVersion(string name) => Version.TryParse(name.Split('_')[0],out var v)?v:new Version(0,0);
    static (HashSet<string> Pinned,Dictionary<string,bool> States) ReadExtensionPreferences(string profile)
    {
        var pinned=new HashSet<string>(StringComparer.Ordinal);
        var states=new Dictionary<string,bool>(StringComparer.Ordinal);
        foreach(string file in new[]{"Preferences","Secure Preferences"})
        {
            try
            {
                using var stream=new FileStream(Path.Combine(profile,file),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                if(stream.Length>16*1024*1024) continue;
                using var doc=JsonDocument.Parse(stream);
                if(!doc.RootElement.TryGetProperty("extensions",out var ext) || ext.ValueKind!=JsonValueKind.Object) continue;
                if(ext.TryGetProperty("pinned_extensions",out var pins) && pins.ValueKind==JsonValueKind.Array)
                    foreach(var pin in pins.EnumerateArray()) if(pin.ValueKind==JsonValueKind.String && pin.GetString() is string id) pinned.Add(id);
                if(ext.TryGetProperty("settings",out var settings) && settings.ValueKind==JsonValueKind.Object)
                    foreach(var entry in settings.EnumerateObject())
                        if(entry.Value.ValueKind==JsonValueKind.Object && entry.Value.TryGetProperty("state",out var state) &&
                            state.ValueKind==JsonValueKind.Number && state.TryGetInt32(out int value)) states[entry.Name]=value==1;
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            catch(JsonException) { }
        }
        return (pinned,states);
    }
    static void ReadPreferences(string profile,ref bool? bookmarks,ref string? search)
    {
        try
        {
            using var stream=new FileStream(Path.Combine(profile,"Preferences"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(stream.Length>16*1024*1024) return;
            using var doc=JsonDocument.Parse(stream);
            var root=doc.RootElement;
            if(bookmarks==null && root.TryGetProperty("bookmark_bar",out var bar) &&
                bar.TryGetProperty("show_on_all_tabs",out var show) && show.ValueKind is JsonValueKind.True or JsonValueKind.False)
                bookmarks=show.GetBoolean();
            if(search==null && root.TryGetProperty("default_search_provider_data",out var provider) &&
                provider.TryGetProperty("template_url_data",out var data) && data.TryGetProperty("keyword",out var keyword) &&
                keyword.ValueKind==JsonValueKind.String)
            {
                string k=keyword.GetString()?.ToLowerInvariant()??"";
                search=k.Contains("duckduckgo")?"DuckDuckGo":k.Contains("bing.")?"Bing":k.Contains("google.")?"Google":null;
            }
        }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
        catch(JsonException) { }
        catch(InvalidOperationException) { }
    }
    readonly record struct Command(byte Id,int Start,int Length);
    sealed class Tab
    {
        public int Window=-1, Index=int.MaxValue, Selected;
        public bool Pinned;
        public readonly SortedDictionary<int,Link> Entries=[];
    }
    static int Int(byte[] b,int p) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p,4));
    static IEnumerable<Command> Commands(byte[] b)
    {
        int p=8;
        while(p+3<=b.Length)
        {
            int size=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p,2));
            if(size<1 || p+2+size>b.Length) yield break;
            yield return new(b[p+2],p+3,size-1);
            p+=2+size;
        }
    }
    static List<Link>? ReadSession(string file)
    {
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(stream.Length<8 || stream.Length>64*1024*1024) return null;
        byte[] bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if(Int(bytes,0)!=0x53534E53 || Int(bytes,4)!=3) return null;
        var commands=Commands(bytes).ToArray();
        if(!commands.Any(c=>c.Id==255)) return null;
        var tabs=new Dictionary<int,Tab>();
        var windows=new HashSet<int>();
        Tab Get(int id) { if(!tabs.TryGetValue(id,out var t)) tabs[id]=t=new(); return t; }
        foreach(var c in commands)
        {
            int p=c.Start;
            if(c.Length<4) continue;
            int id=Int(bytes,p);
            if(c.Id==0 && c.Length>=8)
            { windows.Add(id); Get(Int(bytes,p+4)).Window=id; }
            else if(c.Id==2 && c.Length>=8) Get(id).Index=Int(bytes,p+4);
            else if(c.Id==7 && c.Length>=8) Get(id).Selected=Int(bytes,p+4);
            else if(c.Id==12 && c.Length>=5) Get(id).Pinned=bytes[p+4]!=0;
            else if(c.Id is 3 or 16) tabs.Remove(id);
            else if(c.Id is 4 or 17) windows.Remove(id);
        }
        foreach(var c in commands)
        {
            int p=c.Start;
            if(c.Length<8 || c.Id!=6) continue;
            int id=Int(bytes,p+4);
            if(!tabs.TryGetValue(id,out var tab) || !tab.Pinned || !windows.Contains(tab.Window)) continue;
            if(TryNavigation(bytes,p,c.Length,out int index,out var link)) tab.Entries[index]=link;
        }
        return tabs.Values.Where(t=>t.Pinned && windows.Contains(t.Window) && t.Entries.Count>0)
            .OrderBy(t=>t.Window).ThenBy(t=>t.Index)
            .Select(t=>t.Entries.TryGetValue(t.Selected,out var link)?link:t.Entries.Last().Value).ToList();
    }
    static bool TryNavigation(byte[] b,int start,int length,out int index,out Link link)
    {
        index=0; link=new("","");
        if(length<20) return false;
        int end=start+length;
        int payload=Int(b,start);
        if(payload<16 || payload>length-4) return false;
        index=Int(b,start+8);
        int n=Int(b,start+12), p=start+16;
        if(n<0 || n>end-p) return false;
        string url=Encoding.UTF8.GetString(b,p,n);
        p+=(n+3)&~3;
        if(p+4>end) return false;
        int chars=Int(b,p); p+=4;
        if(chars<0 || chars>(end-p)/2) return false;
        string title=Encoding.Unicode.GetString(b,p,chars*2);
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https")) return false;
        link=new(string.IsNullOrWhiteSpace(title)?uri.Host:title,uri.AbsoluteUri);
        return true;
    }
}

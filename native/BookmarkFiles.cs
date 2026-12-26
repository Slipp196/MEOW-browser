using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Hype;

public static class BookmarkFiles
{
    public static void Import(BrowserForm host)
    {
        using var dialog=new OpenFileDialog { Title="Импорт закладок", Filter="HTML закладки|*.html;*.htm|Все файлы|*.*" };
        if(dialog.ShowDialog(host)!=DialogResult.OK) return;
        try
        {
            var file=new FileInfo(dialog.FileName);
            if(file.Length>20*1024*1024) throw new IOException("Файл слишком большой.");
            string html=File.ReadAllText(file.FullName);
            var pattern=new Regex(@"<a\b[^>]*?\bhref\s*=\s*(?:""(?<url>[^""]*)""|'(?<url>[^']*)'|(?<url>[^\s>]+))[^>]*>(?<title>.*?)</a\s*>",
                RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromSeconds(3));
            var seen=new HashSet<string>(host.Profile.Bookmarks.Select(b=>b.Url),StringComparer.OrdinalIgnoreCase);
            int added=0;
            foreach(Match match in pattern.Matches(html))
            {
                string raw=WebUtility.HtmlDecode(match.Groups["url"].Value);
                if(!Uri.TryCreate(raw,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") || !seen.Add(uri.AbsoluteUri)) continue;
                string title=WebUtility.HtmlDecode(Regex.Replace(match.Groups["title"].Value,@"<[^>]*>","")).Trim();
                host.Profile.Bookmarks.Add(new(string.IsNullOrEmpty(title)?uri.Host:title,uri.AbsoluteUri)); added++;
                if(added>=50000) break;
            }
            host.BookmarksChanged();
            LinkDialog.Notify(host,"Импорт закладок",$"Добавлено закладок: {added}");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
        { LinkDialog.Notify(host,"Импорт закладок",ex.Message); }
    }
    public static void Export(BrowserForm host)
    {
        using var dialog=new SaveFileDialog { Title="Экспорт закладок", Filter="HTML закладки|*.html", FileName="hype-bookmarks.html" };
        if(dialog.ShowDialog(host)!=DialogResult.OK) return;
        try
        {
            var html=new StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n");
            foreach(var link in host.Profile.Bookmarks)
                html.Append("<DT><A HREF=\"").Append(WebUtility.HtmlEncode(link.Url)).Append("\">")
                    .Append(WebUtility.HtmlEncode(link.Title)).Append("</A>\n");
            html.Append("</DL><p>\n"); File.WriteAllText(dialog.FileName,html.ToString(),Encoding.UTF8);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { LinkDialog.Notify(host,"Экспорт закладок",ex.Message); }
    }
}

using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Hype;

public static class Typography
{
    static readonly Dictionary<(float,FontStyle),Font> fonts=[];
    static readonly PrivateFontCollection collection=new();
    static readonly FontFamily? display;
    static IntPtr fontMemory;
    [DllImport("gdi32.dll")]
    static extern IntPtr AddFontMemResourceEx(IntPtr data,uint size,IntPtr reserved,out uint count);
    static Typography()
    {
        // Register the title font for both GDI and GDI+.
        using var stream=typeof(Typography).Assembly.GetManifestResourceStream("MEOW.TitleFont.ttf");
        if(stream!=null)
        {
            using var buffer=new MemoryStream(); stream.CopyTo(buffer);
            byte[] bytes=buffer.ToArray();
            // GDI+ keeps a reference to this memory for the lifetime of the font collection.
            fontMemory=Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes,0,fontMemory,bytes.Length);
            AddFontMemResourceEx(fontMemory,(uint)bytes.Length,IntPtr.Zero,out _);
            collection.AddMemoryFont(fontMemory,bytes.Length);
        }
        display=collection.Families.FirstOrDefault(f=>f.Name.StartsWith("Space Grotesk",StringComparison.Ordinal));
    }
    public static Font Ui(float size,FontStyle style=FontStyle.Regular)
    {
        var key=(size,style);
        if(!fonts.TryGetValue(key,out var font))
        {
            fonts[key]=font=new Font(SystemFonts.MessageBoxFont?.FontFamily??FontFamily.GenericSansSerif,size,style);
        }
        return font;
    }
    static readonly Dictionary<float,Font> titles=[];
    public static Font Display(float size)
    {
        if(!titles.TryGetValue(size,out var font))
            titles[size]=font=display!=null?new Font(display,size,FontStyle.Regular):Ui(size,FontStyle.Bold);
        return font;
    }
}

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;

namespace Hype;

static class BrandIcons
{
    internal record Skin(string Id,string Name,string Tint);
    sealed record Config(string Default,Skin[] Skins);
    static Stream Resource(string name) => typeof(BrandIcons).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("Missing brand resource: "+name);
    static readonly Config config=LoadConfig();
    static readonly Dictionary<string,Bitmap> originals=[];
    static readonly Dictionary<(string,int,int),Bitmap> scaled=[];
    static Config LoadConfig()
    {
        using var stream=Resource("Hype.Brand.skins.json");
        return JsonSerializer.Deserialize<Config>(stream,new JsonSerializerOptions { PropertyNameCaseInsensitive=true })
            ?? throw new InvalidDataException("Invalid brand configuration.");
    }
    internal static string DefaultId => config.Default;
    internal static Skin[] Styles => config.Skins;
    internal static Skin Get(string? id)
    {
        // Map profiles created by earlier versions to the closest supplied skin.
        id=id switch { "graphite"=>"dark","violet"=>"purple","lavender"=>"glass","pearl" or "ocean" or "rose" or "mint"=>"dark",_=>id };
        return Styles.FirstOrDefault(s=>s.Id==id)??Styles.First(s=>s.Id==DefaultId);
    }
    internal static Icon MakeIcon(string id)
    {
        using var stream=Resource("Hype.Brand."+Get(id).Id+".ico");
        using var icon=new Icon(stream);
        return (Icon)icon.Clone();
    }
    internal static void Paint(Graphics g,Rectangle bounds,string? id)
    {
        if(bounds.Width<1 || bounds.Height<1) return;
        string key=Get(id).Id;
        if(!originals.TryGetValue(key,out var original))
        {
            using var stream=Resource("Hype.Brand."+key+".png");
            using var image=Image.FromStream(stream);
            originals[key]=original=new Bitmap(image);
        }
        var size=(key,bounds.Width,bounds.Height);
        if(!scaled.TryGetValue(size,out var bitmap))
        {
            if(scaled.Count>=32)
            {
                var oldest=scaled.Keys.First(); scaled[oldest].Dispose(); scaled.Remove(oldest);
            }
            bitmap=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb);
            using(var canvas=Graphics.FromImage(bitmap))
            using(var attributes=new ImageAttributes())
            {
                canvas.CompositingMode=CompositingMode.SourceCopy;
                canvas.CompositingQuality=CompositingQuality.HighQuality;
                canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
                canvas.PixelOffsetMode=PixelOffsetMode.HighQuality;
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                canvas.DrawImage(original,new Rectangle(0,0,bounds.Width,bounds.Height),
                    0,0,original.Width,original.Height,GraphicsUnit.Pixel,attributes);
            }
            scaled[size]=bitmap;
        }
        g.DrawImage(bitmap,bounds);
    }
}

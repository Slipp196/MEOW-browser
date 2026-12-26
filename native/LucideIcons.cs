using System.Drawing.Imaging;

namespace Hype;

static class LucideIcons
{
    static readonly Dictionary<string,string> names=new() {
        ["back"]="chevron-left", ["forward"]="chevron-right", ["reload"]="refresh-cw",
        ["close"]="x", ["stop"]="x", ["minimize"]="minus", ["maximize"]="square",
        ["restore"]="copy", ["plus"]="plus", ["folder"]="folder", ["extensions"]="puzzle",
        ["more"]="ellipsis", ["search"]="search", ["clock"]="clock", ["sun"]="sun",
        ["moon"]="moon", ["tabs"]="panels-top-left", ["grid"]="layout-grid",
        ["bookmark"]="bookmark", ["history"]="history", ["download"]="download",
        ["play"]="square-play", ["code"]="code", ["settings"]="settings",
        ["star"]="star", ["saved"]="star-filled", ["globe"]="globe", ["pin"]="pin",
        ["audio"]="volume-2", ["muted"]="volume-x"
    };
    static readonly Dictionary<string,Bitmap> sources=[];
    static readonly Dictionary<(string,int,int,int),Bitmap> colored=[];
    internal static IEnumerable<string> ResourceNames => names.Values.Distinct();

    internal static void Paint(Graphics g,string name,Rectangle bounds,Color color)
    {
        if(bounds.Width<1 || bounds.Height<1 || !names.TryGetValue(name,out var icon)) return;
        var key=(icon,bounds.Width,bounds.Height,color.ToArgb());
        if(!colored.TryGetValue(key,out var result))
        {
            if(!sources.TryGetValue(icon,out var source))
            {
                using var stream=typeof(LucideIcons).Assembly.GetManifestResourceStream("Hype.Lucide."+icon+".png")
                    ?? throw new InvalidOperationException("Missing Lucide icon: "+icon);
                using var image=Image.FromStream(stream);
                sources[icon]=source=new Bitmap(image);
            }
            if(colored.Count>=256)
            {
                var oldest=colored.Keys.First(); colored[oldest].Dispose(); colored.Remove(oldest);
            }
            result=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb);
            using var canvas=Graphics.FromImage(result);
            canvas.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            using var attributes=new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix(new float[][] {
                [0,0,0,0,0], [0,0,0,0,0], [0,0,0,0,0], [0,0,0,color.A/255f,0],
                [color.R/255f,color.G/255f,color.B/255f,0,1] }));
            canvas.DrawImage(source,new Rectangle(0,0,bounds.Width,bounds.Height),
                0,0,source.Width,source.Height,GraphicsUnit.Pixel,attributes);
            colored[key]=result;
        }
        g.DrawImageUnscaled(result,bounds.Location);
    }
}

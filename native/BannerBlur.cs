using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Hype;

static class BannerBlur
{
    // Blur a bounded-size copy once, rather than filtering on every repaint.
    internal static Bitmap Create(Image source)
    {
        float scale=Math.Min(1f,Math.Min(1600f/source.Width,1000f/source.Height));
        int w=Math.Max(1,(int)(source.Width*scale)), h=Math.Max(1,(int)(source.Height*scale));
        var bitmap=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(bitmap))
        {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(source,0,0,w,h);
        }
        var bounds=new Rectangle(0,0,w,h);
        var data=bitmap.LockBits(bounds,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try
        {
            int stride=data.Stride;
            if(stride<=0) return bitmap;
            byte[] a=new byte[stride*h], b=new byte[stride*h];
            Marshal.Copy(data.Scan0,a,0,a.Length);
            int radius=Math.Min(2,Math.Max(1,Math.Min(w,h)/100));
            for(int pass=0;pass<2;pass++)
            {
                Filter(a,b,w,h,stride,radius,true);
                Filter(b,a,w,h,stride,radius,false);
            }
            Marshal.Copy(a,0,data.Scan0,a.Length);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
    static void Filter(byte[] input,byte[] output,int w,int h,int stride,int radius,bool horizontal)
    {
        int lines=horizontal?h:w, length=horizontal?w:h, step=horizontal?4:stride, count=radius*2+1;
        for(int line=0;line<lines;line++)
        {
            int start=horizontal?line*stride:line*4;
            int blue=0,green=0,red=0;
            for(int n=-radius;n<=radius;n++)
            {
                int p=start+Math.Clamp(n,0,length-1)*step;
                blue+=input[p]; green+=input[p+1]; red+=input[p+2];
            }
            for(int n=0;n<length;n++)
            {
                int p=start+n*step;
                output[p]=(byte)(blue/count); output[p+1]=(byte)(green/count);
                output[p+2]=(byte)(red/count); output[p+3]=255;
                int remove=start+Math.Clamp(n-radius,0,length-1)*step;
                int add=start+Math.Clamp(n+radius+1,0,length-1)*step;
                blue+=input[add]-input[remove]; green+=input[add+1]-input[remove+1]; red+=input[add+2]-input[remove+2];
            }
        }
    }
}

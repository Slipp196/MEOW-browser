using System.Drawing.Drawing2D;

namespace Hype;

public sealed class Appearance
{
    static readonly Appearance palette=new();
    internal static bool LightMode { get; set; }
    static Color Tone(int dark,int light)
    {
        int rgb=LightMode?light:dark;
        return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    }
    public Color Background => Tone(0x101010,0xF5F5F5);
    public Color Chrome => Tone(0x0B0B0B,0xE9E9E9);
    public Color Surface => Tone(0x191919,0xEFEFEF);
    public Color Raised => Tone(0x242424,0xFFFFFF);
    public Color Line => Tone(0x303030,0xD2D2D2);
    public Color ContentEdge => Tone(0x282828,0xD9D9D9);
    public Color WindowBorderActive => Tone(0x3A3A3A,0xBDBDBD);
    public Color WindowBorderInactive => Tone(0x282828,0xD4D4D4);
    public Color Text => Tone(0xF7F7FC,0x171717);
    public Color Muted => Tone(0xA6A6A6,0x595959);
    public Color Accent => Tone(0xCDCDCD,0x454545);
    public Color NtpHeroStart => Tone(0x2B2B2B,0xE7E7E7);
    public Color NtpHeroMiddle => Tone(0x1D1D1D,0xF0F0F0);
    public Color NtpHeroEnd => Tone(0x141414,0xFAFAFA);
    public Color NtpCard => Tone(0x1D1D1D,0xFFFFFF);
    public Color NtpCardHover => Tone(0x292929,0xE8E8E8);
    public Color NtpCardBorder => Tone(0x303030,0xD2D2D2);

    internal Color TabFill(float selected,float hover)
    {
        float t=Math.Clamp(selected*.85f+hover*.35f,0,1);
        return Color.FromArgb((int)(Chrome.R+(Raised.R-Chrome.R)*t),
            (int)(Chrome.G+(Raised.G-Chrome.G)*t),(int)(Chrome.B+(Raised.B-Chrome.B)*t));
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color? border = null)
    {
        if (r.Width < 1 || r.Height < 1) return;
        using var path = Round(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (border.HasValue) { using var pen = new Pen(border.Value); g.DrawPath(pen, path); }
    }

    public static void PaintControl(Graphics g, Rectangle r, int radius, bool raised = false, bool hover = false)
        => PaintControl(g, r, radius, raised, hover ? 1f : 0f);

    public static void PaintControl(Graphics g, Rectangle r, int radius, bool raised, float hover)
    {
        var a=palette;
        var start=raised?a.Raised:a.Surface;
        float t=Math.Clamp(hover,0,1);
        int delta=LightMode?-12:12;
        var fill=Color.FromArgb((int)(start.R+delta*t),(int)(start.G+delta*t),(int)(start.B+delta*t));
        Box(g, r, radius, fill, raised ? a.Line : null);
    }

    public static Bitmap Monochrome(Image source)
    {
        var result = new Bitmap(32, 32);
        using var g = Graphics.FromImage(result);
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new float[][] {
            [.2126f, .2126f, .2126f, 0, 0], [.7152f, .7152f, .7152f, 0, 0],
            [.0722f, .0722f, .0722f, 0, 0], [0, 0, 0, 1, 0], [0, 0, 0, 0, 1]
        }));
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, new Rectangle(0, 0, 32, 32), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        return result;
    }

    public static void Glyph(Graphics g,string name,Rectangle bounds,Color color)
        => LucideIcons.Paint(g,name,bounds,color);

}

internal static class ShellMetrics
{
    internal const int TopBarHeight=54, ControlTop=11, ControlHeight=32;
    internal const int RailWidth=56, RailInset=8, RailItemHeight=36;
}

internal static class NtpMetrics
{
    internal const int Margin=32, HeroMaxWidth=2000, HeroMaxHeight=400, HeroRadius=18;
    internal const int ContentWidth=620, Columns=4, CardHeight=82, CardGap=10, CardRadius=12;
}

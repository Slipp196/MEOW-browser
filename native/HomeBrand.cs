using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;

namespace Hype;

// The hero uses the same embedded brand artwork as the window and tab icons.
sealed class HomeBanner : Control
{
    readonly BrowserForm host;
    readonly System.Windows.Forms.Timer motion=new() { Interval=16 };
    PointF offset, target;
    long lastTick;
    internal PointF PointerOffset => offset;
    internal Rectangle LogoBounds
    {
        get
        {
            int size=Math.Min((int)(Height*.75f),Math.Min(300,Width/3));
            if(size<16) return Rectangle.Empty;
            bool title=Width>=460;
            int titleWidth=title?Math.Min(340,Width/3):0, gap=title?32:0;
            return new((Width-size-gap-titleWidth)/2,(Height-size)/2,size,size);
        }
    }
    static readonly Bitmap? photo=LoadPhoto();
    Bitmap? backdrop;
    static Bitmap? LoadPhoto()
    {
        try
        {
            using var stream=typeof(HomeBanner).Assembly.GetManifestResourceStream("MEOW.HomeBanner.jpg");
            if(stream==null) return null;
            using var image=Image.FromStream(stream);
            return new Bitmap(image);
        }
        catch(IOException) { return null; }
        catch(ArgumentException) { return null; }
    }
    void EnsureBackdrop()
    {
        if(photo==null || Width<2 || Height<2 || backdrop?.Size==ClientSize) return;
        backdrop?.Dispose();
        backdrop=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
        using var canvas=Graphics.FromImage(backdrop);
        canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
        using var attributes=new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix(new float[][] {
            [.2126f,.2126f,.2126f,0,0], [.7152f,.7152f,.7152f,0,0],
            [.0722f,.0722f,.0722f,0,0], [0,0,0,1,0], [0,0,0,0,1] }));
        float scale=Math.Max(Width/(float)photo.Width,Height/(float)photo.Height);
        int w=(int)Math.Ceiling(photo.Width*scale), h=(int)Math.Ceiling(photo.Height*scale);
        canvas.DrawImage(photo,new Rectangle((Width-w)/2,(int)((Height-h)*.42f),w,h),
            0,0,photo.Width,photo.Height,GraphicsUnit.Pixel,attributes);
        using var shade=new LinearGradientBrush(ClientRectangle,Color.FromArgb(128,0,0,0),
            Color.FromArgb(170,0,0,0),12f);
        canvas.FillRectangle(shade,ClientRectangle);
    }
    public HomeBanner(BrowserForm host)
    {
        this.host=host;
        motion.Tick+=(_,_)=>AdvanceMotion();
        DoubleBuffered=true;
        SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var fill=new SolidBrush(host.Appearance.Background);
        e.Graphics.FillRectangle(fill,e.ClipRectangle);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<2 || Height<2) return;
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using var shape=Appearance.Round(new RectangleF(.5f,.5f,Width-1,Height-1),NtpMetrics.HeroRadius);
        var state=g.Save(); g.SetClip(shape);
        var a=host.Appearance;
        using(var fill=new LinearGradientBrush(ClientRectangle,a.NtpHeroStart,a.NtpHeroEnd,18f))
        {
            fill.InterpolationColors=new ColorBlend {
                Colors=[a.NtpHeroStart,a.NtpHeroMiddle,a.NtpHeroEnd],
                Positions=[0f,.52f,1f] };
            g.FillRectangle(fill,ClientRectangle);
        }
        EnsureBackdrop();
        if(backdrop!=null) g.DrawImageUnscaled(backdrop,Point.Empty);
        else using(var glowPath=new GraphicsPath())
        {
            glowPath.AddEllipse(-Width*.12f,-Height*1.8f,Width*1.18f,Height*3.4f);
            using var light=new PathGradientBrush(glowPath) {
                CenterColor=Color.FromArgb(13,255,255,255),
                SurroundColors=[Color.FromArgb(0,255,255,255)],
                CenterPoint=new PointF(Width*.43f,Height*.32f) };
            g.FillRectangle(light,ClientRectangle);
        }
        g.Restore(state);
        var logo=LogoBounds;
        int size=logo.Width;
        if(size<16) return;
        bool showTitle=Width>=460;
        int titleWidth=showTitle?Math.Min(340,Width/3):0;
        int gap=showTitle?32:0;
        int x=logo.Left;
        var logoState=g.Save();
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        float angle=Math.Clamp(offset.X/14f*2.2f,-2.2f,2.2f);
        float cx=logo.Left+size/2f, cy=logo.Top+size/2f;
        g.TranslateTransform(cx+offset.X,cy+offset.Y);
        g.RotateTransform(angle);
        g.TranslateTransform(-cx,-cy);
        BrandIcons.Paint(g,logo,host.Profile.LogoStyle);
        g.Restore(logoState);
        if(showTitle)
        {
            var font=Typography.Display(Math.Clamp(Height/8,20,46));
            int titleHeight=font.Height*2+2;
            int y=(Height-titleHeight)/2;
            var flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping;
            var heroText=backdrop!=null?Color.FromArgb(247,247,252):a.Text;
            TextRenderer.DrawText(g,"MEOW\nBROWSER",font,new Rectangle(x+size+gap,y,titleWidth,titleHeight),heroText,flags);
        }
        using var edge=new Pen(a.Line); g.DrawPath(edge,shape);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var logo=LogoBounds;
        if(logo.IsEmpty) return;
        float x=logo.Left+logo.Width/2f-e.X, y=logo.Top+logo.Height/2f-e.Y;
        float distance=MathF.Sqrt(x*x+y*y), radius=logo.Width*.95f;
        if(distance>=radius) { SetTarget(PointF.Empty); return; }
        if(distance<1) { x=1; y=0; distance=1; }
        float proximity=1-distance/radius;
        float strength=proximity*proximity*(3-2*proximity)*Math.Min(14,logo.Width*.055f);
        SetTarget(new PointF(x/distance*strength,y/distance*strength));
    }
    void SetTarget(PointF next)
    {
        if(target==next) return;
        target=next;
        if(!SystemInformation.IsMenuAnimationEnabled)
        { offset=target; motion.Stop(); InvalidateMotion(); return; }
        if(!motion.Enabled) { lastTick=Stopwatch.GetTimestamp(); motion.Start(); }
    }
    void InvalidateMotion()
    {
        var area=LogoBounds;
        if(!area.IsEmpty) { area.Inflate(18,18); Invalidate(area); }
    }
    void AdvanceMotion()
    {
        long now=Stopwatch.GetTimestamp();
        float dt=Math.Clamp((float)Stopwatch.GetElapsedTime(lastTick,now).TotalSeconds,0,.05f);
        lastTick=now;
        float t=1-MathF.Exp(-dt/.105f);
        offset=new(offset.X+(target.X-offset.X)*t,offset.Y+(target.Y-offset.Y)*t);
        if(Math.Abs(target.X-offset.X)<.12f && Math.Abs(target.Y-offset.Y)<.12f)
        { offset=target; motion.Stop(); }
        InvalidateMotion();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e); SetTarget(PointF.Empty);
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if(!Visible && motion!=null) { motion.Stop(); offset=target=PointF.Empty; }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) { motion.Dispose(); backdrop?.Dispose(); }
        base.Dispose(disposing);
    }
}

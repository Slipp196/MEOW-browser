using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace Hype;

// A shared timer repaints only the controls that are currently changing.
internal sealed class UiMotion : IDisposable
{
    static void Scaled(Graphics g,Rectangle bounds,float amount,Action paint)
    {
        if(amount<=0) { paint(); return; }
        GraphicsState state=g.Save();
        float x=bounds.X+bounds.Width/2f, y=bounds.Y+bounds.Height/2f;
        g.TranslateTransform(x,y);
        float scale=1+.08f*Math.Clamp(amount,0,1);
        g.ScaleTransform(scale,scale);
        g.TranslateTransform(-x,-y);
        paint();
        g.Restore(state);
    }
    internal static void PaintGlyph(Graphics g,string glyph,Rectangle bounds,Color color,float amount)
        => Scaled(g,bounds,amount,()=>Appearance.Glyph(g,glyph,bounds,color));
    internal static void PaintBrand(Graphics g,Rectangle bounds,string style,float amount)
        => Scaled(g,bounds,amount,()=>BrandIcons.Paint(g,bounds,style));
    internal static void PaintImage(Graphics g,Image image,Rectangle bounds,float amount)
        => Scaled(g,bounds,amount,()=>g.DrawImage(image,bounds));
    static readonly System.Windows.Forms.Timer clock=new() { Interval=16 };
    static readonly HashSet<UiMotion> running=[];
    readonly Control owner;
    float from,to;
    long start;
    bool disposed;
    public float Value { get; private set; }
    static UiMotion()
    {
        clock.Tick += (_,_)=>{
            foreach(var motion in running.ToArray()) motion.Tick();
            if(running.Count==0) clock.Stop();
        };
    }
    public UiMotion(Control owner,float initial=0) { this.owner=owner; Value=from=to=initial; }
    public void Restart()
    {
        if(disposed) return;
        running.Remove(this); Value=from=to=0;
        To(1);
    }
    public void To(float target)
    {
        if(disposed || to==target) return;
        from=Value; to=target; start=Stopwatch.GetTimestamp();
        if(!SystemInformation.IsMenuAnimationEnabled || !owner.IsHandleCreated)
        { Value=target; running.Remove(this); owner.Invalidate(); return; }
        running.Add(this); clock.Start();
    }
    void Tick()
    {
        if(owner.IsDisposed || owner.Disposing) { running.Remove(this); return; }
        float t=Math.Clamp((float)Stopwatch.GetElapsedTime(start).TotalMilliseconds/150,0,1);
        Value=t>=1?to:from+(to-from)*t*t*(3-2*t);
        owner.Invalidate();
        if(t>=1) running.Remove(this);
    }
    public void Dispose() { disposed=true; running.Remove(this); }
}

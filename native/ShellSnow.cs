using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace Hype;

public sealed partial class BrowserForm
{
    readonly System.Windows.Forms.Timer snowTimer=new() { Interval=50 };
    readonly Stopwatch snowClock=new();
    readonly SolidBrush[] snowBrushes=[new(Color.FromArgb(65,235,240,250)),
        new(Color.FromArgb(95,235,240,250)),new(Color.FromArgb(125,235,240,250))];
    double snowTime;
    bool snowInitialized, snowDisposed;

    void UpdateSnow()
    {
        if(snowTimer==null || snowDisposed || Profile==null || IsDisposed || Disposing) return;
        if(!snowInitialized) { snowTimer.Tick+=SnowTick; snowInitialized=true; }
        bool run=Profile.SnowEnabled && Visible && WindowState!=FormWindowState.Minimized;
        if(run && !snowTimer.Enabled) { snowClock.Restart(); snowTime=0; snowTimer.Start(); }
        if(!run && snowTimer.Enabled)
        {
            snowTimer.Stop(); snowClock.Stop();
            chrome?.Invalidate(); sidebar?.Invalidate();
            Current?.InternalView?.Invalidate();
        }
    }

    static int FlakeCount(Size size,int zone) => zone==0
        ? Math.Clamp((int)((long)size.Width*size.Height/26000),12,55) : zone==1?15:20;

    static RectangleF Flake(Size size,int zone,int i,double time)
    {
        if(size.Width<2 || size.Height<2) return RectangleF.Empty;
        double seed=(i+1)*2.3999632297+zone*1.71;
        double fraction=(i*.61803398875+zone*.173)%1;
        double speed=7+(i%5)*2.2;
        float x=(float)((fraction*size.Width+Math.Sin(time*.38+seed)*7+size.Width)%size.Width);
        float y=(float)(((i*.754877666+zone*.217)*size.Height+time*speed)%(size.Height+5))-3;
        float diameter=1.3f+(i%4)*.38f;
        return new(x,y,diameter,diameter);
    }

    void SnowTick(object? sender,EventArgs e)
    {
        double previous=snowTime; snowTime=snowClock.Elapsed.TotalSeconds;
        void Dirty(Control? control,int zone)
        {
            if(control==null || !control.Visible || !control.IsHandleCreated || control.Width<2 || control.Height<2) return;
            using var region=new Region(); region.MakeEmpty();
            for(int i=0;i<FlakeCount(control.ClientSize,zone);i++)
                for(int frame=0;frame<2;frame++)
                {
                    double t=frame==0?previous:snowTime;
                    var r=Rectangle.Ceiling(Flake(control.ClientSize,zone,i,t)); r.Inflate(2,2); region.Union(r);
                }
            control.Invalidate(region);
        }
        Dirty(chrome,1); Dirty(sidebar,2);
        if(sectionIsland==null && Current?.InternalView is HomePage home) Dirty(home,0);
    }

    internal void PaintSnow(Graphics graphics,Size size,int zone)
    {
        if(!Profile.SnowEnabled || !snowTimer.Enabled || size.Width<2 || size.Height<2) return;
        var state=graphics.Save(); graphics.SmoothingMode=SmoothingMode.AntiAlias;
        for(int i=0;i<FlakeCount(size,zone);i++)
            graphics.FillEllipse(snowBrushes[i%3],Flake(size,zone,i,snowTime));
        graphics.Restore(state);
    }

    void DisposeSnow()
    {
        snowDisposed=true; snowTimer.Stop(); snowTimer.Tick-=SnowTick; snowTimer.Dispose();
        foreach(var brush in snowBrushes) brush.Dispose();
    }

    Size shapedSize;
    bool shaping, shapedMax;
    void UpdateWindowShape()
    {
        if(shaping || !IsHandleCreated || IsDisposed || Width<30 || Height<30) return;
        bool round=!fullScreen && WindowState!=FormWindowState.Minimized;
        bool max=WindowState==FormWindowState.Maximized;
        if(round && shapedSize==Size && shapedMax==max && Region!=null || !round && Region==null) return;
        shaping=true;
        try
        {
            var old=Region;
            if(round)
            {
                using var path=new GraphicsPath();
                if(max)
                {
                    const int radius=20;
                    path.AddArc(0,0,radius*2,radius*2,180,90);
                    path.AddLine(radius,0,Width,0); path.AddLine(Width,0,Width,Height);
                    path.AddLine(Width,Height,0,Height); path.CloseFigure();
                }
                else
                {
                    using var rounded=Appearance.Round(new RectangleF(0,0,Width,Height),12);
                    path.AddPath(rounded,false);
                }
                Region=new Region(path); shapedSize=Size; shapedMax=max;
            }
            else Region=null;
            old?.Dispose();
        }
        finally { shaping=false; }
    }
}

namespace Hype;

public sealed partial class BrowserForm
{
    BrowserTab? splitLeft,splitRight;
    readonly HashSet<Control> splitControls=[];
    bool SplitActive => !fullScreen && splitLeft!=null && splitRight!=null &&
        Tabs.Contains(splitLeft) && Tabs.Contains(splitRight) && (Current==splitLeft || Current==splitRight);
    internal void ShowBeside(BrowserTab other)
    {
        if(Current is not { } current || !Tabs.Contains(other) || current==other) return;
        splitLeft=current; splitRight=other;
        ShowCurrent();
    }
    internal void ToggleSplitView()
    {
        if(SplitActive) { splitLeft=splitRight=null; ShowCurrent(); return; }
        if(Current is not { } current) return;
        var other=Tabs.FirstOrDefault(t=>t!=current);
        if(other==null) { NewTab(); other=Current; }
        if(other==null) return;
        splitLeft=current; splitRight=other;
        SelectTab(Tabs.IndexOf(current));
        ShowCurrent();
    }
    void PrepareSplit()
    {
        if(!SplitActive)
        {
            if(!fullScreen && (splitLeft!=null || splitRight!=null)) splitLeft=splitRight=null;
            return;
        }
        if(splitRight is { Dormant:true } sleeping) Navigate(sleeping,sleeping.Url,false);
        if(splitLeft is { Dormant:true } first) Navigate(first,first.Url,false);
    }
    void LayoutSplit()
    {
        var needed=new HashSet<Control>();
        if(SplitActive)
        {
            var area=content.ClientRectangle;
            area.X+=content.Padding.Left; area.Y+=content.Padding.Top;
            area.Width-=content.Padding.Horizontal; area.Height-=content.Padding.Vertical;
            int leftWidth=Math.Max(1,(area.Width-3)/2);
            var left=new Rectangle(area.X,area.Y,leftWidth,Math.Max(1,area.Height));
            var right=new Rectangle(area.X+leftWidth+3,area.Y,Math.Max(1,area.Width-leftWidth-3),Math.Max(1,area.Height));
            void Place(BrowserTab tab,Rectangle bounds)
            {
                Control? control=tab.Internal?tab.InternalView:tab.View;
                if(control==null || control.IsDisposed) return;
                needed.Add(control);
                if(control.Dock!=DockStyle.None) control.Dock=DockStyle.None;
                control.Bounds=bounds;
            }
            Place(splitLeft!,left); Place(splitRight!,right);
        }
        foreach(var control in splitControls)
            if(!needed.Contains(control) && !control.IsDisposed) control.Dock=DockStyle.Fill;
        splitControls.Clear(); splitControls.UnionWith(needed);
    }
}

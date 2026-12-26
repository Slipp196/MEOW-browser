namespace Hype;

sealed class TabStripMotion : IDisposable
{
    internal readonly record struct Frame(Rectangle Bounds,float Selected);
    readonly UiMotion motion;
    readonly UiMotion closing;
    readonly Func<BrowserTab,bool> exists;
    readonly List<(Rectangle Bounds,string Title,bool Pinned,float Selected)> ghosts=[];
    Dictionary<BrowserTab,Frame> from=[], target=[];
    public TabStripMotion(Control owner,Func<BrowserTab,bool> exists)
    { motion=new(owner,1); closing=new(owner,1); this.exists=exists; }
    public void Update(IEnumerable<(BrowserTab Tab,Rectangle Bounds,bool Selected)> layout)
    {
        var next=layout.ToDictionary(x=>x.Tab,x=>new Frame(x.Bounds,x.Selected?1:0));
        if(next.Count==target.Count && next.All(x=>target.TryGetValue(x.Key,out var f) && f==x.Value)) return;
        var previous=target.Keys.ToDictionary(t=>t,t=>Get(t));
        var removed=target.Keys.Where(t=>!next.ContainsKey(t) && !exists(t)).ToArray();
        if(removed.Length>0)
        {
            ghosts.Clear();
            foreach(var tab in removed.Take(8))
            {
                var frame=previous[tab];
                ghosts.Add((frame.Bounds,tab.Title,tab.Pinned,frame.Selected));
            }
            closing.Restart();
        }
        from=new();
        foreach(var (tab,frame) in next)
        {
            if(previous.TryGetValue(tab,out var old)) from[tab]=old;
            else
            {
                var r=frame.Bounds;
                r.Offset(0,4);
                from[tab]=new(r,0);
            }
        }
        target=next;
        if(next.Count>0) motion.Restart();
    }
    public void PaintClosing(Graphics g,Appearance a,Font font)
    {
        float remaining=1-closing.Value;
        if(remaining<=0) { ghosts.Clear(); return; }
        foreach(var ghost in ghosts)
        {
            var r=ghost.Bounds;
            r.Offset(0,(int)(-4*(1-remaining)));
            int shade=(int)(18+(12+21*ghost.Selected)*remaining);
            Appearance.Box(g,r,7,Color.FromArgb(shade,shade,shade));
            int ink=(int)(90+71*remaining);
            var color=Color.FromArgb(ink,ink,ink);
            Appearance.Glyph(g,ghost.Pinned?"pin":"globe",new Rectangle(r.X+10,r.Y+9,16,16),color);
            if(!ghost.Pinned)
                TextRenderer.DrawText(g,ghost.Title,font,new Rectangle(r.X+32,r.Y,Math.Max(1,r.Width-56),r.Height),color,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }
    }
    public Frame Get(BrowserTab tab)
    {
        if(!target.TryGetValue(tab,out var end)) return default;
        if(!from.TryGetValue(tab,out var start)) return end;
        float t=motion.Value;
        int L(int a,int b) => (int)Math.Round(a+(b-a)*t);
        return new(new Rectangle(L(start.Bounds.X,end.Bounds.X),L(start.Bounds.Y,end.Bounds.Y),
            L(start.Bounds.Width,end.Bounds.Width),L(start.Bounds.Height,end.Bounds.Height)),
            start.Selected+(end.Selected-start.Selected)*t);
    }
    public void Dispose() { motion.Dispose(); closing.Dispose(); ghosts.Clear(); }
}

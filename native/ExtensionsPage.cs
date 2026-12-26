using System.Drawing.Drawing2D;
using Microsoft.Web.WebView2.Core;

namespace Hype;

sealed class ExtensionRow : Panel
{
    readonly BrowserForm host;
    readonly Label title,status;
    readonly FlatAction pin,toggle,remove;
    internal ExtensionRow(BrowserForm host,CoreWebView2BrowserExtension ext) 
    {
        this.host=host; DoubleBuffered=true; BackColor=host.Appearance.Surface;
        title=new Label { Text=ext.Name, ForeColor=host.Appearance.Text, BackColor=BackColor, TextAlign=ContentAlignment.MiddleLeft };
        status=new Label { Text=ext.IsEnabled?"Включено":"Выключено", ForeColor=host.Appearance.Muted, BackColor=BackColor };
        pin=new(host,host.Profile.PinnedExtensions.Contains(ext.Id)?"Открепить":"Закрепить");
        toggle=new(host,ext.IsEnabled?"Выключить":"Включить");
        remove=new(host,"Удалить");
        pin.Click+=(_,_)=>host.ToggleExtensionPin(ext.Id);
        toggle.Click+=async (_,_)=>await Run(()=>host.SetExtensionEnabledAsync(ext.Id,!ext.IsEnabled));
        remove.Click+=async (_,_)=>{
            if(LinkDialog.Confirm(host,"Удалить расширение?","Расширение будет удалено из MEOW."))
                await Run(()=>host.RemoveExtensionAsync(ext.Id));
        };
        Controls.AddRange([title,status,pin,toggle,remove]);
    }
    async Task Run(Func<Task> operation)
    {
        try { await operation(); }
        catch(Exception ex) { if(!host.IsDisposed) LinkDialog.Notify(host,"Расширения",ex.Message); }
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if(title==null) return;
        title.Bounds=new(14,6,Math.Max(30,Width-302),25);
        status.Bounds=new(14,31,Math.Max(30,Width-302),20);
        pin.Bounds=new(Width-282,12,92,32);
        toggle.Bounds=new(Width-186,12,92,32);
        remove.Bounds=new(Width-90,12,76,32);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Appearance.Box(e.Graphics,ClientRectangle,9,host.Appearance.Surface,host.Appearance.Line);
    }
}

sealed class ExtensionsPage : VerticalPage
{
    readonly BrowserForm host;
    readonly Label heading,description,state;
    readonly FlatAction install,crx,store;
    readonly List<ExtensionRow> rows=[];
    bool loading;
    public ExtensionsPage(BrowserForm host) : base(host)
    {
        this.host=host;
        Label LabelFor(string text,float size,Color color) => new()
        {
            Text=text, Font=Typography.Ui(size), ForeColor=color, BackColor=host.Appearance.Background,
            TextAlign=ContentAlignment.MiddleLeft
        };
        heading=LabelFor("Расширения",26,host.Appearance.Text);
        description=LabelFor("Расширения Chromium для MEOW",11,host.Appearance.Muted);
        state=LabelFor("Загрузка…",11,host.Appearance.Muted);
        install=new(host,"Добавить папку расширения");
        crx=new(host,"Добавить .crx");
        store=new(host,"Chrome Web Store");
        install.Click+=async (_,_)=>await Install();
        crx.Click+=async (_,_)=>await InstallCrx();
        store.Click+=(_,_)=>host.NewTab("https://chromewebstore.google.com/");
        Controls.AddRange([heading,description,state,install,crx,store]);
        foreach(Control c in Controls) Track(c);
        ArrangeRequested=LayoutPage;
        HandleCreated+=(_,_)=>BeginInvoke(new Action(async ()=>await LoadList()));
        ArrangePage();
    }
    async Task Install()
    {
        using var picker=new FolderBrowserDialog { Description="Выберите папку Chrome-расширения с manifest.json", UseDescriptionForTitle=true };
        if(picker.ShowDialog(host)!=DialogResult.OK) return;
        try { await host.InstallExtensionAsync(picker.SelectedPath); }
        catch(Exception ex) { if(!host.IsDisposed) LinkDialog.Notify(host,"Добавление расширения",ex.Message); }
    }
    async Task InstallCrx()
    {
        using var picker=new OpenFileDialog { Filter="Расширения Chrome (*.crx)|*.crx", CheckFileExists=true };
        if(picker.ShowDialog(host)!=DialogResult.OK) return;
        try { await host.InstallCrxAsync(picker.FileName); }
        catch(Exception ex) { if(!host.IsDisposed) LinkDialog.Notify(host,"Добавление расширения",ex.Message); }
    }
    async Task LoadList()
    {
        if(loading || IsDisposed || Disposing) return;
        loading=true;
        try
        {
            var list=await host.ListExtensionsAsync();
            if(IsDisposed || Disposing) return;
            foreach(var ext in list)
            {
                var row=new ExtensionRow(host,ext);
                rows.Add(row); Controls.Add(row); Track(row);
            }
            state.Text=list.Count==0?"Расширений пока нет. Добавьте распакованное расширение.":"Установленные расширения";
        }
        catch(Exception ex) { if(!IsDisposed) state.Text="Не удалось загрузить список. "+ex.Message; }
        finally { loading=false; if(!IsDisposed) ArrangePage(); }
    }
    void LayoutPage()
    {
        if(heading==null) return;
        int w=Math.Min(760,Math.Max(1,ViewportWidth-48)), x=(ViewportWidth-w)/2, y=28-ScrollOffset;
        heading.Bounds=new(x,y,w,44);
        description.Bounds=new(x,y+46,w,26);
        int bw=Math.Min(210,Math.Max(1,(w-16)/3));
        install.Bounds=new(x,y+84,bw,36); crx.Bounds=new(x+bw+8,y+84,bw,36);
        store.Bounds=new(x+2*(bw+8),y+84,bw,36);
        state.Bounds=new(x,y+134,w,32);
        for(int i=0;i<rows.Count;i++) rows[i].Bounds=new(x,y+174+i*64,w,56);
        SetContentHeight(220+rows.Count*64);
    }
}

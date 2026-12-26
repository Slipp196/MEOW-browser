using System.Drawing.Drawing2D;

namespace Hype;

sealed class DialogField : Panel
{
    readonly Appearance appearance;
    public TextBox Input { get; }
    public DialogField(Appearance appearance,string placeholder)
    {
        this.appearance=appearance;
        BackColor=appearance.Surface; DoubleBuffered=true;
        Input=new TextBox
        {
            BorderStyle=BorderStyle.None, BackColor=appearance.Raised,
            ForeColor=appearance.Text, Font=Typography.Ui(11), PlaceholderText=placeholder,
            TabIndex=0
        };
        Controls.Add(Input);
        Input.GotFocus+=(_,_)=>Invalidate();
        Input.LostFocus+=(_,_)=>Invalidate();
        SetStyle(ControlStyles.ResizeRedraw,true);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if(Input!=null) Input.Bounds=new Rectangle(13,Math.Max(0,(Height-23)/2),Math.Max(1,Width-26),23);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        Appearance.Box(e.Graphics,ClientRectangle,8,appearance.Raised,
            Input.Focused?Color.FromArgb(117,117,117):appearance.Line);
    }
}

sealed class DialogButton : FlatAction
{
    readonly bool primary;
    public DialogButton(BrowserForm host,string text,bool primary=false) : base(host,text)
    { this.primary=primary; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        var a=host.Appearance;
        int shade=primary?(int)(224-20*HoverAmount):(int)(39+10*HoverAmount);
        Appearance.Box(g,ClientRectangle,8,Color.FromArgb(shade,shade,shade),Focused?a.Accent:primary?null:a.Line);
        TextRenderer.DrawText(g,Text,Font,ClientRectangle,primary?Color.FromArgb(18,18,18):a.Text,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
    }
}

public sealed class LinkDialog : Form
{
    readonly TextBox? name,url;
    readonly Label? error;
    string validatedUrl="";
    public Link Result => new(name?.Text.Trim()??"",validatedUrl);
    internal TextBox? NameInput => name;
    internal TextBox? AddressInput => url;

    LinkDialog(BrowserForm host,string title,string description,bool confirm,bool info=false)
    {
        var a=host.Appearance;
        FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false; MinimizeBox=false; MaximizeBox=false;
        int descriptionHeight=confirm?Math.Clamp(TextRenderer.MeasureText(description,Typography.Ui(10),
            new Size(420,600),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+12,76,360):0;
        Size=new Size(470,confirm?129+descriptionHeight:310); BackColor=a.Surface; DoubleBuffered=true;
        using(var path=Appearance.Round(new RectangleF(0,0,Width,Height),14)) Region=new Region(path);
        Font=Typography.Ui(10);
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
        Label LabelAt(string text,Rectangle bounds,Font font,Color color) => new()
        {
            Text=text, Bounds=bounds, Font=font, ForeColor=color, BackColor=a.Surface,
            TextAlign=ContentAlignment.MiddleLeft
        };
        Controls.Add(LabelAt(title,new(24,18,390,38),Typography.Ui(18),a.Text));
        var close=new DialogButton(host,"×") { Bounds=new(424,19,28,28), TabStop=false, Font=Typography.Ui(13) };
        close.Click+=(_,_)=>DialogResult=DialogResult.Cancel;
        Controls.Add(close);
        if(confirm)
        {
            Controls.Add(LabelAt(description,new(24,60,420,descriptionHeight),Typography.Ui(10),a.Muted));
        }
        else
        {
            Controls.Add(LabelAt("Название",new(24,66,420,22),Typography.Ui(10),a.Muted));
            var nameField=new DialogField(a,"Например, YouTube") { Bounds=new(24,92,422,40), TabIndex=0 };
            name=nameField.Input;
            Controls.Add(nameField);
            Controls.Add(LabelAt("Адрес сайта",new(24,142,420,22),Typography.Ui(10),a.Muted));
            var urlField=new DialogField(a,"https://example.com") { Bounds=new(24,168,422,40), TabIndex=1 };
            url=urlField.Input;
            Controls.Add(urlField);
            error=LabelAt("",new(24,212,422,26),Typography.Ui(9),a.Text);
            Controls.Add(error);
        }
        int y=Height-53;
        var cancel=new DialogButton(host,"Отмена") { Bounds=new(244,y,96,36), TabIndex=2 };
        var save=new DialogButton(host,info?"Понятно":confirm?"Очистить":"Сохранить",true)
            { Bounds=new(348,y,98,36), TabIndex=3 };
        cancel.Click+=(_,_)=>DialogResult=DialogResult.Cancel;
        save.Click+=(_,_)=>{ if(confirm || TryAccept()) DialogResult=DialogResult.OK; };
        if(!info) Controls.Add(cancel);
        Controls.Add(save);
        if(!confirm) Shown+=(_,_)=>name?.Focus();
    }
    public LinkDialog(BrowserForm host,string title,Link link,bool shortcut=false) : this(host,title,"",false)
    {
        name!.Text=link.Title; url!.Text=link.Url;
        if(!shortcut && name.Text.Length>0) Shown+=(_,_)=>name.SelectAll();
    }
    internal bool TryAccept()
    {
        if(name==null || url==null || error==null) return false;
        if(string.IsNullOrWhiteSpace(name.Text))
        { error.Text="Введите название."; name.Focus(); return false; }
        string value=url.Text.Trim();
        if(!value.Contains("://",StringComparison.Ordinal)) value="https://"+value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri) ||
            (uri.Scheme!="http" && uri.Scheme!="https") || string.IsNullOrWhiteSpace(uri.Host) ||
            value.Any(char.IsWhiteSpace) || (!uri.Host.Contains('.') && uri.Host!="localhost" && !uri.Host.Contains(':')))
        { error.Text="Введите полный адрес сайта, например https://example.com"; url.Focus(); return false; }
        validatedUrl=uri.AbsoluteUri; error.Text=""; return true;
    }
    public static bool Confirm(BrowserForm host,string title,string description)
    { using var dialog=new LinkDialog(host,title,description,true); return dialog.ShowDialog(host)==DialogResult.OK; }
    public static void Notify(BrowserForm host,string title,string description)
    { using var dialog=new LinkDialog(host,title,description,true,true); dialog.ShowDialog(host); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var pen=new Pen(Color.FromArgb(65,65,65));
        using var path=Appearance.Round(new RectangleF(.5f,.5f,Width-1,Height-1),14);
        e.Graphics.DrawPath(pen,path);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(keyData==Keys.Escape) { DialogResult=DialogResult.Cancel; return true; }
        if(keyData==Keys.Enter && (name?.Focused==true || url?.Focused==true))
        { if(TryAccept()) DialogResult=DialogResult.OK; return true; }
        return base.ProcessCmdKey(ref msg,keyData);
    }
}

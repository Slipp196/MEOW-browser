namespace Hype;

sealed class TextPrompt : Form
{
    readonly DialogField field;
    public string Value => this.field.Input.Text.Trim();
    public TextPrompt(BrowserForm host,string title,string initial="")
    {
        Text=title; FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false; MinimizeBox=false; MaximizeBox=false;
        ClientSize=new(410,142); BackColor=host.Appearance.Surface;
        var label=new Label { Text=title, ForeColor=host.Appearance.Text, Bounds=new(16,10,378,28) };
        field=new DialogField(host.Appearance,"Название") { Bounds=new(16,43,378,38) };
        field.Input.Text=initial;
        var save=new DialogButton(host,"Готово",true) { Bounds=new(214,94,86,34) };
        var cancel=new DialogButton(host,"Отмена") { Bounds=new(308,94,86,34) };
        save.Click+=(_,_)=>{ if(Value.Length>0) DialogResult=DialogResult.OK; };
        cancel.Click+=(_,_)=>DialogResult=DialogResult.Cancel;
        Controls.AddRange([label,field,save,cancel]);
        Shown+=(_,_)=>{ field.Input.Focus(); field.Input.SelectAll(); };
        field.Input.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Enter && Value.Length>0) { e.SuppressKeyPress=true; DialogResult=DialogResult.OK; } };
    }
}

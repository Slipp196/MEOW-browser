namespace Hype;

static class LicenseViewer
{
    internal static void Show(BrowserForm host)
    {
        var assembly=typeof(LicenseViewer).Assembly;
        var text=new System.Text.StringBuilder();
        foreach(string name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("MEOW.Licenses.",StringComparison.Ordinal)).Order())
        {
            using var stream=assembly.GetManifestResourceStream(name);
            if(stream==null) continue;
            using var reader=new StreamReader(stream);
            text.AppendLine(name["MEOW.Licenses.".Length..]).AppendLine().AppendLine(reader.ReadToEnd()).AppendLine();
        }
        using var dialog=new Form { Text="Лицензии MEOW", StartPosition=FormStartPosition.CenterParent,
            Size=new Size(720,540), MinimumSize=new Size(420,300), BackColor=host.Appearance.Background,
            ForeColor=host.Appearance.Text };
        var body=new TextBox { Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical, WordWrap=true,
            Dock=DockStyle.Fill, BorderStyle=BorderStyle.None, BackColor=host.Appearance.Surface,
            ForeColor=host.Appearance.Text, Text=text.ToString() };
        dialog.Padding=new Padding(16); dialog.Controls.Add(body); dialog.ShowDialog(host);
    }
}

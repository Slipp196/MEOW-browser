namespace Hype;

public sealed partial class BrowserForm
{
    internal void ChooseDownloadFolder()
    {
        using var picker=new FolderBrowserDialog { Description="Папка загрузок", UseDescriptionForTitle=true };
        if(Directory.Exists(Profile.DownloadFolder)) picker.SelectedPath=Profile.DownloadFolder;
        if(picker.ShowDialog(this)!=DialogResult.OK) return;
        Profile.DownloadFolder=picker.SelectedPath;
        SaveAppearance();
    }
    internal bool SetDownloadDestination(Microsoft.Web.WebView2.Core.CoreWebView2DownloadStartingEventArgs e)
    {
        string name=Path.GetFileName(e.ResultFilePath);
        if(string.IsNullOrWhiteSpace(name)) name="download";
        string folder=Directory.Exists(Profile.DownloadFolder)?Profile.DownloadFolder:
            Path.GetDirectoryName(e.ResultFilePath)??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(Profile.AskDownloadFolder)
        {
            using var dialog=new SaveFileDialog { FileName=name, InitialDirectory=folder, OverwritePrompt=true };
            if(dialog.ShowDialog(this)!=DialogResult.OK) { e.Cancel=true; return false; }
            e.ResultFilePath=dialog.FileName; return true;
        }
        string path=Path.Combine(folder,name);
        for(int i=1;File.Exists(path) || DownloadOperations.Any(o=>string.Equals(o.ResultFilePath,path,StringComparison.OrdinalIgnoreCase));i++)
            path=Path.Combine(folder,$"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        e.ResultFilePath=path;
        return true;
    }
}

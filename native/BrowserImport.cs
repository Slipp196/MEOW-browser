namespace Hype;

public sealed partial class BrowserForm
{
    bool importingHelium;
    internal async Task ImportHeliumAsync()
    {
        if(importingHelium) return;
        string root=HeliumImport.DefaultRoot;
        if(!HeliumImport.IsRoot(root))
        {
            using var picker=new FolderBrowserDialog
            {
                Description="Выберите папку User Data браузера Helium",
                UseDescriptionForTitle=true
            };
            if(picker.ShowDialog(this)!=DialogResult.OK) return;
            root=picker.SelectedPath;
        }
        importingHelium=true;
        try
        {
            var plan=await Task.Run(()=>HeliumImport.Read(root));
            if(IsDisposed || Disposing) return;
            int tabs=0, extensions=0, skipped=0;
            var selected=Current;
            foreach(var site in plan.Sites)
            {
                if(!Profile.PinnedSites.Any(p=>p.Url==site.Url)) Profile.PinnedSites.Add(site);
                var existing=Tabs.FirstOrDefault(t=>t.Url==site.Url);
                if(existing?.Pinned==true) { skipped++; continue; }
                if(existing!=null) Tabs.Remove(existing);
                var tab=existing??new BrowserTab
                {
                    Url=site.Url,Title=site.Title,Dormant=true
                };
                if(existing==null) tab.Entries[0]=site.Url;
                tab.Pinned=true;
                Tabs.Insert(Tabs.Count(t=>t.Pinned),tab);
                tabs++;
            }
            if(selected!=null) Active=Tabs.IndexOf(selected);
            foreach(var ext in plan.Extensions)
            {
                if(IsDisposed || Disposing) return;
                try
                {
                    var info=await InstallExtensionAsync(ext.Folder,"helium:"+ext.Id,false);
                    if(!ext.Enabled) await SetExtensionEnabledAsync(info.Id,false,false);
                    if(ext.Pinned && !Profile.PinnedExtensions.Contains(info.Id)) Profile.PinnedExtensions.Add(info.Id);
                    extensions++;
                }
                catch(Exception ex) { plan.Warnings.Add("Расширение: "+ex.Message); }
            }
            if(IsDisposed || Disposing) return;
            if(plan.BookmarksBar is bool show) Profile.ShowBookmarksBar=show;
            if(plan.SearchEngine!=null) Profile.SearchEngine=plan.SearchEngine;
            RefreshBookmarksBar();
            RefreshPinnedSites(); ShowCurrent();
            ExtensionPreferencesChanged();
            SaveAppearance();
            appContext?.Changed();
            string message=$"Закреплено вкладок — {tabs}. Уже были закреплены — {skipped}. Расширений обработано — {extensions}.";
            if(plan.Warnings.Count>0)
                message+="\n"+string.Join("\n",plan.Warnings.Take(4));
            message+="\nДанные и настройки самих расширений не переносятся.";
            LinkDialog.Notify(this,"Импорт из Helium",message);
        }
        catch(Exception ex) { if(!IsDisposed && !Disposing) LinkDialog.Notify(this,"Импорт из Helium",ex.Message); }
        finally { importingHelium=false; }
    }
}

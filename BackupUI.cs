using System.Text.Json;
using Microsoft.Win32;

namespace AfterSchool;

partial class Home
{
    Task pendingBackup=Task.CompletedTask;
    DateTime lastQueued;
    volatile string? backupError;
    bool reportedError;

    void SetupBackups()
    {
        ContentRendered+=StartupBackups;
        async void StartupBackups(object? sender,EventArgs args)
        {
            ContentRendered-=StartupBackups;
            await backgroundReady;
            if(!IsVisible)return;
            if(lastQueued==default && (games.Count>0 || File.Exists(Path.Combine(Library.Root,"settings.json"))))
            {
                lastQueued=DateTime.UtcNow;
                var settings=prefs;
                var wallpaper=startupWallpaper;
                var snapshot=games.Select(g=>g.Copy()).ToArray();
                Enqueue(()=>Backups.Create(JsonSerializer.SerializeToUtf8Bytes(snapshot),settings,wallpaper));
            }
            startupWallpaper=null;
            foreach(var g in games.Where(g=>g.BackupSaves))QueueSaves(g);
        }
        Closed+=(_,_)=>pendingBackup.GetAwaiter().GetResult();
    }

    void Enqueue(Action work)
    {
        pendingBackup=pendingBackup.ContinueWith(_=>{
            try{work();}
            catch(Exception ex)
            {
                backupError=ex.Message;
                if(!reportedError)
                {
                    reportedError=true;
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(IsVisible)MessageBox.Show(this,"Your changes were saved, but a backup failed.\n\n"+ex.Message,
                            "After School backups",MessageBoxButton.OK,MessageBoxImage.Warning);
                    }));
                }
            }
        },TaskScheduler.Default);
    }

    void QueueSaves(Game g)
    {
        if(!g.BackupSaves)return;
        var folder=g.Folder;
        Enqueue(()=>GameSaves.Copy(folder));
    }

    void QueueLibrary(bool periodic=false)
    {
        if(periodic && DateTime.UtcNow-lastQueued<TimeSpan.FromMinutes(30))return;
        lastQueued=DateTime.UtcNow;
        try
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(games);
            var settings=prefs;
            var wallpaper=settings.Custom?File.ReadAllBytes(Preferences.Wallpaper):null;
            Enqueue(()=>Backups.Create(bytes,settings,wallpaper));
        }
        catch(Exception e){backupError=e.Message;}
    }

    internal Window BackupWindow(Window settings)
    {
        var w=new Window{Title="Automatic backups",Width=555,Height=455,MinWidth=470,MinHeight=400,
            Owner=settings.IsLoaded?settings:null,Background=Ink("#EDF6FF"),Foreground=Ink(Navy),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FontSize=14};
        var history=new ComboBox{Margin=new(3,8,3,8),MaxDropDownHeight=250};
        var status=Label("",14,Grey);
        var now=Btn("Back up now",()=>{},Blue,"White");
        var restore=Btn("Restore selected",()=>{},Pink,"White");
        restore.IsEnabled=false;
        var browse=Btn("Open folder",()=>{Directory.CreateDirectory(Backups.Folder);Open(Backups.Folder);});
        void RefreshHistory()
        {
            var points=Backups.History();
            history.ItemsSource=points;
            history.SelectedIndex=points.Count>0?0:-1;
            restore.IsEnabled=points.Count>0;
            status.Text=$"{points.Count} restore points   ·   {Backups.Usage()/1048576d:0.0} MiB"+(backupError==null?"":"\nLast error  ·  "+backupError);
        }
        async Task Reload()
        {
            now.IsEnabled=restore.IsEnabled=false;
            status.Text="Checking backups…";
            try{await pendingBackup;RefreshHistory();}
            catch(Exception ex){status.Text=ex.Message;}
            finally{now.IsEnabled=true;}
        }
        if(pendingBackup.IsCompleted)
        {
            try{RefreshHistory();}catch(Exception e){status.Text=e.Message;}
        }
        else w.Loaded+=async (_,_)=>await Reload();
        now.Click+=async (_,_)=>{
            backupError=null;reportedError=false;
            QueueLibrary();
            await Reload();
        };
        restore.Click+=async (_,_)=>{
            if(history.SelectedItem is not RestorePoint point)return;
            if(starting || sessions.Count!=0){MessageBox.Show(w,"Finish playing before restoring.");return;}
            if(MessageBox.Show(w,$"Restore {point}?\n\nThis replaces the library and settings, including playtime. Unsaved settings will close. Game files and saves stay untouched.",
                "Restore backup",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            w.IsEnabled=false;
            try
            {
                await pendingBackup;
                var data=JsonSerializer.SerializeToUtf8Bytes(games);
                var wallpaper=prefs.Custom?File.ReadAllBytes(Preferences.Wallpaper):null;
                var result=await Task.Run(()=>{
                    Backups.Create(data,prefs,wallpaper,false);
                    return Backups.Restore(point);
                });
                games.Clear();games.AddRange(result.Games);prefs=result.Settings;
                w.Close();settings.Close();
                selected=null;section=0;search.Clear();category.SelectedIndex=0;developer.SelectedIndex=0;
                ApplyAppearance();ShowLibrary();QueueLibrary();
            }
            catch(Exception ex){w.IsEnabled=true;MessageBox.Show(ex.Message,"Could not restore backup");}
        };
        var body=Col(Label("Automatic backups",23,Pink,true),
            Label("After School saves the library, settings, custom artwork and background automatically."),
            Label("Keeps up to 10 versions within 512 MiB. The newest version is always kept. Unchanged images share space.",14,Grey),
            status,history,Row(restore,now,browse),
            Label("For a game’s own saves, open Edit in the library. Copy the entire Backups folder to another drive for protection against disk failure.",13,Grey));
        w.Content=PanelBox(Scroll(body));
        return w;
    }

    UIElement SaveOptions(Window owner,TextBox folder,CheckBox enabled,Game? old)
    {
        var note=Label("",13,Grey);
        var copy=Btn("Back up once",()=>{},Blue,"White");
        var recover=Btn("Recover a copy…",()=>{});
        string Root()=>folder.Text.Trim().Trim('"');
        void Update()
        {
            try
            {
                var path=GameSaves.Detect(Root());
                note.Text=path==null?"No save folder found yet. Automatic backup checks again after play.":"Found  ·  "+path;
                copy.IsEnabled=path!=null;
                recover.IsEnabled=Path.IsPathFullyQualified(Root()) && GameSaves.History(Root()).Count>0;
            }
            catch(Exception ex){note.Text=ex.Message;copy.IsEnabled=recover.IsEnabled=false;}
        }
        folder.TextChanged+=(_,_)=>{
            if(old!=null && !string.Equals(old.Folder,Root(),StringComparison.OrdinalIgnoreCase))enabled.IsChecked=false;
            Update();
        };
        copy.Click+=async (_,_)=>{
            var root=Root();copy.IsEnabled=false;
            try
            {
                var result=await Task.Run(()=>GameSaves.Copy(root));
                Update();
                note.Text=result==null?"No save files found.":"Saved a copy  ·  "+result.LastWriteTime.ToString("G");
            }
            catch(Exception ex){Update();MessageBox.Show(ex.Message,"Game save backup failed");}
        };
        recover.Click+=(_,_)=>{
            try
            {
                var items=GameSaves.History(Root());
                if(items.Count==0)return;
                var picker=new Window{Owner=owner,Title="Recover game saves",Width=465,Height=270,ResizeMode=ResizeMode.NoResize,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ink("#EDF6FF")};
                var versions=Choice(items.Select(f=>$"{f.LastWriteTime:G}   ·   {f.Length/1024d:0.0} KiB"));
                var extract=Btn("Choose destination…",()=>{
                    var destination=new OpenFolderDialog();
                    if(destination.ShowDialog(picker)!=true)return;
                    try
                    {
                        var output=GameSaves.Recover(items[versions.SelectedIndex],destination.FolderName);
                        picker.Close();Open(output);
                    }
                    catch(Exception ex){MessageBox.Show(ex.Message,"Recovery failed");}
                },Blue,"White");
                picker.Content=PanelBox(Col(Label("Recover into a new folder. Your active saves will stay untouched."),versions,extract));
                picker.ShowDialog();
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"Could not open backups");}
        };
        Update();
        return Col(enabled,note,Row(copy,recover));
    }
}

using Microsoft.Win32;
namespace AfterSchool;
partial class Home
{
    void Edit(Game? old)=>Editor(old).ShowDialog();
    internal Window Editor(Game? old)
    {
        var draft=old?.Copy()??new Game();
        var w=new Window{Owner=IsLoaded?this:null,Width=620,Height=Math.Min(830,SystemParameters.WorkArea.Height-24),MinWidth=480,MinHeight=460,Title=old==null?"Add game":"Edit game",
            Background=Ink("#EDF6FF"),WindowStartupLocation=WindowStartupLocation.CenterOwner,FontSize=14,Foreground=Ink(Navy)};
        var title=new TextBox{Text=draft.Title};
        var folder=new TextBox{Text=draft.Folder};
        var exe=new TextBox{Text=draft.Exe};
        var japanese=new CheckBox{Content="Launch in Japanese locale",IsChecked=draft.JapaneseLocale,Foreground=Ink(Navy),Margin=new(5,10,4,6),ToolTip="Use Locale Emulator for this 32-bit game only."};
        var saves=new CheckBox{Content="Automatically back up game saves",IsChecked=draft.BackupSaves,Foreground=Ink(Navy),Margin=new(5,8,3,3)};
        var status=Choice(Categories,Array.IndexOf(Categories,draft.Category));
        var info=Label(draft.Id==""?"Search by title, then select a match. You can also save offline.":"Linked to "+draft.Id+". Search again to refresh or replace this match.",14,Grey);
        bool custom=draft.Custom;
        CustomEntry? manual=null;
        var matches=new ComboBox{Padding=new(8),Visibility=Visibility.Collapsed};
        var lookup=Btn("Search VNDB",async ()=>{
            if(title.Text.Trim()==""){info.Text="Enter a title first.";return;}
            title.IsEnabled=false;matches.ItemsSource=null;matches.Visibility=Visibility.Collapsed;
            info.Text="Searching VNDB…";
            try
            {
                var results=await Vndb.Search(title.Text.Trim());
                if(results.Count==0){info.Text="No match. Try a shorter title or save offline.";return;}
                matches.ItemsSource=results;matches.SelectedIndex=0;matches.Visibility=Visibility.Visible;
                info.Text="Confirm the match below. Saving imports the selected entry.";
            }
            catch(Exception e){info.Text="Search failed. You can still save locally. "+e.Message;}
            finally{title.IsEnabled=true;}
        },Blue,"White");
        lookup.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=title});
        title.TextChanged+=(_,_)=>{matches.ItemsSource=null;matches.Visibility=Visibility.Collapsed;info.Text=custom?"Enter your own details. No VNDB lookup will run.":draft.Id==""?"Search to link artwork and characters.":"Existing link retained. Search to replace it.";};
        var browse=Btn("Browse…",()=>{
            var picker=new OpenFolderDialog{Title="Game directory"};
            if(picker.ShowDialog(w)!=true)return;
            folder.Text=picker.FolderName;
            if(title.Text.Trim()=="")title.Text=Path.GetFileName(folder.Text);
            try{
                var files=Directory.EnumerateFiles(folder.Text,"*.exe").Take(2).ToList();
                exe.Text=files.Count==1?files[0]:"";
            }catch(Exception e){info.Text=e.Message;}
        });
        var pick=Btn("Choose…",()=>{
            var picker=new OpenFileDialog{Filter="Game executable (*.exe)|*.exe",InitialDirectory=folder.Text};
            if(picker.ShowDialog(w)!=true)return;
            exe.Text=picker.FileName;
            if(folder.Text=="")folder.Text=Path.GetDirectoryName(exe.Text)!;
            if(title.Text=="")title.Text=Path.GetFileNameWithoutExtension(exe.Text);
        });
        void Commit(Game? game)
        {
            var index=old==null?games.Count:games.IndexOf(old);
            if(old!=null)games.RemoveAt(index);
            if(game!=null)games.Insert(index,game);
            if(!Save()){
                if(game!=null)games.RemoveAt(index);
                if(old!=null)games.Insert(index,old);
                return;
            }
            if(game!=null)QueueSaves(game);
            search.Clear();category.SelectedIndex=0;developer.SelectedIndex=0;selected=game;section=0;
            w.Close();ShowLibrary();
        }
        var save=Btn(old==null?"Add to library":"Save changes",async ()=>{
            if(!title.IsEnabled)return;
            draft.BackupSaves=saves.IsChecked==true;
            draft.JapaneseLocale=japanese.IsChecked==true;
            draft.Title=title.Text.Trim();draft.Category=(string)status.SelectedItem;
            draft.Folder=folder.Text.Trim().Trim('"');draft.Exe=exe.Text.Trim().Trim('"');
            if(draft.Title==""||!Directory.Exists(draft.Folder)||!Path.IsPathFullyQualified(draft.Folder)){info.Text="Enter a title and choose an existing game directory.";return;}
            if(draft.Exe!=""&&(!Path.IsPathFullyQualified(draft.Exe)||!File.Exists(draft.Exe)||!draft.Exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))){info.Text="Choose a valid .exe or leave it blank for now.";return;}
            if(custom)
            {
                try{manual!.Apply(draft);}
                catch(Exception e){MessageBox.Show(w,e.Message,"Check custom details");return;}
            }
            else if(matches.SelectedItem is Match match)
            {
                if(draft.Custom && MessageBox.Show(w,"Importing this match will replace custom details and artwork. Continue?","Replace custom details",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                w.IsEnabled=false;info.Text="Downloading details and character profiles…";
                try{await Vndb.Fetch(draft,match.Id);}
                catch(Exception e){info.Text="Import failed. Retry or skip the lookup. "+e.Message;return;}
                finally{w.IsEnabled=true;}
            }
            if(w.IsVisible)Commit(draft);
        },Pink,"White");
        var skip=Btn("Skip lookup",()=>{matches.ItemsSource=null;matches.Visibility=Visibility.Collapsed;info.Text=draft.Id==""?"Saving locally.":"Keeping the existing VNDB link.";});
        var actions=Row(Btn("Cancel",w.Close),save);
        var remove=Btn("Remove",()=>{
            if(MessageBox.Show(w,"Remove this library entry? Game files will stay on disk.","Remove game",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Commit(null);
        },"#FFE6EF",Pink);
        if(old==null)remove.Visibility=Visibility.Hidden;
        var source=Row();
        var customHost=new ContentControl();
        var online=Col(matches,skip);
        skip.HorizontalAlignment=HorizontalAlignment.Left;
        void Switch(bool useCustom)
        {
            custom=useCustom;
            if(custom && manual==null)
            {
                manual=new CustomEntry(w,draft);
                customHost.Content=manual.Form;
            }
            online.Visibility=lookup.Visibility=custom?Visibility.Collapsed:Visibility.Visible;
            customHost.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
            source.Children.Clear();
            source.Children.Add(Btn("VNDB lookup",()=>Switch(false),custom?"#E8F4FF":Blue,custom?Navy:"White"));
            source.Children.Add(Btn("Custom",()=>Switch(true),custom?Blue:"#E8F4FF",custom?"White":Navy));
            info.Text=custom?"Enter your own details. No VNDB lookup will run.":matches.SelectedItem!=null?"Saving imports the selected entry.":draft.Id==""?"Search for a match or save offline.":"Linked to "+draft.Id+". Search to replace details.";
        }
        Switch(custom);
        var form=Col(Label(old==null?"Add a game":"Edit game",25,Pink,true),
            Label("Game directory"),Line(folder,browse),Label("Launch executable  ·  optional"),Line(exe,pick),japanese,SaveOptions(w,folder,saves,old),
            Label("Category"),status,source,Label("Library title"),Line(title,lookup),online,customHost);
        var footer=Col(info,Line(remove,actions));DockPanel.SetDock(footer,Dock.Bottom);
        w.Content=PanelBox(new DockPanel{Children={footer,Scroll(form)}});
        return w;
    }
}

using System.Windows.Media.Animation;
namespace AfterSchool;
static class Checks
{
    public static async Task Run(string[] args)
    {
        Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        Library.Root=Path.Combine(Path.GetTempPath(),"AfterSchoolTest"+Guid.NewGuid());
        File.WriteAllText("check.log","Started\n");
        using(var updater=typeof(App).Assembly.GetManifestResourceStream("AfterSchoolUpdater.exe"))
            if(updater==null || updater.ReadByte()!=77 || updater.ReadByte()!=90)throw new Exception("Missing embedded updater");
        var home=new Home();
        home.Render("start");
        BackupChecks.Run();
        new Preferences(true).Save(null);
        var moon=new Home();moon.Render("night-start");
        moon.Render("settings",(FrameworkElement)moon.Settings().Content);
        var data=File.ReadAllBytes("start.png");
        new Preferences(true,true,false).Save(data);
        if(!new Home().CustomOk())throw new Exception("Background failed");
        new Preferences().Save(null);
        var editor=home.Editor(null); home.Render("editor",(FrameworkElement)editor.Content);
        var key="local:"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        CustomEntry.StoreImage("start.png",key);
        var local=new Game{JapaneseLocale=true,Custom=true,Title="Custom test",Studio="Zeta, Alpha",Developers=["Zeta","Alpha"],Story="Offline test",Date="2020",Cover=key,Screens=[key],Cast=[new("A","Profile",key)]};
        var dialog=home.Editor(local);
        home.Render("custom",(FrameworkElement)dialog.Content);
        new CustomEntry(dialog,local).Apply(local);
        Library.Save([local]);
        var saved=Library.Load().Single();
        if(!saved.JapaneseLocale || !saved.Custom || saved.Developers.Count!=2 || saved.Date!="2020" || saved.Cast.Single().Bio!="Profile" || saved.Cover!=key || (await Vndb.Picture(saved.Screens.Single(),96)).PixelWidth!=96)throw new Exception("Manual entry failed");
        var requests=Enumerable.Range(0,12).Select(_=>Vndb.Picture(key,92)).ToArray();
        var images=await Task.WhenAll(requests);
        if(images.Any(i=>!ReferenceEquals(i,images[0]) || !i.IsFrozen || i.PixelWidth!=92) ||
           !ReferenceEquals(await Vndb.Picture(key,92),images[0]))throw new Exception("Image reuse failed");
        var cachedUrl="https://t.vndb.org/cv/test.png";
        var id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(cachedUrl)));
        var art=Directory.CreateDirectory(Path.Combine(Library.Root,"Art"));
        File.WriteAllBytes(Path.Combine(art.FullName,id),data);
        var thumbs=Directory.CreateDirectory(Path.Combine(Library.Root,"Thumbnails"));
        File.WriteAllBytes(Path.Combine(thumbs.FullName,id+"-172.png"),[0]);
        foreach(var width in new[]{172,390,1600})
            if((await Vndb.Picture(cachedUrl,width)).PixelWidth!=width)throw new Exception("Image size failed");
        if(!File.Exists(Path.Combine(thumbs.FullName,key[6..]+"-92.png")))throw new Exception("Thumbnail missing");
        File.AppendAllText("check.log","Image reuse, cached VNDB and thumbnail repair passed\n");
        File.AppendAllText("check.log","Custom fields and local art passed"+Environment.NewLine);
        var g=new Game{Title="School Days HQ",Folder=Environment.CurrentDirectory};
        if(args.Contains("--live"))
        {
            var results=await Vndb.Search(g.Title);
            await Vndb.Fetch(g,results.First().Id);
            if(!g.Developers.Contains("0verflow"))throw new Exception("Missing developer credit");
            File.AppendAllText("check.log",$"{g.Id} {g.Studio} {g.Cast.Count} characters, {g.Screens.Count} screens, cover {g.Cover}\n");
            foreach(var url in new[]{g.Cover,g.Screens.FirstOrDefault(),g.Cast.FirstOrDefault(p=>p.Portrait!=null)?.Portrait}.OfType<string>())
                File.AppendAllText("check.log",$"Downloaded {(await Vndb.Picture(url,175)).PixelHeight}px\n");
        }
        else {g.Story="A story about school.";g.Cast=[new("Name","A character description.",null)];}
        Library.Save([g,new Game{Title="Shiny Days",Category="Playing"}]);
        Library.Save(Library.Load());
        var loaded=new Home(Library.Load());
        if(args.Contains("--install-test"))
        {
            try{LocaleInstall.Unpack([0],CancellationToken.None);throw new Exception("Invalid archive accepted");}
            catch(InvalidDataException){}
            var installed=await LocaleInstall.Install(CancellationToken.None);
            if(installed!=await LocaleInstall.Install(CancellationToken.None))throw new Exception("Repeat install failed");
            new Preferences(LocaleEmulator:installed).Save(null);
            await loaded.TestLocale(Preferences.Load().LocaleEmulator);
        }
        else if(args.Contains("--locale"))await loaded.TestLocale();
        await loaded.TestViews();
        File.AppendAllText("check.log","Passed\n");
    }
}
partial class Home
{
    internal bool CustomOk()=>prefs.Custom && prefs.Night && !prefs.Petals && ((BitmapImage)((ImageBrush)root.Background).ImageSource).PixelWidth==2560;
    internal void Render(string name,FrameworkElement? target=null)
    {
        var view=target??root; int width=target==null?1150:600,height=target==null?720:name=="settings"?775:640; view.Measure(new Size(width,height));view.Arrange(new Rect(0,0,width,height));view.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(name+".png");encoder.Save(output);
    }
    internal async Task TestLocale(string? configured=null)
    {
        foreach(var arch in new[]{"x86","x64"})
        {
            var exe=Path.Combine(Library.Root,"Locale test "+arch+".exe");
            File.Copy(Path.GetFullPath(arch=="x86"?"locale/NativeProbe.exe":"locale/Test x64.exe"),exe);
            var game=games[0];
            var prior=game.Playtime;
            if(arch=="x64")
            {
                try{await JapaneseLauncher.Start(exe);throw new Exception("Expected x64 warning");}
                catch(NotSupportedException){File.AppendAllText("check.log","x64 warning passed"+Environment.NewLine);continue;}
            }
            File.AppendAllText("check.log",JapaneseLauncher.Resolve(configured).Path+Environment.NewLine);
            var proc=await JapaneseLauncher.Start(exe,configured);
            Track(game,proc);
            for(int i=0;i<80 && sessions.Count>0;i++){await Task.Delay(100);Tick();}
            var output=File.ReadAllText(exe+".log");
            if(!output.StartsWith("932 1041 3042 ") || sessions.Count>0 || game.Playtime-prior<TimeSpan.FromSeconds(2))throw new Exception("Locale test failed on "+arch+" "+output);
            File.AppendAllText("check.log",$"{arch} locale {output}, recorded {game.Playtime-prior}"+Environment.NewLine);
        }
    }
    internal async Task TestViews()
    {
        await backgroundReady;
        await Task.Delay(550);Render("library");
        if(list.ItemContainerGenerator.ContainerFromIndex(0)==null)throw new Exception("Missing game row");
        foreach(var row in Enumerable.Range(0,list.Items.Count)
            .Select(i=>list.ItemContainerGenerator.ContainerFromIndex(i)).OfType<ContentControl>().Select(c=>(Button)c.Content))
        {
            var content=(StackPanel)row.Content;
            var labels=(StackPanel)content.Children[1];
            if(row.ToolTip!=null || labels.Children.OfType<TextBlock>().Any(t=>t.ToolTip!=null))
                throw new Exception("Library row tooltip returned");
        }
        section=1;Details();Render("screens");
        section=2;Details();Render("characters");
        category.SelectedIndex=1;
        if(selected!=null)throw new Exception("Filter failed");
        search.Text="shiny";category.SelectedIndex=0;
        if(selected?.Title!="Shiny Days")throw new Exception("Search failed");
        search.Clear();
        var original=games[0].Studio;
        var devs=games[0].Developers;
        games[0].Developers=["Zephyr","Second"];games[0].Studio="Zephyr, Second";
        games[1].Studio="Amber";
        ShowLibrary();
        sort.SelectedIndex=6;selected=null;Refresh();
        if(selected!=games[1])throw new Exception("Developer ascending");
        sort.SelectedIndex=7;selected=null;Refresh();
        if(selected!=games[0])throw new Exception("Developer descending");
        developer.SelectedItem="Second";
        if(list.Items.Count!=1 || selected!=games[0])throw new Exception("Co-developer filter");
        games[0].Studio=original;games[0].Developers=devs;
        games[1].Studio="";ShowLibrary();
        File.AppendAllText("check.log","Developer filter and sorting passed"+Environment.NewLine);
        var favorite=games[0];favorite.Played=DateTime.UtcNow;favorite.Favorite=true;favorite.Playtime=TimeSpan.FromHours(2);
        for(int i=0;i<sort.Items.Count;i++)
        {
            selected=null;sort.SelectedIndex=i;Refresh();
            if(selected!=favorite)throw new Exception("Pin failed");
        }
        prefs=new Preferences(true);ApplyAppearance();Refresh();
        await Task.Delay(500);Render("night-library");
        var proc=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--timing-fixture"){UseShellExecute=false})!;
        Track(favorite,proc);
        await Task.Delay(1100);Tick();
        if(favorite.Playtime<=TimeSpan.FromHours(2))throw new Exception("Live timer failed");
        for(int i=0;i<80 && sessions.Count>0;i++){await Task.Delay(150);Tick();}
        if(sessions.Count>0 || Library.Load()[0].Playtime<=TimeSpan.FromHours(2))throw new Exception("Final timer failed");
        File.AppendAllText("check.log","Pinned in all sorts. Stored "+favorite.Playtime+Environment.NewLine);
        await pendingBackup;
        if(!Backups.History().Any(p=>p.State.Games.Any(g=>g.Playtime>TimeSpan.FromHours(2))))throw new Exception("Auto backup failed");
        Render("backups",(FrameworkElement)BackupWindow(Settings()).Content);
        games.Clear();
        games.AddRange(Enumerable.Range(0,1000).Select(i=>new Game{Title=$"Sample {i:D4}"}));
        ShowLibrary();Render("large");
        var count=Enumerable.Range(0,games.Count).Count(i=>list.ItemContainerGenerator.ContainerFromIndex(i)!=null);
        if(count is <1 or >40)throw new Exception($"Expected virtual rows, got {count}");
        var grid=(Grid)VisualTreeHelper.GetChild(list,0);
        var scroll=(ScrollViewer)grid.Children[0];
        scroll.ScrollToEnd();root.UpdateLayout();
        if(list.ItemContainerGenerator.ContainerFromIndex(999) is not ContentControl{Content:Button last})
            throw new Exception("Could not scroll to final game");
        last.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(selected!=list.Items[999] || scroll.VerticalOffset==0)throw new Exception("Scrolled selection failed");
        File.AppendAllText("check.log",$"Rendered {count} rows for 1000 titles and selected the last game\n");
        games.Clear();ShowLibrary();games.Add(new Game{Title="Test"});search.Clear();ShowLibrary();
    }
}

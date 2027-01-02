using Microsoft.Win32;
using System.Text.Json;
namespace AfterSchool;

record Preferences(bool Night=false,bool Custom=false,bool Petals=true,string LocaleEmulator="")
{
    static string FileName=>Path.Combine(Library.Root,"settings.json");
    public static string Wallpaper=>Path.Combine(Library.Root,"background.img");
    public static Preferences Load()
    {
        try{return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName))??new();}
        catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException){return new();}
    }
    public void Save(byte[]? image)
    {
        Directory.CreateDirectory(Library.Root);
        if(Custom && image!=null)
        {
            File.WriteAllBytes(Wallpaper+".tmp",image);
            File.Move(Wallpaper+".tmp",Wallpaper,true);
        }
        File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(this));
        File.Move(FileName+".tmp",FileName,true);
    }
}

static class Palette
{
    static readonly Dictionary<string,string> night=new(){
        [Navy]="#F0F3FF",[Grey]="#B8C7E7",[Pink]="#FF96BE",[Blue]="#92C7FF",
        ["#F5FFFFFF"]="#F2151B32",["#EDF6FF"]="#10152A",["#E6F2FC"]="#303C5D",
        ["#E8F4FF"]="#2A3656",["#F1F7FD"]="#202A46",["#FFDEEB"]="#593852",
        ["#ECF6FF"]="#212C48",["#FFE5EF"]="#4F304E",["#FFE6EF"]="#4F304E",
        ["#FFE8F1"]="#402F50",["#CEFFFFFF"]="#485C709A",["#BCD5E8"]="#425377",
        ["#F3F9FF"]="#232E4A",["#FFFFFF"]="#141D35",["#C4DBEF"]="#435778",
        ["#F9FFCCDF"]="#ABCCA4EF",["#DEFFF2F7"]="#91C4D9FF"
    };
    static readonly Dictionary<string,SolidColorBrush> brushes=[];
    static bool dark;
    static Color Resolve(string hex)=>(Color)ColorConverter.ConvertFromString(dark?night.GetValueOrDefault(hex,hex):hex);
    public static SolidColorBrush Brush(string hex)
    {
        if(!brushes.TryGetValue(hex,out var b)) brushes[hex]=b=new(Resolve(hex));
        return b;
    }
    public static void Apply(bool value)
    {
        dark=value;
        foreach(var (key,b) in brushes)
            if(!b.IsFrozen)b.Color=Resolve(key);
        foreach(var key in night.Keys)
            Application.Current.Resources["Tone"+key[1..]]=new SolidColorBrush(Resolve(key));
    }
}

partial class Home
{
    Preferences prefs=Preferences.Load();
    static BitmapImage Decode(byte[] bytes)
    {
        using var stream=new MemoryStream(bytes);
        var bmp=new BitmapImage();
        bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
        bmp.StreamSource=stream;bmp.DecodePixelWidth=2560;bmp.EndInit();bmp.Freeze();
        return bmp;
    }
    static readonly Lazy<BitmapImage> Day=new(()=>CampusImage("campus"));
    static readonly Lazy<BitmapImage> Night=new(()=>CampusImage("night"));
    static BitmapImage CampusImage(string name)
    {
        using var stream=Application.GetResourceStream(new Uri("pack://application:,,,/"+name+".png")).Stream;
        var image=new BitmapImage();
        image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
        image.StreamSource=stream;image.EndInit();image.Freeze();
        return image;
    }
    static BitmapImage Campus(bool night)=>(night?Night:Day).Value;

    Task backgroundReady=Task.CompletedTask;
    byte[]? startupWallpaper;
    async Task LoadBackground()
    {
        Palette.Apply(prefs.Night);
        root.Background=Ink("#EDF6FF");
        var choice=prefs;
        var path=Preferences.Wallpaper;
        var image=await Task.Run(()=>{
            if(choice.Custom)
            {
                try{startupWallpaper=File.ReadAllBytes(path);return Decode(startupWallpaper);}
                catch{return null;}
            }
            return Campus(choice.Night);
        });
        if(image==null){prefs=choice with{Custom=false};image=Campus(choice.Night);}
        root.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
    }
    void ApplyAppearance(BitmapImage? image=null)
    {
        Palette.Apply(prefs.Night);
        if(prefs.Custom && image==null)
        {
            try{image=Decode(File.ReadAllBytes(Preferences.Wallpaper));}
            catch{prefs=prefs with{Custom=false};}
        }
        root.Background=new ImageBrush(prefs.Custom?image:Campus(prefs.Night)){Stretch=Stretch.UniformToFill};
        Blossoms();
    }
    Button SettingsButton()=>Btn("⚙   Settings",async ()=>{await backgroundReady;if(IsVisible)Settings().ShowDialog();},"#F5FFFFFF");
    internal Window Settings()
    {
        var w=new Window{Title="Settings",Owner=IsLoaded?this:null,Width=520,Height=Math.Min(820,SystemParameters.WorkArea.Height-20),MinWidth=435,MinHeight=460,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ink("#EDF6FF"),FontSize=14,Foreground=Ink(Navy)};
        var theme=Choice(["Day   ·   Spring campus","Night   ·   Moonlit campus"],prefs.Night?1:0);
        var petalsToggle=new CheckBox{Content="Animate falling petals",IsChecked=prefs.Petals,Foreground=Ink(Navy),Margin=new(6,12,6,10)};
        var preview=new Image{Height=145,Stretch=Stretch.UniformToFill};
        var caption=Label("",13,Grey);
        byte[]? pending=null;
        BitmapImage? custom=prefs.Custom?(BitmapImage)((ImageBrush)root.Background).ImageSource:null;
        void Update()
        {
            preview.Source=custom??Campus(theme.SelectedIndex==1);
            caption.Text=custom==null?"Using the theme background.":"Custom background  ·  saved on this computer";
            Palette.Apply(theme.SelectedIndex==1);
        }
        theme.SelectionChanged+=(_,_)=>Update();
        var choose=Btn("Choose image…",()=>{
            var picker=new OpenFileDialog{Title="Choose a background",Filter="Images|*.png;*.jpg;*.jpeg;*.bmp"};
            if(picker.ShowDialog(w)!=true)return;
            try{
                var bytes=File.ReadAllBytes(picker.FileName);
                custom=Decode(bytes);pending=bytes;Update();
            }catch(Exception e){MessageBox.Show(w,e.Message,"Cannot load image");}
        });
        var reset=Btn("Use theme background",()=>{custom=null;pending=null;Update();});
        var manual=prefs.LocaleEmulator??"";
        var location=Label("",13,Grey);
        void UpdateLocation()
        {
            try{location.Text=(manual==""?"Detected  ·  ":"")+JapaneseLauncher.Resolve(manual).Path;}
            catch(Exception e){location.Text=e.Message;}
        }
        UpdateLocation();
        var select=Btn("Choose LEProc.exe…",()=>{
            var picker=new OpenFileDialog{Title="Locate Locale Emulator",Filter="Locale Emulator|LEProc.exe"};
            if(picker.ShowDialog(w)!=true)return;
            try{manual=JapaneseLauncher.Resolve(picker.FileName).Path;UpdateLocation();}
            catch(Exception e){MessageBox.Show(w,e.Message,"Locale Emulator");}
        });
        var detect=Btn("Auto-detect",()=>{manual="";UpdateLocation();});
        bool SavePreferences(){
            var next=new Preferences(theme.SelectedIndex==1,custom!=null,petalsToggle.IsChecked==true,manual);
            try{next.Save(pending);}
            catch(Exception e){MessageBox.Show(w,e.Message,"Could not save settings");return false;}
            prefs=next;ApplyAppearance(custom);QueueLibrary();w.Close();Fade(page);return true;
        }
        var save=Btn("Save settings",()=>SavePreferences(),Pink,"White");
        var update=Btn("Save and check for updates",()=>{
            if(starting || sessions.Count>0){MessageBox.Show(w,"Finish playing before updating After School.");return;}
            try
            {
                var dir=Directory.CreateDirectory(Path.Combine(Library.Root,"Updates"));
                var tool=Path.Combine(dir.FullName,"AfterSchoolUpdater.exe");
                using(var source=typeof(Home).Assembly.GetManifestResourceStream("AfterSchoolUpdater.exe")!)
                using(var file=File.Create(tool))source.CopyTo(file);
                if(!SavePreferences())return;
                var start=new ProcessStartInfo(tool){UseShellExecute=false,WorkingDirectory=dir.FullName};
                start.ArgumentList.Add("--app");start.ArgumentList.Add(Environment.ProcessPath!);
                Process.Start(start)?.Dispose();
            }
            catch(Exception e){MessageBox.Show(e.Message,"Could not start updater");}
        });
        var backups=Btn("Manage backups",()=>BackupWindow(w).ShowDialog());
        var cancellation=new CancellationTokenSource();
        w.Closed+=(_,_)=>{cancellation.Cancel();cancellation.Dispose();};
        string InstallLabel()=>File.Exists(LocaleInstall.Launcher)?"Use local copy":"Install from GitHub";
        var install=Btn(InstallLabel(),()=>{},Blue,"White");
        var releases=Btn("Releases  ↗",()=>Open(LocaleInstall.Releases));
        install.Click+=async (_,_)=>{
            install.IsEnabled=select.IsEnabled=detect.IsEnabled=backups.IsEnabled=update.IsEnabled=save.IsEnabled=false;
            install.Content="Installing…";
            location.Text="Verifying Locale Emulator "+LocaleInstall.Version+"…";
            try
            {
                manual=await LocaleInstall.Install(cancellation.Token);
                location.Text="Ready  ·  Select Save settings to use this copy.";
                location.ToolTip=manual;
            }
            catch(Exception e)
            {
                UpdateLocation();
                if(w.IsVisible)MessageBox.Show(w,e.Message,"Locale Emulator installation failed");
            }
            finally
            {
                install.Content=InstallLabel();
                install.IsEnabled=select.IsEnabled=detect.IsEnabled=backups.IsEnabled=update.IsEnabled=save.IsEnabled=true;
            }
        };
        var actions=Row(Btn("Cancel",w.Close),save);actions.HorizontalAlignment=HorizontalAlignment.Right;
        DockPanel.SetDock(actions,Dock.Bottom);
        var body=Col(Label("Settings",25,Pink,true),
            Line(Label("After School v"+typeof(Home).Assembly.GetName().Version!.ToString(3),14,Navy,true),update),
            Line(Label("Automatic backups   ·   On",14,Blue,true),backups),
            Label("Theme",15,Navy,true),theme,
            Label("Background",15,Navy,true),preview,caption,Row(choose,reset),petalsToggle,
            Label("Locale Emulator  ·  32-bit games",15,Navy,true),location,Row(install,releases),Row(select,detect));
        w.Content=PanelBox(new DockPanel{Children={actions,Scroll(body)}});
        w.Closed+=(_,_)=>Palette.Apply(prefs.Night);
        Update();return w;
    }
}

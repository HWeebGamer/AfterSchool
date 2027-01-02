global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.IO;
global using System.Diagnostics;
global using static AfterSchool.UI;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Input;
using Microsoft.Win32;
namespace AfterSchool;

public partial class App:Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            if(e.Args.Contains("--timing-fixture")){await Task.Delay(1500);Shutdown();return;}
            if(e.Args.Contains("--check")) {await Checks.Run(e.Args);Shutdown();return;}
            if(!Backups.RecoverAtStartup(out var library)){Shutdown();return;}
            new Home(library).Show();
        }
        catch(Exception ex)
        {
            if(e.Args.Contains("--timing-fixture")){await Task.Delay(1500);Shutdown();return;}
            if(e.Args.Contains("--check"))File.WriteAllText("check.log",ex.ToString());
            else MessageBox.Show(ex.Message,"After School");
            Shutdown(1);
        }
    }
}
static class UI
{
    public const string Navy="#26466D", Pink="#D93874", Blue="#2978B7", Grey="#516D89";
    public static SolidColorBrush Ink(string hex)=>Palette.Brush(hex);
    public static TextBlock Label(string text,double size=15,string color=Navy,bool bold=false)=>new(){
        Text=text,FontSize=size,Foreground=Ink(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new(4,5,4,5)};
    public static Button Btn(object title,Action click,string bg="#E6F2FC",string fg=Navy)
    {
        var b=new Button{Content=title,Background=bg is Pink or Blue?new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg)):Ink(bg),Foreground=Ink(fg)};
        b.Click+=(_,_)=>click(); return b;
    }
    public static StackPanel Row(params UIElement[] children)
    {
        var p=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var c in children)p.Children.Add(c);return p;
    }
    public static StackPanel Col(params UIElement[] children)
    {
        var p=Row(children);p.Orientation=Orientation.Vertical;return p;
    }
    public static DockPanel Line(UIElement left,UIElement right)
    {
        DockPanel.SetDock(right,Dock.Right);
        return new DockPanel{Children={right,left}};
    }
    public static DockPanel Above(UIElement header,UIElement body)
    {
        DockPanel.SetDock(header,Dock.Top);
        return new DockPanel{Children={header,body}};
    }
    public static ScrollViewer Scroll(UIElement body)=>new(){Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public static Border PanelBox(UIElement body,double pad=18,string bg="#F5FFFFFF")=>new(){
        Background=Ink(bg),CornerRadius=new(20),BorderBrush=Ink("#CEFFFFFF"),BorderThickness=new(1.5),Padding=new(pad),Child=body,Margin=new(8)};
    public static ComboBox Choice(IEnumerable<string> items,int index=0)=>new(){ItemsSource=items,SelectedIndex=index,Padding=new(9,7,6,7),Margin=new(3,6,3,6),Foreground=Ink(Navy),Background=Brushes.White};
    public static void Fade(FrameworkElement e)
    {
        if(!SystemParameters.ClientAreaAnimation)return;
        var move=new TranslateTransform();e.RenderTransform=move;
        e.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(250)));
        move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(13,0,TimeSpan.FromMilliseconds(290)){EasingFunction=new QuadraticEase()});
    }
    public static void Open(string target)
    {
        try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
        catch(Exception e){MessageBox.Show(e.Message);}
    }
    public static async void Fill(Image img,string url,int width)
    {
        try{img.Source=await Vndb.Picture(url,width);}
        catch{img.ToolTip="Artwork unavailable. Reopen this view to retry.";}
    }
    public static FrameworkElement Art(string? url,int w,int h)
    {
        var img=new Image{Stretch=Stretch.UniformToFill};
        if(url!=null)Fill(img,url,w*2);
        var flower=Label("✿",Math.Min(w/2,36),Pink);flower.HorizontalAlignment=HorizontalAlignment.Center;
        return new Grid{Width=w,Height=h,Background=Ink("#FFE8F1"),Clip=new RectangleGeometry(new Rect(0,0,w,h),9,9),Children={flower,img}};
    }
}

partial class Home:Window
{
    readonly List<Game> games;
    readonly Grid root=new(), page=new(){Margin=new(24)};
    readonly Canvas petals=new(){IsHitTestVisible=false,ClipToBounds=true};
    DockPanel? layout; readonly ContentControl detail=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    readonly GameList list=new();
    bool changingDevelopers;
    readonly TextBox search=new(){Margin=new(3),ToolTip="Search titles"};
    readonly ComboBox developer=Choice(["All developers"]);
    readonly ComboBox category=Choice(["All categories","Favorites",..Categories]),sort=Choice(["Title A–Z","Title Z–A","Last played","Recently added","Release date","Most played","Developer A–Z","Developer Z–A"]);
    static readonly string[] Categories=["Backlog","Playing","Completed","On hold","Dropped"];
    Game? selected;
    int section;
    public Home(List<Game>? library=null)
    {
        games=library??Library.Load();
        list.Build=BuildRow;
        list.Style=(Style)FindResource("GameList");
        Title="After School   ·   Visual Novel Manager";Width=1180;Height=760;MinWidth=930;MinHeight=600;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontSize=14;Foreground=Ink(Navy);
        if(library==null)ApplyAppearance();
        else backgroundReady=LoadBackground();
        SetupTracking();SetupBackups();
        ContentRendered+=WarmLibrary;
        Content=root;root.Children.Add(petals);root.Children.Add(page);
        SizeChanged+=(_,_)=>Blossoms();
        search.TextChanged+=(_,_)=>Refresh();
        developer.SelectionChanged+=(_,_)=>{if(!changingDevelopers)Refresh();};
        category.SelectionChanged+=(_,_)=>Refresh();
        sort.SelectionChanged+=(_,_)=>Refresh();
        ShowLibrary();
    }
    void Blossoms()
    {
        petals.Children.Clear();if(!prefs.Petals)return;
        if(!SystemParameters.ClientAreaAnimation)return;
        var rng=new Random(15);
        for(int i=0;i<22;i++)
        {
            var petal=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,0 Q3,-6 15,-4 Q12,5 0,0"),Fill=Ink(i%2==0?"#F9FFCCDF":"#DEFFF2F7")};
            var spin=new RotateTransform();var drift=new TranslateTransform();
            petal.RenderTransform=new TransformGroup{Children={spin,drift}};
            petals.Children.Add(petal);
            double sec=10+rng.Next(12),x=rng.NextDouble()*(ActualWidth+400);
            DoubleAnimation Loop(double from,double to,double time)=>new(from,to,TimeSpan.FromSeconds(time)){RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromSeconds(-i*3)};
            drift.BeginAnimation(TranslateTransform.XProperty,Loop(x,x-400,sec));
            drift.BeginAnimation(TranslateTransform.YProperty,Loop(-20,ActualHeight+25,sec));
            spin.BeginAnimation(RotateTransform.AngleProperty,Loop(0,360,3+rng.Next(6)));
        }
    }
    void ShowLibrary()
    {
        page.Children.Clear();
        var developerList=games.SelectMany(g=>g.DeveloperNames()).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        changingDevelopers=true;
        developer.ItemsSource=new[]{"All developers","Unassigned"}.Concat(developerList).ToList();
        developer.SelectedIndex=0;
        changingDevelopers=false;
        if(games.Count==0)
        {
            var title=Label("After School",78,"White",true);
            title.FontFamily=new("Georgia");title.FontStyle=FontStyles.Italic;
            title.Effect=new DropShadowEffect{Color=Ink("#235DA0").Color,BlurRadius=10,ShadowDepth=3};
            var sub=Label("✿    V I S U A L   N O V E L   M A N A G E R    ✿",15,"White",true);
            sub.Effect=new DropShadowEffect{Color=Ink("#16477C").Color,BlurRadius=5,ShadowDepth=1};
            var add=Btn("＋   Add your first game",()=>Edit(null),Pink,"White");
            var browse=Btn("Browse VNDB   ↗",()=>Open("https://vndb.org/"),"#F5FFFFFF");
            var settings=SettingsButton();foreach(var b in new[]{add,browse,settings}){b.Width=288;b.FontSize=17;b.Margin=new(0,6,0,6);b.Height=48;}
            var menu=Col(add,browse,settings);menu.Margin=new(0,50,0,0);
            var heading=Col(title,sub,menu);
            foreach(FrameworkElement c in heading.Children)c.HorizontalAlignment=HorizontalAlignment.Center;
            heading.VerticalAlignment=VerticalAlignment.Center;heading.HorizontalAlignment=HorizontalAlignment.Left;
            heading.Margin=new(46,0,0,66);
            page.Children.Add(heading);Fade(heading);return;
        }
        if(layout!=null){page.Children.Add(layout);Refresh();return;}
        var head=Line(Label("✿   After School",25,Pink,true),Btn("＋  Add game",()=>Edit(null),Pink,"White"));
        var hint=Label("Search library…",14,Grey);hint.Margin=new(16,0,0,0);hint.IsHitTestVisible=false;
        hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        search.TextChanged+=(_,_)=>hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        var options=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Children={category,sort}};
        var settingsLink=SettingsButton();DockPanel.SetDock(settingsLink,Dock.Bottom);
        var side=PanelBox(Above(Col(head,new Grid{Children={search,hint}},options,developer),new DockPanel{Children={settingsLink,list}}),12);
        side.Width=353;
        layout=new DockPanel{Children={side,detail}};
        page.Children.Add(layout);Refresh();
    }
    void Refresh()
    {
        var term=search.Text.Trim();
        var query=games.Where(g=>(g.Title.Contains(term,StringComparison.OrdinalIgnoreCase) || g.Studio.Contains(term,StringComparison.OrdinalIgnoreCase)) &&
            (developer.SelectedIndex<=0 || (developer.SelectedIndex==1?!g.DeveloperNames().Any():g.DeveloperNames().Contains((string)developer.SelectedItem,StringComparer.OrdinalIgnoreCase))) &&
            (category.SelectedIndex==0 || (category.SelectedIndex==1?g.Favorite:g.Category==(string)category.SelectedItem)));
        var pinned=query.OrderByDescending(g=>g.Favorite);
        var rows=(sort.SelectedIndex switch{
            1=>pinned.ThenByDescending(g=>g.Title),2=>pinned.ThenByDescending(g=>g.Played),
            3=>pinned.ThenByDescending(g=>g.Added),4=>pinned.ThenByDescending(g=>g.Date),
            5=>pinned.ThenByDescending(g=>g.Playtime),
            6=>pinned.ThenBy(g=>g.Studio.Length==0).ThenBy(g=>g.Studio,StringComparer.CurrentCultureIgnoreCase).ThenBy(g=>g.Title),
            7=>pinned.ThenBy(g=>g.Studio.Length==0).ThenByDescending(g=>g.Studio,StringComparer.CurrentCultureIgnoreCase).ThenBy(g=>g.Title),
            _=>pinned.ThenBy(g=>g.Title)}).ToList();

        if(!rows.Contains(selected!)){selected=rows.FirstOrDefault();section=0;}
        list.ItemsSource=rows;
        Details();
    }
    async void WarmLibrary(object? sender,EventArgs args)
    {
        ContentRendered-=WarmLibrary;
        var covers=list.Items.Cast<Game>().Take(48).Select(g=>g.Cover).OfType<string>().Distinct().ToArray();
        foreach(var url in covers)
        {
            await Task.Delay(100);
            if(!IsVisible)return;
            try{await Vndb.Picture(url,92);}
            catch{ /* A visible row can retry later. */ }
        }
    }

    Button BuildRow(Game g)
    {
        var name=Label((g.Favorite?"♥  ":"")+g.Title,16,Navy,true);name.MaxHeight=46;name.TextTrimming=TextTrimming.CharacterEllipsis;
        var subtitle=Label(g.Studio==""?g.Category:g.Category+"  ·  "+g.Studio,13,Grey);
        subtitle.TextWrapping=TextWrapping.NoWrap;subtitle.TextTrimming=TextTrimming.CharacterEllipsis;
        var text=Col(name,subtitle);text.Width=205;text.Margin=new(8,0,0,0);
        var b=Btn(Row(Art(g.Cover,46,62),text),()=>SelectGame(g),selected==g?"#FFDEEB":"#F1F7FD");
        b.Padding=new(6);System.Windows.Automation.AutomationProperties.SetName(b,g.Title+" "+g.Studio);return b;
    }

    void SelectGame(Game game)
    {
        void Highlight(Game? item,string color)
        {
            if(item!=null && list.ItemContainerGenerator.ContainerFromItem(item) is ContentControl{Content:Button button})
                button.Background=Ink(color);
        }
        Highlight(selected,"#F1F7FD");
        selected=game;section=0;
        Highlight(game,"#FFDEEB");
        Details();
    }

    sealed class GameList:ItemsControl
    {
        public Func<Game,Button> Build=null!;
        protected override DependencyObject GetContainerForItemOverride()=>new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        protected override void PrepareContainerForItemOverride(DependencyObject container,object item)
            =>((ContentControl)container).Content=Build((Game)item);
        protected override void ClearContainerForItemOverride(DependencyObject container,object item)
            =>((ContentControl)container).Content=null;
    }
}

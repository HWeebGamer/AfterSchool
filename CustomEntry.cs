using Microsoft.Win32;
using System.Globalization;
using System.Security.Cryptography;

namespace AfterSchool;

sealed class CustomEntry
{
    readonly Window owner;
    readonly TextBox developerList=new(),date=new(),story=Paragraph();
    readonly StackPanel previews=Col(),people=Col();
    readonly List<string> screens;
    readonly List<(TextBox Name,TextBox Bio,ContentControl Portrait)> cast=[];
    readonly ContentControl cover=new();
    readonly Dictionary<string,string> pending=[];
    readonly Dictionary<string,BitmapImage> thumbnails=[];
    public StackPanel Form {get;}
    static TextBox Paragraph()=>new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=82,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    public CustomEntry(Window window,Game game)
    {
        owner=window;
        developerList.Text=string.Join("; ",game.DeveloperNames());
        date.Text=game.Date??"";
        story.Text=game.Story;
        screens=[..game.Screens];
        var fields=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,
            Children={Col(Label("Developer"),developerList),Col(Label("Release date  ·  YYYY-MM-DD"),date)}};
        fields.Children[0].SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,10,0));
        Form=Col(fields,Label("Separate multiple developers with a semicolon.",13,Grey),
            Label("Synopsis"),story,Label("Cover / library icon",15,Navy,true),cover,
            Line(Label("Previews",15,Navy,true),Btn("＋  Images",()=>Pick(true,path=>{screens.Add(path);DrawScreens();}))),previews,
            Line(Label("Characters",15,Navy,true),Btn("＋  Character",()=>AddPerson(new("","",null)))),people);
        SetImage(cover,game.Cover);
        DrawScreens();
        foreach(var p in game.Cast)AddPerson(p);
    }
    void Pick(bool multiple,Action<string> accept)
    {
        var picker=new OpenFileDialog{Multiselect=multiple,Filter="Images|*.png;*.jpg;*.jpeg;*.bmp"};
        if(picker.ShowDialog(owner)!=true)return;
        foreach(var path in picker.FileNames)
        {
            try
            {
                var bytes=File.ReadAllBytes(path);
                var thumbnail=Vndb.DecodePicture(bytes,110);
                var key="local:"+Convert.ToHexString(SHA256.HashData(bytes));
                pending[key]=path;thumbnails[key]=thumbnail;
                accept(key);
            }
            catch(Exception e){MessageBox.Show(owner,e.Message,"Cannot open image");}
        }
    }
    FrameworkElement Thumb(string key)
    {
        if(thumbnails.TryGetValue(key,out var thumbnail))
            return new Image{Width=60,Height=58,Stretch=Stretch.Uniform,Source=thumbnail};
        if(key.StartsWith("local:"))return Art(key,60,58);
        return Label("VNDB image",13,Grey);
    }
    void SetImage(ContentControl host,string? key)
    {
        host.Tag=key;
        var row=Row();
        if(key!=null)row.Children.Add(Thumb(key));
        row.Children.Add(Btn(key==null?"Choose image…":"Replace…",()=>Pick(false,path=>SetImage(host,path))));
        if(key!=null)row.Children.Add(Btn("Clear",()=>SetImage(host,null)));
        host.Content=row;
    }
    void DrawScreens()
    {
        previews.Children.Clear();
        foreach(var key in screens)
        {
            var row=Row(Thumb(key),Btn("Remove",()=>{screens.Remove(key);DrawScreens();}));
            if(pending.TryGetValue(key,out var path))row.Children.Add(Label(Path.GetFileName(path),13,Grey));
            previews.Children.Add(row);
        }
    }
    void AddPerson(Person person)
    {
        var name=new TextBox{Text=person.Name};
        var bio=Paragraph();bio.Text=person.Bio;
        var portrait=new ContentControl();SetImage(portrait,person.Portrait);
        var entry=(name,bio,portrait);cast.Add(entry);
        var card=Col();
        card.Children.Add(Line(Label("Name"),Btn("Remove",()=>{people.Children.Remove(card);cast.Remove(entry);})));
        card.Children.Add(name);card.Children.Add(Label("Description"));card.Children.Add(bio);
        card.Children.Add(Label("Portrait"));card.Children.Add(portrait);
        people.Children.Add(card);
    }
    internal static string StoreImage(string path,string key)
    {
        var bytes=File.ReadAllBytes(path);
        var hash=Convert.ToHexString(SHA256.HashData(bytes));
        if(key!="local:"+hash)throw new IOException("Image changed. Choose it again.");
        var dir=Path.Combine(Library.Root,"CustomArt");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,hash),bytes);
        return key;
    }
    public void Apply(Game game)
    {
        var release=date.Text.Trim();
        if(release!="" && !DateTime.TryParseExact(release,["yyyy","yyyy-MM","yyyy-MM-dd"],CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
            throw new InvalidDataException("Enter a year, YYYY-MM or YYYY-MM-DD, or leave the release date blank.");
        if(cast.Any(p=>string.IsNullOrWhiteSpace(p.Name.Text)))throw new InvalidDataException("Enter a name for each character or remove the empty entry.");
        string? Copy(string? key)=>key!=null && pending.TryGetValue(key,out var path)?StoreImage(path,key):key;
        var art=Copy((string?)cover.Tag);
        var shots=screens.Distinct().Select(s=>Copy(s)!).ToList();
        var profiles=cast.Select(p=>new Person(p.Name.Text.Trim(),p.Bio.Text.Trim(),Copy((string?)p.Portrait.Tag))).ToList();
        game.Custom=true;
        game.Developers=developerList.Text.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        game.Studio=string.Join(", ",game.Developers);
        game.Date=release==""?null:release;
        game.Story=story.Text.Trim();
        game.Cover=art;game.Screens=shots;game.Cast=profiles;
    }
}

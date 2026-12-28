using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace AfterSchool;

record Person(string Name,string Bio,string? Portrait);
record Match(string Id,string Title,string? Date)
{
    public override string ToString() => $"{Title}    ·    {Date ?? "Undated"}    ·    {Id}";
}
class Game
{
    public string Title {get;set;}="";
    public string Folder {get;set;}="";
    public string Exe {get;set;}="";
    public string Category {get;set;}="Backlog";
    public TimeSpan Playtime {get;set;}
    public bool BackupSaves {get;set;}
    public bool JapaneseLocale {get;set;}
    public bool Favorite {get;set;}
    public DateTime Added {get;set;}=DateTime.UtcNow;
    public DateTime? Played {get;set;}
    public string Id {get;set;}="";
    public string? Cover {get;set;}
    public string? Date {get;set;}
    public bool Custom {get;set;}
    public List<string> Developers {get;set;}=[];
    public IEnumerable<string> DeveloperNames()=>Developers.Count>0?Developers:Studio.Split(", ",StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    public string Studio {get;set;}="";
    public string Story {get;set;}="";
    public List<string> Screens {get;set;}=[];
    public List<Person> Cast {get;set;}=[];
    public Game Copy()=> (Game)MemberwiseClone();
}

static class Library
{
    public static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AfterSchool");
    static string FileName=>Path.Combine(Root,"library.json");
    public static List<Game> Load()=>File.Exists(FileName)?JsonSerializer.Deserialize<List<Game>>(File.ReadAllText(FileName))??throw new JsonException("Empty library."):[];
    public static void Save(List<Game> games)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(games));
        if(File.Exists(FileName)) File.Replace(FileName+".tmp",FileName,FileName+".bak");
        else File.Move(FileName+".tmp",FileName);
    }
}

static class Vndb
{
    static readonly HttpClient Client=new(){Timeout=TimeSpan.FromSeconds(20)};
    static Vndb()=>Client.DefaultRequestHeaders.UserAgent.ParseAdd("AfterSchool/1.0");
    static async Task<JsonArray> Query(string endpoint,object filters,string fields,int results=20,int page=1)
    {
        using var response=await Client.PostAsJsonAsync("https://api.vndb.org/kana/"+endpoint,new {filters,fields,results,page});
        if(!response.IsSuccessStatusCode)
            throw new IOException($"VNDB returned {(int)response.StatusCode}. "+(response.StatusCode==System.Net.HttpStatusCode.BadRequest?await response.Content.ReadAsStringAsync():"Please retry later."));
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!["results"]!.AsArray();
    }
    public static async Task<List<Match>> Search(string title)
    {
        var rows=await Query("vn",new[]{Regex.IsMatch(title,@"^v\d+$")?"id":"search","=",title},"title,released");
        return rows.Select(n=>new Match(n!["id"]!.ToString(),n["title"]!.ToString(),(string?)n["released"])).ToList();
    }
    static string Clean(JsonNode? node)
    {
        var s=Regex.Replace(node?.ToString()??"", @"\[spoiler\].*?(\[/spoiler\]|$)","[Spoiler hidden]",RegexOptions.Singleline|RegexOptions.IgnoreCase);
        return Regex.Replace(s,@"\[/?(url|i|b|u|s|quote|code|raw)(=[^\]]*)?\]","").Trim();
    }
    static string? Art(JsonNode? n,string field="url") =>
        n!=null && (double?)n["sexual"]==0 && (double?)n["violence"]==0 && (int?)n["votecount"]>0 ? (string?)n[field] : null;
    public static async Task Fetch(Game g,string id)
    {
        var filter=new[]{"id","=",id};
        var vn=(await Query("vn",filter,"title,released,developers.name,description,image{url,sexual,violence,votecount},screenshots{url,sexual,violence,votecount}")).Single()!;
        List<Person> cast=[];
        for(int page=1;;page++)
        {
            var rows=await Query("character",new object[]{"vn","=",filter},"name,description,image{url,sexual,violence,votecount},vns{id,role,spoiler}",100,page);
            foreach(var row in rows)
            {
                var link=row!["vns"]!.AsArray().FirstOrDefault(x=>(string?)x!["id"]==id && (int?)x["spoiler"]==0);
                if(link==null) continue;
                cast.Add(new(row["name"]!.ToString(),Clean(row["description"]),Art(row["image"])));
            }
            if(rows.Count<100) break;
            await Task.Delay(1200);
        }
        g.Id=id;
        g.Date=(string?)vn["released"];
        g.Developers=vn["developers"]!.AsArray().Select(x=>x!["name"]!.ToString()).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        g.Studio=string.Join(", ",g.Developers);
        g.Custom=false;
        g.Story=Clean(vn["description"]);
        g.Cover=Art(vn["image"]);
        g.Screens=vn["screenshots"]!.AsArray().Select(x=>Art(x)).OfType<string>().Distinct().ToList();
        g.Cast=cast;
    }
    internal static BitmapImage DecodePicture(byte[] bytes,int width)
    {
        using var stream=new MemoryStream(bytes);
        var bmp=new BitmapImage();
        bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
        bmp.StreamSource=stream;bmp.DecodePixelWidth=width;
        bmp.EndInit();bmp.Freeze();return bmp;
    }
    static readonly SemaphoreSlim Downloads=new(3);
    public static async Task<BitmapImage> Picture(string url,int width)
    {
        if(Regex.IsMatch(url,@"^local:[A-F0-9]{64}$"))
            return await Task.Run(()=>DecodePicture(File.ReadAllBytes(Path.Combine(Library.Root,"CustomArt",url[6..])),width));
        var uri=new Uri(url);
        if(uri.Scheme!="https" || uri.Host!="t.vndb.org") throw new IOException("Invalid image host");
        var dir=Path.Combine(Library.Root,"Art");
        var file=Path.Combine(dir,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url))));
        await Downloads.WaitAsync();
        try
        {
            Directory.CreateDirectory(dir);
            var bytes=File.Exists(file)?await File.ReadAllBytesAsync(file):await Client.GetByteArrayAsync(uri);
            var result=await Task.Run(()=>DecodePicture(bytes,width));
            if(!File.Exists(file)) File.WriteAllBytes(file,bytes);
            return result;
        }
        finally { Downloads.Release(); }
    }
}

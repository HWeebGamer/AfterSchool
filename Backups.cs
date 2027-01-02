using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AfterSchool;

record Snapshot(List<Game> Games,Preferences Settings,string? Background)
{
    public IEnumerable<string> Artwork()=>Games.SelectMany(g=>g.Screens.Cast<string?>()
        .Concat(g.Cast.Select(p=>p.Portrait)).Append(g.Cover))
        .OfType<string>().Where(s=>s.StartsWith("local:",StringComparison.Ordinal))
        .Select(s=>s[6..]).Distinct();
    public IEnumerable<string> Media()=>Artwork().Append(Background).OfType<string>().Distinct();
}

record RestorePoint(FileInfo File,Snapshot State)
{
    public override string ToString()=>$"{File.LastWriteTime:G}   ·   {State.Games.Count} titles";
}

static class Backups
{
    public const int Limit=10;
    public const long Budget=512L*1024*1024;
    public static string Folder=>Path.Combine(Library.Root,"Backups");
    static string MediaFolder=>Path.Combine(Folder,"Media");
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string HashFile(string path)
    {
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
    static string MediaPath(string key)
    {
        if(!Regex.IsMatch(key,@"\A[A-F0-9]{64}\z"))throw new InvalidDataException("Invalid artwork reference.");
        return Path.Combine(MediaFolder,key+".bin");
    }
    static string Original(string key)=>Path.Combine(Library.Root,"CustomArt",key);
    static void AtomicWrite(string path,byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            File.Move(tmp,path,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }

    public static RestorePoint Read(FileInfo file)
    {
        var data=File.ReadAllBytes(file.FullName);
        if(file.Name!="AfterSchool-"+Hash(data)+".json")throw new InvalidDataException("Backup checksum mismatch.");
        var state=JsonSerializer.Deserialize<Snapshot>(data)??throw new InvalidDataException("Empty backup.");
        if(state.Settings==null || state.Games==null || state.Settings.Custom!=(state.Background!=null))
            throw new InvalidDataException("Incomplete backup.");
        foreach(var key in state.Media())MediaPath(key);
        return new(file,state);
    }

    public static List<RestorePoint> History()
    {
        List<RestorePoint> points=[];
        if(!Directory.Exists(Folder))return points;
        foreach(var file in new DirectoryInfo(Folder).EnumerateFiles("AfterSchool-*.json").OrderByDescending(f=>f.LastWriteTimeUtc))
        {
            if(!Regex.IsMatch(file.Name,@"^AfterSchool-[A-F0-9]{64}\.json$"))continue;
            try{points.Add(Read(file));}
            catch(Exception e) when(e is InvalidDataException or JsonException){ /* Leave damaged files untouched. */ }
        }
        return points;
    }

    public static long Usage()=>!Directory.Exists(Folder)?0:
        new DirectoryInfo(Folder).EnumerateFiles("AfterSchool-*.json").Sum(f=>f.Length)+
        (Directory.Exists(MediaFolder)?new DirectoryInfo(MediaFolder).EnumerateFiles("*.bin").Sum(f=>f.Length):0);

    public static RestorePoint Create(byte[] library,Preferences prefs,byte[]? wallpaper,bool prune=true)
    {
        var games=JsonSerializer.Deserialize<List<Game>>(library)??throw new InvalidDataException("Invalid library.");
        if(prefs.Custom && wallpaper==null)throw new InvalidDataException("Missing custom background.");
        var snapshot=new Snapshot(games,prefs,prefs.Custom?Hash(wallpaper!):null);
        using var guard=Lock();
        foreach(var key in snapshot.Media())
        {
            var copy=MediaPath(key);
            if(File.Exists(copy) && HashFile(copy)==key)continue;
            var bytes=key==snapshot.Background?wallpaper!:File.ReadAllBytes(Original(key));
            if(Hash(bytes)!=key)throw new InvalidDataException("Custom artwork is damaged.");
            AtomicWrite(copy,bytes);
        }
        var json=JsonSerializer.SerializeToUtf8Bytes(snapshot);
        var file=Path.Combine(Folder,"AfterSchool-"+Hash(json)+".json");
        if(!File.Exists(file) || HashFile(file)!=Hash(json))AtomicWrite(file,json);
        else File.SetLastWriteTimeUtc(file,DateTime.UtcNow);
        var point=Read(new FileInfo(file));
        if(prune)Prune(point);
        return point;
    }

    static FileStream Lock()
    {
        Directory.CreateDirectory(Folder);
        return new FileStream(Path.Combine(Folder,"backup.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    // Prefer the three most recent changes, then one per day, then any remaining history.
    internal static void Prune(RestorePoint newest,long budget=Budget)
    {
        var points=History();
        var ordered=points.Prepend(newest).DistinctBy(p=>p.File.Name).ToList();
        var candidates=ordered.Take(3).Concat(ordered.DistinctBy(p=>p.File.LastWriteTime.Date))
            .Concat(ordered).DistinctBy(p=>p.File.Name);
        HashSet<string> keep=[],media=[];
        long used=0;
        foreach(var point in candidates)
        {
            if(keep.Count==Limit)break;
            var extra=point.State.Media().Except(media).ToList();
            var size=point.File.Length+extra.Sum(k=>new FileInfo(MediaPath(k)) is {Exists:true} f?f.Length:0);
            if(keep.Count>0 && used+size>budget)continue;
            used+=size;
            keep.Add(point.File.Name);
            media.UnionWith(extra);
        }
        foreach(var point in points.Where(p=>!keep.Contains(p.File.Name)))point.File.Delete();
        if(!Directory.Exists(MediaFolder))return;
        foreach(var file in new DirectoryInfo(MediaFolder).EnumerateFiles("*.bin"))
            if(Regex.IsMatch(file.Name,@"^[A-F0-9]{64}\.bin$") && !media.Contains(Path.GetFileNameWithoutExtension(file.Name)))
                file.Delete();
    }

    public static Snapshot Restore(RestorePoint point)
    {
        using var guard=Lock();
        var state=Read(point.File).State;
        foreach(var key in state.Media())
            if(HashFile(MediaPath(key))!=key)throw new InvalidDataException("Damaged backup artwork. Choose an earlier backup.");

        // Only restore content-addressed art and the three known application files.
        foreach(var key in state.Artwork())
            if(!File.Exists(Original(key)) || HashFile(Original(key))!=key)
                AtomicWrite(Original(key),File.ReadAllBytes(MediaPath(key)));
        var live=new Dictionary<string,byte[]>();
        if(state.Background!=null)live.Add(Preferences.Wallpaper,File.ReadAllBytes(MediaPath(state.Background)));
        live.Add(Path.Combine(Library.Root,"settings.json"),JsonSerializer.SerializeToUtf8Bytes(state.Settings));
        live.Add(Path.Combine(Library.Root,"library.json"),JsonSerializer.SerializeToUtf8Bytes(state.Games));
        var previous=live.Keys.ToDictionary(path=>path,path=>File.Exists(path)?File.ReadAllBytes(path):null);
        var written=new Stack<string>();
        try
        {
            foreach(var (path,bytes) in live){AtomicWrite(path,bytes);written.Push(path);}
        }
        catch
        {
            foreach(var path in written)
                if(previous[path] is byte[] bytes)AtomicWrite(path,bytes);else File.Delete(path);
            throw;
        }
        return state;
    }

    public static bool RecoverAtStartup(out List<Game> library)
    {
        library=[];
        var path=Path.Combine(Library.Root,"library.json");
        bool missing=!File.Exists(path);
        if(!missing)
        {
            try{library=Library.Load();return true;}
            catch(JsonException){}
        }
        var previous=path+".bak";
        var points=History();
        if(missing && points.Count==0 && !File.Exists(previous))return true;
        if(MessageBox.Show("The library is missing or unreadable. Recover the most recent usable backup?",
            "After School recovery",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return false;
        if(!missing)File.Copy(path,path+"."+Guid.NewGuid().ToString("N")+".damaged");
        foreach(var point in points)
        {
            try{library=Restore(point).Games;return true;}
            catch(Exception e) when(e is IOException or InvalidDataException or JsonException){ }
        }
        if(File.Exists(previous))
        {
            var data=File.ReadAllBytes(previous);
            if(JsonSerializer.Deserialize<List<Game>>(data) is {} recovered){library=recovered;AtomicWrite(path,data);return true;}
        }
        throw new IOException("No usable backup found. Check "+Folder);
    }
}

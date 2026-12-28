using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AfterSchool;

static class GameSaves
{
    const long MaxBytes=256L*1024*1024;
    static readonly string[] Names=["save","saves","savedata","save_data","save data","save-data",@"game\saves"];
    static readonly HashSet<string> Excluded=new(StringComparer.OrdinalIgnoreCase)
        {".exe",".dll",".lnk",".url",".bat",".cmd",".ps1",".js",".vbs",".scr",".com",".msi",".hta",".reg"};
    static readonly object Gate=new();

    static bool Safe(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    public static string? Detect(string root)
    {
        if(!Path.IsPathFullyQualified(root) || !Directory.Exists(root))return null;
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if(path==Path.GetPathRoot(path) || !Safe(path))return null;
        foreach(var name in Names)
        {
            var candidate=Path.Combine(path,name);
            if(Directory.Exists(candidate) && Safe(Path.GetDirectoryName(candidate)!) && Safe(candidate))
                return candidate;
        }
        return null;
    }
    public static string Folder(string root)
    {
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();
        return Path.Combine(Backups.Folder,"GameSaves",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path))));
    }
    public static List<FileInfo> History(string root)
    {
        var dir=new DirectoryInfo(Folder(root));
        return dir.Exists?dir.EnumerateFiles("Save-*.zip")
            .Where(f=>Regex.IsMatch(f.Name,@"^Save-[A-F0-9]{64}\.zip$") && Safe(f.FullName))
            .OrderByDescending(f=>f.LastWriteTimeUtc).ToList():[];
    }
    static string Hash(string file)
    {
        using var stream=File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static FileInfo? Copy(string root)
    {
        lock(Gate)
        {
            var path=Detect(root);
            if(path==null)return null;
            var dir=Folder(root);
            if(dir.StartsWith(path+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Cannot store backups inside a save folder.");
            var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,
                IgnoreInaccessible=false,MaxRecursionDepth=20};
            var files=Directory.EnumerateFiles(path,"*",options).Where(f=>!Excluded.Contains(Path.GetExtension(f)))
                .Order(StringComparer.Ordinal).Take(10001).ToArray();
            if(files.Length==0)return null;
            if(files.Length>10000 || files.Sum(f=>new FileInfo(f).Length)>MaxBytes)
                throw new IOException("Save folder exceeds 256 MiB or 10,000 files. No existing backups were removed.");
            Directory.CreateDirectory(dir);
            var temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create))
                foreach(var file in files)
                {
                    var before=new FileInfo(file);
                    var changed=before.LastWriteTimeUtc;
                    var name=Path.GetRelativePath(root,file).Replace('\\','/');
                    var entry=zip.CreateEntry(name,CompressionLevel.Fastest);
                    entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
                    using var source=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                    using var dest=entry.Open();
                    source.CopyTo(dest);
                    if(File.GetLastWriteTimeUtc(file)!=changed)throw new IOException("Save changed during backup. Retry when the game is closed.");
                }
                var hash=Hash(temp);
                var final=Path.Combine(dir,"Save-"+hash+".zip");
                if(!File.Exists(final) || Hash(final)!=hash)File.Move(temp,final,true);
                else File.SetLastWriteTimeUtc(final,DateTime.UtcNow);
                var newest=new FileInfo(final);
                var used=newest.Length;
                int count=1;
                foreach(var old in History(root).Where(f=>f.Name!=newest.Name))
                {
                    if(count>=3 || used+old.Length>MaxBytes)old.Delete();
                    else{used+=old.Length;count++;}
                }
                return newest;
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }

    // Always recover into a fresh directory, never overwrite live game files.
    public static string Recover(FileInfo file,string destination)
    {
        lock(Gate)
        {
            if(file.Name!="Save-"+Hash(file.FullName)+".zip")throw new InvalidDataException("Save archive checksum mismatch.");
            var output=Path.Combine(destination,"Recovered saves "+Guid.NewGuid().ToString("N")[..8]);
            if(Directory.Exists(output))throw new IOException("Please choose a different destination.");
            ZipFile.ExtractToDirectory(file.FullName,output);
            return output;
        }
    }
}

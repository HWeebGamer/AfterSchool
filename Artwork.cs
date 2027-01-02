using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AfterSchool;

static partial class Vndb
{
    readonly record struct ImageKey(string Root,string Url,int Width);
    static readonly Lock ArtLock=new();
    static readonly SemaphoreSlim Decoders=new(2),Downloads=new(2);
    static readonly Dictionary<ImageKey,Task<BitmapImage>> Loading=[];
    static readonly Dictionary<string,Task<byte[]>> Fetching=[];
    static readonly LinkedList<ImageKey> Recent=new();
    static readonly Dictionary<ImageKey,(BitmapImage Image,LinkedListNode<ImageKey> Node,long Size)> Ready=[];
    static long memory;
    const long MemoryLimit=64L<<20,DiskLimit=128L<<20;
    static int writes;

    public static Task<BitmapImage> Picture(string url,int width)
    {
        var key=new ImageKey(Library.Root,url,width);
        lock(ArtLock)
        {
            if(Ready.TryGetValue(key,out var hit))
            {
                Recent.Remove(hit.Node);
                Recent.AddFirst(hit.Node);
                return Task.FromResult(hit.Image);
            }
            if(Loading.TryGetValue(key,out var pending))return pending;
            return Loading[key]=Task.Run(async ()=>{
                try
                {
                    var image=await LoadPicture(key);
                    long size=(long)image.PixelWidth*image.PixelHeight*4;
                    lock(ArtLock)
                    {
                        Ready[key]=(image,Recent.AddFirst(key),size);
                        memory+=size;
                        while(memory>MemoryLimit || Ready.Count>512)
                        {
                            Ready.Remove(Recent.Last!.Value,out var old);
                            Recent.RemoveLast();
                            memory-=old.Size;
                        }
                    }
                    return image;
                }
                finally{lock(ArtLock)Loading.Remove(key);}
            });
        }
    }

    static async Task<BitmapImage> LoadPicture(ImageKey key)
    {
        var local=Regex.IsMatch(key.Url,@"\Alocal:[A-F0-9]{64}\z");
        var id=local?key.Url[6..]:Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Url)));
        var source=Path.Combine(key.Root,local?"CustomArt":"Art",id);
        var folder=Path.Combine(key.Root,"Thumbnails");
        var thumb=Path.Combine(folder,$"{id}-{key.Width}.png");
        var small=key.Width<=400;
        await Decoders.WaitAsync();
        try
        {
            if(small && File.Exists(thumb))
            {
                try{return DecodePicture(File.ReadAllBytes(thumb),key.Width);}
                catch(Exception e) when(e is IOException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException){ }
            }
            if(local || File.Exists(source))
            {
                try{return DecodeAndStore(File.ReadAllBytes(source));}
                catch(Exception e) when(!local && e is (IOException or NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException)){ }
            }
        }
        finally{Decoders.Release();}

        var bytes=await Download(key.Url,source);
        await Decoders.WaitAsync();
        try{return DecodeAndStore(bytes);}
        finally{Decoders.Release();}

        BitmapImage DecodeAndStore(byte[] bytes)
        {
            var image=DecodePicture(bytes,key.Width);
            if(small)
            {
                TryCache(thumb,stream=>{
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(image));
                    png.Save(stream);
                });
                if(Interlocked.Increment(ref writes)%32==1)Trim(folder);
            }
            return image;
        }
    }

    static Task<byte[]> Download(string url,string path)
    {
        var uri=new Uri(url);
        if(uri.Scheme!="https" || uri.Host!="t.vndb.org")throw new IOException("Invalid image host");
        lock(ArtLock)
        {
            if(Fetching.TryGetValue(path,out var pending))return pending;
            return Fetching[path]=Task.Run(async ()=>{
                await Downloads.WaitAsync();
                try
                {
                    var bytes=await Client.GetByteArrayAsync(uri);
                    TryCache(path,stream=>stream.Write(bytes));
                    return bytes;
                }
                finally{Downloads.Release();lock(ArtLock)Fetching.Remove(path);}
            });
        }
    }

    // A full or read-only cache must never prevent displaying the original.
    static void TryCache(string path,Action<Stream> write)
    {
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                using(var stream=File.Create(temp))write(stream);
                File.Move(temp,path,true);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or NotSupportedException or System.Runtime.InteropServices.COMException){ }
    }

    static void Trim(string folder)
    {
        try
        {
            long total=0;
            foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*.png").OrderByDescending(f=>f.LastWriteTimeUtc))
                if(Regex.IsMatch(file.Name,@"\A[A-F0-9]{64}-\d+\.png\z") && (total+=file.Length)>DiskLimit)
                    file.Delete();
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){ }
    }
}

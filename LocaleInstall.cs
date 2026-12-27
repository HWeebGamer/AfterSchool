using System.IO.Compression;
using System.Net.Http;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Resources;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace AfterSchool;

static class LocaleInstall
{
    internal const string Releases="https://github.com/xupefei/Locale-Emulator/releases";
    internal const string Version="2.5.0.1";
    const string Download=Releases+"/download/v"+Version+"/Locale.Emulator."+Version+".zip";
    const string Hash="808FF584426D52CC775AD6406DA00622F454BE95BD4C8FBCA42EEF4B7235AD5C";
    static string Folder=>Path.Combine(Library.Root,"LocaleEmulator",Version);
    public static string Launcher=>Path.Combine(Folder,"LEProc.exe");

    public static async Task<string> Install(CancellationToken token)
    {
        if(Directory.Exists(Folder))
            return JapaneseLauncher.Resolve(Launcher).Path;
        using var client=new HttpClient{MaxResponseContentBufferSize=8*1024*1024,Timeout=TimeSpan.FromSeconds(60)};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AfterSchool/1.0");
        using var response=await client.GetAsync(Download,token);
        response.EnsureSuccessStatusCode();
        var bytes=await response.Content.ReadAsByteArrayAsync(token);
        return await Task.Run(()=>Unpack(bytes,token),token);
    }

    internal static string Unpack(byte[] bytes,CancellationToken token)
    {
        if(Convert.ToHexString(SHA256.HashData(bytes))!=Hash)
            throw new InvalidDataException("The GitHub download failed its SHA-256 check. Nothing was installed.");
        var temp=Folder+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(temp);
        try
        {
            ZipFile.ExtractToDirectory(new MemoryStream(bytes),temp);
            ExtractLibrary(temp);
            var profile=new XElement("Profile",new XAttribute("Name","Run in Japanese"),
                new XAttribute("Guid",Guid.NewGuid()),new XAttribute("MainMenu",false),
                new XElement("Parameter",""),new XElement("Location","ja-JP"),
                new XElement("Timezone","Tokyo Standard Time"),new XElement("RunAsAdmin",false),
                new XElement("RedirectRegistry",true),new XElement("IsAdvancedRedirection",false),
                new XElement("RunWithSuspend",false));
            new XElement("LEConfig",new XElement("Profiles",profile)).Save(Path.Combine(temp,"LEConfig.xml"));
            JapaneseLauncher.Resolve(Path.Combine(temp,"LEProc.exe"));
            token.ThrowIfCancellationRequested();
            Directory.Move(temp,Folder);
            return Launcher;
        }
        finally
        {
            if(Directory.Exists(temp))Directory.Delete(temp,true);
        }
    }

    // The official installer packages LECommonLibrary.dll as a byte-array resource.
    static void ExtractLibrary(string directory)
    {
        using var pe=new PEReader(File.OpenRead(Path.Combine(directory,"LEInstaller.exe")));
        var metadata=pe.GetMetadataReader();
        var resource=metadata.ManifestResources.Select(h=>metadata.GetManifestResource(h))
            .Single(r=>metadata.GetString(r.Name)=="LEInstaller.Properties.Resources.resources");
        var offset=checked(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress+(int)resource.Offset);
        var reader=pe.GetSectionData(offset).GetReader();
        using var resources=new ResourceReader(new MemoryStream(reader.ReadBytes(reader.ReadInt32())));
        resources.GetResourceData("LECommonLibrary",out var type,out var payload);
        if(type!="ResourceTypeCode.ByteArray" || BitConverter.ToInt32(payload)!=payload.Length-4)
            throw new InvalidDataException("Missing Locale Emulator runtime.");
        File.WriteAllBytes(Path.Combine(directory,"LECommonLibrary.dll"),payload.AsSpan(4));
    }
}

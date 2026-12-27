using Microsoft.Win32;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace AfterSchool;

static partial class JapaneseLauncher
{
    public static string Detect()
    {
        const string key=@"CLSID\{C52B9871-E5E9-41FD-B84D-C5ACADBEC7AE}\InprocServer32";
        try
        {
            using var registration=Registry.ClassesRoot.OpenSubKey(key);
            if(registration?.GetValue("CodeBase") is string location &&
               Uri.TryCreate(location,UriKind.Absolute,out var uri) && uri.IsFile && !uri.IsUnc)
            {
                var path=Path.Combine(Path.GetDirectoryName(uri.LocalPath)!,"LEProc.exe");
                if(File.Exists(path))return path;
            }
        }
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException){}
        return "";
    }

    public static (string Path,string Profile) Resolve(string? configured)
    {
        var path=string.IsNullOrWhiteSpace(configured)?Detect():configured;
        if(!Path.IsPathFullyQualified(path) || !File.Exists(path) ||
            !Path.GetFileName(path).Equals("LEProc.exe",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose Locale Emulator’s LEProc.exe in Settings.");
        var directory=Path.GetDirectoryName(path)!;
        foreach(var file in new[]{"LEConfig.xml","LECommonLibrary.dll","LoaderDll.dll","LocaleEmulator.dll"})
            if(!File.Exists(Path.Combine(directory,file)))throw new IOException($"Missing {file}. Choose a complete Locale Emulator installation in Settings.");
        var profile=XDocument.Load(Path.Combine(directory,"LEConfig.xml")).Descendants("Profile")
            .Where(x=>string.Equals((string?)x.Element("Location"),"ja-JP",StringComparison.OrdinalIgnoreCase)
                && bool.TryParse((string?)x.Element("RunAsAdmin"),out var admin) && !admin
                && !string.Equals((string?)x.Element("RunWithSuspend"),"true",StringComparison.OrdinalIgnoreCase)
                && Guid.TryParse((string?)x.Attribute("Guid"),out _))
            .OrderByDescending(x=>(string?)x.Attribute("Name")=="Run in Japanese")
            .FirstOrDefault();
        if(profile==null)throw new IOException("Create a non-admin Japanese (ja-JP) profile in Locale Emulator, then retry.");
        return (path,profile.Attribute("Guid")!.Value);
    }
    static void CheckTarget(string exe)
    {
        using var file=File.OpenRead(exe);
        using var pe=new PEReader(file);
        if(pe.PEHeaders.CoffHeader.Machine!=Machine.I386)
            throw new NotSupportedException("Locale Emulator requires a 32-bit Windows game. Choose the game's x86 executable in Edit or turn off Japanese locale.");
    }
}

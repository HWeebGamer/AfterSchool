using System;
using System.Net;
using System.Net.Http;
using System.IO;
using System.Threading;
using System.Security.Cryptography;
using AfterSchoolUpdates;

class UpdateChecks
{
    static void Main(string[] args)
    {
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"AfterSchoolUpgrade-"+Guid.NewGuid())).FullName;
        var target=Path.Combine(root,"AfterSchool.exe");
        var next=Path.Combine(root,"candidate.exe");
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        using(var client=new HttpClient())
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AfterSchoolUpdater/1.0");
            var release=Release.Latest(client,CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("Downloading "+release.tag_name);
            release.Download(client,target,n=>{},CancellationToken.None).GetAwaiter().GetResult();
            release.Verify(target);
            if(args.Length==0)return;
            var old=Release.Installed(target);
            File.Copy(args[0],next);
            var asset=new Asset{name="AfterSchool.exe",size=new FileInfo(next).Length};
            using(var file=File.OpenRead(next))
            using(var hash=SHA256.Create())
                asset.digest="sha256:"+BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
            var candidate=new Release{tag_name="v"+Release.Installed(next),assets=new[]{asset}};
            candidate.Validate();
            var digest=asset.digest;
            asset.digest="sha256:"+new string('0',64);
            try{candidate.Replace(target,next,old);throw new Exception("Bad hash accepted");}
            catch(InvalidDataException){Console.WriteLine("Invalid digest rejected");}
            asset.digest=digest;
            var backup=candidate.Replace(target,next,old);
            candidate.Verify(target);
            release.Verify(backup);
            var duplicate=backup+"."+Guid.NewGuid().ToString("N");
            var extra=backup+"."+Guid.NewGuid().ToString("N");
            File.Copy(backup,duplicate);File.Copy(backup,extra);
            var personal=target+".v0.9.0.bak";
            File.WriteAllText(personal,"unrelated");
            Release.TrimBackups(target,backup);
            if(!File.Exists(backup) || File.Exists(duplicate)==File.Exists(extra) || !File.Exists(personal))
                throw new Exception("Updater backup rotation failed");
            Console.WriteLine("Upgrade and backup verified for "+old+" to "+Release.Installed(target));
        }
    }
}

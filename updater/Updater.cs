using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyVersion("1.0.2.0")]
[assembly:System.Reflection.AssemblyProduct("After School Updater")]

namespace AfterSchoolUpdates
{
    [DataContract]
    class Asset
    {
        [DataMember] public string name {get;set;}
        [DataMember] public string digest {get;set;}
        [DataMember] public long size {get;set;}
    }

    [DataContract]
    class Release
    {
        const string Repo="HWeebGamer/AfterSchool";
        [DataMember] public string tag_name {get;set;}
        [DataMember] public Asset[] assets {get;set;}
        [DataMember] public bool draft {get;set;}
        [DataMember] public bool prerelease {get;set;}
        internal Version Version;
        internal Asset FileAsset;

        internal static async Task<Release> Latest(HttpClient client,CancellationToken token)
        {
            using(var response=await client.GetAsync("https://api.github.com/repos/"+Repo+"/releases/latest",token))
            {
                response.EnsureSuccessStatusCode();
                using(var stream=await response.Content.ReadAsStreamAsync())
                {
                    var result=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);
                    result.Validate();
                    return result;
                }
            }
        }

        internal void Validate()
        {
            if(draft || prerelease || tag_name==null || !tag_name.StartsWith("v") ||
               !System.Version.TryParse(tag_name.Substring(1),out Version) || Version.Build<0 ||
               tag_name!="v"+Version.ToString(3))
                throw new InvalidDataException("Unexpected GitHub release version.");
            FileAsset=assets.SingleOrDefault(a=>a.name=="AfterSchool.exe");
            if(FileAsset==null || FileAsset.digest==null || !FileAsset.digest.StartsWith("sha256:") ||
               FileAsset.digest.Length!=71 || FileAsset.size<=0 || FileAsset.size>300000000)
                throw new InvalidDataException("The release is missing a verifiable AfterSchool.exe.");
        }

        internal static Version Installed(string path)
        {
            var info=FileVersionInfo.GetVersionInfo(path);
            if(info.ProductName!="AfterSchool" || info.OriginalFilename!="AfterSchool.dll")
                throw new InvalidDataException("Choose the existing After School application.");
            return new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);
        }

        internal async Task Download(HttpClient client,string temp,Action<int> progress,CancellationToken token)
        {
            var url="https://github.com/"+Repo+"/releases/download/"+tag_name+"/AfterSchool.exe";
            using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token))
            {
                response.EnsureSuccessStatusCode();
                using(var stream=await response.Content.ReadAsStreamAsync())
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                {
                    var buffer=new byte[81920];
                    int read;
                    while((read=await stream.ReadAsync(buffer,0,buffer.Length,token))>0)
                    {
                        if(output.Position+read>FileAsset.size)throw new InvalidDataException("Unexpected download size.");
                        await output.WriteAsync(buffer,0,read,token);
                        progress((int)(100*output.Position/FileAsset.size));
                    }
                }
            }
        }

        internal void Verify(string temp)
        {
            using(var stream=File.OpenRead(temp))
            using(var hasher=SHA256.Create())
            {
                var hash=BitConverter.ToString(hasher.ComputeHash(stream)).Replace("-","");
                if(stream.Length!=FileAsset.size || !String.Equals("sha256:"+hash,FileAsset.digest,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 verification failed. Your current app was left in place.");
            }
            if(Installed(temp)!=Version)throw new InvalidDataException("The downloaded app version does not match GitHub.");
        }

        // Keep the last two updater-created rollback copies, never arbitrary .bak files.
        internal static void TrimBackups(string target,string newest)
        {
            try
            {
                var prefix=Path.GetFileName(target)+".v";
                var pattern="^"+System.Text.RegularExpressions.Regex.Escape(prefix)+@"(\d+\.\d+\.\d+)\.bak(?:\.[0-9a-f]{32})?$";
                int kept=1;
                foreach(var file in new DirectoryInfo(Path.GetDirectoryName(target)).EnumerateFiles(prefix+"*.bak*").OrderByDescending(f=>f.LastWriteTimeUtc))
                {
                    var match=System.Text.RegularExpressions.Regex.Match(file.Name,pattern);
                    if(!match.Success || String.Equals(file.FullName,newest,StringComparison.OrdinalIgnoreCase) ||
                       (file.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    try
                    {
                        if(Installed(file.FullName).ToString()!=match.Groups[1].Value)continue;
                        if(kept++>=2)file.Delete();
                    }
                    catch(InvalidDataException){}
                }
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            catch(System.ComponentModel.Win32Exception){}
        }

        internal string Replace(string target,string temp,Version previous)
        {
            Verify(temp);
            if(Installed(target)!=previous || Version<=previous)
                throw new InvalidOperationException("The installed version changed. Check again.");
            var backup=target+".v"+previous+".bak";
            if(File.Exists(backup))backup+="."+Guid.NewGuid().ToString("N");
            File.Replace(temp,target,backup);
            return backup;
        }
    }

    sealed class Updater:Form
    {
        readonly Label status=new Label{Dock=DockStyle.Fill,Padding=new Padding(15),TextAlign=ContentAlignment.MiddleLeft};
        readonly ProgressBar bar=new ProgressBar{Dock=DockStyle.Bottom,Height=8};
        readonly CancellationTokenSource cancel=new CancellationTokenSource();
        readonly string[] args;
        bool running=true;

        [STAThread]
        static void Main(string[] args)
        {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();
            Application.Run(new Updater(args));
        }

        Updater(string[] args)
        {
            this.args=args;
            Text="After School  ·  Software update";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Segoe UI",10);
            ClientSize=new Size(470,115);
            MaximizeBox=false;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            Controls.Add(status);Controls.Add(bar);
            Shown+=Check;
            FormClosing+=(s,e)=>{if(running){e.Cancel=true;cancel.Cancel();}};
        }

        string Target()
        {
            if(args.Length==2 && args[0]=="--app")return Path.GetFullPath(args[1]);
            var adjacent=Path.Combine(Application.StartupPath,"AfterSchool.exe");
            if(File.Exists(adjacent))return adjacent;
            using(var picker=new OpenFileDialog{Title="Select your current AfterSchool.exe",Filter="After School|*.exe"})
                return picker.ShowDialog(this)==DialogResult.OK?picker.FileName:null;
        }

        static Process FindRunning(string path)
        {
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            {
                try{if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return p;}
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){}
                p.Dispose();
            }
            return null;
        }

        async void Check(object sender,EventArgs e)
        {
            string temp=null;
            try
            {
                var path=Target();
                if(path==null)return;
                var current=Release.Installed(path);
                status.Text="After School v"+current+"   ·   Checking GitHub…";
                using(var client=new HttpClient())
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("AfterSchoolUpdater/1.0");
                    cancel.CancelAfter(TimeSpan.FromMinutes(5));
                    var release=await Release.Latest(client,cancel.Token);
                    if(release.Version<=current)
                    {
                        MessageBox.Show(this,"After School v"+current+" is up to date.",Text);
                        return;
                    }
                    if(MessageBox.Show(this,"Update v"+current+" to "+release.tag_name+"?\n\n"+path+
                        "\n\nAfter School will close and restart. The previous EXE will be backed up.",Text,
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                    temp=path+"."+Guid.NewGuid().ToString("N")+".exe";
                    status.Text="Downloading "+release.tag_name+"…";
                    await release.Download(client,temp,n=>bar.Value=n,cancel.Token);
                    status.Text="Verifying download…";
                    await Task.Run(()=>release.Verify(temp));
                    cancel.Token.ThrowIfCancellationRequested();
                    using(var app=FindRunning(path))
                    {
                        if(app!=null)
                        {
                            status.Text="Waiting for After School to close…";
                            if(!app.HasExited)app.CloseMainWindow();
                            if(!await Task.Run(()=>app.WaitForExit(15000)))
                                throw new IOException("After School is still running. Close it and try again.");
                        }
                    }
                    cancel.Token.ThrowIfCancellationRequested();
                    var backup=release.Replace(path,temp,current);
                    temp=null;
                    try{Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false});}
                    catch{File.Replace(backup,path,null);throw;}
                    Release.TrimBackups(path,backup);
                }
            }
            catch(OperationCanceledException){if(!cancel.IsCancellationRequested)MessageBox.Show(this,"The update request timed out. Please try again.",Text);}
            catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            finally
            {
                if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
                running=false;Close();
            }
        }
    }
}

using System.Text.Json;
using System.Security.Cryptography;

namespace AfterSchool;
static class BackupChecks
{
    public static void Run()
    {
        var root=Library.Root;
        Library.Root=Path.Combine(root,"Backup test");
        try
        {
            Directory.CreateDirectory(Library.Root);
            var art=File.ReadAllBytes("start.png");
            var hash=Convert.ToHexString(SHA256.HashData(art));
            var key=CustomEntry.StoreImage("start.png","local:"+hash);
            var settings=new Preferences(true,true,false);
            Game g=new(){Title="Initial",Favorite=true,BackupSaves=true,Playtime=TimeSpan.FromMinutes(75),Cover=key,
                Screens=[key],Cast=[new Person("Character","Description",key)]};
            byte[] Data()=>JsonSerializer.SerializeToUtf8Bytes(new[]{g});
            RestorePoint Save()=>Backups.Create(Data(),settings,art);
            var point=Save();Save();
            if(Backups.History().Count!=1 || Backups.Usage()>art.Length+10000)throw new Exception("Artwork duplicated");
            Library.Save([]);
            new Preferences().Save(null);
            var original=Path.Combine(Library.Root,"CustomArt",hash);
            File.WriteAllText(original,"damaged");
            Backups.Restore(point);
            var restored=Library.Load().Single();
            if(!restored.Favorite || !restored.BackupSaves || restored.Playtime!=g.Playtime || Preferences.Load()!=settings ||
               !File.ReadAllBytes(original).SequenceEqual(art) || !File.ReadAllBytes(Preferences.Wallpaper).SequenceEqual(art))
                throw new Exception("Restore failed");
            var unrelated=Path.Combine(Backups.Folder,"user.json");
            File.WriteAllText(unrelated,"unrelated");
            for(int i=0;i<13;i++)
            {
                g.Title="Update "+i;
                point=Save();
            }
            if(Backups.History().Count!=10 || !File.Exists(unrelated))throw new Exception("History retention failed");
            Backups.Prune(point,1);
            if(Backups.History().Count!=1 || !File.Exists(point.File.FullName))throw new Exception("Size limit failed");
            File.WriteAllText(point.File.FullName,"bad checksum");
            try{Backups.Restore(point);throw new Exception("Invalid backup accepted");}catch(InvalidDataException){}
            if(Library.Load().Single().Title!="Initial")throw new Exception("Bad backup overwrote live files");
            Save();
            var folder=Path.Combine(Library.Root,"Example Game");
            var saveDir=Directory.CreateDirectory(Path.Combine(folder,"game","saves")).FullName;
            File.WriteAllText(Path.Combine(folder,"private.txt"),"outside save folder");
            File.WriteAllText(Path.Combine(saveDir,"ignore.exe"),"excluded");
            var slot=Path.Combine(saveDir,"slot1.save");
            for(int i=0;i<5;i++)
            {
                File.WriteAllText(slot,i.ToString());
                GameSaves.Copy(folder);
            }
            GameSaves.Copy(folder);
            var history=GameSaves.History(folder);
            if(history.Count!=3)throw new Exception("Save rotation failed");
            var output=GameSaves.Recover(history.Last(),Library.Root);
            var files=Directory.GetFiles(output,"*",SearchOption.AllDirectories);
            if(files.Length!=1 || File.ReadAllText(files.Single())!="2" || File.ReadAllText(slot)!="4")throw new Exception("Save recovery failed");
            File.AppendAllText("check.log","Backup restore, integrity, deduplication, storage limits and save rotation passed\n");
        }
        finally{Library.Root=root;}
    }
}

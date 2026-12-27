namespace AfterSchool;

static partial class JapaneseLauncher
{
    public static async Task<Process> Start(string exe,string? configured=null)
    {
        CheckTarget(exe);
        var (launcher,profile)=Resolve(configured);
        var name=Path.GetFileNameWithoutExtension(exe);
        var previous=new HashSet<int>();
        foreach(var p in Process.GetProcessesByName(name))
            using(p)previous.Add(p.Id);

        var info=new ProcessStartInfo(launcher){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
        info.ArgumentList.Add("-runas");
        info.ArgumentList.Add(profile);
        info.ArgumentList.Add(exe);
        using var helper=Process.Start(info)??throw new IOException("Could not start Locale Emulator.");
        // LEProc returns before the game closes. Only track a newly started copy of this exact executable.
        var wait=Stopwatch.StartNew();
        while(wait.Elapsed<TimeSpan.FromSeconds(12))
        {
            Process? game=null;
            foreach(var p in Process.GetProcessesByName(name))
            {
                try
                {
                    if(game==null && !previous.Contains(p.Id) && string.Equals(p.MainModule?.FileName,exe,StringComparison.OrdinalIgnoreCase))
                    {
                        game=p;
                        continue;
                    }
                }
                catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
                p.Dispose();
            }
            if(game!=null)return game;
            if(helper.HasExited && helper.ExitCode!=0)
                throw new IOException($"Locale Emulator exited with code {helper.ExitCode}. Check the selected game executable.");
            await Task.Delay(100);
        }
        throw new IOException("Could not detect the game after Japanese locale launch. Select the game EXE directly and check the Japanese profile in Locale Emulator. Playtime tracking has not started.");
    }
}

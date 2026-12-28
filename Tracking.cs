using System.Windows.Threading;
namespace AfterSchool;

partial class Home
{
    sealed record Session(Process Process,TimeSpan Previous,Stopwatch Watch);
    readonly Dictionary<Game,Session> sessions=[];
    readonly DispatcherTimer ticker=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly Stopwatch checkpoint=new();
    TextBlock? clockLabel;

    static string Duration(TimeSpan t)=>$"{(long)t.TotalHours}h {t.Minutes:00}m {t.Seconds:00}s";
    string TimeText(Game game)
    {
        var text="Playtime   "+Duration(game.Playtime);
        if(sessions.TryGetValue(game,out var session))
            text+="     •     This session   "+Duration(session.Watch.Elapsed);
        return text;
    }
    void SetupTracking()
    {
        ticker.Tick+=(_,_)=>Tick();
        Closing+=(_,e)=>{
            if(starting){e.Cancel=true;return;}
            Tick();
            if(sessions.Count==0)return;
            if(MessageBox.Show(this,"A game is running. Close After School and stop tracking? The game will stay open.",
                "Playtime",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
            {e.Cancel=true;return;}
            Tick();
            foreach(var game in sessions.Keys)QueueSaves(game);
            if(!Save())e.Cancel=true;
        };
        Closed+=(_,_)=>{
            ticker.Stop();
            foreach(var s in sessions.Values)s.Process.Dispose();
        };
    }
    void Tick()
    {
        if(sessions.Count==0)return;
        bool ended=false;
        foreach(var (game,session) in sessions.ToArray())
        {
            var elapsed=session.Watch.Elapsed;
            if(session.Process.HasExited)
            {
                try
                {
                    var runtime=session.Process.ExitTime.ToUniversalTime()-session.Process.StartTime.ToUniversalTime();
                    if(runtime>=TimeSpan.Zero && runtime<=elapsed+TimeSpan.FromSeconds(1))elapsed=runtime;
                }
                catch(System.ComponentModel.Win32Exception){ }
                catch(InvalidOperationException){ }
                session.Process.Dispose();
                sessions.Remove(game);QueueSaves(game);
                ended=true;
            }
            game.Playtime=session.Previous+elapsed;
        }
        if(sessions.Count==0)ticker.Stop();
        if(selected!=null && clockLabel!=null)clockLabel.Text=TimeText(selected);
        if(ended || checkpoint.Elapsed>=TimeSpan.FromSeconds(30))
        {
            checkpoint.Restart();Save(periodic:!ended);
            if(ended || sort.SelectedIndex==5)Refresh();
        }
    }
    void Track(Game game,Process process)
    {
        sessions.Add(game,new(process,game.Playtime,Stopwatch.StartNew()));
        if(!ticker.IsEnabled){checkpoint.Restart();ticker.Start();}
        game.Played=DateTime.UtcNow;Save();Refresh();
    }
    bool starting;
    async void Play(Game g)
    {
        if(starting || sessions.ContainsKey(g))return;
        if(!File.Exists(g.Exe)){MessageBox.Show(this,"Choose your game's executable in Edit.");Edit(g);return;}
        try
        {
            if(g.JapaneseLocale){starting=true;Refresh();}
            var process=g.JapaneseLocale?await JapaneseLauncher.Start(Path.GetFullPath(g.Exe),prefs.LocaleEmulator):Process.Start(new ProcessStartInfo(g.Exe){WorkingDirectory=Path.GetDirectoryName(g.Exe),UseShellExecute=false});
            if(process!=null && !Dispatcher.HasShutdownStarted)Track(g,process);
        }
        catch(Exception e){MessageBox.Show(this,e.Message,"Launch failed");}
        finally{if(starting){starting=false;Refresh();}}
    }
}

namespace AfterSchool;
partial class Home
{
    class DetailHeight:System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type t,object p,System.Globalization.CultureInfo c)=>Math.Max(400,(double)value*.83);
        public object ConvertBack(object value,Type t,object p,System.Globalization.CultureInfo c)=>throw new NotSupportedException();
    }
    int previewGeneration;
    async Task WarmDetails(Game game,int generation)
    {
        await Task.Delay(450);
        if(!IsVisible || generation!=previewGeneration)return;
        var pictures=game.Screens.Select(url=>(Url:url,Width:390))
            .Concat(game.Cast.Select(p=>p.Portrait).OfType<string>().Select(url=>(Url:url,Width:172)));
        foreach(var (url,width) in pictures.Distinct())
        {
            if(!IsVisible || generation!=previewGeneration)return;
            try{await Vndb.Picture(url,width);}
            catch{ /* The gallery can retry later. */ }
            await Task.Delay(200);
        }
    }
    void Details()
    {
        int generation=++previewGeneration;
        if(selected is not Game g){detail.Content=null;return;}
        if(section==0)_=WarmDetails(g,generation);
        var heart=Btn(g.Favorite?"♥":"♡",()=>{g.Favorite=!g.Favorite;if(!Save())g.Favorite=!g.Favorite;Refresh();},"#FFE5EF",Pink);
        heart.ToolTip="Toggle favorite";
        var active=sessions.ContainsKey(g);
        var edit=Btn("Edit",()=>Edit(g));edit.IsEnabled=!active && !starting;
        var play=Btn(active?"Running":starting?"Starting…":"▶  Play",()=>Play(g),Pink,"White");play.IsEnabled=!active && !starting;
        var tools=Row(heart,edit,play);
        var title=Label(g.Title,25,Navy,true);title.MaxHeight=72;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var meta=Label(string.Join("   ·   ",new[]{g.Studio,g.Date,g.Category,g.JapaneseLocale?"Japanese locale":null}.Where(s=>!string.IsNullOrEmpty(s))),14,Grey);
        meta.MaxHeight=40;
        var tabs=Row();
        foreach(var (caption,i) in new[]{"Overview","Previews","Characters"}.Select((s,i)=>(s,i)))
            tabs.Children.Add(Btn(caption,()=>{section=i;Details();},section==i?Blue:"#E8F4FF",section==i?"White":Navy));
        clockLabel=Label(TimeText(g),14,Blue,true);
        var header=Col(Line(title,tools),meta,clockLabel,tabs);
        var content=Col();content.Margin=new(0,12,0,0);
        if(section==0)
        {
            var story=Label(g.Story.Length>0?g.Story:g.Id==""?"Choose Edit to add a synopsis or search VNDB.":"No synopsis available.",15);
            story.LineHeight=24;story.Margin=new(14,0,4,10);
            var cover=Art(g.Cover,134,185);cover.VerticalAlignment=VerticalAlignment.Top;
            content.Children.Add(new DockPanel{Children={cover,story}});
            content.Children.Add(Label(g.Played.HasValue?"Last played  "+g.Played.Value.ToLocalTime().ToString("g"):"Not played yet",13,Grey));
            var actions=Row(Btn("Open folder",()=>Open(g.Folder)));
            if(g.Id!="")actions.Children.Add(Btn("VNDB  ↗",()=>Open("https://vndb.org/"+g.Id)));
            content.Children.Add(actions);
        }
        if(section==1)
        {
            var gallery=new WrapPanel();
            foreach(var url in g.Screens)
            {
                var b=Btn(Art(url,195,112),()=>Preview(g,url),"White");
                b.Padding=new(2);gallery.Children.Add(b);
            }
            content.Children.Add(gallery);
            if(g.Screens.Count==0)content.Children.Add(Label("No previews available."));
        }
        if(section==2)
        {
            foreach(var person in g.Cast)
            {
                var portrait=Art(person.Portrait,86,104);portrait.VerticalAlignment=VerticalAlignment.Top;portrait.Margin=new(0,6,10,0);
                var bio=Label(person.Bio==""?"No description available.":person.Bio);
                bio.LineHeight=22;
                content.Children.Add(PanelBox(new DockPanel{Children={portrait,Col(Label(person.Name,18,Blue,true),bio)}},10,"#ECF6FF"));
            }
            if(g.Cast.Count==0)content.Children.Add(Label("No character entries available."));
        }
        Fade(content);
        var panel=PanelBox(Above(header,Scroll(content)));
        panel.SetBinding(MaxHeightProperty,new System.Windows.Data.Binding("ActualHeight"){Source=page,Converter=new DetailHeight()});
        panel.VerticalAlignment=VerticalAlignment.Bottom;
        detail.Content=panel;
    }
    void Preview(Game g,string url)
    {
        var w=new Window{Owner=this,Width=860,Height=570,Title=g.Title,Background=Ink("#152A43"),WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var img=new Image{Stretch=Stretch.Uniform};
        var index=g.Screens.IndexOf(url);
        void Display(int step)
        {
            index=(index+step+g.Screens.Count)%g.Screens.Count;
            img=new Image{Stretch=Stretch.Uniform};
            Fill(img,g.Screens[index],1600);Fade(img);
            var controls=Row(Btn("‹  Previous",()=>Display(-1)),Label($"{index+1} / {g.Screens.Count}",15,"White"),Btn("Next  ›",()=>Display(1)));
            controls.HorizontalAlignment=HorizontalAlignment.Center;
            DockPanel.SetDock(controls,Dock.Bottom);w.Content=new DockPanel{Children={controls,img}};
        }
        w.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)w.Close();};
        Display(0);w.ShowDialog();
    }
    bool Save(bool periodic=false)
    {
        try{Library.Save(games);QueueLibrary(periodic);return true;}
        catch(Exception e){MessageBox.Show(this,e.Message,"Could not save library");return false;}
    }
}

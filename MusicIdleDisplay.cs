using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public partial class Desk {
    const string IdleMusicModeKey="music-inactive-mode",IdleMusicFallbackKey="music-inactive-fallback";
    sealed class IdleMusicView {
        public Window Window;
        public Border Frame;
        public StackPanel Player,Readout;
        public TextBlock Primary,Secondary,Tertiary;
        public Image Glyph;
        public string Mode="keep";
    }
    readonly Dictionary<string,IdleMusicView> idleMusicViews=new Dictionary<string,IdleMusicView>(StringComparer.Ordinal);

    static string MusicInactiveOption(Placement pos,string key){
        string value;
        return pos!=null&&pos.Extra!=null&&pos.Extra.Values!=null&&pos.Extra.Values.TryGetValue(key,out value)?value:"";
    }
    static string MusicInactiveBehavior(Placement pos){
        var mode=MusicInactiveOption(pos,IdleMusicModeKey);
        return mode=="hide"||mode=="replace"?mode:"keep";
    }
    static string MusicInactiveFallback(Placement pos){
        return MusicInactiveOption(pos,IdleMusicFallbackKey)=="clock"?"clock":"weather";
    }
    static string IdleMusicMode(Placement pos,bool playerAvailable){
        if(playerAvailable)return "keep";
        var choice=MusicInactiveBehavior(pos);
        return choice=="replace"?MusicInactiveFallback(pos):choice;
    }
    // presentedMedia survives the short metadata handoff when Windows swaps sessions between tracks.
    bool MusicPlayerAvailable { get { return session!=null||presentedMedia!=null; } }
    bool TileHiddenByMusicIdle(string id,Placement pos){
        return WidgetKind(id)=="music"&&IdleMusicMode(pos,MusicPlayerAvailable)=="hide";
    }
    bool IdleMusicUses(string kind){
        if(MusicPlayerAvailable||WidgetsSuppressed)return false;
        foreach(var id in idleMusicViews.Keys){
            Placement pos;
            if(p.Layout.TryGetValue(id,out pos)&&pos!=null&&pos.Visible&&IdleMusicMode(pos,false)==kind)return true;
        }
        return false;
    }
    static void CopyMusicInactiveBehavior(Placement source,Placement target){
        var mode=MusicInactiveBehavior(source);
        if(mode!="keep")target.Extra.Values[IdleMusicModeKey]=mode;
        if(MusicInactiveOption(source,IdleMusicFallbackKey)=="clock")target.Extra.Values[IdleMusicFallbackKey]="clock";
    }

    void AddMusicInactiveOptions(StackPanel host,Placement draft){
        host.Children.Add(StudioTitle(L("Когда нет плеера","When no media player is open"),14));
        var mode=new ComboBox{Name="MusicIdleBehavior",Margin=new Thickness(0,4,0,9),ItemsSource=new[]{
            L("Оставить плеер","Keep the player"),L("Скрыть виджет","Hide the widget"),L("Показать другой виджет","Show another widget")}};
        var fallbackLabel=GuideText(L("Что показать вместо плеера","Show instead of the player"),11,StudioMuted);
        var fallback=new ComboBox{Name="MusicIdleFallback",Margin=new Thickness(0,4,0,9),ItemsSource=new[]{L("Погода","Weather"),L("Часы","Clock")}};
        System.Windows.Automation.AutomationProperties.SetName(mode,L("Когда нет плеера","When no media player is open"));
        System.Windows.Automation.AutomationProperties.SetName(fallback,L("Что показать вместо плеера","Show instead of the player"));
        var current=MusicInactiveBehavior(draft);mode.SelectedIndex=current=="hide"?1:current=="replace"?2:0;
        fallback.SelectedIndex=MusicInactiveFallback(draft)=="clock"?1:0;
        Action update=()=>{
            var visibility=ShowIf(mode.SelectedIndex==2);fallback.Visibility=visibility;fallbackLabel.Visibility=visibility;
        };
        mode.SelectionChanged+=(sender,args)=>{
            if(mode.SelectedIndex<0)return;
            draft.Extra.Values[IdleMusicModeKey]=mode.SelectedIndex==1?"hide":mode.SelectedIndex==2?"replace":"keep";update();
        };
        fallback.SelectionChanged+=(sender,args)=>{if(fallback.SelectedIndex>=0)draft.Extra.Values[IdleMusicFallbackKey]=fallback.SelectedIndex==1?"clock":"weather";};
        host.Children.Add(mode);host.Children.Add(fallbackLabel);host.Children.Add(fallback);
        host.Children.Add(GuideText(L("Пауза не скрывает виджет. Скрытие или замена сработает только без подключённого плеера.",
            "Pausing keeps the music widget visible. It hides or changes only while no player is connected."),11,StudioMuted));
        update();
    }
    void RegisterIdleMusicView(string id,Window window,Border frame,StackPanel player){
        if(WidgetKind(id)!="music")return;
        var view=new IdleMusicView{Window=window,Frame=frame,Player=player};
        idleMusicViews[id]=view;
        window.Closed+=(sender,args)=>{
            IdleMusicView current;
            if(idleMusicViews.TryGetValue(id,out current)&&ReferenceEquals(current,view))idleMusicViews.Remove(id);
        };
    }
    void BuildIdleMusicReadout(IdleMusicView view,string kind){
        var host=new StackPanel{Name="IdleMusicReplacement",VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true};
        view.Glyph=null;view.Primary=null;view.Secondary=null;view.Tertiary=null;
        if(kind=="weather"){
            view.Secondary=Metric(host,13);
            var row=new DockPanel();host.Children.Add(row);
            view.Glyph=NewWeatherGlyph();DockPanel.SetDock(view.Glyph,Dock.Left);row.Children.Add(view.Glyph);
            view.Primary=Label("",27,white);view.Primary.FontWeight=FontWeights.SemiBold;view.Primary.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(view.Primary);
            view.Tertiary=Metric(host,11);
        }else{
            view.Primary=Metric(host,40);view.Primary.FontWeight=FontWeights.SemiBold;view.Primary.TextAlignment=TextAlignment.Center;
            view.Secondary=Metric(host,13);view.Secondary.TextAlignment=TextAlignment.Center;
            view.Tertiary=Metric(host,12);view.Tertiary.TextAlignment=TextAlignment.Center;
        }
        view.Readout=host;view.Frame.Child=host;
    }
    void PaintIdleMusicReadout(IdleMusicView view,Placement pos){
        if(view.Readout==null||view.Frame.Child!=view.Readout)return;
        var ink=WidgetBrush(pos,"text",ThemeWidgetInk(pos));var accent=ThemeWidgetAccent(pos);
        if(view.Mode=="weather"){
            Placement style;
            if(!p.Layout.TryGetValue("weather",out style)||style==null)style=new Placement();
            PaintWeatherGlyph(view.Glyph,style);
            view.Primary.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
            view.Secondary.Text=String.IsNullOrEmpty(p.City)?L("Выбери город","Choose a city"):p.City;
            view.Tertiary.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString(L("dd.MM HH:mm","dd MMM HH:mm"),UiCulture);
        }else{
            Placement style;
            if(!p.Layout.TryGetValue("clock",out style)||style==null)style=new Placement();
            PaintClockCaptions(style,DateTime.Now,view.Primary,view.Secondary,view.Tertiary);
        }
        view.Primary.Foreground=ink;view.Secondary.Foreground=ink;view.Tertiary.Foreground=accent;
    }
    void RefreshIdleMusicReadouts(){
        foreach(var pair in idleMusicViews){
            Placement pos;
            if(p.Layout.TryGetValue(pair.Key,out pos)&&pos!=null&&pos.Visible)PaintIdleMusicReadout(pair.Value,pos);
        }
    }
    bool ApplyIdleMusicAppearance(string id,IdleMusicView view,Placement pos,bool playerAvailable){
        string next=IdleMusicMode(pos,playerAvailable);
        if(view.Mode==next)return false;
        bool readoutActive=view.Readout!=null;
        view.Mode=next;
        if(next=="clock"||next=="weather"){
            BuildIdleMusicReadout(view,next);
            SizeTileContent(id,view.Window,view.Frame,view.Readout,pos);
            PaintIdleMusicReadout(view,pos);
            return true;
        }
        if(readoutActive){
            view.Frame.Child=view.Player;view.Readout=null;view.Glyph=null;view.Primary=view.Secondary=view.Tertiary=null;
            ApplyWidgetTheme(id,view.Window);
        }
        return true;
    }
    void RefreshMusicInactivity(bool updateReadouts=true){
        if(IsDesignSelfTest||quitting)return;
        bool requireTimedReadout=false;
        foreach(var pair in idleMusicViews.ToArray()){
            Placement pos;if(!p.Layout.TryGetValue(pair.Key,out pos)||pos==null)continue;
            var view=pair.Value;
            bool changed=!WidgetsSuppressed&&ApplyIdleMusicAppearance(pair.Key,view,pos,MusicPlayerAvailable);
            bool show=pos.Visible&&!WidgetsSuppressed&&view.Mode!="hide";
            if(show&&!view.Window.IsVisible)view.Window.Show();
            else if(!show&&view.Window.IsVisible)view.Window.Hide();
            if(changed&&show&&view.Readout!=null)requireTimedReadout=true;
        }
        if(requireTimedReadout&&updateReadouts)Tick();
    }
    void CheckMusicInactivity(){
        var paused=new object();var active=new object();Func<object,bool> isPlaying=x=>ReferenceEquals(x,active);
        CheckStudio(ReferenceEquals(PickMusicSession<object>(null,new[]{paused},isPlaying),paused)&&
            ReferenceEquals(PickMusicSession(paused,new[]{paused,active},isPlaying),active)&&
            PickMusicSession<object>(null,new object[0],isPlaying)==null,
            "A registered paused session keeps the widget even without a current Windows session");
        const string youtube="Chrome._crx_youtube",spotify="SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";
        const string yandex=@"C:\Music\YandexMusic.exe",browserWithMusicTitle="Chrome._crx_spotify";
        Func<string,bool> allPlaying=x=>true;
        CheckStudio(IsDedicatedMusicApplication(spotify)&&IsDedicatedMusicApplication(yandex)&&
            IsDedicatedMusicApplication("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App")&&
            !IsDedicatedMusicApplication(youtube)&&!IsDedicatedMusicApplication(browserWithMusicTitle)&&
            PickMusicSession(youtube,new[]{youtube,spotify},allPlaying,IsDedicatedMusicApplication)==spotify&&
            PickMusicSession(youtube,new[]{yandex,youtube},allPlaying,IsDedicatedMusicApplication)==yandex&&
            PickMusicSession(spotify,new[]{yandex,spotify,youtube},allPlaying,IsDedicatedMusicApplication)==spotify,
            "Playing dedicated music beats the browser session, while Windows current breaks equal-priority ties");
        CheckStudio(PickMusicSession(spotify,new[]{spotify,youtube},x=>x==youtube,IsDedicatedMusicApplication)==youtube&&
            PickMusicSession(youtube,new[]{youtube,spotify},x=>false,IsDedicatedMusicApplication)==youtube&&
            PickMusicSession(null,new[]{spotify},x=>false,IsDedicatedMusicApplication)==spotify,
            "Paused music does not suppress active browser playback; paused-only fallback remains available");

        var pos=p.Layout["music"];var original=pos.Extra;
        try{
            pos.Extra=new Slot12Options();
            CheckStudio(IdleMusicMode(pos,false)=="keep","Old profiles keep showing their music widget");
            pos.Extra.Values[IdleMusicModeKey]="hide";
            CheckStudio(IdleMusicMode(pos,false)=="hide"&&IdleMusicMode(pos,true)=="keep","A missing source can hide the widget; a connected player stays even while paused");
            pos.Extra.Values[IdleMusicModeKey]="replace";pos.Extra.Values[IdleMusicFallbackKey]="clock";
            var retained=json.Deserialize<Placement>(json.Serialize(pos.Draft()));
            CheckStudio(IdleMusicMode(retained,false)=="clock"&&IdleMusicMode(retained,true)=="keep","Per-widget replacement survives serialization");
            var editor=new StackPanel();AddMusicInactiveOptions(editor,retained);
            var choices=editor.Children.OfType<ComboBox>().ToArray();choices[1].SelectedIndex=0;
            CheckStudio(choices[1].Visibility==Visibility.Visible&&IdleMusicMode(retained,false)=="weather","Settings switch to the live weather fallback");
            choices[0].SelectedIndex=1;
            CheckStudio(choices[1].Visibility==Visibility.Collapsed&&IdleMusicMode(retained,false)=="hide","Fallback controls stay hidden outside replacement mode");
            var view=idleMusicViews["music"];var previousForecast=p.Forecast;
            try{
                p.Forecast="16.5 °C";
                pos.Extra.Values[IdleMusicFallbackKey]="weather";
                CheckStudio(ApplyIdleMusicAppearance("music",view,pos,false)&&view.Readout==view.Frame.Child&&
                    view.Primary.Text==p.Forecast&&view.Glyph!=null,"Production idle view swaps the live card, using real weather data and glyph");
                CheckStudio(ApplyIdleMusicAppearance("music",view,pos,true)&&view.Frame.Child==view.Player&&view.Readout==null,
                    "A connected (even paused) player restores the original widget without moving it");
            }finally{p.Forecast=previousForecast;}
        }finally{pos.Extra=original;}
    }
}

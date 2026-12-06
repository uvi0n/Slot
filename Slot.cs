using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

public class Placement { public Slot12Options Extra=new Slot12Options(); public int CopyOrdinal; public bool? CopyCalendarGrid,CopyCalendarMonday,CopyCalendarWeekends; public PulseOptions Pulse=new PulseOptions(); public LauncherOptions Launcher=new LauncherOptions(); public TodayTasksOptions Tasks=new TodayTasksOptions(); public BatteryOptions Battery=new BatteryOptions(); public NetworkHealthOptions NetworkHealth=new NetworkHealthOptions(); public MarketOptions Markets=new MarketOptions(); public WidgetLook Look=new WidgetLook(); public Placement Draft(){var copy=(Placement)MemberwiseClone();copy.Extra=(Extra??new Slot12Options()).Copy();copy.Look=Look==null?new WidgetLook():Look.Copy();copy.Markets=(Markets??new MarketOptions()).Copy();copy.Pulse=(Pulse??new PulseOptions()).Copy();copy.Launcher=(Launcher??new LauncherOptions()).Copy();copy.Tasks=(Tasks??new TodayTasksOptions()).Copy();copy.Battery=(Battery??new BatteryOptions()).Copy();copy.NetworkHealth=(NetworkHealth??new NetworkHealthOptions()).Copy();return copy;} public bool StudioMusicArt=true,StudioMusicGlow=true,StudioLyrics=true,StudioAutoLyrics=false; public double StudioMusicLight=.72; public string Material; public bool FollowsLibrarySurface; public double MaterialOpacity=.8, MaterialRadius=16; public double X,Y, Width, Height; public string MediaPath="",Fit="Заполнить",Ratio="16:9"; public bool TrackBar=true; public bool Visible,Locked,AlwaysOnTop; public string Theme; public double Scale; public bool Art=true, Title=true, Artist=true, Player=true, Time=true, Controls=true, Volume=true; }
public class Profile {
    public Dictionary<string,Placement> Layout = new Dictionary<string,Placement>();
    public List<string> FavoriteWidgetIds=new List<string>();
    public List<SavedWidgetStyle> SavedWidgetStyles=new List<SavedWidgetStyle>();
    public Dictionary<string,Placement> StarterStyleOverrides=new Dictionary<string,Placement>(StringComparer.Ordinal);
    public string UiLanguage = "ru"; public Dictionary<string,Dictionary<string,Slot12ModeEntry>> DesktopModes=new Dictionary<string,Dictionary<string,Slot12ModeEntry>>();
    public string Theme = "Midnight", Accent = "", City = "", Zone = "";
    public string SlotInterface = "";
    public double X = 50, Y = 60, Scale = 1, Latitude, Longitude;
    public Dictionary<string,string> ThemeAccents=new Dictionary<string,string>(); public bool AutoUpdate=true, HideSwitcher=true, StayDesktop=true, MonthGrid=true, Monday=true, Weekends=true; public string ImageFile="",GifFile=""; public Dictionary<string,string> Titles=new Dictionary<string,string>(); public Dictionary<string,string[]> Blocks=new Dictionary<string,string[]>();
    public bool Clock = true, Weather = true;
    public string Forecast = "";
    public int? WeatherCode;
    public bool? WeatherIsDay;
    public bool WeatherConditionChecked;
    public Dictionary<string,string> StudioLyricsFiles=new Dictionary<string,string>();
    public string StudioLyricsFolder=""; public bool StudioKaralyr,StudioLiriQo; public bool StudioTrackCredits=true;
    public List<string> RecentAccents=new List<string>();
    public string DefaultWidgetMaterial;
    public bool PauseOnFullscreen=true;
    public bool StudioMotion=true, StudioNeutralLayout=false, StudioWelcomePending=false;
    public string StudioSelectedWallpaper="";
    public bool AutoBakeWallpaperPanels;
    public bool DesktopSnapGrid=true,DesktopSnapEdges=true;
    public List<string> BakedWallpaperExports=new List<string>();
    public Dictionary<string,string> LayoutPresetBackdrops=new Dictionary<string,string>();public Dictionary<string,string> LayoutPresetEnginePaths=new Dictionary<string,string>();
    [ScriptIgnore] public bool FreshInstall; // A missing file, not just a missing field.
    public Dictionary<string,Dictionary<string,StudioCoordinate>> LayoutPresets = new Dictionary<string,Dictionary<string,StudioCoordinate>>(); public Dictionary<string,StudioBlock[]> StudioBlocks = new Dictionary<string,StudioBlock[]>();
    public DateTime Updated;
}

public partial class Desk : Window {
    const string BrandName="Slot";
    static string folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),IsDesignPreview?"DeskLayers-Redesign-Preview":"DeskLayers");}}
    static string file {get{return Path.Combine(folder,"profile.json");}}
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
    Profile p;

    readonly DispatcherTimer minute = new DispatcherTimer();
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    bool connectingMedia;
    readonly DispatcherTimer mediaRetry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
    string lyricTrackTitle="",lyricTrackArtist="";
    TextBlock title, artist, clock, date, weather;
    Image cover;

    public Brush Accent;
    int revision, locationRequest;
    const int ArtworkHandoffMs=160;
    bool readingTrack;
    GlobalSystemMediaTransportControlsSession presentedMedia;
    bool fetching;
    string status="",performer="";
    BitmapSource art;
    static SolidColorBrush ColorBrush(string value) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }
    static TextBlock Label(string value, double size, Brush ink) {
        return new TextBlock { Text=value, FontSize=size, Foreground=ink, TextTrimming=TextTrimming.CharacterEllipsis, Margin=new Thickness(0,2,0,2) };
    }
    static Button ActionButton(string name, Action action) {
        var b = new Button { Template=buttonSkin, Content=name, Padding=new Thickness(10,4,10,4), Margin=new Thickness(0,2,5,2), Background=ColorBrush("#263145"), Foreground=Brushes.White, BorderThickness=new Thickness(0), Cursor=Cursors.Hand };
        b.Click += delegate { action(); }; return b;
    }
    bool preserveProfileBackup;
    Profile Read() {
        if(IsDesignSelfTest)return new Profile{AutoUpdate=false,UiLanguage=englishSelfTest?"en":"ru"};
        return ReadProfile(file,out preserveProfileBackup);
    }
    static Profile ReadProfile(string profilePath){bool backup;return ReadProfile(profilePath,out backup);}
    static Profile ReadProfile(string profilePath,out bool usedBackup){
        bool hasProfile=File.Exists(profilePath)||File.Exists(profilePath+".bak");
        usedBackup=false;
        foreach(string path in new[]{profilePath,profilePath+".bak"})try{
            var loaded=json.Deserialize<Profile>(File.ReadAllText(path));
            if(loaded!=null&&loaded.Layout!=null&&loaded.Layout.Values.All(x=>x!=null)){
                usedBackup=path!=profilePath;return loaded;
            }
        }catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}catch(UnauthorizedAccessException){}
        return new Profile{StudioWelcomePending=!hasProfile,FreshInstall=!hasProfile,DefaultWidgetMaterial=hasProfile?null:"Стекло"};
    }
    static void WriteProfileFile(string path,Profile profile,bool preserveBackup){
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        var staging=path+".tmp";
        File.WriteAllText(staging,json.Serialize(profile));
        if(File.Exists(path))File.Replace(staging,path,preserveBackup?path+".damaged":path+".bak");
        else File.Move(staging,path);
    }
    bool SaveProfile() {
        if(IsDesignSelfTest){RecordSlotHistory();return false;}
        try { WriteProfileFile(file,p,preserveProfileBackup);preserveProfileBackup=false;RecordSlotHistory();return true; }
        catch(IOException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
    }
    static void CheckProfileRecovery(string path){
        var profile=new Profile{DesktopSnapGrid=false};profile.Layout["weather"]=new Placement{X=-780.5,Y=115,Width=310,Height=118,Visible=true};
        profile.Layout["music"]=new Placement{X=40,Y=120,Visible=false};
        WriteProfileFile(path,profile,false);WriteProfileFile(path,profile,false);
        bool usedBackup;var normal=ReadProfile(path,out usedBackup);
        CheckStudio(!usedBackup&&normal.Layout["weather"].X==-780.5&&normal.Layout["weather"].Width==310&&
            !normal.Layout["music"].Visible&&!normal.DesktopSnapGrid&&normal.DesktopSnapEdges,
            "Restart preserves widget home, size, visibility and snap preferences");
        File.WriteAllText(path,"{\"Layout\":null}");
        var backup=ReadProfile(path,out usedBackup);
        CheckStudio(usedBackup&&backup.Layout["weather"].Visible,"Invalid primary layout falls back to the last good profile");
        var safe=File.ReadAllText(path+".bak");backup.Layout["weather"].Y=116;
        WriteProfileFile(path,backup,usedBackup);
        CheckStudio(File.ReadAllText(path+".bak")==safe&&ReadProfile(path).Layout["weather"].Y==116,
            "The first save after recovery preserves the last good backup instead of replacing it with bad data");
    }
    void Save(){SaveProfile();}
    static Placement InitialPlacement(Profile settings,string id,int index,bool preview){
        var pos=new Placement{X=settings.X+(index/3)*245,Y=settings.Y+(index%3)*130,
            Visible=!settings.StudioWelcomePending&&(id=="music"||(id=="clock"&&settings.Clock)||(id=="weather"&&settings.Weather)),
            StudioAutoLyrics=id=="music"&&settings.FreshInstall&&!preview};
        if(settings.FreshInstall&&IsNote(id))pos.Theme=id=="sketchnote"?Rose:Lemon;
        if(id==CanvasTextId)pos.Material="Прозрачный";
        AdoptLibrarySurface(settings,id,pos);return pos;
    }
    static bool ShouldProvisionStartup(Profile settings,bool preview){return settings.FreshInstall&&!preview;}
    void ProvisionFirstRunStartup(){
        if(!ShouldProvisionStartup(p,IsDesignPreview))return;
        // Persist the fresh settings before touching Run. A later Windows/user opt-out
        // must never be treated as an unprocessed default on startup.
        if(!SaveProfile())return;
        p.FreshInstall=false;
        if(!StartupEnabled())SetStartup(true);
    }
    static void CheckFirstRunDefaults(string filename){
        var profilePath=filename+".first-run-"+Guid.NewGuid().ToString("N")+".json";
        var first=ReadProfile(profilePath);
        var music=InitialPlacement(first,"music",0,false);
        CheckStudio(first.AutoUpdate&&first.StayDesktop&&first.HideSwitcher&&first.StudioMotion&&first.StudioWelcomePending&&
            !music.Visible&&music.StudioLyrics&&music.StudioAutoLyrics,"Clean defaults and hidden first-run player");
        CheckStudio(ShouldProvisionStartup(first,false)&&!ShouldProvisionStartup(first,true)&&!InitialPlacement(first,"music",0,true).StudioAutoLyrics,
            "Preview never provisions sign-in or default online lyrics");
        first.Layout["music"]=music;
        File.WriteAllText(profilePath,json.Serialize(first));
        var restarted=ReadProfile(profilePath);
        CheckStudio(!ShouldProvisionStartup(restarted,false)&&restarted.Layout["music"].StudioAutoLyrics&&restarted.StudioWelcomePending,
            "Fresh defaults persist exactly once, even before onboarding closes");
        File.WriteAllText(profilePath,"{\"AutoUpdate\":false,\"HideSwitcher\":false,\"StayDesktop\":false,\"StudioMotion\":false,\"Layout\":{\"music\":{\"StudioLyrics\":false,\"StudioAutoLyrics\":false}}}");
        var saved=ReadProfile(profilePath);
        CheckStudio(!ShouldProvisionStartup(saved,false)&&!saved.AutoUpdate&&!saved.HideSwitcher&&!saved.StayDesktop&&!saved.StudioMotion&&
            !saved.Layout["music"].StudioLyrics&&!saved.Layout["music"].StudioAutoLyrics,"Existing saved opt-outs stay off");
        File.WriteAllText(profilePath,"{\"Layout\":{\"music\":{}}}");
        var legacy=ReadProfile(profilePath);
        CheckStudio(!ShouldProvisionStartup(legacy,false)&&legacy.Layout["music"].StudioLyrics&&!legacy.Layout["music"].StudioAutoLyrics&&
            !InitialPlacement(legacy,"music",0,false).StudioAutoLyrics,"Existing profiles keep their prior effective lookup defaults");
        File.WriteAllText(profilePath,"{");
        var unreadable=ReadProfile(profilePath);
        CheckStudio(!ShouldProvisionStartup(unreadable,false)&&!InitialPlacement(unreadable,"music",0,false).StudioAutoLyrics,
            "Unreadable old profile is not mistaken for a fresh install");
    }
    async Task Connect() {
        if(quitting||fullscreenPaused||connectingMedia||manager!=null)return;
        connectingMedia=true;mediaRetry.Stop();mediaRetry.Tick-=RetryMedia;mediaRetry.Tick+=RetryMedia;
        try{
            manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if(manager!=null){
                manager.CurrentSessionChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(Bind));
                manager.SessionsChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(Bind));
                Application.Current.Exit+=(s,e)=>WatchMusicPlayback(new GlobalSystemMediaTransportControlsSession[0]);
                Bind();
            }
        }catch(Exception){}
        finally{
            connectingMedia=false;if(manager==null&&!quitting&&!fullscreenPaused)mediaRetry.Start();
        }
    }
    void RetryMedia(object sender,EventArgs args){if(quitting){mediaRetry.Stop();return;}Connect();}
    static bool IsLiveMedia(GlobalSystemMediaTransportControlsSession item){
        if(item==null)return false;
        try{return item.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;}
        catch(Exception){return false;}
    }
    static readonly HashSet<string> MusicApplicationIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "Spotify","Spotify.exe","SpotifyAB.SpotifyMusic","SpotifyMusic","YandexMusic","YandexMusic.exe",
        "Yandex Music","Yandex Music.exe","Yandex.Music","ru.yandex.music","AppleMusic","AppleMusic.exe",
        "AppleInc.AppleMusicWin","iTunes","iTunes.exe","TIDAL","TIDAL.exe","com.tidal.desktop","Deezer","Deezer.exe",
        "AmazonMusic","Amazon Music.exe","AmazonMusic.exe","foobar2000","foobar2000.exe","MusicBee","MusicBee.exe",
        "AIMP","AIMP.exe","Winamp","Winamp.exe"
    };
    static bool IsDedicatedMusicApplication(string app){
        if(String.IsNullOrWhiteSpace(app))return false;
        app=app.Trim();
        int slash=Math.Max(app.LastIndexOf('\\'),app.LastIndexOf('/'));
        if(slash>=0)app=app.Substring(slash+1);
        int packaged=app.IndexOf('!');
        if(packaged>=0)app=app.Substring(0,packaged);
        int publisher=app.IndexOf('_');
        if(publisher>=0)app=app.Substring(0,publisher);
        return MusicApplicationIds.Contains(app);
    }
    static bool IsDedicatedMusicSession(GlobalSystemMediaTransportControlsSession item){
        try{return IsDedicatedMusicApplication(item.SourceAppUserModelId);}
        catch(Exception){return false;}
    }
    static T PickMusicSession<T>(T preferred,IEnumerable<T> available,Func<T,bool> isPlaying,Func<T,bool> isMusic=null) where T:class {
        var best=preferred;int bestRank=preferred==null?-1:MusicSessionRank(preferred,isPlaying,isMusic);
        foreach(var item in available){
            if(item==null||ReferenceEquals(item,preferred))continue;
            int rank=MusicSessionRank(item,isPlaying,isMusic);
            if(rank>bestRank){best=item;bestRank=rank;}
            if(bestRank==2)break;
        }
        return best;
    }
    static int MusicSessionRank<T>(T session,Func<T,bool> isPlaying,Func<T,bool> isMusic){
        return !isPlaying(session)?0:isMusic!=null&&isMusic(session)?2:1;
    }
    readonly HashSet<GlobalSystemMediaTransportControlsSession> watchedMusicSessions=new HashSet<GlobalSystemMediaTransportControlsSession>();
    int mediaPlaybackBindQueued;
    void WatchMusicPlayback(IEnumerable<GlobalSystemMediaTransportControlsSession> available){
        var next=new HashSet<GlobalSystemMediaTransportControlsSession>(available);
        foreach(var old in watchedMusicSessions.Where(x=>!next.Contains(x)).ToArray()){
            try{old.PlaybackInfoChanged-=PlaybackChanged;}catch(Exception){}
            watchedMusicSessions.Remove(old);
        }
        foreach(var item in next){
            if(item==null||watchedMusicSessions.Contains(item))continue;
            try{item.PlaybackInfoChanged+=PlaybackChanged;watchedMusicSessions.Add(item);}catch(Exception){}
        }
    }
    void Bind() {
        if(manager==null||quitting||fullscreenPaused)return;
        GlobalSystemMediaTransportControlsSession current;
        GlobalSystemMediaTransportControlsSession[] sessions;
        try{
            current=manager.GetCurrentSession();
            sessions=manager.GetSessions().Where(x=>x!=null).ToArray();
        }catch(Exception){return;}
        WatchMusicPlayback(current==null?sessions:sessions.Concat(new[]{current}));
        var preferred=PickMusicSession(current,sessions,IsLiveMedia,IsDedicatedMusicSession);
        if(ReferenceEquals(session,preferred)){if(session!=null&&!readingTrack)UpdatePlayer();return;}
        if(session!=null) { session.TimelinePropertiesChanged-=TimelineChanged; session.MediaPropertiesChanged-=Metadata; }
        session=preferred;
        if(session!=null) { session.TimelinePropertiesChanged+=TimelineChanged; session.MediaPropertiesChanged+=Metadata; }
        RefreshTrack();
    }

    void Metadata(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) {
        Dispatcher.BeginInvoke(new Action(()=>{if(ReferenceEquals(s,session))RefreshTrack();}));
    }
    static bool SameTrackCaption(string oldTitle,string oldArtist,string oldAlbum,string title,string artist,string album){
        return String.Equals(oldTitle,title,StringComparison.OrdinalIgnoreCase)&&String.Equals(oldArtist,artist,StringComparison.OrdinalIgnoreCase)&&
            String.Equals(oldAlbum??"",album??"",StringComparison.OrdinalIgnoreCase);
    }
    async Task<BitmapSource> ReadMusicArtwork(Windows.Storage.Streams.IRandomAccessStreamReference thumbnail,int request){
        if(thumbnail==null)return null;
        try{
            using(var stream=await thumbnail.OpenReadAsync()) using(var input=stream.AsStreamForRead()){
                if(request!=revision||quitting)return null;
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth=160;bmp.StreamSource=input;bmp.EndInit();bmp.Freeze();
                return bmp;
            }
        }catch(Exception){return null;}
    }
    static int PartialMusicRetryDelay(int attempt,bool hasNames,bool hasArtwork){
        if(hasNames&&hasArtwork)return 0;
        return attempt==0?400:attempt==1?1200:0;
    }
    void RefreshTrack(){RefreshTrackWithRetry(0);}
    async void RetryPartialMusic(GlobalSystemMediaTransportControlsSession source,int request,int attempt,bool hasNames,bool hasArtwork){
        int delay=PartialMusicRetryDelay(attempt,hasNames,hasArtwork);
        if(delay<=0||source==null)return;
        await Task.Delay(delay);
        if(!quitting&&!fullscreenPaused&&request==revision&&ReferenceEquals(session,source))
            RefreshTrackWithRetry(attempt+1);
    }
    async void RefreshTrackWithRetry(int attempt){
        if(fullscreenPaused||quitting)return;
        int request=++revision;var source=session;readingTrack=true;
        try{
            if(source==null){
                // Certain players remove and re-add their Windows media session mid-transition.
                if(presentedMedia!=null)await Task.Delay(ArtworkHandoffMs);
                if(request!=revision||quitting)return;
                presentedMedia=null;studioTrackHasMetadata=false;
                studioTrackAlbum=lyricTrackTitle=lyricTrackArtist="";
                status=L("Ожидаю плеер","Waiting for a player");
                performer=L("Включите музыку на компьютере","Play something on your PC");art=null;
                readingTrack=false;ShowTrack(true);return;
            }
            var data=await source.TryGetMediaPropertiesAsync();
            if(request!=revision||quitting)return;
            if(attempt==0&&(data==null||String.IsNullOrWhiteSpace(data.Title))&&presentedMedia!=null){
                // Some media sessions publish one empty metadata record between consecutive tracks.
                await Task.Delay(80);
                if(request!=revision||quitting)return;
                data=await source.TryGetMediaPropertiesAsync();
                if(request!=revision||quitting)return;
            }
            if(data==null)throw new InvalidOperationException("No media properties");
            string resolvedTitle,resolvedArtist;
            bool names=ResolveLyricNames(data.Title,data.Artist,data.AlbumArtist,out resolvedTitle,out resolvedArtist);
            string nextTitle=String.IsNullOrWhiteSpace(data.Title)?L("Без названия","Untitled"):names?resolvedTitle:data.Title;
            string nextArtist=(names?resolvedArtist:data.Artist)??"";
            bool unchanged=names&&studioTrackHasMetadata&&ReferenceEquals(presentedMedia,source)&&SameTrackCaption(status,performer,studioTrackAlbum,nextTitle,nextArtist,data.AlbumTitle);
            var incoming=unchanged&&art!=null?Task.FromResult<BitmapSource>(null):ReadMusicArtwork(data.Thumbnail,request);
            // Give fast thumbnails one frame with the labels. Slow thumbnails update only the image later.
            if(!unchanged&&!incoming.IsCompleted)await Task.WhenAny(incoming,Task.Delay(ArtworkHandoffMs));
            if(request!=revision||quitting)return;
            var ready=incoming.IsCompleted?await incoming:null;
            if(request!=revision||quitting)return;
            status=nextTitle;performer=nextArtist;studioTrackAlbum=data.AlbumTitle;
            lyricTrackTitle=resolvedTitle;lyricTrackArtist=resolvedArtist;studioTrackHasMetadata=names;presentedMedia=source;
            if(ready!=null||!unchanged)art=ready;
            readingTrack=false;ShowTrack(true);
            if(ready==null){
                var late=await incoming;
                if(late!=null&&request==revision&&!quitting){art=late;PaintMusicArtwork();RefreshMusicScenery();if(blockPanels.Count>0&&!studioFocus)RefreshBlocks();}
                if(request!=revision||quitting)return;
            }
            RetryPartialMusic(source,request,attempt,names,art!=null);
        }catch(Exception){
            if(request==revision&&!quitting){
                readingTrack=false;
                if(!ReferenceEquals(source,presentedMedia)){
                    presentedMedia=source;studioTrackHasMetadata=false;
                    studioTrackAlbum=lyricTrackTitle=lyricTrackArtist="";
                    status=L("Данные трека недоступны","Track details unavailable");performer="";art=null;
                }
                ShowTrack(true);
                RetryPartialMusic(source,request,attempt,false,false);
            }
        }finally{if(request==revision)readingTrack=false;}
    }
    static readonly Lazy<ImageSource> neutralMusicCover=new Lazy<ImageSource>(()=>{
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.DrawRectangle(ColorBrush("#273541"),null,new Rect(0,0,64,64));
            dc.DrawGeometry(ColorBrush("#9BAAB5"),null,Geometry.Parse("M28,23 L45,19 45,39 C45,45 35,48 32,42 C30,38 37,35 41,36 L41,25 32,27 32,44 C32,50 22,52 19,47 C17,43 23,40 28,41 Z"));
        }
        group.Freeze();var picture=new DrawingImage(group);picture.Freeze();return picture;
    });
    void PaintMusicArtwork(){
        var pixels=(ImageSource)art??neutralMusicCover.Value;
        if(!ReferenceEquals(cover.Source,pixels))cover.Source=pixels;
        cover.Visibility=ShowIf(p.Layout["music"].Art);
    }
    void ShowTrack(bool updatePlayback=false){
        if(title.Text!=status)title.Text=status;
        var shownArtist=DisplayedTrackArtist();if(artist.Text!=shownArtist)artist.Text=shownArtist;
        PaintMusicArtwork();PaintReplicaMusic(CurrentMediaSeconds());
        if(blockPanels.Count>0&&!studioFocus)RefreshBlocks();
        if(updatePlayback){UpdatePlayer();return;}
        RefreshMusicInactivity();RefreshMusicScenery();
        if(!readingTrack){RenderStudioLyrics(CurrentMediaSeconds());CheckAutoLyrics();}
    }

    void CheckBufferedTrackHandoff(){
        CheckStudio(PartialMusicRetryDelay(0,true,false)==400&&PartialMusicRetryDelay(1,false,true)==1200&&
            PartialMusicRetryDelay(2,false,false)==0&&PartialMusicRetryDelay(0,true,true)==0,
            "Incomplete media metadata gets two bounded retries; complete media never polls");
        var pos=p.Layout["music"];var originalArt=art;var originalLook=pos.Look.Copy();var visible=pos.Art;
        try{
            pos.Art=true;pos.Look.PlayerLayout="cover";ApplyMusicLayout(pos);
            art=null;PaintMusicArtwork();var fallback=cover.Source;
            double width=cover.Width,height=cover.Height;
            CheckStudio(cover.Visibility==Visibility.Visible&&fallback!=null&&width>100,"Track without art keeps album-art footprint");
            art=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{32,64,96,255},4);PaintMusicArtwork();
            CheckStudio(ReferenceEquals(cover.Source,art)&&cover.Width==width&&cover.Height==height,"Incoming artwork doesn't resize the widget");
            art=null;PaintMusicArtwork();
            CheckStudio(ReferenceEquals(cover.Source,fallback)&&cover.Width==width,"Missing artwork returns to same-size placeholder");
            pos.Art=false;PaintMusicArtwork();CheckStudio(cover.Visibility==Visibility.Collapsed,"Artist can still disable cover art");
            CheckStudio(SameTrackCaption("Track","Artist","Album","track","artist","album")&&
                !SameTrackCaption("Track","Artist","Album","Track","Artist","Single"),"Handoff only reuses artwork for the same recording caption");
        }finally{art=originalArt;pos.Look=originalLook;pos.Art=visible;ApplyMusicLayout(pos);PaintMusicArtwork();}
    }
    void UpdateClock() {
        var now=DateTime.Now;
        if(clock!=null&&clockDay!=null&&date!=null&&calendar!=null){
            PaintClockCaptions(p.Layout["clock"],now,clock,clockDay,date);
            calendar.Text=now.ToString("dd MMMM",widgetRussian);
        }
        UpdateWeatherFields();
    }
    DateTime retry;
    System.Windows.Threading.DispatcherTimer systemWidgetTimer;
    DateTime nextBatterySample;
    static bool IsUtilityWidget(string id){return id=="pulse"||id=="launcher"||id=="tasks"||id=="battery"||id=="network";}
    bool UtilityWidgetVisible(string id){Placement setting;return p.Layout.TryGetValue(id,out setting)&&setting.Visible;}
    bool UtilityBlockIsOnDesktop(Func<StudioBlock,bool> match){
        return p.StudioBlocks.Any(group=>group.Value!=null&&UtilityWidgetVisible(group.Key)&&group.Value.Any(x=>x!=null&&match(x)));
    }
    void RefreshCustomWidgetReadouts(){
        if(quitting)return;
        if(!studioFocus)foreach(var entry in blockPanels){
            StudioBlock[] blocks;
            if(UtilityWidgetVisible(entry.Key)&&p.StudioBlocks.TryGetValue(entry.Key,out blocks)&&blocks!=null&&
                blocks.Any(b=>b!=null&&IsUtilityReadout(b.Content)))PaintStudioWidget(entry.Key,entry.Value);
        }
        PaintOpenUtilityBuilder();
    }
    void RefreshSystemWidgetDemand(){
        if(IsDesignSelfTest||quitting||fullscreenPaused)return;
        bool needPulse=(!studioFocus&&(WidgetKindOnDesktop("pulse")||UtilityBlockIsOnDesktop(b=>PulseBuilderMetric(b.Content)!=null)))||
            (IsVisible&&OpenUtilityBuilderNeeds("pulse"));
        bool needBattery=(!studioFocus&&(WidgetKindOnDesktop("battery")||UtilityBlockIsOnDesktop(b=>b.Content=="Заряд устройства")))||
            (IsVisible&&OpenUtilityBuilderNeeds("battery"));
        if(!needPulse&&!needBattery){if(systemWidgetTimer!=null)systemWidgetTimer.Stop();return;}
        if(systemWidgetTimer==null){
            systemWidgetTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
            systemWidgetTimer.Tick+=(sender,args)=>RefreshSystemWidgetDemand();
        }
        if(!systemWidgetTimer.IsEnabled)systemWidgetTimer.Start();
        if(needPulse)RefreshPulseReadings();
        if(needBattery&&DateTime.UtcNow>=nextBatterySample){nextBatterySample=DateTime.UtcNow.AddSeconds(25);RefreshBatteryReadings();}
    }
    readonly MarketBook marketBook=new MarketBook();
    DateTime nextMarketRefresh;
    bool marketRefreshRunning;
    System.Windows.Threading.DispatcherTimer marketRefreshTimer;
    Action redrawMarketInspector;
    bool HasMarketsOnDesktop(){
        Placement pos;
        if(WidgetKindOnDesktop("markets"))return true;
        return p.StudioBlocks.Any(kv=>kv.Value!=null&&p.Layout.TryGetValue(kv.Key,out pos)&&pos.Visible&&
            kv.Value.Any(b=>b!=null&&(b.Content=="Курс валюты"||b.Content=="Курс криптовалюты")));
    }
    void RefreshMarketViews(){
        if(quitting)return;
        Placement pos;if(p.Layout.TryGetValue("markets",out pos))PaintMarketsWidget(pos);PaintReplicaReadouts("markets");
        if(HasMarketsOnDesktop())RefreshBlocks();
        PaintOpenMarketBuilder();
        if(redrawMarketInspector!=null)redrawMarketInspector();
    }
    async void RequestMarketRefresh(bool force=false){
        if(IsDesignSelfTest||quitting||fullscreenPaused)return;
        if(marketRefreshTimer==null){
            marketRefreshTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(60)};
            marketRefreshTimer.Tick+=(sender,args)=>{
                if(quitting||!((!studioFocus&&HasMarketsOnDesktop())||(IsVisible&&(redrawMarketInspector!=null||OpenBuilderNeedsMarketRates())))){
                    marketRefreshTimer.Stop();return;
                }
                RequestMarketRefresh();
            };
        }
        if(!marketRefreshTimer.IsEnabled)marketRefreshTimer.Start();
        var now=DateTime.UtcNow;
        if(marketRefreshRunning||(now<nextMarketRefresh&&(!force||now<nextMarketRefresh.AddSeconds(-50))))return;
        marketRefreshRunning=true;nextMarketRefresh=now.AddSeconds(60);
        var work=BackgroundWorkToken;
        try{await marketBook.RefreshAsync(work);}
        catch(OperationCanceledException){}
        catch(Exception ex){System.Diagnostics.Trace.TraceWarning("Market rates: "+ex.Message);}
        finally{marketRefreshRunning=false;if(!fullscreenPaused&&!work.IsCancellationRequested)RefreshMarketViews();else nextMarketRefresh=DateTime.MinValue;}
    }
    void Tick() {
        minute.Stop(); if(WidgetsSuppressed)return; UpdateClock(); UpdateExtras(); if((WidgetKindOnDesktop("weather")||IdleMusicUses("weather")) && p.City.Length>0 && DateTime.UtcNow>=retry && (!p.WeatherConditionChecked||(DateTime.UtcNow-p.Updated).TotalMinutes>=30)) FetchWeather();
        if(HasMarketsOnDesktop())RequestMarketRefresh();
        RefreshSystemWidgetDemand();
        minute.Interval=TimeSpan.FromMilliseconds(60010-DateTime.Now.TimeOfDay.TotalMilliseconds%60000); if(IdleMusicUses("weather")||IdleMusicUses("clock")||p.Layout.Any(pair=>tiles.ContainsKey(pair.Key) && WidgetKind(pair.Key)!="music" && !IsNote(pair.Key) && pair.Value.Visible)) minute.Start();
    }
    async void FetchWeather() {
        if(fetching||IsDesignSelfTest||fullscreenPaused)return;fetching=true;int id=locationRequest;var work=BackgroundWorkToken;
        try{
            string url=String.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code,is_day",p.Latitude,p.Longitude);
            Dictionary<string,object> data;
            using(var reply=await http.GetAsync(url,work)){
                reply.EnsureSuccessStatusCode();work.ThrowIfCancellationRequested();
                data=json.DeserializeObject(await reply.Content.ReadAsStringAsync()) as Dictionary<string,object>;
            }
            work.ThrowIfCancellationRequested();
            if(id!=locationRequest)return;
            double temp;int? code;bool? day;
            if(!TryCurrentWeather(data,out temp,out code,out day))throw new FormatException("Unexpected Open-Meteo current weather response");
            p.Forecast=temp.ToString("0.#",UiCulture)+" °C";p.WeatherCode=code;p.WeatherIsDay=day;p.WeatherConditionChecked=true;p.Updated=DateTime.UtcNow;retry=DateTime.MinValue;Save();UpdateWeatherFields();
        }catch(Exception){if(!work.IsCancellationRequested&&id==locationRequest&&!fullscreenPaused){retry=DateTime.UtcNow.AddMinutes(5);UpdateWeatherFields();}}
        finally{fetching=false;}
    }
    void OpenDeskLink(string url){
        if(IsDesignSelfTest)return;
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception){MessageBox.Show(this,L("Не удалось открыть браузер.","Could not open the browser."),BrandName);}
    }
    Window editor;
    void Settings(){
        if(editor!=null){Activate();return;}
        var w=new Window{Title=L("Настройки Slot","Slot Settings")};editor=w;w.Closed+=(s,e)=>editor=null;
        var appearance=new StackPanel();var motion=new StackPanel();var desktop=new StackPanel();var weatherPanel=new StackPanel();var advanced=new StackPanel();
        appearance.Children.Add(StudioTitle(L("Оформление приложения","App appearance"),21));
        var intro=Label(L("Тема окна не меняет цвет виджетов. Их общий стиль можно выбрать ниже.","The interface theme does not recolor widgets. Choose their shared style below."),13,StudioMuted);intro.TextWrapping=TextWrapping.Wrap;appearance.Children.Add(intro);
        appearance.Children.Add(StudioTitle(L("Язык интерфейса","Interface language"),15));
        appearance.Children.Add(SlotInterfaceSelector());
        var language=new ComboBox{Name="UiLanguageSelector",ItemsSource=new[]{"Русский","English"},
            SelectedIndex=p.UiLanguage=="en"?1:0,Visibility=Visibility.Collapsed};
        appearance.Children.Add(language);
        var languageRow=new WrapPanel{Margin=new Thickness(0,3,0,9)};appearance.Children.Add(languageRow);
        for(int i=0;i<language.Items.Count;i++){
            int index=i;var choice=StudioButton((string)language.Items[index],()=>language.SelectedIndex=index);
            choice.Tag=index;choice.MinWidth=84;languageRow.Children.Add(choice);
        }
        Action markLanguage=()=>{foreach(Button button in languageRow.Children){
            var selected=Equals(button.Tag,language.SelectedIndex);button.Background=selected?StudioSelected:StudioPanel;
            button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            System.Windows.Automation.AutomationProperties.SetHelpText(button,selected?L("Выбран","Selected"):"");
        }};
        language.SelectionChanged+=(s,e)=>markLanguage();markLanguage();
        var languageInfo=GuideText("",12,StudioMuted);languageInfo.Margin=new Thickness(0,0,0,12);appearance.Children.Add(languageInfo);
        Action languageHint=()=>{languageInfo.Text=(language.SelectedIndex==1)!=englishUi?L("Сохраните настройки и перезапустите Slot, чтобы сменить язык.","Save and restart Slot to change the language."):"";languageInfo.Visibility=ShowIf(languageInfo.Text.Length>0);};
        language.SelectionChanged+=(s,e)=>languageHint();languageHint();
        var restart=StudioButton(L("Перезапустить Slot","Restart Slot"),RestartForLanguage);
        restart.Visibility=ShowIf((p.UiLanguage=="en")!=englishUi);restart.HorizontalAlignment=HorizontalAlignment.Left;appearance.Children.Add(restart);
        var themes=new ComboBox{ItemsSource=appPalettes.Select(v=>v.Id).ToArray(),SelectedItem=Palette(p.Theme).Id,Visibility=Visibility.Collapsed};appearance.Children.Add(themes);
        var samplesRow=new WrapPanel{Margin=new Thickness(0,8,0,14)};appearance.Children.Add(samplesRow);
        foreach(var item in appPalettes){
            string value=item.Id;var content=new StackPanel{Width=126};content.Children.Add(ThemeSample(item));
            var label=Label(PaletteName(item),13,StudioText);label.Margin=new Thickness(0,5,0,0);content.Children.Add(label);
            var b=StudioButton("",()=>themes.SelectedItem=value);b.Content=content;b.Margin=new Thickness(0,0,7,5);b.Padding=new Thickness(7);b.Tag=value;b.ToolTip=PaletteName(item);
            System.Windows.Automation.AutomationProperties.SetName(b,PaletteName(item));samplesRow.Children.Add(b);
        }
        Action marks=()=>{foreach(var b in samplesRow.Children.OfType<Button>()){
            bool selected=Equals(b.Tag,themes.SelectedItem);b.Background=selected?StudioSelected:StudioPanel;
            var caption=(TextBlock)((StackPanel)b.Content).Children[1];caption.Text=PaletteName(Palette((string)b.Tag))+(selected?"  ✓":"");
            caption.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        }};
        themes.SelectionChanged+=(s,e)=>marks();marks();
        appearance.Children.Add(StudioTitle(L("Цвет акцента","Accent color"),17));var swatches=new WrapPanel();appearance.Children.Add(swatches);
        var accent=new TextBox{Text=p.Accent};foreach(string hexColor in new[]{"#9CE7C1","#9CB5DB","#BCA7E4","#E5A6A7","#DFC5A1","#9FAAB8"}){
            string value=hexColor;var b=StudioButton("   ",()=>accent.Text=value);b.Background=ColorBrush(value);b.ToolTip=value;swatches.Children.Add(b);}
        var colorDetails=new StackPanel();colorDetails.Children.Add(Label(L("Свой цвет · #RRGGBB","Custom color · #RRGGBB"),13,StudioMuted));colorDetails.Children.Add(accent);AddWheel(colorDetails,accent);
        var customColor=new Expander{Header=L("Свой цвет","Custom color"),Foreground=StudioMuted,Content=colorDetails,Margin=new Thickness(0,4,0,12)};
        appearance.Children.Add(customColor);customColor.Expanded+=(sender,args)=>{if(!IsDesignSelfTest)Dispatcher.BeginInvoke(new Action(()=>colorDetails.BringIntoView()),System.Windows.Threading.DispatcherPriority.Loaded);};
        themes.SelectionChanged+=(sender,args)=>{string custom;accent.Text=p.ThemeAccents.TryGetValue((string)themes.SelectedItem,out custom)?custom:"";};
        motion.Children.Add(StudioTitle(L("Плавные переходы","Smooth transitions"),21));motion.Children.Add(Label(L("Мягкое появление страниц и панели настройки.","Fade and slide between pages and settings."),13,StudioMuted));
        var transitions=Option(motion,L("Анимировать переходы","Animate transitions"),p.StudioMotion);
        var fullscreen=Option(motion,L("Пауза Slot в полноэкранном режиме","Pause Slot in full screen"),p.PauseOnFullscreen);
        fullscreen.Name="SlotFullscreenPauseOption";
        motion.Children.Add(GuideText(L("Когда игра или видео занимает экран, Slot не обновляет виджеты и откладывает фоновые загрузки.",
            "When a game or video fills the screen, Slot pauses widgets and defers background downloads."),12,StudioMuted));
        desktop.Children.Add(StudioTitle(L("Рабочий стол","Desktop"),21));
        var sw=Option(desktop,L("Скрывать виджеты в Alt+Tab","Hide widgets from Alt+Tab"),p.HideSwitcher);var desk=Option(desktop,L("Оставлять виджеты при Win+D","Keep widgets visible with Win+D"),p.StayDesktop);
        weatherPanel.Children.Add(StudioTitle(L("Город · Open-Meteo","City · Open-Meteo"),21));var city=new TextBox{Text=p.City};weatherPanel.Children.Add(city);var selectedCity=CitySearch(w,weatherPanel,city);
        advanced.Children.Add(StudioTitle(L("Запуск и обновления","Startup and updates"),21));
        advanced.Children.Add(StudioButton(L("Быстрый старт","Quick Start"),()=>{w.Close();ShowWelcome(false);}));
        advanced.Children.Add(StudioButton(L("Репозиторий Slot на GitHub","Slot repository on GitHub"),()=>OpenDeskLink("https://github.com/uvi0n/Slot")));
        var startup=Option(advanced,L("Запускать при входе в Windows","Start when signing in to Windows"),StartupEnabled());var updates=Option(advanced,L("Автоматически устанавливать обновления","Install updates automatically"),p.AutoUpdate);
        advanced.Children.Add(BuildSlotUpdatePanel(w));
        var trackCredits=Option(advanced,L("Дополнять исполнителей Spotify","Complete Spotify artist credits"),p.StudioTrackCredits);
        trackCredits.Name="SpotifyArtistCredits";
        advanced.Children.Add(GuideText(L("Если Spotify передаёт не всех исполнителей, Slot ищет название трека и исполнителя в MusicBrainz или Deezer. Можно выключить.",
            "When Spotify does not supply all artists, Slot searches MusicBrainz or Deezer using the track title and artist. Turn this off to stop lookups."),12,StudioMuted));

        advanced.Children.Add(StudioButton(L("Скачать Slot вручную","Download Slot manually"),()=>OpenDeskLink("https://github.com/uvi0n/Slot/releases/latest/download/Slot.exe")));
        if(IsDesignPreview){startup.IsEnabled=false;updates.IsEnabled=false;advanced.Children.Add(Label(L("В тестовом режиме эти параметры не меняются.","These settings cannot be changed in preview mode."),13,StudioMuted));}
        var message=Label("",13,StudioMuted);
        var apply=StudioButton(L("Сохранить","Save"),delegate{
            message.Foreground=StudioError;var hex=String.IsNullOrWhiteSpace(accent.Text)?"":NormalizeColorInput(accent.Text);if(hex==null){message.Text=L("Пример цвета: #9CE7C1 или rgb(29, 185, 84)","Example color: #9CE7C1 or rgb(29, 185, 84)");return;}
            string name=city.Text.Trim();double lat=p.Latitude,lon=p.Longitude;var hit=selectedCity();
            if(hit!=null){lat=hit.latitude;lon=hit.longitude;name=hit.name;}
            else if(name.Length>0&&name!=p.City){message.Text=L("Выберите город из подсказок.","Select a city from the suggestions.");return;}
            try{
                bool startupChanged=IsDesignPreview||StartupEnabled()==(startup.IsChecked==true)||SetStartup(startup.IsChecked==true);
                if(!startupChanged)startup.IsChecked=StartupEnabled();
                if(name!=p.City||lat!=p.Latitude||lon!=p.Longitude){locationRequest++;p.Updated=DateTime.MinValue;p.Forecast="";p.WeatherCode=null;p.WeatherIsDay=null;p.WeatherConditionChecked=false;retry=DateTime.MinValue;}
                if(hit!=null)p.Zone=hit.timezone;else if(name.Length==0)p.Zone="";
                p.HideSwitcher=sw.IsChecked==true;p.StayDesktop=desk.IsChecked==true;p.StudioMotion=transitions.IsChecked==true;p.PauseOnFullscreen=fullscreen.IsChecked==true;CheckFullscreenState(true);SyncCurrentWaves();
                p.City=name;p.Latitude=lat;p.Longitude=lon;p.Theme=(string)themes.SelectedItem??"Midnight";p.Accent=hex;p.ThemeAccents[p.Theme]=hex;p.UiLanguage=language.SelectedIndex==1?"en":"ru";restart.Visibility=ShowIf((p.UiLanguage=="en")!=englishUi);if(ValidAccent(hex))RememberAccent(hex);p.AutoUpdate=updates.IsChecked==true;p.StudioTrackCredits=trackCredits.IsChecked==true;PaintTrackCredit();QueueTrackCredits();
                SyncDesktop();foreach(var tile in tiles.Values)SwitchStyle(tile);ConfigureUpdates();ApplyTheme();Save();Tick();message.Foreground=StudioGood;message.Text=!startupChanged?L("Остальные настройки сохранены. Windows не разрешила изменить автозапуск.","Other settings saved. Windows did not let Slot change startup."):(p.UiLanguage=="en")!=englishUi?L("Сохранено. Перезапустите Slot.","Saved. Restart Slot."):L("Сохранено","Saved");
            }catch(Exception){message.Text=L("Не удалось сохранить настройки.","Could not save your settings.");}
        },true);
        StudioSettings(w,appearance,motion,desktop,weatherPanel,advanced,apply,message);
    }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

public partial class Desk {
    static readonly string[] ids={"music","media","clock","textnote","weather","calendar","custom","sketchnote","markets","pulse","launcher","tasks","battery","network"};
    static readonly string[] names={"Музыка","Медиа","Часы","Заметка","Погода","Календарь","Конструктор","Заметка с рисунком","Курсы валют","Пульс ПК","Лаунчер","Задачи на сегодня","Заряд устройств","Пинг и потери"};
    static readonly string[] glyphs={"♫","▧","◷","✎","☁","▦","⊞","✐","⇄","▥","↗","☑","▱"};
    readonly Dictionary<string,Window> tiles=new Dictionary<string,Window>();
    readonly Dictionary<string,Button> switches=new Dictionary<string,Button>();
    TextBlock calendar;
    bool quitting;
    static readonly Brush pale=ColorBrush("#B9C6DE"), white=Brushes.White;
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool StartupEnabled() {
        if(IsDesignPreview)return false;
        try{using(var key=Registry.CurrentUser.OpenSubKey(runKey))return key!=null&&key.GetValue("DeskLayers")!=null;}
        catch(System.Security.SecurityException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(IOException){return false;}
    }
    static bool SetStartup(bool enabled) {
        if(IsDesignPreview)return false;
        try{
            using(var key=Registry.CurrentUser.CreateSubKey(runKey)){
                if(key==null)return false;
                if(enabled)key.SetValue("DeskLayers","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --background");
                else key.DeleteValue("DeskLayers",false);
            }
            return StartupEnabled()==enabled;
        }catch(System.Security.SecurityException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(IOException){return false;}
    }
    public Desk(bool background) {
        p=Read();layoutSnapGrid=p.DesktopSnapGrid;layoutSnapEdges=p.DesktopSnapEdges; englishUi=p.UiLanguage=="en"; Language=System.Windows.Markup.XmlLanguage.GetLanguage(UiCulture.Name);
        status=L("Ожидаю плеер","Waiting for a player");performer=L("Включите музыку на компьютере","Play something on your PC");MigrateMedia(); Title=BrandName; var area=SystemParameters.WorkArea;Width=Math.Min(810,area.Width*.90);Height=Math.Min(568,area.Height*.88);MinWidth=Math.Min(740,Width);MinHeight=Math.Min(420,Height);
        Background=ColorBrush("#111722"); WindowStartupLocation=WindowStartupLocation.CenterScreen;
        RegisterSlot12Cards();Shell();
        for(int i=0;i<ids.Length;i++) {
            string id=ids[i]; Placement pos;
            if(!p.Layout.TryGetValue(id,out pos)) {
                pos=InitialPlacement(p,id,i,IsDesignPreview);
                p.Layout[id]=pos;
            }
            CreateTile(id,pos);
            Card(id,DefaultWidgetName(i),IconFor(id));
        }
        CreateSlot12Tiles(); RestoreExtras(); ApplyTheme(); minute.Tick+=delegate { Tick(); };
        if(!IsDesignSelfTest)ShowSlotHome();
        if(IsDesignSelfTest){InitializeSlotHistory();UpdateClock();UpdateExtras();return;}
        ProvisionFirstRunStartup();InitializeSlotHistory();
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); tray.Text=BrandName; tray.Visible=true;
        var menu=new Forms.ContextMenuStrip();menu.Items.Add(L("Библиотека","Library"),null,delegate { OpenLibrary(); });studioFocusMenu=(Forms.ToolStripMenuItem)menu.Items.Add(L("Фокус: скрыть виджеты","Focus: hide widgets"),null,delegate { SetStudioFocus(!studioFocus); });menu.Items.Add(L("Выход","Quit"),null,delegate { Quit(); });
        tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate { OpenLibrary(); };
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!quitting){e.Cancel=true;Hide();} };
        Dispatcher.BeginInvoke(new Action(async delegate {
            StartFullscreenWatch();StartDisplayLayoutWatch();StartAdaptiveWallpaperWatch();StartSlotWallpaperRoutines();StartBakedPanelWatch();UpdateSuppressedWindows();
            if(!background) OpenLibrary();
            Tick(); ConfigureUpdates(); await Connect();
        }));
    }
    void Quit(bool alreadySaved=false){if(quitting)return;quitting=true;RestoreBakedPanelOnQuit();StopSlotWallpaperRoutines();StopAdaptiveWallpaperWatch();StopDisplayLayoutWatch();StopFullscreenWatch();if(!alreadySaved){foreach(var note in notes.Values)note.Flush();Save();}minute.Stop();tray.Dispose();ApplyPendingUpdateOnExit();Application.Current.Shutdown();}
    void OpenLibrary(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();MaybeShowWelcome();CheckUpdateOnLibraryOpen();}
    void Sync(string id){ SyncStudioCard(id);if(switches.ContainsKey(id))switches[id].Content=p.Layout[id].Visible?L("Скрыть","Hide"):L("На рабочий стол","Add to desktop"); }
    void Toggle(string id){
        var pos=p.Layout[id];pos.Visible=!pos.Visible;
        if(pos.Visible){if(!IsDesignSelfTest&&!WidgetsSuppressed&&!TileHiddenByMusicIdle(id,pos))tiles[id].Show();} else {if(IsNote(id))notes[id].Flush();tiles[id].Hide();}
        Sync(id);Filter();Save();Tick();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();else if(studioSection==SlotHomeSection)ShowSlotHome();
    }
    static Size ResponsiveTileBaseline(string id,Placement pos){
        id=WidgetKind(id);
        var start=StudioStartingSize(id);
        if(id=="music"&&MusicLayoutKey(pos)=="triptych")return new Size(640,224);
        if(id=="music"&&MusicLayoutKey(pos)=="cover")return new Size(start.Width,305);
        return start;
    }
    static double ResponsiveTileZoom(string id,Placement pos,double width,double height,bool automaticHeight){
        id=WidgetKind(id);
        if(id=="clock")return 1; // Clock typography already fits width and height independently.
        var start=ResponsiveTileBaseline(id,pos);
        if(Double.IsNaN(width)||Double.IsInfinity(width)||width<=0)width=start.Width;
        if(Double.IsNaN(height)||Double.IsInfinity(height)||height<=0)height=start.Height;
        double horizontal=Math.Max(.15,(width-40)/Math.Max(1,start.Width-40));
        double vertical=Math.Max(.15,(height-24)/Math.Max(1,start.Height-24));
        if(automaticHeight||id=="music")return Bound(horizontal,.65,3.2);
        // Keep aspect ratio and leave room for the narrow dimension.
        var balanced=Math.Pow(horizontal,.64)*Math.Pow(vertical,.36);
        return Bound(Math.Min(balanced,Math.Min(horizontal*1.16,vertical*1.22)),.65,3.2);
    }
    static double ContentZoom(FrameworkElement content){
        var zoom=content.LayoutTransform as ScaleTransform;
        return zoom==null?1:zoom.ScaleX;
    }
    void SizeTileContent(string id,Window w,Border shell,StackPanel content,Placement pos){
        bool automatic=w.SizeToContent==SizeToContent.Height||w.SizeToContent==SizeToContent.WidthAndHeight;
        double width=w.ActualWidth>0?w.ActualWidth:w.Width,height=w.ActualHeight>0?w.ActualHeight:w.Height;
        double scale=WidgetKind(id)=="pulse"&&PulseUsesWidthFit(pos)?PulseWidthFitZoom(pos):
            WidgetKind(id)=="pulse"&&PulseUsesCompactSizing(pos)?1:ResponsiveTileZoom(id,pos,width,height,automatic);
        var transform=content.LayoutTransform as ScaleTransform;
        if(transform==null){transform=new ScaleTransform(scale,scale);content.LayoutTransform=transform;}
        else if(Math.Abs(transform.ScaleX-scale)>.004)transform.ScaleX=transform.ScaleY=scale;
        if(IsNote(id)&&w.SizeToContent==SizeToContent.Manual&&shell.ActualHeight>0)
            notes[id].Fit(Math.Max(0,shell.ActualHeight-shell.Padding.Top-shell.Padding.Bottom-shell.BorderThickness.Top-shell.BorderThickness.Bottom)/ContentZoom(content));
    }
    TextBlock Metric(StackPanel stack,double size){var t=Label("",size,white);stack.Children.Add(t);return t;}
    void AddWidgetPositionMenu(ContextMenu menu,string id,Window window,Placement pos){
        var pin=new MenuItem{Name="DesktopWidgetPositionLock",IsCheckable=true};
        Action paint=()=>{
            pin.IsChecked=pos.Locked;
            pin.Header=pos.Locked?L("Разблокировать положение","Unlock position"):L("Закрепить положение","Lock position");
        };
        menu.Items.Add(pin);menu.Opened+=delegate{paint();};
        pin.Click+=delegate{
            // The model is authoritative: clicks and assistive activation both toggle it.
            pos.Locked=!pos.Locked;
            if(pos.Locked)ForgetDesktopWidgetDraft(id);
            if(id=="music")RefreshMusicResizeGrips(pos);
            RefreshWidgetPointerSurface(id,window,pos);
            paint();Save();
            if(refreshPlacementPage!=null)refreshPlacementPage();
        };
        paint();
    }
    void CheckWidgetPositionMenu(){
        var fixture=new Window{AllowsTransparency=true,WindowStyle=WindowStyle.None};
        var menu=new ContextMenu();
        var pos=new Placement{X=72.5,Y=-36.25,Visible=true};
        var before=new Point(pos.X,pos.Y);
        AddWidgetPositionMenu(menu,"position-lock-fixture",fixture,pos);
        RefreshWidgetPointerSurface("position-lock-fixture",fixture,pos);
        var pin=(MenuItem)menu.Items[0];
        string lockLabel=englishUi?"Lock position":"Закрепить положение";
        string unlockLabel=englishUi?"Unlock position":"Разблокировать положение";
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent,menu));
        CheckStudio(pin.Name=="DesktopWidgetPositionLock"&&pin.IsEnabled&&pin.IsCheckable&&!pin.IsChecked&&
            Equals(pin.Header,lockLabel)&&((SolidColorBrush)fixture.Background).Color.A==1,
            "The widget menu exposes the localized, unchecked Lock position action");
        pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,pin));
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent,menu));
        CheckStudio(pos.Locked&&pin.IsEnabled&&pin.IsChecked&&Equals(pin.Header,unlockLabel)&&
            ((SolidColorBrush)fixture.Background).Color.A==0&&json.Deserialize<Placement>(json.Serialize(pos.Draft())).Locked,
            "A locked widget keeps its unlock action available and transparent regions stay click-through");
        pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,pin));
        CheckStudio(!pos.Locked&&!pin.IsChecked&&Equals(pin.Header,lockLabel)&&new Point(pos.X,pos.Y)==before&&
            ((SolidColorBrush)fixture.Background).Color.A==1,
            "Unlock reverses the action without moving the widget and restores the drag hit area");
        pos.Locked=true; // The desktop map can change this independently.
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent,menu));
        CheckStudio(pin.IsChecked&&Equals(pin.Header,unlockLabel),"Reopening the menu reflects a lock changed elsewhere");
        fixture.Close();
    }
    void CreateTile(string id,Placement pos) {
        AdoptLibrarySurface(p,id,pos);
        var w=new Window {Title=DisplayName(id),Language=Language,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,SizeToContent=SizeToContent.WidthAndHeight,AllowsTransparency=true,Background=Brushes.Transparent};
        var starting=StudioStartingSize(id);
        var knownSize=new Size(pos.Width>0?pos.Width:starting.Width,pos.Height>0?pos.Height:starting.Height);
        var savedPosition=LiveDisplayWidgetPosition(knownSize,new Point(pos.X,pos.Y));
        w.Left=savedPosition.X;w.Top=savedPosition.Y;
        var stack=new StackPanel {MinWidth=154,MaxWidth=290}; var shell=new Border { Child=stack,CornerRadius=new CornerRadius(18),Padding=new Thickness(20,12,20,14) };w.Content=shell;
        string kind=WidgetKind(id);
        if(TryBuildSlot12Widget(id,stack,pos)||BuildReplicaReadout(id,w,stack,shell,pos)){}
        else if(id=="music") {
            cover=new Image{Stretch=Stretch.UniformToFill,Visibility=Visibility.Collapsed};
            liveWave=new MusicWave(false);PaintVisualizerLook(pos);
            liveMusicBody=stack;liveMusicHeader=new StackPanel{Name="MusicUpperPanel"};liveMusicMetadata=new StackPanel();liveMusicLyrics=new StackPanel();
            title=Metric(liveMusicMetadata,20);artist=Metric(liveMusicMetadata,13);BuildPlayer(liveMusicLyrics);
            ApplyMusicLayout(pos);BuildMusicScenery(shell,stack,w);ShowTrack();
        } else if(id=="clock"){
            stack.MinWidth=0;stack.ClipToBounds=true;shell.ClipToBounds=true;
            clock=Metric(stack,42);clock.FontWeight=FontWeights.SemiBold;clock.TextAlignment=TextAlignment.Center;
            clock.TextTrimming=TextTrimming.None;clock.Margin=new Thickness(0,1,0,1);
            var secondary=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,ClipToBounds=true};stack.Children.Add(secondary);
            clockDay=Label("",13,white);clockDay.Margin=new Thickness(0,1,9,1);secondary.Children.Add(clockDay);
            date=Label("",13,white);date.Margin=new Thickness(0,1,0,1);secondary.Children.Add(date);
            w.SizeChanged+=(sender,args)=>ClockLooks(w,pos);
        }
        else if(id=="weather"){
            weatherCity=Metric(stack,13);
            var conditions=new DockPanel();stack.Children.Add(conditions);
            liveWeatherGlyph=NewWeatherGlyph();DockPanel.SetDock(liveWeatherGlyph,Dock.Left);conditions.Children.Add(liveWeatherGlyph);
            weather=Label("",27,white);weather.FontWeight=FontWeights.SemiBold;weather.VerticalAlignment=VerticalAlignment.Center;conditions.Children.Add(weather);
            var meta=new WrapPanel();stack.Children.Add(meta);
            weatherUpdated=Label("",11,white);weatherUpdated.Margin=new Thickness(0,0,9,0);meta.Children.Add(weatherUpdated);
            weatherZone=Label("",11,white);meta.Children.Add(weatherZone);
        }
        else if(id=="markets")BuildMarketsWidget(stack,pos);
        else if(id=="pulse")BuildPulseWidget(stack,pos);
        else if(id=="launcher")BuildLauncherWidget(stack,pos);
        else if(id=="tasks")BuildTodayTasksWidget(stack,pos);
        else if(id=="battery")BuildBatteryWidget(stack,pos);else if(id=="network")BuildNetworkHealthWidget(stack,pos);
        else if(id=="calendar"){calendar=Metric(stack,24);MonthPanel=new StackPanel();stack.Children.Add(MonthPanel);}
        else if(IsNote(id))BuildNote(id,stack);
        else if(IsMedia(id)){stack.Children.Add(MarkWidgetMoveRole(MediaSurface(id,300),"media-content"));}else BuildSpecial(id,stack);
        var menu=new ContextMenu();
        var customize=new MenuItem{Name="DesktopWidgetSettings",Header=L("Настроить","Customize")};
        customize.Click+=(sender,args)=>EditWidget(id);menu.Items.Add(customize);
        if(kind=="pulse")AddPulseQuickSizeMenu(menu,pos,()=>{ApplyWidgetTheme(id,w);Save();});
        AddWidgetPositionMenu(menu,id,w,pos);
        var over=new MenuItem{Name="WidgetAlwaysOnTop",Header=L("Поверх всех окон","Always on top"),IsCheckable=true,IsChecked=pos.AlwaysOnTop};
        menu.Items.Add(over);menu.Opened+=(sender,args)=>over.IsChecked=pos.AlwaysOnTop;
        over.Click+=(sender,args)=>{pos.AlwaysOnTop=over.IsChecked;SyncDesktop();Save();};
        var hide=new MenuItem {Header=L("Скрыть","Hide")};hide.Click+=delegate{Toggle(id);};menu.Items.Add(hide);AddSlotHistoryMenu(menu);shell.ContextMenu=menu;
        bool note=IsNote(id);
        stack.MaxWidth=double.PositiveInfinity;stack.VerticalAlignment=note?VerticalAlignment.Stretch:kind=="music"?VerticalAlignment.Top:VerticalAlignment.Center;
        if(note){stack.Width=double.NaN;stack.MinWidth=190;}if(IsCanvasDecoration(id)){stack.ClipToBounds=true;shell.ClipToBounds=true;stack.VerticalAlignment=CanvasVerticalAlignment(pos,kind==CanvasPanelId);}
        w.MinWidth=kind=="calendar"?275:kind=="music"?218:kind=="markets"?240:kind=="s12-drawing"?230:note?225:160;w.MinHeight=note?130:kind=="markets"?135:kind=="s12-drawing"?165:48;
        if(pos.Width>0 && pos.Height>0){w.SizeToContent=SizeToContent.Manual;w.Width=pos.Width;w.Height=pos.Height;}
        else{var initial=StudioStartingSize(id);w.Width=initial.Width;
            if(IsMedia(id)||kind=="calendar"){w.SizeToContent=SizeToContent.Height;w.MinHeight=Math.Max(w.MinHeight,initial.Height);}
            else{w.SizeToContent=SizeToContent.Manual;w.Height=initial.Height;}
        }
        Action sizeContents=()=>SizeTileContent(id,w,shell,stack,pos);
        w.SizeChanged+=(sender,args)=>sizeContents();
        if(note)shell.SizeChanged+=(sender,args)=>sizeContents();
        sizeContents();
        if(id=="music")stack.LayoutUpdated+=delegate{
            double unscaled=stack.DesiredSize.Height/ContentZoom(stack);
            double min=Math.Max(CoverLayoutMinimum(pos),(unscaled+shell.Padding.Top+shell.Padding.Bottom)*(pos.Scale>0?pos.Scale:p.Scale));
            if(Math.Abs(w.MinHeight-min)>1)w.MinHeight=Math.Max(48,min);
        };
        ResizeEdges(id,w,shell,pos);RefreshFrostOnMove(id,w,shell,pos);
        MoveWidget(w,shell,pos);
        w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!quitting&&p.Layout.ContainsKey(id)){e.Cancel=true;if(pos.Visible)Toggle(id);}};
        tiles[id]=w;RefreshWidgetPointerSurface(id,w,pos);w.SourceInitialized+=(sender,args)=>RefreshWidgetPointerSurface(id,w,pos);WireTile(w);WatchZoneWindow(id,w);RegisterIdleMusicView(id,w,shell,stack);
    }
    void ApplyTheme(){
        ApplyAppPalette();section.Foreground=StudioText;Background=StudioBase;
        foreach(var entry in tiles)ApplyWidgetTheme(entry.Key,entry.Value);
        RefreshWidgetThemeReadouts();
    }
    void RefreshWidgetThemeReadouts(){UpdateClock();RenderMonth();UpdatePlayer();}
    void ApplyWidgetTheme(string id,Window tile){
        var pos=p.Layout[id];
        if(UsesAdaptiveWallpaper(pos)){
            CaptureAdaptiveWallpaper(pos,tile);
            if(Slot12Descriptor(id)!=null)RefreshSlot12Widget(id);
            if(IsBuilder(id)){StackPanel host;if(blockPanels.TryGetValue(id,out host))PaintStudioWidget(id,host);}
        }
        var theme=WidgetTheme(pos);bool pixel=theme=="Pixel Arcade";
        var ink=ThemeWidgetInk(pos);
        var b=(Border)tile.Content;b.Background=ThemeWidgetFill(theme);b.LayoutTransform=new ScaleTransform(pos.Scale>0?pos.Scale:p.Scale,pos.Scale>0?pos.Scale:p.Scale);
        tile.FontFamily=WidgetFont(pos,pixel?"Consolas":"Segoe UI");ink=WidgetBrush(pos,"text",ink);tile.UseLayoutRounding=pixel;
        if(!p.StudioBlocks.ContainsKey(id))foreach(var t in Texts(b))t.Foreground=ink; if(IsNote(id))notes[id].Style(b,theme);
        if(pixel){b.Background=PixelPaper();b.CornerRadius=new CornerRadius(1);b.BorderBrush=ColorBrush("#85AC74");b.BorderThickness=new Thickness(2);}
        else {b.BorderThickness=new Thickness(0);if(!IsNote(id))b.CornerRadius=new CornerRadius(theme=="Vinyl"?6:18);}
        if(WidgetKind(id)=="music"&&(String.IsNullOrEmpty(pos.Material)||pos.Material=="Тема"))b.Background=pixel?b.Background:ColorBrush(Palette(theme).WidgetTop);
        if(!UsesDesktopPanelGlass(id,pos))StudioMaterial(b,pos,tile);
        ApplyCustomFrame(b,pos);ApplyCanvasDecorationFrame(WidgetKind(id),b,pos,tile);if(id=="music"){PaintVisualizerLook(pos);ApplyMusicLayout(pos);ResetMusicBase(b.Background);}var accent=ThemeWidgetAccent(pos);if(id=="music")playerName.Foreground=accent;
        ReplicaMusic playerCopy;if(replicaMusic.TryGetValue(id,out playerCopy))playerCopy.Apply();
        ApplySpecificLook(id,tile,b,pos,ink,accent);PaintReplicaInstance(id);BindLiveWidgetParts(id,b,pos,WidgetKind(id)==CanvasPanelId?(Action)(()=>InvalidateZonePanel(tile)):null);
        RefreshWidgetPointerSurface(id,tile,pos);var contents=b.Child as StackPanel;if(contents!=null){if(IsCanvasDecoration(id)){contents.VerticalAlignment=CanvasVerticalAlignment(pos,WidgetKind(id)==CanvasPanelId);PaintCanvasDecorationText(contents,pos);}SizeTileContent(id,tile,b,contents,pos);}
        if(id=="markets")PaintMarketsWidget(pos);
        if(id=="pulse")PaintPulseWidget(pos);
        if(id=="launcher")PaintLauncherWidget(pos);
        if(id=="tasks")PaintTodayTasksWidget(pos);
        if(id=="battery")PaintBatteryWidget(pos);
        if(IsMedia(id)&&MediaChanged!=null)MediaChanged(id);
        if(WidgetKind(id)==CanvasPanelId)InvalidateZonePanel(tile);
    }
    void UpdateExtras(){
        RenderMonth();RefreshBlocks();
    }
    [STAThread] public static void Main(string[] args){
        if(args.Length==2&&args[0]=="--zone-overlap-smoke"){RunZoneOverlapSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--label-mask-smoke"){RunZoneLabelMaskSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--desktop-icons-smoke"){RunDesktopIconPreviewSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--icon-mask-smoke"){RunZoneIconMaskSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--zone-compositor-smoke"){RunZoneCompositorSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--desktop-zone-smoke"){RunNativeZoneSmoke(args[1]);return;}
        if(args.Length==2&&args[0]=="--track-credits-smoke"){
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            RunTrackCreditsSmoke(args[1]);return;
        }
        englishSelfTest=args.Length==2&&args[0]=="--redesign-self-test-en";
        IsDesignSelfTest=englishSelfTest||args.Length==2&&args[0]=="--redesign-self-test";
        IsDesignPreview=IsDesignSelfTest||args.Contains("--redesign-preview");
        if(englishSelfTest){RunEnglishSelfTest(args[1]);return;}
        if(IsDesignSelfTest){RunDesignSelfTest(args[1]);return;}
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        if(InstallUpdate(args)||!WaitForLanguageRestart(args)) return;
        bool first;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,(IsDesignPreview?@"Local\DeskLayers.Redesign.Preview":@"Local\DeskLayers.Library.Open"),out first)){
            if(!first){if(!args.Contains(SilentUpdateRestartArg))signal.Set();return;}
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown}; var desk=new Desk(args.Contains("--background"));
            var wait=ThreadPool.RegisterWaitForSingleObject(signal,delegate {desk.Dispatcher.BeginInvoke(new Action(desk.OpenLibrary));},null,-1,false);
            app.Run();wait.Unregister(null);
        }
    }
}



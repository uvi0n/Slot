using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    readonly Grid stage=new Grid();readonly DockPanel home=new DockPanel();readonly WrapPanel cards=new WrapPanel();
    string filter="Все"; TextBox search; TextBlock section;
    readonly Dictionary<string,Border> covers=new Dictionary<string,Border>(); readonly Dictionary<string,StackPanel> blockPanels=new Dictionary<string,StackPanel>();
    static Brush Slate=ColorBrush("#182538");
    string DisplayName(string id){
        string title;if(p.Titles.TryGetValue(id,out title)&&!String.IsNullOrWhiteSpace(title))return title;
        string kind=WidgetKind(id);var title12=Slot12Name(id);if(title12!=null)return title12+(IsWidgetCopy(id)?" · "+WidgetCopyNumber(id):"");var index=Array.IndexOf(ids,kind);
        if(index<0)return IsMedia(id)?L("Медиа","Media"):IsNote(id)?L("Заметка","Note"):L("Свой виджет","Custom widget");
        return DefaultWidgetName(index)+(IsWidgetCopy(id)?" · "+WidgetCopyNumber(id):"");
    }
    bool IsBuilder(string id){return WidgetKind(id)=="custom" || id.StartsWith("block-");}
    void Shell(){
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(10)});
        Content=stage;stage.Children.Add(home);home.Background=StudioBase;
        var title=Label("",12,StudioText);title.Margin=new Thickness(12,0,0,0);
        title.Inlines.Add(new System.Windows.Documents.InlineUIContainer(new Image{Source=Sample("Mark"),Width=19,Height=19,Margin=new Thickness(0,0,7,0)}){BaselineAlignment=BaselineAlignment.Center});
        title.Inlines.Add(new System.Windows.Documents.Run(L("Slot   ·   Рабочий стол","Slot   ·   Desktop")));
        var header=Heading(title,false);header.Height=38;header.Background=StudioBase;
        var chrome=new Border{Child=header,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,0,1)};
        DockPanel.SetDock(chrome,Dock.Top);home.Children.Add(chrome);
        var rail=StudioNavigation();DockPanel.SetDock(rail,Dock.Left);home.Children.Add(rail);
        var main=new DockPanel();home.Children.Add(main);
        main.Children.Add(studioContent);studioContent.HorizontalContentAlignment=HorizontalAlignment.Stretch;studioContent.VerticalContentAlignment=VerticalAlignment.Stretch;
        galleryContent=StudioLibrary();SetStudioSection("Библиотека",galleryContent,false);
        Styles();if(IsDesignSelfTest)return;StartDesktopWatcher();var handle=new WindowInteropHelper(this).EnsureHandle();HwndSource.FromHwnd(handle).AddHook(HotMessage);
        if(!IsDesignPreview)RegisterHotKey(handle,71,0x4003,0x4E);
        Application.Current.SessionEnding+=(s,e)=>{foreach(var note in notes.Values)note.Flush();Save();};
    }
    void Card(string id,string name,string glyph){AddStudioCard(id,name);}
    // Each translated card is searchable by its common names in either UI language.
    static string LibrarySearchTerms(string id){
        switch(WidgetKind(id)){
            case "music":return "музыка музыкальный плеер трек песни spotify яндекс субтитры lyrics player audio";
            case "media":return "медиа картинка фото фотография gif гиф видео image photo picture video";
            case "clock":return "часы время часики clock time";
            case "weather":return "погода прогноз температура осадки weather forecast";
            case "calendar":return "календарь дата месяц праздники calendar date month";
            case "pulse":return "пульс пк мониторинг процессор видеокарта температура cpu gpu ram vram цп цпу озу датчики usage hardware performance temperature";
            case "battery":return "батарея батарейка заряд аккумулятор наушники мышь bluetooth battery charge";
            case "network":return "сеть интернет пинг wifi wi-fi ethernet network ping connection";
            case "markets":return "деньги курсы валюта обмен крипта биржа currency crypto rates";
            case "launcher":return "ярлыки запуск программы приложения launcher shortcuts apps";
            case "tasks":return "задачи список чеклист дела tasks checklist to-do";
            case "s12-drawing":return "доска рисовалка рисование рисунок скетч паинт paint drawing sketch";
            case "s12-desktop-panel":return "панель фон рамка стекло рабочий стол panel desktop glass";
            default:
                return IsNote(id)?"заметка блокнот записи note notepad memo":
                    IsBuilderKind(id)?"конструктор блоки свой виджет widget builder":"";
        }
    }
    static bool IsBuilderKind(string id){return WidgetKind(id)=="custom"||id.StartsWith("block-",StringComparison.Ordinal);}
    static string NormalizeLibraryQuery(string value){return value.Replace('ё','е').Replace('Ё','Е');}
    static bool LibraryQueryMatches(string title,string id,string[] normalizedTerms){
        if(normalizedTerms.Length==0)return true;
        var searchable=NormalizeLibraryQuery(title+" "+LibrarySearchTerms(id));
        foreach(var term in normalizedTerms)
            if(searchable.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)return false;
        return true;
    }
    void Filter(){
        if(search==null)return;
        string query=search.Text.Trim();
        var terms=NormalizeLibraryQuery(query).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        int placed=0,matched=0,addedMatches=0;
        foreach(var e in covers){
            string id=e.Key;
            bool extra=IsWidgetCopy(id)||p.Titles.ContainsKey(id),active=p.Layout[id].Visible;
            if(active)placed++;
            InsertLibraryCard(e.Value,id,active);
            bool liked=IsWidgetLiked(id);SyncLibraryFavorite(id,liked);
            bool kind=filter==FavoritesFilter&&liked||filter=="Все"||filter=="Системные"&&!extra||filter=="Мои"&&extra||filter==DesktopFilter&&active;
            // Retire gallery templates without deleting existing widget instances or their settings.
            if(RetiredLibraryWidget(id)&&filter!=DesktopFilter&&filter!=FavoritesFilter)kind=false;
            bool visible=kind&&LibraryQueryMatches(DisplayName(id),id,terms);
            e.Value.Visibility=ShowIf(visible);if(visible){matched++;if(active)addedMatches++;}
        }
        ShowLibraryGroupHeaders(addedMatches,matched-addedMatches);
        RefreshLibraryResults(placed,matched,query.Length>0);
    }

    void RestoreExtras(){ReconcileWidgetInstances();}
    string CreateExtra(bool note,string name,bool persist=true){string id=(note?"note-":"block-")+Guid.NewGuid().ToString("N");p.Layout[id]=new Placement{X=90,Y=90,Visible=true,Theme=note?(p.Titles.Keys.Count(IsNote)%2==0?Lemon:Rose):null};p.Titles[id]=name;CreateTile(id,p.Layout[id]);Card(id,name,note?"✎":"⊞");ApplyTheme();if(!IsDesignSelfTest&&!WidgetsSuppressed)tiles[id].Show();if(persist)Save();Filter();return id;}
    void NewNote(){string id=CreateExtra(true,L("Заметка ","Note ")+(1+p.Titles.Keys.Count(IsNote)));tiles[id].Activate();}
    [DllImport("user32")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint vk);
    IntPtr HotMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x312&&wp.ToInt32()==71){NewNote();handled=true;}
        if(msg==0x007e||msg==0x02e0)ScheduleDisplayLayoutRefresh(); // WM_DISPLAYCHANGE / WM_DPICHANGED
        return IntPtr.Zero;
    }
    [DllImport("user32")]static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder text,int n);
    void SwitchStyle(Window w){var h=new WindowInteropHelper(w).Handle;if(h==IntPtr.Zero)return;int v=GetWindowLong(h,-20);SetWindowLong(h,-20,(p.HideSwitcher||zoneSurfaces.ContainsKey(w))?(v|128)&~0x40000:(v&~128)|0x40000);}
    delegate void ForegroundEvent(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32")]static extern IntPtr SetWinEventHook(uint low,uint high,IntPtr module,ForegroundEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32")]static extern bool UnhookWinEvent(IntPtr handle);
    [DllImport("user32")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32")]static extern IntPtr GetAncestor(IntPtr hwnd,uint kind);
    [DllImport("user32")]static extern IntPtr GetTopWindow(IntPtr parent);
    [DllImport("user32")]static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32")]static extern IntPtr GetShellWindow();
    [DllImport("user32")]static extern bool ShowWindow(IntPtr hwnd,int command);
    const int WidgetExTopmost=0x8,WidgetExToolWindow=0x80;
    const uint WidgetNoActivateOrMove=0x0001|0x0002|0x0010|0x0200;
    ForegroundEvent desktopEvent; IntPtr desktopHook,desktopMinimizeHook,desktopReorderHook;
    bool desktopMode,desktopEventPending;
    uint desktopReorderShellPid;
    static string DesktopWindowClass(IntPtr hwnd){
        if(hwnd==IntPtr.Zero)return "";
        var text=new System.Text.StringBuilder(80);
        GetClassName(hwnd,text,text.Capacity);return text.ToString();
    }
    static bool IsDesktop(IntPtr hwnd){
        var name=DesktopWindowClass(hwnd);
        if(name!="Progman"&&name!="WorkerW")return false;
        var shell=GetShellWindow();uint shellPid,windowPid;
        return shell!=IntPtr.Zero&&GetWindowThreadProcessId(shell,out shellPid)!=0&&
            GetWindowThreadProcessId(hwnd,out windowPid)!=0&&shellPid==windowPid;
    }
    static bool ShellDesktopTransition(IntPtr foreground,IntPtr root,IntPtr owner){
        if(foreground==IntPtr.Zero)return true;
        var shell=GetShellWindow();uint shellPid;
        if(shell==IntPtr.Zero||GetWindowThreadProcessId(shell,out shellPid)==0)return false;
        foreach(var candidate in new[]{foreground,root,owner}){
            uint pid;
            if(candidate==IntPtr.Zero||GetWindowThreadProcessId(candidate,out pid)==0||pid!=shellPid)continue;
            var name=DesktopWindowClass(candidate);
            if(name=="Shell_TrayWnd"||name=="Shell_SecondaryTrayWnd")return true;
        }
        return false;
    }
    static bool WidgetDesktopFocus(bool shellForeground,bool shellTransition,IntPtr ordinaryApp){
        return shellForeground||shellTransition&&ordinaryApp==IntPtr.Zero;
    }
    static bool WidgetDesktopMode(bool keep,bool previous,bool shellForeground,bool widgetForeground){
        // Desktop focus permits restoration, but never changes the widget's topmost flag.
        return keep&&(shellForeground||previous&&widgetForeground);
    }
    static bool DesktopOnlyWidgetLift(bool desktopMode,IntPtr ordinaryApp){
        return desktopMode&&ordinaryApp==IntPtr.Zero;
    }
    static bool WidgetTopmost(bool pinned,bool shown,bool suppressed,bool desktopOnly=false){
        return shown&&!suppressed&&(pinned||desktopOnly);
    }
    static bool PlaceWidgetBelow(IntPtr widget,IntPtr anchor){
        return widget!=IntPtr.Zero&&anchor!=IntPtr.Zero&&
            (GetWindow(widget,3)==anchor||SetWindowPos(widget,anchor,0,0,0,0,WidgetNoActivateOrMove));
    }
    static void RestoreDesktopWidget(IntPtr hwnd){
        if(hwnd!=IntPtr.Zero&&(IsIconic(hwnd)||!IsWindowVisible(hwnd)))ShowWindow(hwnd,4); // SW_SHOWNOACTIVATE
    }
    static bool IsAboveDesktopSurface(IntPtr hwnd,IntPtr shell){
        var cursor=GetTopWindow(IntPtr.Zero);
        for(int i=0;i<512&&cursor!=IntPtr.Zero;i++,cursor=GetWindow(cursor,2)){
            if(cursor==hwnd)return true;
            if(cursor==shell)return false;
        }
        return false;
    }
    static bool OrdinaryDepthWindow(IntPtr hwnd,HashSet<IntPtr> widgetHandles){
        if(hwnd==IntPtr.Zero||widgetHandles.Contains(hwnd)||!IsWindowVisible(hwnd)||IsIconic(hwnd))return false;
        if((GetWindowLong(hwnd,-20)&(WidgetExTopmost|WidgetExToolWindow))!=0)return false;
        switch(DesktopWindowClass(hwnd)){
            case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
            case "TaskListThumbnailWnd":case "#32768":return false;
        }
        GameRect rectangle;
        if(MonitorFromWindow(hwnd,0)==IntPtr.Zero||!GetWindowRect(hwnd,out rectangle)||rectangle.Right<=rectangle.Left||rectangle.Bottom<=rectangle.Top)return false;
        int cloaked;return GameDwmFlag(hwnd,14,out cloaked,4)!=0||cloaked==0;
    }
    static IEnumerable<IntPtr> WindowsInDepth(){
        var hwnd=GetTopWindow(IntPtr.Zero);
        for(int limit=0;limit<512&&hwnd!=IntPtr.Zero;limit++){
            yield return hwnd;
            var next=GetWindow(hwnd,2);if(next==hwnd)break;hwnd=next; // GW_HWNDNEXT
        }
    }
    static IntPtr BottomWindowInDepth(IEnumerable<IntPtr> depth,Func<IntPtr,bool> ordinary,IntPtr shell,IntPtr alternateShell){
        var last=IntPtr.Zero;
        foreach(var hwnd in depth){
            // A visible native app can remain non-minimized UNDER a raised Progman
            // after Show Desktop. It is not a visible occluder in this mode.
            if(hwnd==shell||hwnd==alternateShell)break;
            if(ordinary(hwnd))last=hwnd;
        }
        return last;
    }
    static IntPtr VisibleDesktopBoundary(IntPtr hwnd){
        return IsDesktop(hwnd)&&IsWindowVisible(hwnd)&&!IsIconic(hwnd)?hwnd:IntPtr.Zero;
    }
    static IntPtr BottomOrdinaryApp(HashSet<IntPtr> widgetHandles,IntPtr shell=default(IntPtr),IntPtr alternateShell=default(IntPtr)){
        // Without a raised desktop fence, keep widgets behind every ordinary app.
        return BottomWindowInDepth(WindowsInDepth(),hwnd=>OrdinaryDepthWindow(hwnd,widgetHandles),shell,alternateShell);
    }

    readonly DispatcherTimer desktopSettle=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
    readonly DispatcherTimer desktopDepthWatch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(400)};
    void EnsureDesktopReorderHook(){
        var shell=GetShellWindow();uint pid=0;
        if(shell!=IntPtr.Zero)GetWindowThreadProcessId(shell,out pid);
        if(desktopEvent==null||pid==desktopReorderShellPid)return;
        if(desktopReorderHook!=IntPtr.Zero)UnhookWinEvent(desktopReorderHook);
        desktopReorderShellPid=pid;
        desktopReorderHook=pid==0?IntPtr.Zero:SetWinEventHook(0x8004,0x8004,IntPtr.Zero,desktopEvent,pid,0,2);
    }
    void SyncDesktop(){
        if(quitting||IsDesignSelfTest)return;
        EnsureDesktopReorderHook();
        var foreground=GetForegroundWindow();var owner=foreground==IntPtr.Zero?IntPtr.Zero:GetAncestor(foreground,3); // GA_ROOTOWNER
        var handles=new HashSet<IntPtr>();
        foreach(var window in tiles.Values){
            var hwnd=new WindowInteropHelper(window).Handle;if(hwnd!=IntPtr.Zero)handles.Add(hwnd);
        }
        bool activeWidget=handles.Contains(foreground)||handles.Contains(owner);
        var root=foreground==IntPtr.Zero?IntPtr.Zero:GetAncestor(foreground,2); // GA_ROOT (the icon list can have focus)
        bool shellForeground=IsDesktop(foreground)||IsDesktop(root)||(DesktopWindowClass(foreground)=="#32768"&&IsDesktop(owner));
        bool shellTransition=ShellDesktopTransition(foreground,root,owner);
        // Respect Explorer's current depth only while resolving Show Desktop.
        // On regular app focus the full window stack still protects app content.
        bool raisedDepth=p.StayDesktop&&(shellForeground||shellTransition||desktopMode&&activeWidget);
        var shellBoundary=raisedDepth?VisibleDesktopBoundary(GetShellWindow()):IntPtr.Zero;
        var alternateBoundary=raisedDepth?VisibleDesktopBoundary(root):IntPtr.Zero;
        var behind=WidgetsSuppressed?IntPtr.Zero:BottomOrdinaryApp(handles,shellBoundary,alternateBoundary);
        bool desktopFocus=WidgetDesktopFocus(shellForeground,shellTransition,behind);
        desktopMode=WidgetDesktopMode(p.StayDesktop,desktopMode,desktopFocus,activeWidget)&&!WidgetsSuppressed;
        // On real Win+D Explorer raises Progman over the normal band. HWND_TOP alone
        // cannot reliably move a background process above it. Use temporary topmost only
        // while the desktop owns focus and no ordinary window can be covered.
        bool desktopOnly=DesktopOnlyWidgetLift(desktopMode,behind);
        if(desktopOnly&&!desktopDepthWatch.IsEnabled)desktopDepthWatch.Start();
        else if(!desktopOnly&&desktopDepthWatch.IsEnabled)desktopDepthWatch.Stop();
        IntPtr bottomLifted=IntPtr.Zero;
        bool wantsZones=!WidgetsSuppressed&&tiles.Any(entry=>WidgetKind(entry.Key)==CanvasPanelId&&entry.Value.IsVisible&&PanelBelowIcons(p.Layout[entry.Key]));
        if(wantsZones&&!zoneWatch.IsEnabled)zoneWatch.Start();
        else if(!wantsZones&&zoneWatch.IsEnabled)zoneWatch.Stop();
        var zoneHost=wantsZones?FindZoneHost():new ZoneHost();
        var zoneAnchor=zoneHost.Icons;
        foreach(var entry in tiles.OrderBy(entry=>IsCanvasDecoration(entry.Key)?1:0)){
            Placement pos;if(!p.Layout.TryGetValue(entry.Key,out pos))continue;
            var w=entry.Value;
            if(BakedPanelCurrent(entry.Key)){RemoveZoneSurface(w);RemoveCanvasOverhang(w);if(w.IsVisible)w.Hide();continue;}
            RefreshWidgetPointerSurface(entry.Key,w,pos);
            var hwnd=new WindowInteropHelper(w).Handle;
            if(desktopMode&&pos.Visible&&w.IsVisible)RestoreDesktopWidget(hwnd);
            if(SyncZonePanel(entry.Key,w,pos,zoneHost,ref zoneAnchor))continue;
            bool top=WidgetTopmost(pos.AlwaysOnTop,pos.Visible&&w.IsVisible,WidgetsSuppressed,desktopOnly);
            if(w.Topmost!=top)w.Topmost=top;
            if(!pos.Visible||!w.IsVisible||WidgetsSuppressed||hwnd==IntPtr.Zero||IsIconic(hwnd)){RemoveCanvasOverhang(w);continue;}

            if(top){
                // Temporary lifts keep decoration widgets behind the other lifted widgets.
                if(desktopOnly&&!pos.AlwaysOnTop&&(bottomLifted==IntPtr.Zero||PlaceWidgetBelow(hwnd,bottomLifted)))bottomLifted=hwnd;
            }else if(PlaceWidgetBelow(hwnd,behind))behind=hwnd;
            SyncCanvasOverhang(entry.Key,w,pos,hwnd);
        }
    }

    bool desktopForegroundCheckPending,desktopFullscreenSettle;
    void ScheduleDesktop(){
        SyncDesktop();
        desktopSettle.Stop();desktopSettle.Start();
    }
    void QueueDesktopSync(bool foregroundChanged=false){
        if(quitting||IsDesignSelfTest)return;
        if(foregroundChanged)desktopForegroundCheckPending=true;
        if(desktopEventPending)return;
        desktopEventPending=true;
        Dispatcher.BeginInvoke(new Action(()=>{
            desktopEventPending=false;
            bool checkForeground=desktopForegroundCheckPending;desktopForegroundCheckPending=false;
            if(quitting)return;
            if(checkForeground){
                CheckFullscreenForegroundChange();
                // Exclusive D3D can outlive the focus event briefly while the graphics mode switches.
                desktopFullscreenSettle=fullscreenPaused;
            }
            ScheduleDesktop();
        }),DispatcherPriority.Background);
    }
    void StartDesktopWatcher(){
        zoneWatch.Tick+=(s,e)=>ZoneWatchTick();
        desktopDepthWatch.Tick+=(s,e)=>SyncDesktop();
        Application.Current.Exit+=(s,e)=>{
            zoneWatch.Stop();foreach(var window in zoneSurfaces.Keys.ToArray())RemoveZoneSurface(window);
        };
        desktopSettle.Tick+=(s,e)=>{
            desktopSettle.Stop();
            if(desktopFullscreenSettle){desktopFullscreenSettle=false;CheckFullscreenForegroundChange();}
            SyncDesktop();
        };
        desktopEvent=delegate(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time){
            // Some shells finish minimizing their last app after the foreground event.
            if(evt==3)QueueDesktopSync(true);
            else if(evt==0x8004){
                // Explorer may reorder its desktop surface without sending a foreground change.
                if(p.StayDesktop&&child==0&&(obj==0||obj==-4)&&IsDesktop(hwnd))QueueDesktopSync(true);
            }else if(p.StayDesktop&&hwnd!=IntPtr.Zero&&obj==0&&child==0)QueueDesktopSync();
        };
        // Observe focus even if Win+D support is disabled: native z-order is still enforced.
        desktopHook=SetWinEventHook(3,3,IntPtr.Zero,desktopEvent,0,0,0);
        desktopMinimizeHook=SetWinEventHook(0x0016,0x0017,IntPtr.Zero,desktopEvent,0,0,2); // MINIMIZESTART/END, skip own process
        EnsureDesktopReorderHook();
        Application.Current.Exit+=(s,e)=>{
            desktopSettle.Stop();desktopDepthWatch.Stop();if(desktopHook!=IntPtr.Zero)UnhookWinEvent(desktopHook);
            if(desktopMinimizeHook!=IntPtr.Zero)UnhookWinEvent(desktopMinimizeHook);
            if(desktopReorderHook!=IntPtr.Zero)UnhookWinEvent(desktopReorderHook);
        };
    }
    void WireTile(Window w){
        w.SourceInitialized+=(s,e)=>{SwitchStyle(w);QueueDesktopSync();};
        w.StateChanged+=(s,e)=>QueueDesktopSync();
        w.IsVisibleChanged+=(s,e)=>QueueDesktopSync();
    }
    void CheckDesktopWidgetZOrder(){
        var saved=json.Deserialize<Placement>("{}");
        CheckStudio(!saved.AlwaysOnTop&&!WidgetTopmost(false,true,false)&&WidgetTopmost(true,true,false),
            "Widgets are below normal app windows unless explicitly pinned");
        var pinned=new Placement{AlwaysOnTop=true};
        CheckStudio(pinned.Draft().AlwaysOnTop&&json.Deserialize<Placement>(json.Serialize(pinned)).AlwaysOnTop,
            "An individual topmost pin is persisted");
        CheckStudio(WidgetDesktopMode(true,false,true,false)&&WidgetDesktopMode(true,true,false,true)&&
            !WidgetDesktopMode(true,false,false,true)&&!WidgetDesktopMode(true,true,false,false)&&!WidgetDesktopMode(false,true,true,true),
            "Desktop restoration survives widget interactions without promoting other apps");
        var appHandle=new IntPtr(123);
        CheckStudio(WidgetDesktopFocus(true,false,appHandle)&&WidgetDesktopFocus(false,true,IntPtr.Zero)&&
            !WidgetDesktopFocus(false,true,appHandle)&&!WidgetDesktopFocus(false,false,IntPtr.Zero),
            "Win+D restores through transient shell focus without lifting over a visible app");
        CheckStudio(DesktopOnlyWidgetLift(true,IntPtr.Zero)&&WidgetTopmost(false,true,false,true)&&
            !DesktopOnlyWidgetLift(true,appHandle)&&!DesktopOnlyWidgetLift(false,IntPtr.Zero)&&
            !WidgetTopmost(false,true,false,DesktopOnlyWidgetLift(true,appHandle))&&
            !WidgetTopmost(true,false,false,true)&&!WidgetTopmost(true,true,true,true),
            "Win+D temporarily lifts visible widgets only on the unoccupied desktop");
        var raisedShell=new IntPtr(124);var lingeringApp=new IntPtr(125);var workerDesktop=new IntPtr(126);
        Func<IntPtr,bool> ordinary=hwnd=>hwnd==appHandle||hwnd==lingeringApp;
        CheckStudio(BottomWindowInDepth(new[]{raisedShell,lingeringApp},ordinary,raisedShell,IntPtr.Zero)==IntPtr.Zero&&
            BottomWindowInDepth(new[]{appHandle,raisedShell,lingeringApp},ordinary,raisedShell,IntPtr.Zero)==appHandle&&
            BottomWindowInDepth(new[]{workerDesktop,appHandle,raisedShell},ordinary,raisedShell,workerDesktop)==IntPtr.Zero&&
            BottomWindowInDepth(new[]{appHandle,raisedShell,lingeringApp},ordinary,IntPtr.Zero,IntPtr.Zero)==lingeringApp,
            "Win+D ignores an app left behind raised Explorer without lifting over an app still in front");

        var menu=((Border)tiles["clock"].Content).ContextMenu;
        var command=menu.Items.OfType<MenuItem>().Single(i=>i.Name=="WidgetAlwaysOnTop");
        CheckStudio(command.IsCheckable,"Desktop widget has a checkable topmost command");
        var fixture=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true};
        var drag=new Placement();
        RefreshWidgetPointerSurface("clock",fixture,drag);
        CheckStudio(((SolidColorBrush)fixture.Background).Color.A==1&&fixture.Background.IsFrozen,
            "An unlocked widget has a compositor hit area even where its material is fully transparent");
        drag.Locked=true;RefreshWidgetPointerSurface("clock",fixture,drag);
        CheckStudio(((SolidColorBrush)fixture.Background).Color.A==0,
            "Locking restores true zero-alpha desktop pixels; decorations also retain native pass-through");
        drag.Locked=false;RefreshWidgetPointerSurface("clock",fixture,drag);
        CheckStudio(((SolidColorBrush)fixture.Background).Color.A==1,
            "Unlocking restores the full-window target without recreating the widget");
        var bounds=new Size(220,104);
        CheckStudio(ResizeEdgeDirections(new Point(120,51),bounds)==new Point(0,0)&&
            ResizeEdgeDirections(new Point(120,5),bounds)==new Point(0,-1)&&
            ResizeEdgeDirections(new Point(120,99),bounds)==new Point(0,1)&&
            ResizeEdgeDirections(new Point(5,51),bounds)==new Point(-1,0)&&
            ResizeEdgeDirections(new Point(215,51),bounds)==new Point(1,0)&&
            ResizeEdgeDirections(new Point(205,16),bounds)==new Point(1,-1),
            "Empty interior drags; transparent sides and corners keep their own resize targets");
        CheckStudio(InteractiveResizeTarget(new Button())&&InteractiveResizeTarget(new Slider())&&
            InteractiveResizeTarget(new TextBox())&&!InteractiveResizeTarget(new Grid()),
            "Expanding the hit area does not change drag exclusions for interactive content");
        fixture.Close();
    }
    void Overlay(Window token){
        var body=(StackPanel)token.Content;token.Content=null;var panel=new DockPanel();
        var heading=new DockPanel();DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
        var close=ActionButton("×",token.Close);DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);heading.Children.Add(Label(token.Title,21,white));
        foreach(var child in body.Children.OfType<TextBlock>())child.Foreground=pale;
        panel.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var shade=new Grid{Background=ColorBrush("#990D1420")};var surface=new Border{Width=460,MaxWidth=ActualWidth>100?ActualWidth:460,Margin=new Thickness(8,18,8,18),Padding=new Thickness(18),Background=Slate,CornerRadius=new CornerRadius(16),Child=panel};
        shade.Children.Add(surface);stage.Children.Add(shade);home.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=5};home.IsEnabled=false;
        token.Closed+=(s,e)=>{stage.Children.Remove(shade);home.Effect=null;home.IsEnabled=true;};
    }
    void ThemeCards(Panel host,ComboBox combo){
        combo.Visibility=Visibility.Collapsed;
        var row=new WrapPanel{Margin=new Thickness(0,4,0,9)};host.Children.Insert(host.Children.IndexOf(combo)+1,row);
        Action refresh=()=>{foreach(Button button in row.Children){bool selected=Equals(button.Tag,combo.SelectedItem);
            button.Background=selected?StudioSelected:StudioPanel;button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;}};
        foreach(string variant in combo.Items){string name=variant;string display=name=="Общее"?L("Как в приложении","Match app"):IsSticky(name)?StickyName(name):PaletteName(Palette(name));
            var button=StudioButton(display,()=>combo.SelectedItem=name);button.Tag=name;row.Children.Add(button);}
        combo.SelectionChanged+=(s,e)=>refresh();refresh();
    }
    void AddWheel(Panel panel,TextBox hex){StudioColorPicker(panel,hex);}
    static Color WheelColor(double x,double y){double r=Math.Sqrt(x*x+y*y)/44;if(r>1)return Colors.Transparent;double h=(Math.Atan2(y,x)/Math.PI*3+6)%6;Func<double,byte> ch=n=>(byte)(255*(1-r*Math.Max(0,Math.Min(1,Math.Min((n+h)%6,4-(n+h)%6)))));return Color.FromRgb(ch(5),ch(3),ch(1));}
    StackPanel MonthPanel;string monthKey="";int monthOffset;
    void RenderMonth(){
        if(MonthPanel==null||!p.Layout.ContainsKey("calendar"))return;
        var look=p.Layout["calendar"];var today=DateTime.Today;
        string key=today.ToString("d")+":"+monthOffset+":"+p.MonthGrid+":"+p.Monday+":"+p.Weekends+":"+CalendarAgendaKey(look);
        if(key==monthKey)return;monthKey=key;MonthPanel.Children.Clear();if(CalendarShowsAgenda(look)){MonthPanel.Children.Add(BuildCalendarAgenda(look,today,false));return;}if(!p.MonthGrid)return;
        MonthPanel.Children.Add(CalendarMonth(look,today,monthOffset,p.Monday,p.Weekends,delta=>{monthOffset=Math.Max(-1200,Math.Min(1200,monthOffset+delta));RenderMonth();}));
    }
    static bool IsCalendarWeekend(DateTime day){return day.DayOfWeek==DayOfWeek.Saturday||day.DayOfWeek==DayOfWeek.Sunday;}
    static string CalendarHolidayKey(DateTime day){return day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static DateTime[] CalendarHolidayDates(WidgetLook look){
        if(look==null||look.CalendarHolidays==null)return new DateTime[0];
        var dates=new SortedSet<DateTime>();DateTime parsed;
        foreach(string value in look.CalendarHolidays)
            if(DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)
                &&parsed.Year>=1900&&parsed.Year<=2100)dates.Add(parsed);
        return dates.ToArray();
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Placement,CalendarPreviewFocus> calendarPreviewMonths=
        new System.Runtime.CompilerServices.ConditionalWeakTable<Placement,CalendarPreviewFocus>();
    sealed class CalendarPreviewFocus {public DateTime Date;}
    int CalendarPreviewMonthOffset(Placement draft,DateTime today,int fallback){
        CalendarPreviewFocus focus;
        return calendarPreviewMonths.TryGetValue(draft,out focus)?(focus.Date.Year-today.Year)*12+focus.Date.Month-today.Month:fallback;
    }
    void AddCalendarHolidayOptions(StackPanel host,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        var box=new StackPanel{Name="CalendarHolidayOptions",Margin=new Thickness(0,10,0,5)};
        host.Children.Add(box);
        box.Children.Add(StudioTitle(L("Праздничные даты","Holiday dates"),15));
        var hint=Label(L("Добавьте свои даты. Цвет праздников можно изменить отдельно от выходных.",
            "Add your own dates. Holiday color is separate from weekends."),12,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        var row=new DockPanel{Margin=new Thickness(0,6,0,5)};box.Children.Add(row);
        var pick=new DatePicker{Name="CalendarHolidayDatePicker",SelectedDate=DateTime.Today,DisplayDateStart=new DateTime(1900,1,1),
            DisplayDateEnd=new DateTime(2100,12,31),Language=System.Windows.Markup.XmlLanguage.GetLanguage(widgetRussian.IetfLanguageTag),ToolTip=L("Выберите дату праздника","Choose a holiday date")};
        System.Windows.Automation.AutomationProperties.SetName(pick,L("Дата праздника","Holiday date"));
        var alert=Label("",12,StudioMuted);alert.TextWrapping=TextWrapping.Wrap;
        var list=new ListBox{Name="CalendarHolidayList",MaxHeight=112,Margin=new Thickness(0,0,0,5)};
        System.Windows.Automation.AutomationProperties.SetName(list,L("Добавленные праздники","Added holidays"));
        var empty=Label(L("Праздничных дат пока нет.","No holiday dates yet."),12,StudioMuted);
        Action refresh=()=>{
            var dates=CalendarHolidayDates(draft.Look);
            list.ItemsSource=dates.Select(x=>new CalendarHolidayChoice{Date=x,Text=x.ToString("d MMMM yyyy",widgetRussian)}).ToArray();
            list.Visibility=ShowIf(dates.Length>0);empty.Visibility=ShowIf(dates.Length==0);
        };
        Action<DateTime> focus=date=>{
            calendarPreviewMonths.Remove(draft);calendarPreviewMonths.Add(draft,new CalendarPreviewFocus{Date=date});redraw();
        };
        var add=StudioButton(L("Добавить","Add"),()=>{
            if(!pick.SelectedDate.HasValue){alert.Text=L("Выберите дату.","Choose a date.");return;}
            var date=pick.SelectedDate.Value.Date;var dates=CalendarHolidayDates(draft.Look);
            if(!dates.Contains(date)){
                draft.Look.CalendarHolidays=dates.Concat(new[]{date}).OrderBy(x=>x).Select(CalendarHolidayKey).ToList();
                refresh();
            }
            alert.Text="";list.SelectedItem=list.Items.Cast<CalendarHolidayChoice>().FirstOrDefault(x=>x.Date==date);
            focus(date);
        });add.Name="CalendarHolidayAdd";DockPanel.SetDock(add,Dock.Right);row.Children.Add(add);row.Children.Add(pick);
        pick.DateValidationError+=(s,e)=>{e.ThrowException=false;alert.Text=L("Введите корректную дату или выберите её в календаре.",
            "Enter a valid date or choose it in the calendar.");};
        box.Children.Add(alert);box.Children.Add(empty);box.Children.Add(list);
        var actions=new WrapPanel();box.Children.Add(actions);
        var remove=StudioButton(L("Удалить дату","Remove date"),()=>{
            var selected=list.SelectedItem as CalendarHolidayChoice;if(selected==null)return;
            draft.Look.CalendarHolidays=CalendarHolidayDates(draft.Look).Where(x=>x!=selected.Date).Select(CalendarHolidayKey).ToList();
            refresh();redraw();
        });remove.Name="CalendarHolidayRemove";
        var view=StudioButton(L("Найти дату в примере","Show date in preview"),()=>{var selected=list.SelectedItem as CalendarHolidayChoice;if(selected!=null)focus(selected.Date);});
        view.Name="CalendarHolidayFind";actions.Children.Add(view);actions.Children.Add(remove);
        var today=StudioButton(L("Текущий месяц","Current month"),()=>{calendarPreviewMonths.Remove(draft);redraw();});
        today.Name="CalendarHolidayCurrentMonth";actions.Children.Add(today);
        Action update=()=>view.IsEnabled=remove.IsEnabled=list.SelectedItem is CalendarHolidayChoice;
        list.SelectionChanged+=(s,e)=>update();refresh();update();
    }
    sealed class CalendarHolidayChoice {
        public DateTime Date;public string Text;
        public override string ToString(){return Text;}
    }
    static string CalendarDateRole(DateTime date,DateTime month,DateTime today,bool isHoliday){
        if(date.Month!=month.Month||date.Year!=month.Year)return "calendar-neighbor";
        if(isHoliday)return "calendar-holiday";
        if(date.Date==today.Date)return "calendar-today";
        return IsCalendarWeekend(date)?"calendar-weekend":"calendar-weekday";
    }
    Brush CalendarWeekendThemeInk(Placement look){
        bool light=WidgetTheme(look)=="Paper"||WidgetTheme(look)=="Sorbet";
        return ColorBrush(light?"#973D49":"#FFAEAA");
    }
    Brush CalendarDateInk(Placement look,string role,bool isWeekend,bool highlightWeekends){
        // Keep the shared color highest and the pre-existing single dates color as the editable base.
        string explicitColor=WidgetColor(look,"unified-ink")??WidgetColor(look,role);
        if(explicitColor==null&&role=="calendar-today")
            explicitColor=WidgetColor(look,isWeekend?"calendar-weekend":"calendar-weekday");
        if(explicitColor==null&&role=="calendar-holiday"){
            bool light=WidgetTheme(look)=="Paper"||WidgetTheme(look)=="Sorbet";
            return ColorBrush(light?"#765527":"#FFD17A");
        }
        if(explicitColor==null)explicitColor=WidgetColor(look,"days");
        if(explicitColor!=null)return ColorBrush(explicitColor);
        return isWeekend&&highlightWeekends?CalendarWeekendThemeInk(look):WidgetBrush(look,"text",ThemeWidgetInk(look));
    }
    static string CalendarTodayMarkerMode(WidgetLook look){
        var value=look==null?null:look.CalendarTodayMarker;
        return value=="outline"||value=="none"?value:"fill";
    }
    Brush CalendarTodayMarkerBrush(Placement pos){
        var chosen=WidgetColor(pos,"calendar-today-marker");
        return chosen==null?ThemeWidgetAccent(pos):ColorBrush(chosen);
    }
    void PaintCalendarTodayMarker(Border cell,Placement pos){
        var mode=CalendarTodayMarkerMode(pos.Look);
        if(mode=="none")return;
        var marker=CalendarTodayMarkerBrush(pos);
        if(mode=="outline"){
            cell.BorderBrush=marker;cell.BorderThickness=new Thickness(1);
        }else{
            var color=((SolidColorBrush)marker).Color;
            cell.Background=new SolidColorBrush(Color.FromArgb(52,color.R,color.G,color.B));
        }
    }
    void AddCalendarTodayMarkerOptions(StackPanel host,Placement draft,Action redraw,Action editColor){
        var box=new StackPanel{Margin=new Thickness(0,8,0,3)};
        box.Children.Add(StudioTitle(L("Отметка сегодняшнего дня","Today's marker"),14));host.Children.Add(box);
        var values=new[]{"fill","outline","none"};
        var labels=new[]{L("Мягкая заливка","Soft fill"),L("Скруглённая обводка","Rounded outline"),L("Без отметки","No marker")};
        var chooser=new ComboBox{Name="CalendarTodayMarkerStyle",ItemsSource=labels,SelectedIndex=Array.IndexOf(values,CalendarTodayMarkerMode(draft.Look)),Margin=new Thickness(0,4,0,5)};
        System.Windows.Automation.AutomationProperties.SetName(chooser,L("Стиль отметки сегодняшнего дня","Today's marker style"));
        chooser.SelectionChanged+=(sender,args)=>{if(chooser.SelectedIndex>=0){draft.Look.CalendarTodayMarker=values[chooser.SelectedIndex];redraw();}};
        box.Children.Add(chooser);
        var color=StudioButton(L("Цвет отметки","Marker color"),editColor);color.Name="CalendarTodayEditMarkerColor";
        color.HorizontalAlignment=HorizontalAlignment.Left;box.Children.Add(color);
    }
    void CheckCalendarTodayMarker(){
        var pos=new Placement();
        var raw=new Border{CornerRadius=new CornerRadius(5)};
        PaintCalendarTodayMarker(raw,pos);
        CheckStudio(raw.Background is SolidColorBrush&&((SolidColorBrush)raw.Background).Color.A==52&&raw.BorderThickness.Left==0,"Legacy calendar keeps soft fill");
        var source=pos.Draft();var host=new StackPanel();int updates=0,opens=0;
        AddCalendarTodayMarkerOptions(host,source,()=>updates++,()=>opens++);
        StudioTestChildren(host).OfType<ComboBox>().Single(x=>x.Name=="CalendarTodayMarkerStyle").SelectedIndex=1;
        StudioTestChildren(host).OfType<Button>().Single(x=>x.Name=="CalendarTodayEditMarkerColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        source.Look.Colors["calendar-today-marker"]="#D73844";source.Look.Colors["calendar-today"]="#E6EEFF";
        var restored=json.Deserialize<Placement>(json.Serialize(source.Draft()));
        var ring=new Border{CornerRadius=new CornerRadius(5)};PaintCalendarTodayMarker(ring,restored);
        CheckStudio(updates==1&&opens==1&&ring.Background==null&&ring.BorderThickness.Left==1&&
            ((SolidColorBrush)ring.BorderBrush).Color==ColorBrush("#D73844").Color&&ring.CornerRadius.TopLeft==5&&
            WidgetColor(restored,"calendar-today")=="#E6EEFF"&&CalendarTodayMarkerMode(pos.Look)=="fill",
            "The rounded outline and color persist separately from digit colors and the live original");
        restored.Look.CalendarTodayMarker="none";var empty=new Border();PaintCalendarTodayMarker(empty,restored);
        CheckStudio(empty.Background==null&&empty.BorderBrush==null,"The calendar marker can be hidden");
    }
    Brush CalendarRoleSwatch(Placement look,string key){
        if(key=="calendar-today-marker")return CalendarTodayMarkerBrush(look);
        if(key=="weekdays")return WidgetBrush(look,key,ThemeWidgetAccent(look));
        bool weekend=key=="calendar-weekend"||(key=="calendar-today"&&IsCalendarWeekend(DateTime.Today));
        Brush ink=CalendarDateInk(look,key,weekend,p.Weekends);
        if(key=="calendar-neighbor"&&(WidgetColor(look,key)==null||WidgetColor(look,"unified-ink")!=null)){
            ink=ink.Clone();ink.Opacity=.56;
        }
        return ink;
    }
    StackPanel CalendarMonth(Placement look,DateTime today,int offset,bool monday,bool weekends,Action<int> navigate){
        var host=new StackPanel();var month=new DateTime(today.Year,today.Month,1).AddMonths(offset);
        var ink=WidgetBrush(look,"text",ThemeWidgetInk(look));var accent=ThemeWidgetAccent(look);
        if(WidgetPart(look,"month-nav")){
            var bar=new DockPanel{Margin=new Thickness(0,2,0,4)};host.Children.Add(bar);
            foreach(var d in new[]{-1,1}){
                int delta=d;var b=NoteTool(d<0?"‹":"›",d<0?L("Предыдущий месяц","Previous month"):L("Следующий месяц","Next month"),navigate==null?(Action)null:()=>navigate(delta));
                b.Background=Brushes.Transparent;b.Foreground=ink;b.FontSize=21;DockPanel.SetDock(b,d<0?Dock.Left:Dock.Right);bar.Children.Add(MarkWidgetMoveRole(b,d<0?"calendar-nav-back":"calendar-nav-forward"));
            }
            var caption=Label(month.ToString("MMMM yyyy",widgetRussian),14,WidgetBrush(look,"month-nav",accent));caption.HorizontalAlignment=HorizontalAlignment.Center;caption.VerticalAlignment=VerticalAlignment.Center;caption.FontFamily=WidgetElementFont(look,"month-nav",WidgetTheme(look)=="Pixel Arcade"?"Consolas":"Segoe UI");bar.Children.Add(MarkWidgetMoveRole(navigate==null?MarkDraftRole(caption,"month-nav accent"):caption,"month-nav"));
        }
        var grid=new UniformGrid{Columns=7};host.Children.Add(grid);var start=month.AddDays(-(((int)month.DayOfWeek+(monday?6:0))%7));
        string fallback=WidgetTheme(look)=="Pixel Arcade"?"Consolas":"Segoe UI";
        var headlineFont=WidgetElementFont(look,"weekdays",fallback);var dateFont=WidgetElementFont(look,"days",fallback);
        var holidays=new HashSet<DateTime>(CalendarHolidayDates(look.Look));
        for(int i=0;i<49;i++){
            bool heading=i<7;if(heading&&!WidgetPart(look,"weekdays"))continue;
            var d=start.AddDays(heading?i:i-7);bool isWeekend=IsCalendarWeekend(d);
            string role=heading?"weekdays":CalendarDateRole(d,month,today,holidays.Contains(d.Date));
            var tint=heading?WidgetBrush(look,"weekdays",isWeekend&&weekends?CalendarWeekendThemeInk(look):accent):
                CalendarDateInk(look,role,isWeekend,weekends);
            var t=Label(heading?d.ToString("ddd",widgetRussian):d.Day.ToString(),13,tint);t.TextAlignment=TextAlignment.Center;t.FontFamily=heading?headlineFont:dateFont;
            if(role=="calendar-neighbor"&&(WidgetColor(look,role)==null||WidgetColor(look,"unified-ink")!=null))t.Opacity=.56;
            var cell=new Border{Margin=new Thickness(1,0,1,1),CornerRadius=new CornerRadius(5),Child=t};
            if(role=="calendar-holiday"){
                cell.ToolTip=L("Праздник","Holiday")+" · "+d.ToString("D",widgetRussian);
                System.Windows.Automation.AutomationProperties.SetName(cell,(string)cell.ToolTip);
            }
            bool isToday=!heading&&d.Date==today.Date;
            if(isToday){PaintCalendarTodayMarker(cell,look);t.FontWeight=FontWeights.Bold;}
            string markerRole=isToday&&CalendarTodayMarkerMode(look.Look)!="none"?" calendar-today-marker":"";
            grid.Children.Add(MarkWidgetMoveRole(navigate==null?MarkDraftRole(cell,heading?"weekdays accent":role+" days "+(isWeekend&&weekends?"accent":"text")+markerRole):cell,IndexedMoveRole("calendar-cell-",i)));
        }
        return host;
    }

    void BuildSpecial(string id,StackPanel stack){
        if(IsBuilder(id)){blockPanels[id]=stack;return;}
    }
    void RefreshBlocks(){foreach(var e in blockPanels){if(PaintStudioWidget(e.Key,e.Value))continue;string[] rows;if(!p.Blocks.TryGetValue(e.Key,out rows))rows=new[]{L("Текст:Мой виджет","Текст:My widget"),"Время"};var now=DateTime.Now;
        if(e.Value.Children.Count!=rows.Length){e.Value.Children.Clear();for(int i=0;i<rows.Length;i++)e.Value.Children.Add(MarkWidgetMoveRole(Label("",18,pale),IndexedMoveRole("widget-row-",i)));}
        for(int i=0;i<rows.Length;i++){string row=rows[i];((TextBlock)e.Value.Children[i]).Text=row=="Время"?now.ToString("HH:mm"):row=="Дата"?now.ToString("D",UiCulture):row=="Погода"?p.City+" "+p.Forecast:row=="Трек"?status:row=="Линия"?"────────":row.StartsWith("Текст:")?row.Substring(6):row;}}}
    public class WidgetFile {public string Name;public string[] Blocks;public StudioBlock[] Layout;}
    void Builder(string id){if(editor!=null)editor.Close();StudioBuilder(id);}
    void Styles(){
        using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("StudioSkin")){var styles=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);Application.Current.Resources.MergedDictionaries.Add(styles);}
        InstallStudioSelect(Application.Current.Resources);
    }
}


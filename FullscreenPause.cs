using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

public partial class Desk {
    [StructLayout(LayoutKind.Sequential)]
    struct GameRect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct GameMonitor { public int Size; public GameRect Area,Work; public int Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref GameMonitor info);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out GameRect area);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GameDwmRect(IntPtr hwnd,int key,out GameRect result,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GameDwmFlag(IntPtr hwnd,int key,out int result,int size);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    readonly uint gameSlotPid=(uint)Process.GetCurrentProcess().Id;
    readonly DispatcherTimer fullscreenPoll=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1250)};
    CancellationTokenSource activeBackgroundWork=new CancellationTokenSource();
    bool fullscreenPaused,updateBlockedByFullscreen;
    int clearFullscreenSamples;
    uint lastGameProbePid;
    IntPtr lastGameProbeWindow;
    bool lastGameProbeResult;
    event Action FullscreenActivityChanged;
    bool WidgetsSuppressed { get {return studioFocus||fullscreenPaused;} }
    CancellationToken BackgroundWorkToken { get {return activeBackgroundWork.Token;} }

    static bool CoversMonitor(GameRect window,GameRect area,bool maximizedWithCaption){
        if(maximizedWithCaption||area.Right<=area.Left||area.Bottom<=area.Top)return false;
        const int slop=4;
        return window.Left<=area.Left+slop&&window.Top<=area.Top+slop&&
            window.Right>=area.Right-slop&&window.Bottom>=area.Bottom-slop;
    }
    static bool IsDotaProcessName(string name){
        return String.Equals(name,"dota2",StringComparison.OrdinalIgnoreCase)||String.Equals(name,"dota2.exe",StringComparison.OrdinalIgnoreCase);
    }
    bool ForegroundIsKnownGame(IntPtr window,uint pid){
        if(lastGameProbeWindow==window&&lastGameProbePid==pid)return lastGameProbeResult;
        lastGameProbeWindow=window;lastGameProbePid=pid;lastGameProbeResult=false;
        try{using(var process=Process.GetProcessById((int)pid))lastGameProbeResult=IsDotaProcessName(process.ProcessName);}
        catch(Exception){}
        return lastGameProbeResult;
    }
    bool ForegroundBlocksSlot(){return ForegroundBlocksSlot(GetForegroundWindow());}
    bool ForegroundBlocksSlot(IntPtr hwnd){
        try{
            int state;bool notified=SHQueryUserNotificationState(out state)==0;
            if(notified&&state==1)return true; // Windows lock or screen saver.
            uint pid;
            if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out pid)==0||pid==gameSlotPid||
                !IsWindowVisible(hwnd)||IsIconic(hwnd))return false;
            var name=new StringBuilder(70);GetClassName(hwnd,name,name.Capacity);
            switch(name.ToString()){
                case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "#32768":case "TaskListThumbnailWnd":return false;
            }
            int cloaked;if(GameDwmFlag(hwnd,14,out cloaked,4)==0&&cloaked!=0)return false;
            if(ForegroundIsKnownGame(hwnd,pid))return true; // Dota may use a smaller captioned window.
            if(notified&&state==3)return true; // Exclusive Direct3D, even if its window rectangle is unusual.
            var display=MonitorFromWindow(hwnd,2);
            var info=new GameMonitor{Size=Marshal.SizeOf(typeof(GameMonitor))};
            if(display==IntPtr.Zero||!GetMonitorInfo(display,ref info))return false;
            GameRect bounds;
            if(GameDwmRect(hwnd,9,out bounds,Marshal.SizeOf(typeof(GameRect)))!=0&&!GetWindowRect(hwnd,out bounds))return false;
            bool maximized=IsZoomed(hwnd)&&(GetWindowLong(hwnd,-16)&0x00C00000)==0x00C00000;
            return CoversMonitor(bounds,info.Area,maximized);
        }catch(Exception){return false;}
    }
    void StartFullscreenWatch(){
        if(IsDesignSelfTest||IsDesignPreview)return;
        fullscreenPoll.Tick+=(sender,args)=>{CheckFullscreenState(false);CheckVisibleWidgetHealth();};
        fullscreenPoll.Start();CheckFullscreenState(true);
    }
    void CheckFullscreenState(bool immediate){
        if(quitting||IsDesignSelfTest||IsDesignPreview)return;
        if(!p.PauseOnFullscreen){clearFullscreenSamples=0;SetFullscreenPaused(false);return;}
        if(ForegroundBlocksSlot()){clearFullscreenSamples=0;SetFullscreenPaused(true);}
        else if(fullscreenPaused&&(immediate||++clearFullscreenSamples>=2)){clearFullscreenSamples=0;SetFullscreenPaused(false);}
    }
    static bool IsFullscreenSwitchSurface(string name){
        switch(name){
            case "#32768":case "TaskListThumbnailWnd":case "MultitaskingViewFrame":case "TaskSwitcherWindow":return true;
            default:return false;
        }
    }
    static bool ConfirmedFullscreenDeparture(IntPtr observed,IntPtr current,bool visible,bool minimized,bool cloaked,string windowClass){
        return observed!=IntPtr.Zero&&observed==current&&visible&&!minimized&&!cloaked&&
            !String.IsNullOrEmpty(windowClass)&&!IsFullscreenSwitchSurface(windowClass);
    }
    // A real focus change is more reliable than an idle poll. A missing HWND or
    // the Alt+Tab UI is not a departure; leave the fallback's hysteresis intact.
    void CheckFullscreenForegroundChange(){
        if(quitting||IsDesignSelfTest||IsDesignPreview||!fullscreenPoll.IsEnabled||!p.PauseOnFullscreen)return;
        var hwnd=GetForegroundWindow();
        if(hwnd==IntPtr.Zero)return;
        var windowClass=new StringBuilder(70);GetClassName(hwnd,windowClass,windowClass.Capacity);
        int cloakFlags;bool cloaked=GameDwmFlag(hwnd,14,out cloakFlags,4)==0&&cloakFlags!=0;
        bool visible=IsWindowVisible(hwnd),minimized=IsIconic(hwnd);
        if(!ConfirmedFullscreenDeparture(hwnd,GetForegroundWindow(),visible,minimized,cloaked,windowClass.ToString()))return;
        bool blocked=ForegroundBlocksSlot(hwnd);
        if(hwnd!=GetForegroundWindow())return;
        clearFullscreenSamples=0;
        SetFullscreenPaused(blocked);
    }
    void StopFullscreenWatch(){
        fullscreenPoll.Stop();activeBackgroundWork.Cancel();activeBackgroundWork.Dispose();
    }
    static bool ShouldShowDesktopWidget(bool enabled,bool suppressed,bool idleHidden,bool wallpaperPanel){
        return enabled&&!suppressed&&!idleHidden&&!wallpaperPanel;
    }
    bool WantsDesktopWidget(string id,Placement pos){
        return ShouldShowDesktopWidget(pos.Visible,WidgetsSuppressed,TileHiddenByMusicIdle(id,pos),BakedPanelCurrent(id));
    }
    void CheckVisibleWidgetHealth(){
        if(quitting||IsDesignSelfTest||WidgetsSuppressed||!p.StayDesktop)return;
        bool restored=false;
        foreach(var entry in tiles){
            Placement pos;
            if(!p.Layout.TryGetValue(entry.Key,out pos)||!WantsDesktopWidget(entry.Key,pos))continue;
            var w=entry.Value;
            if(!w.IsVisible){w.Show();restored=true;continue;}
            if(!desktopMode)continue;
            var hwnd=new System.Windows.Interop.WindowInteropHelper(w).Handle;
            if(hwnd!=IntPtr.Zero&&(!IsWindowVisible(hwnd)||IsIconic(hwnd))){
                // Recheck the real foreground before undoing a native minimize.
                if(ForegroundBlocksSlot())return;
                RestoreDesktopWidget(hwnd);restored=true;
            }
        }
        if(restored)SyncDesktop();
    }
    void UpdateSuppressedWindows(){
        if(IsDesignSelfTest)return;
        RefreshMusicInactivity(false);
        foreach(var entry in tiles){
            if(WantsDesktopWidget(entry.Key,p.Layout[entry.Key])){if(!entry.Value.IsVisible)entry.Value.Show();}
            else if(entry.Value.IsVisible){
                if(IsNote(entry.Key))notes[entry.Key].Flush();
                entry.Value.Hide();
            }
        }
    }
    void SetFullscreenPaused(bool paused){
        if(fullscreenPaused==paused)return;
        fullscreenPaused=paused;
        if(paused){
            activeBackgroundWork.Cancel();
            if(updateAttempt!=null){updateBlockedByFullscreen=true;updateAttempt.Cancel();}
            if(pendingAutoLyrics!=null)pendingAutoLyrics.Cancel();
            minute.Stop();progress.Stop();lyricsPoll.Stop();mediaRetry.Stop();
            if(systemWidgetTimer!=null)systemWidgetTimer.Stop();
            if(marketRefreshTimer!=null)marketRefreshTimer.Stop();
            UpdateVolumePolling(false);
            RefreshMusicVisualizer(p.Layout["music"],null);
            revision++;readingTrack=false;
        }else{
            activeBackgroundWork.Dispose();activeBackgroundWork=new CancellationTokenSource();
            if(!IsDesignSelfTest){
                // A monitor can disappear while the game owns focus. Reproject from saved homes before showing the windows.
                if(System.Windows.Input.Mouse.Captured==null)RefreshDisplayWidgetPositions(false);else ScheduleDisplayLayoutRefresh();
            }
        }
        UpdateSuppressedWindows();
        if(!IsDesignSelfTest)SyncDesktop();
        var changed=FullscreenActivityChanged;if(changed!=null)changed();
        if(paused)CancelMarketChart();
        if(!IsDesignSelfTest)tray.Text=paused?L("Slot · пауза в полноэкранном режиме","Slot · paused in full screen"):BrandName;
        RefreshMusicScenery();
        if(paused)return;
        if(updateBlockedByFullscreen&&startedUpdates){
            updateBlockedByFullscreen=false;updateTimer.Stop();updateTimer.Interval=FirstUpdateDelay;updateTimer.Start();
        }
        Tick();
        if(!IsDesignSelfTest){
            if(manager==null){var connect=Connect();GC.KeepAlive(connect);}
            else{var previousSession=session;Bind();if(ReferenceEquals(previousSession,session)&&session!=null)RefreshTrack();}
        }
    }
    void CheckFullscreenSettings(){
        var monitor=new GameRect{Left=-1920,Top=-40,Right=0,Bottom=1040};
        var game=monitor;
        var normal=monitor;normal.Bottom-=44;
        CheckStudio(CoversMonitor(game,monitor,false)&&!CoversMonitor(normal,monitor,false)&&!CoversMonitor(game,monitor,true),
            "Native bounds distinguish fullscreen, a visible taskbar and an ordinary maximized window on a negative monitor");
        CheckStudio(IsDotaProcessName("dota2")&&IsDotaProcessName("DOTA2.EXE")&&!IsDotaProcessName("Dota2Overlay")&&!IsDotaProcessName("steam"),
            "Windowed Dota enters the configurable game pause without matching Steam or overlay processes");
        var target=new IntPtr(10);var other=new IntPtr(20);
        CheckStudio(ConfirmedFullscreenDeparture(target,target,true,false,false,"Progman")&&
            ConfirmedFullscreenDeparture(target,target,true,false,false,"Notepad")&&
            !ConfirmedFullscreenDeparture(target,other,true,false,false,"Progman")&&
            !ConfirmedFullscreenDeparture(IntPtr.Zero,IntPtr.Zero,true,false,false,"Progman")&&
            !ConfirmedFullscreenDeparture(target,target,true,false,false,"MultitaskingViewFrame")&&
            !ConfirmedFullscreenDeparture(target,target,true,true,false,"Notepad")&&
            !ConfirmedFullscreenDeparture(target,target,true,false,true,"Notepad")&&
            !ConfirmedFullscreenDeparture(target,target,false,false,false,"Notepad"),
            "A confirmed desktop/app focus change can resume immediately without flashing through transient switch surfaces");
        CheckStudio(ShouldShowDesktopWidget(true,false,false,false)&&!ShouldShowDesktopWidget(false,false,false,false)&&
            !ShouldShowDesktopWidget(true,true,false,false)&&!ShouldShowDesktopWidget(true,false,true,false)&&
            !ShouldShowDesktopWidget(true,false,false,true),"Desktop recovery does not unhide excluded widgets or duplicate wallpaper panels");
        var old=p.Layout["music"].Visible;
        CheckStudio(new Profile().PauseOnFullscreen&&!json.Deserialize<Profile>("{\"PauseOnFullscreen\":false}").PauseOnFullscreen,
            "Fullscreen pausing defaults on but respects explicit opt-out");
        SetFullscreenPaused(true);
        var cancelled=BackgroundWorkToken;
        CheckStudio(cancelled.IsCancellationRequested&&WidgetsSuppressed&&!progress.IsEnabled&&!lyricsPoll.IsEnabled&&!volumePoll.IsEnabled,
            "Entering fullscreen stops polling and cancels background tasks");
        SetFullscreenPaused(false);
        CheckStudio(!WidgetsSuppressed&&!BackgroundWorkToken.IsCancellationRequested&&cancelled.IsCancellationRequested&&p.Layout["music"].Visible==old,
            "Leaving fullscreen makes fresh work possible without changing saved widget visibility");
    }
}

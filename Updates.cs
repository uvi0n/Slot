using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

[assembly: AssemblyTitle("Slot")]
[assembly: AssemblyProduct("Slot")]
[assembly: AssemblyDescription("Desktop widgets for Windows")]
[assembly: AssemblyVersion("1.3.48.0")]
[assembly: AssemblyFileVersion("1.3.48.0")]

public partial class Desk {
    const string repository="https://raw.githubusercontent.com/uvi0n/Slot/";
    const string legacyRepository="https://raw.githubusercontent.com/uvi0n/DeskLayers/";
    const string releaseAssets="https://github.com/uvi0n/Slot/releases/download/";
    class ReleaseInfo { public string version {get;set;} public string sha256 {get;set;} }
    class PendingSlotUpdate {
        public string Path,Digest;
        public Version Version;
        public bool Manual;
    }
    enum UpdatePanelState { Idle, Checking, Downloading, Paused, Ready, Current, Failed, VerificationFailed, InstallFailed, InstallPathUnsupported, Available }
    const int UpdateManifestLimit=16*1024, UpdatePayloadLimit=16*1024*1024;
    const int UpdateChunkBytes=4096, UpdateBytesPerSecond=24*1024, ManualUpdateBytesPerSecond=256*1024;
    static readonly TimeSpan FirstUpdateDelay=TimeSpan.FromSeconds(15), RegularUpdateInterval=TimeSpan.FromMinutes(10);
    static readonly TimeSpan LibraryUpdateMinGap=TimeSpan.FromMinutes(2);
    const string SilentUpdateRestartArg="--update-background";
    static readonly TimeSpan AutoInstallPoll=TimeSpan.FromSeconds(2);
    readonly DispatcherTimer updateTimer=new DispatcherTimer(DispatcherPriority.Background);
    readonly DispatcherTimer autoInstallTimer=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=AutoInstallPoll};
    DateTime autoInstallRetryAfter=DateTime.MinValue;
    // Keep a failed helper from restarting the same copy repeatedly.
    static readonly TimeSpan AutoInstallRetryDelay=TimeSpan.FromMinutes(30);

    CancellationTokenSource updateAttempt;
    PendingSlotUpdate pendingSlotUpdate;
    Version availableSlotVersion,sidebarRequestedUpdate;
    bool SidebarUpdateWillInstall { get {return pendingSlotUpdate!=null&&sidebarRequestedUpdate==pendingSlotUpdate.Version;} }
    int updateFailures;
    DateTime lastUpdateCheckUtc=DateTime.MinValue;
    bool startedUpdates,updatesEnabled;
    volatile bool manualUpdateRequested;
    bool activeUpdatePaused,updateHelperStarted;
    int updateBytesRead,updateBytesExpected;
    UpdatePanelState updatePanelState;
    string previousInstallerIssue;
    event Action UpdatePanelChanged;
    static string InstalledVersion {get{return Assembly.GetExecutingAssembly().GetName().Version.ToString(3);}}
    static string OwnPath {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");}
    static string UpdateFileHash(string path){
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create()){
            if(file.Length<=0||file.Length>UpdatePayloadLimit)throw new InvalidDataException("Invalid update file size.");
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
        }
    }
    static void WriteUpdateStatus(string state){
        try{
            var cache=Path.Combine(folder,"updates");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache,"status.txt"),DateTime.UtcNow.ToString("o")+" "+state+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static string ReadPreviousInstallerIssue(){
        try{
            var marker=new FileInfo(Path.Combine(folder,"updates","status.txt"));
            if(!marker.Exists||marker.Length>1024)return null;
            var line=File.ReadAllText(marker.FullName).Trim();
            int split=line.IndexOf(' ');
            if(split<0)return null;
            string state=line.Substring(split+1);
            return state.StartsWith("installer-",StringComparison.Ordinal)?state:null;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    static TimeSpan UpdateRetryDelay(int failures){
        return TimeSpan.FromMinutes(failures<=1?2:failures==2?5:failures==3?15:30);
    }
    void ScheduleUpdate(TimeSpan delay){
        updateTimer.Stop();
        if(startedUpdates&&!quitting&&!fullscreenPaused){updateTimer.Interval=delay;updateTimer.Start();}
    }
    static bool UpdateAllowed(bool automatic,bool explicitRequest){return automatic||explicitRequest;}
    void ChangeUpdatePanel(UpdatePanelState state){
        updatePanelState=state;
        var changed=UpdatePanelChanged;if(changed!=null)changed();
    }
    void HandleUpdateFullscreenChanged(){
        if(fullscreenPaused){
            if(updateAttempt!=null)activeUpdatePaused=true;
            if(updateAttempt!=null||manualUpdateRequested)ChangeUpdatePanel(UpdatePanelState.Paused);
        }else if(manualUpdateRequested&&updateAttempt==null){CheckUpdate();}
    }
    static bool ShouldCheckOnOpen(bool enabled,bool checking,bool downloaded,bool blocked,DateTime previous,DateTime now){
        return enabled&&!checking&&!downloaded&&!blocked&&(now<previous||now-previous>=LibraryUpdateMinGap);
    }
    void CheckUpdateOnLibraryOpen(){
        if(IsDesignPreview||!ShouldCheckOnOpen(startedUpdates,updateAttempt!=null,pendingSlotUpdate!=null,
            fullscreenPaused||quitting,lastUpdateCheckUtc,DateTime.UtcNow))return;
        CheckUpdate();
    }
    void RequestSlotUpdate(){
        if(IsDesignPreview||quitting)return;
        manualUpdateRequested=true;
        previousInstallerIssue=null;
        if(fullscreenPaused){
            ChangeUpdatePanel(UpdatePanelState.Paused);
            return;
        }
        updateTimer.Stop();
        if(updateAttempt==null)CheckUpdate();else ChangeUpdatePanel(updatePanelState);
    }
    void ConfigureUpdates(){
        if(IsDesignPreview)return;
        bool first=!startedUpdates;
        if(first){
            updateTimer.Tick+=delegate {updateTimer.Stop();CheckUpdate();};
            autoInstallTimer.Tick+=delegate {TryAutoInstallSlotUpdate();};
            FullscreenActivityChanged+=HandleUpdateFullscreenChanged;
            previousInstallerIssue=ReadPreviousInstallerIssue();
            if(previousInstallerIssue!=null)autoInstallRetryAfter=DateTime.UtcNow+AutoInstallRetryDelay;
            startedUpdates=true;
        }
        // Unrelated Settings saves must not reset the timer or start another HTTP request.
        if(!first&&updatesEnabled==p.AutoUpdate)return;
        updatesEnabled=p.AutoUpdate;
        ReconcileAutoInstallTimer();
        updateFailures=0;
        ScheduleUpdate(FirstUpdateDelay);
        if(!updatesEnabled){
            if(pendingSlotUpdate!=null&&!pendingSlotUpdate.Manual){
                pendingSlotUpdate=null;
                ChangeUpdatePanel(UpdatePanelState.Idle);
            }
            updateBlockedByFullscreen=false;
            if(!manualUpdateRequested){
                if(updateAttempt!=null)updateAttempt.Cancel();
                if(pendingSlotUpdate==null){
                    ChangeUpdatePanel(UpdatePanelState.Idle);
                    WriteUpdateStatus("disabled");
                }
            }
        }
        if(fullscreenPaused)updateBlockedByFullscreen=true;
    }
    static string[] UpdateManifestUrls(string stamp){
        return new[]{repository+"main/update.json?check="+stamp,legacyRepository+"main/update.json?check="+stamp};
    }
    static string[] UpdatePayloadUrls(Version version){
        string tag="v"+version.ToString(3);
        return new[]{repository+tag+"/Slot.exe",releaseAssets+tag+"/Slot.exe"};
    }
    static bool TryParseUpdateManifest(string text,out ReleaseInfo release,out Version version){
        version=null;
        release=json.Deserialize<ReleaseInfo>(text.TrimStart('\uFEFF'));
        return release!=null&&UsableUpdateDigest(release.sha256)&&Version.TryParse(release.version,out version)&&
            version.Build>=0&&version.Revision>=0;
    }
    static async Task<T> TryUpdateSources<T>(string[] urls,Func<string,Task<T>> load,CancellationToken stop){
        Exception problem=null;
        foreach(string url in urls){
            stop.ThrowIfCancellationRequested();
            try{return await load(url);}
            catch(Exception e){
                if(!(e is IOException||e is InvalidDataException||e is HttpRequestException||e is InvalidOperationException||
                     e is ArgumentException||e is OperationCanceledException||e is BadImageFormatException))throw;
                stop.ThrowIfCancellationRequested();problem=e;
            }
        }
        throw new IOException("No update source returned a valid response.",problem);
    }
    static bool UsableUpdateDigest(string expected){
        if(expected==null||expected.Length!=64)return false;
        foreach(char digit in expected)if(!Uri.IsHexDigit(digit))return false;
        return true;
    }
    static async Task<string> CopyUpdateAsync(Stream source,Stream target,int byteLimit,int rate,
        CancellationToken stop,Func<int,CancellationToken,Task> pause,Func<int> requestedRate=null,Action<int> progress=null){
        var buffer=new byte[UpdateChunkBytes];int total=0;
        using(var sha=SHA256.Create()){
            while(true){
                stop.ThrowIfCancellationRequested();
                int count=await source.ReadAsync(buffer,0,Math.Min(buffer.Length,byteLimit-total+1),stop).ConfigureAwait(false);
                if(count==0)break;
                if(count>byteLimit-total)throw new InvalidDataException("Update exceeds its size limit.");
                total+=count;
                sha.TransformBlock(buffer,0,count,buffer,0);
                await target.WriteAsync(buffer,0,count,stop).ConfigureAwait(false);
                // Back-pressure before the next socket read. Fixed per-chunk pacing
                // deliberately does not accumulate burst credit after a slow read.
                if(progress!=null)progress(total);
                int activeRate=requestedRate==null?rate:requestedRate();
                if(activeRate>0)await pause((int)Math.Ceiling(count*1000.0/activeRate),stop).ConfigureAwait(false);
            }
            if(total==0)throw new InvalidDataException("Empty update response.");
            sha.TransformFinalBlock(buffer,0,0);
            return BitConverter.ToString(sha.Hash).Replace("-","");
        }
    }
    static async Task<string> ReadUpdateResponseAsync(string url,Stream target,int byteLimit,int rate,CancellationToken stop,
        Func<int> requestedRate=null,IProgress<Tuple<int,int>> progress=null){
        using(var request=new HttpRequestMessage(HttpMethod.Get,url))
        {
            if(rate==0)request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
            using(var reply=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,stop).ConfigureAwait(false)){
                reply.EnsureSuccessStatusCode();
                var size=reply.Content.Headers.ContentLength;
                if(size.HasValue&&(size.Value<=0||size.Value>byteLimit))throw new InvalidDataException("Invalid update content length.");
                // Disposing the response also interrupts framework HTTP streams whose ReadAsync
                // may otherwise wait for data even after their cancellation token is signalled.
                using(stop.Register(reply.Dispose))
                using(var stream=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false)){
                    Action<int> report=null;
                    if(progress!=null){
                        int expected=(int)(size??0),reported=0;
                        progress.Report(Tuple.Create(0,expected));
                        report=total=>{
                            if(total-reported<64*1024&&total!=expected)return;
                            reported=total;progress.Report(Tuple.Create(total,expected));
                        };
                    }
                    return await CopyUpdateAsync(stream,target,byteLimit,rate,stop,Task.Delay,requestedRate,report).ConfigureAwait(false);
                }
            }
        }
    }

    async void CheckUpdate(){
        if(fullscreenPaused){updateBlockedByFullscreen=true;return;}
        if(quitting||!startedUpdates)return;
        if(updateAttempt!=null){ScheduleUpdate(FirstUpdateDelay);return;}
        lastUpdateCheckUtc=DateTime.UtcNow;
        activeUpdatePaused=false;
        updateTimer.Stop();
        var attempt=new CancellationTokenSource(TimeSpan.FromMinutes(15));updateAttempt=attempt;
        ChangeUpdatePanel(UpdatePanelState.Checking);
        string temporary=null;
        TimeSpan next=RegularUpdateInterval;
        string step="manifest";
        try{
            var manifest=await TryUpdateSources<Tuple<ReleaseInfo,Version>>(UpdateManifestUrls(Guid.NewGuid().ToString("N")),async url=>{
                using(var data=new MemoryStream()){
                    await ReadUpdateResponseAsync(url,data,UpdateManifestLimit,0,attempt.Token);
                    ReleaseInfo release;Version version;
                    if(!TryParseUpdateManifest(Encoding.UTF8.GetString(data.ToArray()),out release,out version))
                        throw new InvalidDataException("Invalid update manifest.");
                    return Tuple.Create(release,version);
                }
            },attempt.Token);
            var expected=manifest.Item1.sha256;var ver=manifest.Item2;
            if(quitting||fullscreenPaused)return;
            attempt.Token.ThrowIfCancellationRequested();
            // A fresh manifest can withdraw or replace an earlier staged release.
            if(pendingSlotUpdate!=null&&(pendingSlotUpdate.Version!=ver||
                !String.Equals(pendingSlotUpdate.Digest,expected,StringComparison.OrdinalIgnoreCase)))pendingSlotUpdate=null;
            availableSlotVersion=ver>Assembly.GetExecutingAssembly().GetName().Version?ver:null;
            if(sidebarRequestedUpdate!=availableSlotVersion)sidebarRequestedUpdate=null;
            if(availableSlotVersion==null){
                updateFailures=0;
                manualUpdateRequested=false;
                previousInstallerIssue=null;
                ChangeUpdatePanel(UpdatePanelState.Current);
                WriteUpdateStatus("up-to-date "+InstalledVersion);
                return;
            }
            // With auto updates off, discover the version from the small manifest only.
            // Downloading still needs the user's click or the automatic setting.
            if(!UpdateAllowed(p.AutoUpdate,manualUpdateRequested)){
                updateFailures=0;
                ChangeUpdatePanel(UpdatePanelState.Available);
                return;
            }
            step="download";updateBytesRead=updateBytesExpected=0;
            var progress=new Progress<Tuple<int,int>>(transfer=>{
                if(!ReferenceEquals(updateAttempt,attempt)||updatePanelState!=UpdatePanelState.Downloading)return;
                updateBytesRead=transfer.Item1;updateBytesExpected=transfer.Item2;
                ChangeUpdatePanel(UpdatePanelState.Downloading);
            });
            ChangeUpdatePanel(UpdatePanelState.Downloading);
            string cache=Path.Combine(folder,"updates",ver.ToString());Directory.CreateDirectory(cache);
            string staged=Path.Combine(cache,"Slot.exe");
            if(!ValidStagedUpdate(staged,ver,expected)){
                temporary=Path.Combine(cache,Guid.NewGuid().ToString("N")+".download");
                await TryUpdateSources<bool>(UpdatePayloadUrls(ver),async url=>{
                    string digest;
                    using(var payload=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None,UpdateChunkBytes,true)){
                        digest=await ReadUpdateResponseAsync(url,payload,UpdatePayloadLimit,UpdateBytesPerSecond,attempt.Token,
                            ()=>manualUpdateRequested?ManualUpdateBytesPerSecond:UpdateBytesPerSecond,progress);
                    }
                    if(!String.Equals(digest,expected,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Update integrity check failed.");
                    var assembly=AssemblyName.GetAssemblyName(temporary);
                    if(assembly.Name!="Slot"||assembly.Version!=ver)
                        throw new InvalidDataException("Unexpected update assembly.");
                    return true;
                },attempt.Token);
                if(!UpdateAllowed(p.AutoUpdate,manualUpdateRequested)||quitting||fullscreenPaused)return;
                attempt.Token.ThrowIfCancellationRequested();
                if(File.Exists(staged))File.Replace(temporary,staged,null);else File.Move(temporary,staged);
                temporary=null;
            }
            bool explicitlyRequested=manualUpdateRequested||(pendingSlotUpdate!=null&&pendingSlotUpdate.Manual);
            pendingSlotUpdate=new PendingSlotUpdate{Path=staged,Digest=expected,Version=ver,Manual=explicitlyRequested};
            manualUpdateRequested=false;
            updateFailures=0;
            ChangeUpdatePanel(UpdatePanelState.Ready);
            WriteUpdateStatus("ready "+ver.ToString(3));
        }catch(Exception e){
            if(UpdateAllowed(p.AutoUpdate,manualUpdateRequested)&&!quitting&&!fullscreenPaused&&!activeUpdatePaused){
                if(p.AutoUpdate)next=UpdateRetryDelay(++updateFailures);
                manualUpdateRequested=false;
                sidebarRequestedUpdate=null;
                var reason=e.InnerException??e;
                ChangeUpdatePanel(reason is InvalidDataException||reason is BadImageFormatException?
                    UpdatePanelState.VerificationFailed:UpdatePanelState.Failed);
                WriteUpdateStatus(step+"-"+(attempt.IsCancellationRequested?"timeout":e.GetType().Name));
                Trace.TraceWarning("Update: "+e.Message);
            }else if(!quitting&&!fullscreenPaused&&!activeUpdatePaused){
                // Failed background discovery must not leave the sidebar in a false busy state.
                next=UpdateRetryDelay(++updateFailures);
                ChangeUpdatePanel(availableSlotVersion!=null?UpdatePanelState.Available:UpdatePanelState.Idle);
            }
        }finally{
            if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
            updateAttempt=null;attempt.Dispose();
            if(activeUpdatePaused&&manualUpdateRequested&&!fullscreenPaused&&!quitting)
                Dispatcher.BeginInvoke(new Action(CheckUpdate),DispatcherPriority.Background);
            else ScheduleUpdate(activeUpdatePaused?FirstUpdateDelay:next);
            ReconcileAutoInstallTimer();
            if(pendingSlotUpdate!=null&&(p.AutoUpdate||SidebarUpdateWillInstall)&&!quitting)
                Dispatcher.BeginInvoke(new Action(TryAutoInstallSlotUpdate),DispatcherPriority.Background);
        }
    }
    static bool ValidStagedUpdate(string path,Version version,string digest){
        try{
            if(!File.Exists(path)||!String.Equals(UpdateFileHash(path),digest,StringComparison.OrdinalIgnoreCase))return false;
            var assembly=AssemblyName.GetAssemblyName(path);
            return assembly.Name=="Slot"&&assembly.Version==version;
        }catch(IOException){return false;}catch(InvalidDataException){return false;}catch(UnauthorizedAccessException){return false;}catch(BadImageFormatException){return false;}
    }
    static bool SlotAutoInstallAllowed(bool automatic,bool staged,bool previewOrShuttingDown,
        bool modal,bool widgetInteraction,bool desktopDraft,bool fullscreen){
        return automatic&&staged&&!previewOrShuttingDown&&!modal&&!widgetInteraction&&!desktopDraft&&!fullscreen;
    }
    bool SlotAutoInstallNow(){
        if(IsDesignPreview||quitting||(!p.AutoUpdate&&!SidebarUpdateWillInstall)||pendingSlotUpdate==null||updateAttempt!=null||
            DateTime.UtcNow<autoInstallRetryAfter||editor!=null||DesktopDraftCount()!=0||studioFocus||
            fullscreenPaused||System.Windows.Input.Mouse.Captured!=null)return false;
        try{

            var foreground=GetForegroundWindow();uint owner=0;
            if(foreground!=IntPtr.Zero&&foreground!=new System.Windows.Interop.WindowInteropHelper(this).Handle&&
                GetWindowThreadProcessId(foreground,out owner)!=0&&owner==gameSlotPid)return false;
            bool widgetInteraction=false;
            foreach(var tile in tiles.Values){
                if(tile.IsVisible&&(tile.IsActive||tile.IsKeyboardFocusWithin)){
                    widgetInteraction=true;break;
                }
            }
            bool modal=stage!=null&&stage.Children.Count>1;
            var app=System.Windows.Application.Current;
            if(app==null)return false;
            foreach(System.Windows.Window window in app.Windows){
                if(window.IsVisible&&!ReferenceEquals(window,this)&&!tiles.ContainsValue(window)){
                    modal=true;break;
                }
            }
            // Respect presentation/game state even when the regular background pause preference is off.
            int shellState;
            bool presentation=SHQueryUserNotificationState(out shellState)==0&&shellState>=1&&shellState<=4;
            return SlotAutoInstallAllowed(p.AutoUpdate||SidebarUpdateWillInstall,pendingSlotUpdate!=null,IsDesignPreview||quitting,
                modal,widgetInteraction,DesktopDraftCount()!=0,presentation||ForegroundBlocksSlot());
        }catch(Exception){return false;}
    }
    void ReconcileAutoInstallTimer(){
        if(!IsDesignPreview&&(p.AutoUpdate||SidebarUpdateWillInstall)&&!quitting&&pendingSlotUpdate!=null){
            if(!autoInstallTimer.IsEnabled)autoInstallTimer.Start();
        }else autoInstallTimer.Stop();
    }
    void TryAutoInstallSlotUpdate(){
        if(!SlotAutoInstallNow())return;
        if(!IsSlotUpdateFile(Path.GetFileName(OwnPath))){
            autoInstallTimer.Stop();
            autoInstallRetryAfter=DateTime.UtcNow+AutoInstallRetryDelay;
            ChangeUpdatePanel(UpdatePanelState.InstallPathUnsupported);
        }else if(!PersistBeforeAutoRestart()){
            autoInstallRetryAfter=DateTime.UtcNow+AutoInstallRetryDelay;
            WriteUpdateStatus("installer-save-incomplete");
            ChangeUpdatePanel(UpdatePanelState.InstallFailed);
        }else if(TryStartPendingUpdate(true)){
            // TryStartPendingUpdate re-checks active editors and fullscreen immediately before the helper starts.
            // Notes and the profile were already flushed on this dispatcher turn.
            Quit(true);
        }else if(pendingSlotUpdate==null){
            ChangeUpdatePanel(UpdatePanelState.VerificationFailed);
            ReconcileAutoInstallTimer();
            ScheduleUpdate(UpdateRetryDelay(1));
        }else if(SlotAutoInstallNow()){
            autoInstallRetryAfter=DateTime.UtcNow+AutoInstallRetryDelay;
            ChangeUpdatePanel(UpdatePanelState.InstallFailed);
        }
    }
    bool PersistBeforeAutoRestart(){
        try{
            foreach(var note in notes.Values)note.Flush();
            foreach(var note in notes.Values)if(note.HasUnsavedChanges)return false;
            return SaveProfile();
        }catch(Exception){return false;}
    }
    bool TryStartPendingUpdate(bool resumeBackground=false){
        if(updateHelperStarted)return true;
        var pending=pendingSlotUpdate;
        if(pending==null||!UpdateAllowed(p.AutoUpdate,pending.Manual))return false;
        if(!IsSlotUpdateFile(Path.GetFileName(OwnPath))){
            WriteUpdateStatus("installer-target-filename");
            return false;
        }
        // Only a payload already verified against an official manifest may be passed to the helper.
        try{
            if(!ValidStagedUpdate(pending.Path,pending.Version,pending.Digest)){
                pendingSlotUpdate=null;
                WriteUpdateStatus("staged-payload-unavailable");
                return false;
            }
            if(resumeBackground&&!SlotAutoInstallNow())return false;
            string mode=resumeBackground?"auto":"exit";
            string arguments="--install "+Process.GetCurrentProcess().Id+" \""+OwnPath+"\" "+mode+" "+pending.Digest;
            using(var helper=Process.Start(new ProcessStartInfo(pending.Path,arguments){UseShellExecute=false,CreateNoWindow=true})){
                updateHelperStarted=helper!=null;
                if(!updateHelperStarted)WriteUpdateStatus("installer-start-failed");
            }
        }catch(Exception e){WriteUpdateStatus("installer-start-"+e.GetType().Name);}
        return updateHelperStarted;
    }
    void InstallDownloadedSlotUpdate(){
        if(IsDesignPreview||quitting||fullscreenPaused)return;
        if(!IsSlotUpdateFile(Path.GetFileName(OwnPath))){
            ChangeUpdatePanel(UpdatePanelState.InstallPathUnsupported);
        }else if(TryStartPendingUpdate())Quit();
        else ChangeUpdatePanel(UpdatePanelState.InstallFailed);
    }
    void ApplyPendingUpdateOnExit(){
        updateTimer.Stop();
        autoInstallTimer.Stop();
        if(updateAttempt!=null)updateAttempt.Cancel();
        TryStartPendingUpdate();
    }
    void RequestSidebarUpdate(){
        if(IsDesignPreview||quitting||availableSlotVersion==null)return;
        sidebarRequestedUpdate=availableSlotVersion;
        autoInstallRetryAfter=DateTime.MinValue;
        if(pendingSlotUpdate!=null&&pendingSlotUpdate.Version==sidebarRequestedUpdate){
            pendingSlotUpdate.Manual=true;
            previousInstallerIssue=null;
            ChangeUpdatePanel(UpdatePanelState.Ready);
            ReconcileAutoInstallTimer();TryAutoInstallSlotUpdate();
        }else RequestSlotUpdate();
    }
    System.Windows.FrameworkElement BuildSidebarUpdate(){
        var button=StudioButton("",RequestSidebarUpdate,true);
        button.Name="SidebarUpdateButton";
        button.MinHeight=31;
        button.FontSize=12;
        button.Padding=new System.Windows.Thickness(8,5,8,5);
        button.HorizontalContentAlignment=System.Windows.HorizontalAlignment.Center;
        button.Margin=new System.Windows.Thickness(0,0,0,8);
        var glyph=new System.Windows.Controls.TextBlock{Text="\uE72C",FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
            Margin=new System.Windows.Thickness(0,0,7,0),VerticalAlignment=System.Windows.VerticalAlignment.Center};
        var text=new System.Windows.Controls.TextBlock{VerticalAlignment=System.Windows.VerticalAlignment.Center,TextTrimming=System.Windows.TextTrimming.CharacterEllipsis};
        var row=new System.Windows.Controls.DockPanel{LastChildFill=true};
        row.Children.Add(glyph);row.Children.Add(text);button.Content=row;
        Action paint=()=>{
            var version=availableSlotVersion;
            bool available=version!=null;
            bool requested=available&&sidebarRequestedUpdate==version;
            bool canRetry=updatePanelState==UpdatePanelState.Failed||updatePanelState==UpdatePanelState.VerificationFailed||
                updatePanelState==UpdatePanelState.InstallFailed||updatePanelState==UpdatePanelState.InstallPathUnsupported;
            button.Visibility=available?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
            button.IsEnabled=!IsDesignPreview&&available&&!fullscreenPaused&&(!requested||canRetry);
            string release=available?version.ToString(3):"";
            string caption=L("Обновить ","Update ")+release;
            if(requested&&!canRetry){
                if(updatePanelState==UpdatePanelState.Ready)
                    caption=L("Готово к установке","Ready to install");
                else if(updatePanelState==UpdatePanelState.Downloading&&updateBytesExpected>0){
                    int progress=Math.Min(99,(int)((long)updateBytesRead*100/updateBytesExpected));
                    caption=L("Скачиваю ","Downloading ")+progress+"%";
                }else if(fullscreenPaused)caption=L("Обновление на паузе","Update paused");
                else caption=L("Обновляю…","Updating…");
            }
            text.Text=caption;
            button.ToolTip=requested&&updatePanelState==UpdatePanelState.Ready?
                L("Slot обновится, когда вы закончите редактирование.","Slot updates when you finish editing."):
                L("Скачать и установить версию ","Download and install version ")+release;
            System.Windows.Automation.AutomationProperties.SetName(button,caption);
        };
        UpdatePanelChanged+=paint;
        FullscreenActivityChanged+=paint;
        Closed+=delegate {UpdatePanelChanged-=paint;FullscreenActivityChanged-=paint;};
        paint();return button;
    }
    System.Windows.FrameworkElement BuildSlotUpdatePanel(System.Windows.Window owner){
        var panel=new System.Windows.Controls.StackPanel { Margin=new System.Windows.Thickness(0,12,0,9) };
        panel.Children.Add(StudioTitle(L("Обновление Slot","Slot update"),16));
        panel.Children.Add(GuideText(L("Установлена версия ","Installed version: ")+InstalledVersion,12,StudioMuted));
        var actions=new System.Windows.Controls.WrapPanel();
        panel.Children.Add(actions);
        var download=StudioButton(L("Скачать обновление","Download update"),RequestSlotUpdate,true);
        download.Name="DownloadSlotUpdate";
        download.ToolTip=L("Проверить и скачать обновление, не меняя настройку автообновления.","Check for and download an update without changing the automatic updates setting.");
        actions.Children.Add(download);
        var install=StudioButton(L("Установить и выйти","Install and exit"),InstallDownloadedSlotUpdate);
        install.Name="InstallSlotUpdate";
        actions.Children.Add(install);
        var status=GuideText("",12,StudioMuted);
        status.Name="SlotUpdateStatus";
        System.Windows.Automation.AutomationProperties.SetLiveSetting(status,System.Windows.Automation.AutomationLiveSetting.Polite);
        panel.Children.Add(status);
        Action refresh=()=>{
            var ready=pendingSlotUpdate!=null;
            bool busy=updatePanelState==UpdatePanelState.Checking||updatePanelState==UpdatePanelState.Downloading||
                (updatePanelState==UpdatePanelState.Paused&&manualUpdateRequested);
            bool canAccelerate=(updatePanelState==UpdatePanelState.Downloading||updatePanelState==UpdatePanelState.Checking)&&!manualUpdateRequested;
            download.IsEnabled=!IsDesignPreview&&!ready&&(!busy||canAccelerate);
            download.Content=canAccelerate?L("Ускорить загрузку","Speed up download"):L("Скачать обновление","Download update");
            install.Visibility=ready?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
            install.IsEnabled=!IsDesignPreview&&!fullscreenPaused&&!busy;
            status.Foreground=updatePanelState==UpdatePanelState.Failed||updatePanelState==UpdatePanelState.VerificationFailed||
                updatePanelState==UpdatePanelState.InstallFailed||updatePanelState==UpdatePanelState.InstallPathUnsupported?StudioError:StudioMuted;
            switch(updatePanelState){
                case UpdatePanelState.Checking: status.Text=L("Проверяю обновления…","Checking for updates…");break;
                case UpdatePanelState.Downloading:
                    if(updateBytesExpected>0){
                        int pc=Math.Min(99,(int)((long)updateBytesRead*100/updateBytesExpected));
                        status.Text=updateBytesRead>=updateBytesExpected?L("Проверяю файл…","Verifying the file…"):
                            L("Скачиваю обновление: ","Downloading the update: ")+pc+"%";
                    }else if(updateBytesRead>0)status.Text=L("Скачано: ","Downloaded: ")+(updateBytesRead/1024)+L(" КБ"," KB");
                    else status.Text=L("Скачиваю обновление…","Downloading the update…");
                    break;
                case UpdatePanelState.Paused: status.Text=L("Пауза на время полноэкранного режима. Продолжу после выхода.","Paused while an app is in full screen. Resumes when you leave full screen.");break;
                case UpdatePanelState.Ready:
                    string version=ready?pendingSlotUpdate.Version.ToString(3):"";
                    status.Text=p.AutoUpdate?
                        L("Версия "+version+" готова. Slot перезапустится сам, если нет открытых редакторов и полноэкранного режима. Можно установить вручную.",
                            "Version "+version+" is ready. Slot restarts automatically when no editor is open and no app is full screen. You can also install manually."):
                        L("Версия "+version+" скачана. Установится при выходе через значок в трее.",
                            "Version "+version+" is ready. It installs when you quit from the tray.");
                    if(previousInstallerIssue!=null){
                        status.Text+=" "+L("Прошлая попытка установки не завершилась. Можно повторить.","The last installation did not complete. You can try again.");
                        status.Foreground=StudioError;
                    }
                    break;
                case UpdatePanelState.Available: status.Text=L("Доступна новая версия. Нажмите «Скачать обновление».","A new version is available. Select Download update.");break;
                case UpdatePanelState.Current: status.Text=L("У вас последняя версия.","You're on the latest version.");break;
                case UpdatePanelState.Failed: status.Text=L("Не удалось скачать обновление. Попробуйте ещё раз.","Could not download the update. Try again.");break;
                case UpdatePanelState.VerificationFailed: status.Text=L("Не удалось проверить обновление. Оно не будет установлено.","The update did not pass verification and will not be installed.");break;
                case UpdatePanelState.InstallFailed: status.Text=L("Не удалось подготовить установку. Скачайте обновление снова или попробуйте ещё раз.","Could not start installation. Download the update again or retry.");break;
                case UpdatePanelState.InstallPathUnsupported: status.Text=L("Эта копия переименована. Скачайте Slot.exe на GitHub и запустите его.","This copy has been renamed. Download Slot.exe from GitHub and run it.");break;
                default:
                    status.Text=previousInstallerIssue!=null?
                        L("Прошлое обновление не установилось. Скачайте его снова.","The previous update was not installed. Download it again."):
                        L("Новый файл заменит только программу. Виджеты и настройки останутся.","An update replaces only the app. Your widgets and settings are kept.");
                    if(previousInstallerIssue!=null)status.Foreground=StudioError;
                    break;
            }
            var peer=System.Windows.Automation.Peers.FrameworkElementAutomationPeer.FromElement(status);
            if(peer!=null)peer.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
        };
        UpdatePanelChanged+=refresh;
        FullscreenActivityChanged+=refresh;
        owner.Closed+=delegate {UpdatePanelChanged-=refresh;FullscreenActivityChanged-=refresh;};
        refresh();
        if(IsDesignSelfTest)CheckStudio(!download.IsEnabled&&install.Visibility==System.Windows.Visibility.Collapsed&&status.Text.Length>0,
            "Update panel presents status and blocks real downloads in a test profile");
        return panel;
    }
    static async Task CheckUpdateTransfer(){
        var now=new DateTime(2026,12,4,12,20,0,DateTimeKind.Utc);
        CheckStudio(RegularUpdateInterval==TimeSpan.FromMinutes(10)&&
            ShouldCheckOnOpen(true,false,false,false,now.AddMinutes(-2),now)&&
            !ShouldCheckOnOpen(true,false,false,false,now.AddSeconds(-119),now)&&
            !ShouldCheckOnOpen(false,false,false,false,now.AddHours(-1),now)&&
            !ShouldCheckOnOpen(true,true,false,false,now.AddHours(-1),now)&&
            !ShouldCheckOnOpen(true,false,true,false,now.AddHours(-1),now)&&
            !ShouldCheckOnOpen(true,false,false,true,now.AddHours(-1),now),
            "Auto-update checks at ten minutes and when reopening Slot, without duplicates or fullscreen downloads");
        CheckStudio(SlotAutoInstallAllowed(true,true,false,false,false,false,false)&&
            !SlotAutoInstallAllowed(false,true,false,false,false,false,false)&&
            !SlotAutoInstallAllowed(true,false,false,false,false,false,false)&&
            !SlotAutoInstallAllowed(true,true,true,false,false,false,false)&&
            !SlotAutoInstallAllowed(true,true,false,true,false,false,false)&&
            !SlotAutoInstallAllowed(true,true,false,false,true,false,false)&&
            !SlotAutoInstallAllowed(true,true,false,false,false,true,false)&&
            !SlotAutoInstallAllowed(true,true,false,false,false,false,true),
            "Auto installs as soon as the update is verified; open editors, active widget edits, and fullscreen still block it");
        CheckStudio(ManualUpdateBytesPerSecond>UpdateBytesPerSecond&&UpdateBytesPerSecond==24*1024,
            "Manual download can accelerate without changing automatic pacing");
        var pace=new List<int>();var copied=new List<int>();int activeRate=UpdateBytesPerSecond;
        using(var response=new MemoryStream(new byte[UpdateChunkBytes*2]))
        using(var local=new MemoryStream()){
            await CopyUpdateAsync(response,local,UpdateChunkBytes*2,UpdateBytesPerSecond,CancellationToken.None,
                (ms,ct)=>{pace.Add(ms);activeRate=ManualUpdateBytesPerSecond;return Task.FromResult(0);},
                ()=>activeRate,copied.Add);
            CheckStudio(copied.Count==2&&copied[0]==UpdateChunkBytes&&copied[1]==UpdateChunkBytes*2&&pace.Count==2&&pace[0]>pace[1]&&
                local.Length==UpdateChunkBytes*2,"Manual click speeds an existing transfer without a restart; progress reports transferred bytes");
        }
        bool hashed,autoResume;string sampleDigest=new String('a',64);
        CheckStudio(UpdateHelperFlags(new[]{"--install","1","Slot.exe","auto",sampleDigest},out hashed,out autoResume)&&hashed&&autoResume&&
            UpdateHelperFlags(new[]{"--install","1","Slot.exe","exit",sampleDigest},out hashed,out autoResume)&&hashed&&!autoResume&&
            UpdateHelperFlags(new[]{"--install","1","Slot.exe","background"},out hashed,out autoResume)&&!hashed&&!autoResume&&
            UpdateHelperFlags(new[]{"--install","1","Slot.exe","library"},out hashed,out autoResume)&&!hashed&&!autoResume&&
            !UpdateHelperFlags(new[]{"--install","1","Slot.exe","auto"},out hashed,out autoResume)&&
            !UpdateHelperFlags(new[]{"--install","1","Slot.exe","auto","bad"},out hashed,out autoResume),
            "Automatic restart requires a SHA-256, preserves manual exit mode and accepts the legacy four arguments");
        CheckStudio(!UpdateAllowed(false,false)&&UpdateAllowed(false,true)&&UpdateAllowed(true,false),
            "Manual update is allowed on explicit request without enabling automatic updates");
        var bytes=new byte[UpdateChunkBytes*2+37];
        for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(i%251);
        using(var output=new MemoryStream()){
            var waits=new System.Collections.Generic.List<int>();
            var digest=await CopyUpdateAsync(new MemoryStream(bytes),output,bytes.Length,UpdateChunkBytes*2,CancellationToken.None,
                (milliseconds,stop)=>{waits.Add(milliseconds);return Task.FromResult(0);}).ConfigureAwait(false);
            CheckStudio(waits.Count==3&&waits[0]==500&&waits[1]==500&&waits[2]==5&&
                Hash(output.ToArray())==digest&&digest==Hash(bytes)&&UsableUpdateDigest(digest)&&!UsableUpdateDigest(new String('z',64)),"Paced transfer and full SHA-256 integrity");
        }
        bool capped=false;
        using(var output=new MemoryStream()){
            try{await CopyUpdateAsync(new MemoryStream(bytes),output,UpdateChunkBytes,0,CancellationToken.None,Task.Delay).ConfigureAwait(false);}
            catch(InvalidDataException){capped=true;}
            CheckStudio(capped&&output.Length<=UpdateChunkBytes,"Oversized payload is stopped before writing past the bound");
        }
        using(var stop=new CancellationTokenSource())
        using(var output=new MemoryStream()){
            bool canceled=false;
            try{await CopyUpdateAsync(new MemoryStream(bytes),output,bytes.Length,UpdateChunkBytes*2,stop.Token,(ms,token)=>{
                stop.Cancel();return Task.Delay(ms,token);
            }).ConfigureAwait(false);}catch(OperationCanceledException){canceled=true;}
            CheckStudio(canceled&&output.Length==UpdateChunkBytes,"Cancel after the first chunk stops background transfer");
        }
        var feed=UpdateManifestUrls("fixture");
        CheckStudio(feed[0].StartsWith(repository)&&feed[1].StartsWith(legacyRepository)&&
            feed[0].EndsWith("update.json?check=fixture")&&UpdateRetryDelay(1)==TimeSpan.FromMinutes(2)&&
            UpdateRetryDelay(2)<UpdateRetryDelay(3)&&UpdateRetryDelay(99)==TimeSpan.FromMinutes(30),
            "Updater uses fresh trusted manifests and bounded retry intervals");
        ReleaseInfo release;Version version;
        CheckStudio(TryParseUpdateManifest("{\"version\":\"1.0.9.0\",\"sha256\":\""+Hash(bytes)+"\"}",out release,out version)&&
            version==new Version(1,0,9,0)&&UpdatePayloadUrls(version)[1]=="https://github.com/uvi0n/Slot/releases/download/v1.0.9/Slot.exe"&&
            !TryParseUpdateManifest("{\"version\":\"1.0.9\",\"sha256\":\""+Hash(bytes)+"\"}",out release,out version),
            "Updater pins both official payload locations to a validated four-part release version and digest");
        var called=new System.Collections.Generic.List<string>();
        var loaded=await TryUpdateSources<string>(new[]{"first","second"},source=>{
            called.Add(source);
            if(source=="first")throw new InvalidDataException("fixture");
            return Task.FromResult("verified");
        },CancellationToken.None).ConfigureAwait(false);
        CheckStudio(loaded=="verified"&&called.Count==2&&called[1]=="second","Updater retries on the trusted fallback after an invalid response");
        using(var stop=new CancellationTokenSource()){
            called.Clear();bool aborted=false;
            try{await TryUpdateSources<string>(new[]{"first","second"},source=>{
                called.Add(source);stop.Cancel();throw new OperationCanceledException();
            },stop.Token).ConfigureAwait(false);}catch(OperationCanceledException){aborted=true;}
            CheckStudio(aborted&&called.Count==1,"Fullscreen cancellation never starts another update source");
        }
    }
    static bool IsSlotUpdateFile(string filename){
        return filename!=null&&System.Text.RegularExpressions.Regex.IsMatch(filename,
            @"\A(?:Slot|DeskLayers)(?: \([1-9][0-9]{0,2}\))?\.exe\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
    static bool CanReplaceSlotAssembly(AssemblyName before,AssemblyName after){
        return (before.Name=="DeskLayers"||before.Name=="Slot")&&after.Name=="Slot"&&before.Version<after.Version;
    }
    static void WriteInstallerStatus(string state){
        // Write only for the app's own updater cache, not when run from a portable/test folder.
        string expected=Path.Combine(folder,"updates",Assembly.GetExecutingAssembly().GetName().Version.ToString(),"Slot.exe");
        if(String.Equals(OwnPath,expected,StringComparison.OrdinalIgnoreCase))WriteUpdateStatus(state);
    }
    static bool UpdateHelperFlags(string[] args,out bool hashed,out bool autoResume){
        autoResume=args.Length==5&&args[3]=="auto"&&UsableUpdateDigest(args[4]);
        hashed=autoResume||(args.Length==5&&args[3]=="exit"&&UsableUpdateDigest(args[4]));
        return hashed||(args.Length==4&&(args[3]=="background"||args[3]=="library"));
    }
    static void ResumeSlotUpdateInBackground(string target){
        using(var app=Process.Start(new ProcessStartInfo(target,"--background "+SilentUpdateRestartArg){
            UseShellExecute=false,CreateNoWindow=true})){
            if(app==null)WriteInstallerStatus("installer-background-start-failed");
        }
    }
    static bool InstallUpdate(string[] args){
        if(args.Length==0 || args[0]!="--install")return false;
        bool hashed,autoResume;
        if(!UpdateHelperFlags(args,out hashed,out autoResume))return true;
        string target=null;
        bool parentExited=false;
        try{
            target=Path.GetFullPath(args[2]);
            if(!IsSlotUpdateFile(Path.GetFileName(target)))return true;
            var candidate=Assembly.GetExecutingAssembly().GetName();
            var old=AssemblyName.GetAssemblyName(target);
            if(!CanReplaceSlotAssembly(old,candidate))return true;
            int pid;if(!int.TryParse(args[1],out pid)||pid<=0)return true;
            if(autoResume&&!String.Equals(UpdateFileHash(OwnPath),args[4],StringComparison.OrdinalIgnoreCase)){
                WriteInstallerStatus("installer-integrity-failed");return true;
            }
            try{
                using(var process=Process.GetProcessById(pid)){
                    try{
                        if(!String.Equals(process.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase)){
                            WriteInstallerStatus("installer-target-process-mismatch");return true;
                        }
                    }catch(System.ComponentModel.Win32Exception){if(!process.HasExited)throw;}
                    if(!process.WaitForExit(30000)){WriteInstallerStatus("installer-exit-timeout");return true;}
                }
            }catch(ArgumentException){}
            parentExited=true;
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.Copy(OwnPath,temp);
                if(hashed&&!String.Equals(UpdateFileHash(temp),args[4],StringComparison.OrdinalIgnoreCase)){
                    WriteInstallerStatus("installer-integrity-failed");return true;
                }
                // Retry a briefly locked EXE, e.g. while Windows is releasing the last handle.
                for(int retries=0;;retries++){
                    try{
                        // Another updater must not overwrite a newer copy that won the race.
                        if(!CanReplaceSlotAssembly(AssemblyName.GetAssemblyName(target),candidate))return true;
                        File.Replace(temp,target,null);
                        break;
                    }
                    catch(IOException e){
                        int code=e.HResult&0xFFFF;
                        if(retries>=5||!(code==32||code==33))throw;
                        Thread.Sleep(150*(retries+1));
                    }
                }
            }finally{if(File.Exists(temp))File.Delete(temp);}
            WriteInstallerStatus("installed "+InstalledVersion);
            if(autoResume)ResumeSlotUpdateInBackground(target);
            else if(!hashed)Process.Start(target,args[3]=="background"?"--background":"");
        }catch(Exception e){
            WriteInstallerStatus("installer-"+e.GetType().Name);
            // After a failed atomic replacement, reopen the unchanged copy quietly, never the temporary payload.
            if(autoResume&&parentExited&&target!=null){
                try{ResumeSlotUpdateInBackground(target);}
                catch(Exception){WriteInstallerStatus("installer-background-recovery-failed");}
            }
        }
        return true;
    }
}

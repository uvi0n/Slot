using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    [DllImport("user32.dll", EntryPoint="GetDpiForSystem")] static extern uint BakedPanelSystemDpi();
    static Rect BakedPanelImageTarget(Rect screen,Size image,int position){
        if(position==2)return screen;
        double scale=position==0?1:position==3?Math.Min(screen.Width/image.Width,screen.Height/image.Height):
            Math.Max(screen.Width/image.Width,screen.Height/image.Height);
        double width=image.Width*scale,height=image.Height*scale;
        return new Rect(screen.Left+(screen.Width-width)/2,screen.Top+(screen.Height-height)/2,width,height);
    }
    static void WriteBakedPanelPng(BitmapSource bitmap,string path){
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(stream);
    }
    static void DrawBakedPanelWallpaper(DrawingContext dc,BitmapSource image,
        DesktopWallpaperInstall.AdaptiveDisplay display){
        Rect screen=display.Bounds;int position=display.Position;
        dc.DrawRectangle(FrozenTone(display.Solid),null,screen);
        if(position==1){
            var fill=new ImageBrush(image){TileMode=TileMode.Tile,Stretch=Stretch.Fill,
              ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,image.PixelWidth,image.PixelHeight)};
            dc.DrawRectangle(fill,null,screen);
        }else dc.DrawImage(image,BakedPanelImageTarget(screen,new Size(image.PixelWidth,image.PixelHeight),position));
    }
    static void DrawBakedPanel(DrawingContext dc,BitmapSource image,
        DesktopWallpaperInstall.AdaptiveDisplay display,Rect panel,Placement placement,double dpi){
        Rect screen=display.Bounds;int position=display.Position;
        var source=new AdaptiveImage(image,image.PixelWidth,image.PixelHeight);
        Brush back=CreatePanelGlassBackdrop(source,screen,panel,position,display.Solid,PanelGlassBlurPercent(placement)/10).Item1;
        double radius=Math.Min(panel.Height/2,Math.Min(64,Math.Max(0,placement.MaterialRadius))*dpi);
        bool clean=CanvasFlag(placement,PanelCleanGlassFlag);
        dc.DrawRoundedRectangle(DesktopPanelGlassFill(back,placement,clean),
            clean?null:new Pen(FrozenTone(Color.FromArgb(86,206,226,245)),Math.Max(1,dpi)),panel,radius,radius);
        var heading=CanvasPlainText(DailyValue(placement,"canvas-heading"),100,false);
        var caption=CanvasPlainText(DailyValue(placement,"canvas-caption"),300,true);
        double height=DrawBakedPanelText(dc,placement,panel,dpi,"canvas-heading",heading,0);
        DrawBakedPanelText(dc,placement,panel,dpi,"canvas-caption",caption,height);
    }
    static double DrawBakedPanelText(DrawingContext dc,Placement model,Rect panel,double dpi,string role,string value,double offset){
        if(String.IsNullOrEmpty(value))return 0;
        bool title=role=="canvas-heading";
        double defaultSize=CanvasTextSize(model,true);
        if(!title)defaultSize=Math.Max(10,defaultSize*.62);
        var size=CanvasLabelNumber(model,role+"-size",defaultSize,8,96)*dpi;
        var font=new Typeface(WidgetElementFont(model,role,"Segoe UI"),FontStyles.Normal,CanvasPanelWeight(model,role),FontStretches.Normal);
        var custom=WidgetColor(model,role)??WidgetColor(model,title?"text":"accent");
        var ink=custom==null?Colors.White:ColorBrush(custom).Color;
        var opacity=CanvasLabelNumber(model,role+"-opacity",100,0,100);
        var brush=FrozenTone(Color.FromArgb((byte)(ink.A*opacity/100),ink.R,ink.G,ink.B));
        var text=new FormattedText(value,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,font,size,brush,1);
        text.MaxTextWidth=panel.Width;text.MaxLineCount=title?1:3;text.TextAlignment=CanvasTextAlignment(model,true);
        WidgetPartPosition anchor=null;
        if(model.Look!=null&&model.Look.ElementPositions!=null)model.Look.ElementPositions.TryGetValue(role,out anchor);
        var vertical=CanvasVerticalAlignment(model,true);
        double resting=vertical==VerticalAlignment.Center?.5:vertical==VerticalAlignment.Bottom?1:0;
        double x=anchor==null?0:(Bound(anchor.X,0,1)-.5)*panel.Width+anchor.OutsideX*dpi;
        double y=(anchor==null?resting:Bound(anchor.Y,0,1))*Math.Max(0,panel.Height-text.Height)+
            (anchor==null?offset:anchor.OutsideY*dpi);
        dc.DrawText(text,new Point(panel.Left+x,panel.Top+2*dpi+y));
        return text.Height;
    }
    static RenderTargetBitmap RenderBakedPanelWallpaper(BitmapSource image,DesktopWallpaperInstall.AdaptiveDisplay display,
        Rect panel,Placement placement,double dpi){
        return RenderBakedPanelsWallpaper(image,display,placement==null?new BakedPanelPart[0]:
            new[]{new BakedPanelPart{Bounds=panel,Appearance=placement,Dpi=dpi}});
    }
    sealed class BakedPanelPart {
        internal string Id,Stamp;
        internal Rect Bounds;
        internal Placement Appearance;
        internal double Dpi;
    }
    static RenderTargetBitmap RenderBakedPanelsWallpaper(BitmapSource image,DesktopWallpaperInstall.AdaptiveDisplay display,BakedPanelPart[] parts){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new TranslateTransform(-display.Bounds.Left,-display.Bounds.Top));
            DrawBakedPanelWallpaper(dc,image,display);
            foreach(var part in parts)DrawBakedPanel(dc,image,display,part.Bounds,part.Appearance,part.Dpi);
            dc.Pop();
        }
        var result=new RenderTargetBitmap((int)display.Bounds.Width,(int)display.Bounds.Height,96,96,PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
    WallpaperPanelLease.Record bakedPanelState;
    bool bakedPanelBusy;
    readonly System.Windows.Threading.DispatcherTimer bakedPanelTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(4)
    };
    readonly System.Windows.Threading.DispatcherTimer bakedStartupTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(2)
    };
    DateTime bakedStartupDeadline;
    int bakedStartupAttempts;
    bool bakedExportBusy;
    static string BakedPanelStore(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Slot","PanelWallpaper");
    }
    static WallpaperPanelLease BakedPanelLease(){
        return new WallpaperPanelLease(BakedPanelStore(),DesktopWallpaperInstall.ReadBakedPanelWallpaper,DesktopWallpaperInstall.SetBakedPanelWallpaper);
    }
    static bool BakedPanelStaticDesktop(){
        using(var engine=DesktopWallpaperSource.FindRunningEngine())if(engine!=null)return false;
        using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers")){
            var value=key==null?null:key.GetValue("BackgroundType");
            return value==null||(value is int&&(int)value==0);
        }
    }
    static BitmapSource BakedPanelLoad(string path){
        if(!DesktopWallpaperSource.IsFixedLocalPath(path)||!DesktopWallpaperSource.NoReparsePoints(path))
            throw new IOException("Wallpaper is not a regular local file.");
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(input.Length<8||input.Length>32L*1024*1024)throw new IOException("Wallpaper file exceeds the render limit.");
            var decoder=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            if(!(decoder is JpegBitmapDecoder||decoder is PngBitmapDecoder||decoder is BmpBitmapDecoder)||decoder.Frames.Count!=1)
                throw new IOException("Wallpaper is not a static JPEG, PNG or BMP.");
            var frame=decoder.Frames[0];
            if(frame.PixelWidth<=0||frame.PixelHeight<=0||frame.PixelWidth>16384||frame.PixelHeight>16384||
                (long)frame.PixelWidth*frame.PixelHeight>32L*1024*1024)
                throw new IOException("Wallpaper dimensions exceed the render limit.");
            var bitmap=new CachedBitmap(frame,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            bitmap.Freeze();return bitmap;
        }
    }
    static bool CanBakePanelAppearance(Placement p){
        return p!=null&&p.Visible&&!p.AlwaysOnTop&&p.Material=="Стекло"&&
            !FullyClearBackground(p)&&!CanvasFlag(p,CanvasOutlineFlag)&&
            p.Width>=48&&p.Height>=36&&p.Width<=3000&&p.Height<=2000;
    }
    bool CanBakePanelSelection(string id){
        Placement pos;
        return !String.IsNullOrEmpty(id)&&WidgetKind(id)==CanvasPanelId&&p.Layout.TryGetValue(id,out pos)&&CanBakePanelAppearance(pos);
    }
    static string BakedPanelStamp(Placement placement){
        return Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(placement)));
    }
    static bool BakedPanelStampMatches(Placement placement,string stamp){
        if(BakedPanelStamp(placement)==stamp)return true;
        var state=json.DeserializeObject(json.Serialize(placement)) as Dictionary<string,object>;
        object nested;
        if(state==null||!state.TryGetValue("Pulse",out nested))return false;
        var pulse=nested as Dictionary<string,object>;
        if(pulse==null)return false;
        // A Pulse schema upgrade does not change the appearance of an embedded desktop panel.
        pulse.Remove("FitWidthOnly");
        if(Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(state)))==stamp)return true;
        pulse.Remove("KeepManualSize");
        if(Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(state)))==stamp)return true;
        pulse.Remove("HideGauges");pulse.Remove("GaugeLength");
        if(Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(state)))==stamp)return true;
        foreach(string key in new[]{"ShowCpuFan","ShowGpuFan","ShowCpuPower","ShowGpuPower","ShowSsdTemp",
            "LayoutMode","HideHeading","MetricOrder","HiddenParts"})pulse.Remove(key);
        return Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(state)))==stamp;
    }
    static Dictionary<string,string> WallpaperPanelMembers(WallpaperPanelLease.Record record){
        if(record!=null&&record.Members!=null&&record.Members.Count>0)return record.Members;
        var items=new Dictionary<string,string>(StringComparer.Ordinal);
        if(record!=null&&!String.IsNullOrEmpty(record.Widget))items[record.Widget]=record.Stamp;
        return items;
    }
    bool BakedPanelCurrent(string id){
        return id!=null&&bakedPanelState!=null&&(bakedPanelState.Members!=null&&bakedPanelState.Members.Count>0?
            bakedPanelState.Members.ContainsKey(id):String.Equals(bakedPanelState.Widget,id,StringComparison.Ordinal));
    }
    string[] VisibleGlassPanels(){return tiles.Keys.Where(CanBakePanelSelection).OrderBy(id=>p.Layout[id].Y).ThenBy(id=>p.Layout[id].X).ToArray();}
    BakedPanelPart ReadBakedPanelPart(string id){
        Window win;
        if(!CanBakePanelSelection(id)||!tiles.TryGetValue(id,out win))return null;
        var handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;
        ZoneRect raw;
        if(handle==IntPtr.Zero||!ZoneWindowRect(handle,out raw)||raw.Right<=raw.Left||raw.Bottom<=raw.Top)return null;
        return new BakedPanelPart{Id=id,Stamp=BakedPanelStamp(p.Layout[id]),Appearance=p.Layout[id].Draft(),
            Bounds=new Rect(raw.Left,raw.Top,raw.Right-raw.Left,raw.Bottom-raw.Top),
            Dpi=Math.Max(1,Math.Min(3,GetDpiForWindow(handle)/96.0))};
    }
    void StartBakedPanelWatch(){
        if(IsDesignSelfTest||IsDesignPreview)return;
        bakedPanelTimer.Tick+=(s,e)=>CheckBakedPanel();
        try{
            bakedPanelState=BakedPanelLease().Load();
            if(bakedPanelState!=null){CheckBakedPanel();if(bakedPanelState!=null)bakedPanelTimer.Start();}
        }catch(Exception){}
        if(p.AutoBakeWallpaperPanels){
            bakedStartupAttempts=0;bakedStartupDeadline=DateTime.UtcNow.AddMinutes(15);
            bakedStartupTimer.Tick+=RunStartupWallpaperPanels;
            bakedStartupTimer.Start();
        }
    }
    static bool ShouldStartPanelBake(bool enabled,bool blocked,bool alreadyEmbedded,int count){
        return enabled&&!blocked&&!alreadyEmbedded&&count>0;
    }
    bool StartupPanelBakeBlocked(){
        return quitting||WidgetsSuppressed||fullscreenPaused||studioFocus||slotWallpaperRoutineBusy;
    }
    async void RunStartupWallpaperPanels(object sender,EventArgs args){
        if(!p.AutoBakeWallpaperPanels||quitting||DateTime.UtcNow>=bakedStartupDeadline){bakedStartupTimer.Stop();return;}
        if(StartupPanelBakeBlocked()||bakedPanelBusy||bakedExportBusy)return;
        var ids=VisibleGlassPanels();
        if(ids.Length==0||ids.All(BakedPanelCurrent)){bakedStartupTimer.Stop();return;}
        if(++bakedStartupAttempts>=12){bakedStartupTimer.Stop();return;}
        if(!ShouldStartPanelBake(p.AutoBakeWallpaperPanels,StartupPanelBakeBlocked(),ids.All(BakedPanelCurrent),ids.Length)||
            ids.Any(id=>ReadBakedPanelPart(id)==null))return;
        if(!BakedPanelStaticDesktop()){bakedStartupTimer.Stop();return;}
        bakedStartupTimer.Stop();
        try{await BakeWallpaperPanels(ids,true,true);}catch(Exception){}
    }
    void CheckBakedPanel(){
        if(bakedPanelState==null||bakedPanelBusy||quitting)return;
        try{
            var active=bakedPanelState;
            var current=DesktopWallpaperInstall.ReadBakedPanelWallpaper(active.Monitor);
            if(String.IsNullOrEmpty(current))return;
            bool same=String.Equals(current,active.Generated,StringComparison.OrdinalIgnoreCase);
            var members=WallpaperPanelMembers(active);
            var expected=members.Count>0&&members.All(member=>CanBakePanelSelection(member.Key)&&BakedPanelStampMatches(p.Layout[member.Key],member.Value));
            if(!same||!expected||studioFocus)EndBakedPanel(false);
        }catch(Exception){}
    }
    bool EndBakedPanel(bool fromExit){
        var old=bakedPanelState;
        if(!BakedPanelLease().Restore())return false;
        bakedPanelState=null;bakedPanelTimer.Stop();
        if(!fromExit&&old!=null){
            foreach(var id in WallpaperPanelMembers(old).Keys){
                Window w;Placement pos;
                if(tiles.TryGetValue(id,out w)&&p.Layout.TryGetValue(id,out pos)&&!WidgetsSuppressed&&pos.Visible)w.Show();
            }
            QueueDesktopSync();
            if(refreshPlacementPage!=null)refreshPlacementPage();
        }
        return true;
    }
    void RestoreBakedPanelOnQuit(){
        bakedStartupTimer.Stop();bakedPanelTimer.Stop();
        if(bakedPanelState==null)return;
        try{EndBakedPanel(true);}catch(Exception){}
    }
    System.Threading.Tasks.Task<string> BakeSelectedPanel(string id){return BakeWallpaperPanels(new[]{id},false);}
    async System.Threading.Tasks.Task<string> BakeWallpaperPanels(string[] ids,bool group,bool startup=false){
        if(!startup)bakedStartupTimer.Stop();
        if(IsDesignSelfTest||IsDesignPreview||bakedPanelBusy||bakedExportBusy||(startup&&StartupPanelBakeBlocked())||(!group&&bakedPanelState!=null)||ids.Length<1||ids.Length>MaxWidgetCopies+1)
            return L("Сохрани панель со стеклянным фоном, без режима «Поверх всех окон».","Save the panel with a glass background and Always on top turned off.");
        if(!BakedPanelStaticDesktop())return L("Нужны статичные обои Windows. Слайд-шоу и Wallpaper Engine не меняю.","Use a static Windows wallpaper. Slideshows and Wallpaper Engine are not changed.");
        var parts=ids.Select(ReadBakedPanelPart).ToArray();
        if(parts.Any(part=>part==null))return L("Не удалось прочитать положение панели.","Could not read the panel position.");
        var area=parts[0].Bounds;
        foreach(var part in parts)area.Union(part.Bounds);
        var target=DesktopWallpaperInstall.GetBakedPanelDisplay(area);
        var previous=bakedPanelState;
        if(target==null||(previous!=null&&(!String.Equals(target.Id,previous.Monitor,StringComparison.OrdinalIgnoreCase)||
            !String.Equals(target.Display.File,previous.Generated,StringComparison.OrdinalIgnoreCase))))
            return L("Панели должны целиком быть на одном экране. Нужны статичные обои Windows в режиме «Заполнение».",
                "The panels must fit on one monitor with static Windows wallpaper set to Fill.");
        string original=previous==null?target.Display.File:previous.Original;
        if(IsSavedPanelWallpaper(original,p.BakedWallpaperExports))
            return L("На этих обоях панели уже нарисованы. Выбери исходное фото, чтобы встроить их заново.",
                "These exported wallpapers already contain the panels. Choose the original picture to embed them again.");
        string dir=BakedPanelStore();string generated=Path.Combine(dir,"panel-"+Guid.NewGuid().ToString("N")+".png");
        bakedPanelBusy=true;
        try{
            var lease=BakedPanelLease();
            var state=lease.Load();
            if(state!=null&&(previous==null||!String.Equals(state.Generated,previous.Generated,StringComparison.OrdinalIgnoreCase)))
                return L("Сначала верни исходные обои.","Restore the original wallpaper first.");
            Directory.CreateDirectory(dir);
            if(!DesktopWallpaperSource.NoReparsePoints(dir))throw new IOException("Unsafe panel wallpaper directory.");
            var completed=new System.Threading.Tasks.TaskCompletionSource<bool>();
            var worker=new System.Threading.Thread(()=>{
                try{
                    var image=BakedPanelLoad(original);
                    WriteBakedPanelPng(RenderBakedPanelsWallpaper(image,target.Display,parts),generated);
                    completed.TrySetResult(true);
                }catch(Exception e){completed.TrySetException(e);}
            }){IsBackground=true,Name="Slot panel wallpaper renderer"};
            worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
            await completed.Task;
            if(quitting||(startup&&(!p.AutoBakeWallpaperPanels||StartupPanelBakeBlocked()))||!BakedPanelStaticDesktop()||parts.Any(part=>{
                var now=ReadBakedPanelPart(part.Id);
                return now==null||now.Stamp!=part.Stamp||now.Bounds!=part.Bounds||now.Dpi!=part.Dpi;
            }))return L("Панель или обои изменились. Копия не применена.","The panel or wallpaper changed. The copy was not applied.");
            var confirmedTarget=DesktopWallpaperInstall.GetBakedPanelDisplay(area);
            if(confirmedTarget==null||confirmedTarget.Id!=target.Id||confirmedTarget.Display.Bounds!=target.Display.Bounds||
                !String.Equals(confirmedTarget.Display.File,target.Display.File,StringComparison.OrdinalIgnoreCase))
                return L("Обои изменились. Копия не применена.","The wallpaper changed. The copy was not applied.");
            if(previous!=null&&!EndBakedPanel(false))
                return L("Не удалось вернуть исходные обои. Панели не заменены.","Could not restore the original wallpaper. The panels were not replaced.");
            var members=parts.ToDictionary(part=>part.Id,part=>part.Stamp,StringComparer.Ordinal);
            if(!lease.Apply(target.Id,original,generated,parts[0].Id,parts[0].Stamp,members))
                return L("Windows не приняла копию обоев. Исходный фон сохранён.","Windows did not apply the copy. The original is retained.");
            bakedPanelState=lease.Load();
            foreach(var part in parts){
                var win=tiles[part.Id];
                RemoveZoneSurface(win);RemoveCanvasOverhang(win);win.Hide();
            }
            bakedPanelTimer.Start();
            return L("Панели встроены в обои. Ярлыки Windows остались на своих местах.",
                "The panels are embedded. Windows shortcuts stay in place.");
        }catch(Exception){return L("Не удалось встроить панель. Исходные обои можно вернуть кнопкой ниже.",
            "Could not bake the panel. You can try restoring the original wallpaper below.");}
        finally{
            bakedPanelBusy=false;
            if(refreshPlacementPage!=null&&!quitting)Dispatcher.BeginInvoke(new Action(()=>{
                if(refreshPlacementPage!=null&&!quitting)refreshPlacementPage();
            }));
        }
    }
    static string PanelExportHash(string path){
        if(!DesktopWallpaperSource.IsFixedLocalPath(path)||!DesktopWallpaperSource.NoReparsePoints(path))return null;
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=System.Security.Cryptography.SHA256.Create()){
            if(stream.Length<8||stream.Length>128L*1024*1024)return null;
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
    }
    static bool IsSavedPanelWallpaper(string path,List<string> known){
        if(known==null||known.Count==0)return false;
        try{
            var hash=PanelExportHash(path);
            return hash!=null&&known.Take(32).Contains(hash,StringComparer.OrdinalIgnoreCase);
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static bool PanelExportTargetAllowed(string path,string source,string active,string managed){
        if(!DesktopWallpaperSource.IsFixedLocalPath(path)||!String.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase))return false;
        string full=Path.GetFullPath(path);
        string managedPrefix=Path.GetFullPath(managed).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        return !File.Exists(full)&&!Directory.Exists(full)&&DesktopWallpaperSource.NoReparsePoints(Path.GetDirectoryName(full))&&
            !full.StartsWith(managedPrefix,StringComparison.OrdinalIgnoreCase)&&
            !String.Equals(full,source,StringComparison.OrdinalIgnoreCase)&&!String.Equals(full,active,StringComparison.OrdinalIgnoreCase);
    }
    static void SavePanelExport(BitmapSource image,string path,string source,string active,string managed){
        if(!PanelExportTargetAllowed(path,source,active,managed))throw new IOException("Choose a new PNG outside the managed wallpaper folder.");
        string temp=Path.Combine(Path.GetDirectoryName(path),".slot-panel-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            WriteBakedPanelPng(new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0),temp);
            if(!PanelExportTargetAllowed(path,source,active,managed))throw new IOException("Export destination changed.");
            File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    async System.Threading.Tasks.Task<string> SaveWallpaperWithPanels(){
        if(IsDesignSelfTest||IsDesignPreview||bakedPanelBusy||bakedExportBusy||!BakedPanelStaticDesktop())
            return L("Экспорт работает со статичными обоями Windows в режиме «Заполнение».","Export requires static Windows wallpaper in Fill mode.");
        var ids=VisibleGlassPanels();
        var parts=ids.Select(ReadBakedPanelPart).ToArray();
        if(parts.Length==0||parts.Any(x=>x==null))
            return L("Добавь и сохрани хотя бы одну стеклянную панель.","Add and save at least one glass panel.");
        var area=parts[0].Bounds;foreach(var part in parts)area.Union(part.Bounds);
        var target=DesktopWallpaperInstall.GetBakedPanelDisplay(area);
        var active=bakedPanelState;
        if(target==null||(active!=null&&(!String.Equals(target.Id,active.Monitor,StringComparison.OrdinalIgnoreCase)||
            !String.Equals(target.Display.File,active.Generated,StringComparison.OrdinalIgnoreCase))))
            return L("Для экспорта все панели должны быть на одном экране. Нужен режим «Заполнение».",
                "Export requires all panels on one screen with wallpaper in Fill mode.");
        var source=active==null?target.Display.File:active.Original;
        if(IsSavedPanelWallpaper(source,p.BakedWallpaperExports))
            return L("Эти обои уже содержат панели. Для нового экспорта выбери исходное фото.","This wallpaper already contains panels. Select the original picture before exporting again.");
        var picker=new Microsoft.Win32.SaveFileDialog{
            Title=L("Сохранить обои с панелями","Save wallpaper with panels"),Filter="PNG (*.png)|*.png",DefaultExt=".png",
            AddExtension=true,OverwritePrompt=false,FileName="Slot-panels-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")
        };
        if(picker.ShowDialog(this)!=true)return null;
        string path=picker.FileName,managed=BakedPanelStore();
        if(!PanelExportTargetAllowed(path,source,active==null?null:active.Generated,managed))
            return L("Выбери новое имя PNG вне папки обоев Slot. Существующие файлы не перезаписываются.",
                "Choose a new PNG outside Slot's wallpaper folder. Existing files are not overwritten.");
        bakedExportBusy=true;
        try{
            var completed=new System.Threading.Tasks.TaskCompletionSource<string>();
            var worker=new System.Threading.Thread(()=>{
                try{
                    SavePanelExport(RenderBakedPanelsWallpaper(BakedPanelLoad(source),target.Display,parts),
                        path,source,active==null?null:active.Generated,managed);
                    completed.TrySetResult(PanelExportHash(path));
                }catch(Exception e){completed.TrySetException(e);}
            }){IsBackground=true,Name="Slot wallpaper PNG exporter",Priority=System.Threading.ThreadPriority.BelowNormal};
            worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
            string digest=await completed.Task;
            if(digest!=null&&!quitting){
                p.BakedWallpaperExports=new[]{digest}.Concat(p.BakedWallpaperExports??new List<string>())
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToList();
                Save();
            }
            return L("PNG сохранён. Обои Windows не изменены.","PNG saved. Windows wallpaper was not changed.");
        }catch(Exception){return L("Не удалось сохранить PNG. Выбери доступную папку и новое имя.","Could not save the PNG. Choose a writable folder and a new filename.");}
        finally{bakedExportBusy=false;}
    }
    static void CheckBakedWallpaperPanel(){
        var original=NeutralWallpaperImage();
        var box=new Rect(96,65,136,82);
        var display=new DesktopWallpaperInstall.AdaptiveDisplay(new Rect(0,0,320,180),null,4,Colors.Black);
        var p=new Placement{Visible=true,Material="Стекло",Height=82,Width=136,MaterialOpacity=.8,MaterialRadius=15};
        p.Extra.Flags[CanvasIconsFlag]=false; // The legacy layer is not required for baked wallpaper.
        p.Extra.Values["canvas-heading"]="Folders";
        CheckStudio(CanBakePanelAppearance(p),"Baked wallpaper accepts a visible glass panel with the legacy icon layer off");
        var before=RenderBakedPanelWallpaper(original,display,box,null,1);
        var after=RenderBakedPanelWallpaper(original,display,box,p,1);
        int stride=320*4;
        var a=new byte[stride*180];var b=new byte[stride*180];
        before.CopyPixels(a,stride,0);after.CopyPixels(b,stride,0);
        int touched=0;var allowed=box;allowed.Inflate(2,2);
        for(int y=0;y<180;y++)for(int x=0;x<320;x++){
            int i=y*stride+x*4;
            if(a[i]==b[i]&&a[i+1]==b[i+1]&&a[i+2]==b[i+2]&&a[i+3]==b[i+3])continue;
            CheckStudio(allowed.Contains(x+.5,y+.5),"Wallpaper outside the rounded panel must stay unchanged.");
            touched++;
        }
        CheckStudio(touched>200,"Wallpaper compositor draws a real frosted panel");
        var panels=new[]{new Rect(16,12,112,38),new Rect(16,68,112,38),new Rect(16,126,112,38)};
        var group=RenderBakedPanelsWallpaper(original,display,panels.Select(rect=>new BakedPanelPart{Bounds=rect,Appearance=p,Dpi=1}).ToArray());
        var bytes=new byte[a.Length];group.CopyPixels(bytes,stride,0);
        foreach(var area in panels){
            int index=(int)area.Top*stride+((int)area.Left+40)*4;
            int center=index+18*stride;
            CheckStudio(Enumerable.Range(0,4).Any(c=>bytes[center+c]!=a[center+c]),"Every panel in the group contributes pixels");
        }
        CheckStudio(bytes.Skip(200*4).Take(4).SequenceEqual(a.Skip(200*4).Take(4)),"Group preserves wallpaper away from panels");
        CheckStudio(ShouldStartPanelBake(true,false,false,3)&&!ShouldStartPanelBake(false,false,false,3)&&
            !ShouldStartPanelBake(true,true,false,3)&&!ShouldStartPanelBake(true,false,true,3)&&!ShouldStartPanelBake(true,false,false,0),
            "Panel startup is opt-in and does not render when blocked or already embedded");
        CheckStudio(json.Deserialize<Profile>(json.Serialize(new Profile{AutoBakeWallpaperPanels=true})).AutoBakeWallpaperPanels,
            "Auto embed preference is stored in the profile");
        var tmpDir=Path.Combine(Path.GetTempPath(),"slot-wallpaper-export-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tmpDir);
        var output=Path.Combine(tmpDir,"composited.png");var managed=Path.Combine(tmpDir,"managed");Directory.CreateDirectory(managed);
        try{
            CheckStudio(!PanelExportTargetAllowed(Path.Combine(managed,"panel.png"),null,null,managed)&&
                !PanelExportTargetAllowed(output,output,null,managed),"Export blocks managed paths and sources");
            SavePanelExport(group,output,null,null,managed);
            var reloaded=BakedPanelLoad(output);var unpacked=new byte[bytes.Length];var expectedPng=new byte[bytes.Length];
            new FormatConvertedBitmap(reloaded,PixelFormats.Bgra32,null,0).CopyPixels(unpacked,stride,0);
            new FormatConvertedBitmap(group,PixelFormats.Bgra32,null,0).CopyPixels(expectedPng,stride,0);
            CheckStudio(reloaded.PixelWidth==320&&reloaded.PixelHeight==180,"Export retains the wallpaper resolution");
            CheckStudio(unpacked.SequenceEqual(expectedPng),"PNG round trip retains straight-alpha composite pixels");
            CheckStudio(IsSavedPanelWallpaper(output,new List<string>{PanelExportHash(output)}),"A saved PNG is recognized by content");
            CheckStudio(!PanelExportTargetAllowed(output,null,null,managed),"Export never overwrites existing files");
        }finally{if(File.Exists(output))File.Delete(output);Directory.Delete(managed);Directory.Delete(tmpDir);}
        p.AlwaysOnTop=true;CheckStudio(!CanBakePanelAppearance(p),"Pinned panels are ineligible");
    }
    string RemovePanelFromWallpaper(){
        bakedStartupTimer.Stop();
        if(bakedPanelBusy||bakedPanelState==null)return null;
        try{
            return EndBakedPanel(false)?null:
                L("Не удалось вернуть обои. Проверь, что монитор подключён, а исходный файл доступен.",
                  "Could not restore the wallpaper. Check that the display is connected and the original file is available.");
        }catch(Exception){
            return L("Не удалось вернуть обои. Slot сохранил данные для восстановления.",
                     "Could not restore the wallpaper. Slot kept the recovery information.");
        }
    }
    StackPanel BuildDesktopMapWallpaperReturn(out Action refresh){
        var box=new StackPanel{Name="DesktopMapWallpaperPanelStatus",Margin=new Thickness(0,0,0,6)};
        var row=new DockPanel();
        var button=StudioButton(L("Убрать из обоев","Remove from wallpaper"),()=>{});
        button.Name="DesktopMapRemoveFromWallpaper";
        button.ToolTip=L("Вернуть исходные обои и снова редактировать панель.","Restore the original wallpaper and make the panel editable again.");
        var actions=new WrapPanel();
        var embedAll=StudioButton(L("Встроить все панели","Embed all panels"),()=>{});
        embedAll.Name="DesktopMapEmbedAllPanels";
        var export=StudioButton(L("Сохранить обои с панелями","Save wallpaper with panels"),()=>{});
        export.Name="DesktopMapExportWallpaperPanels";
        export.ToolTip=L("Сохраняет отдельный PNG без ярлыков и не меняет обои Windows.","Saves a separate PNG without desktop icons and leaves Windows wallpaper unchanged.");
        actions.Children.Add(embedAll);actions.Children.Add(export);actions.Children.Add(button);
        DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
        var title=GuideText(L("Панель встроена в обои","Panel is embedded in the wallpaper"),12,StudioText);
        title.VerticalAlignment=VerticalAlignment.Center;title.TextWrapping=TextWrapping.Wrap;row.Children.Add(title);
        box.Children.Add(row);
        var auto=new CheckBox{Name="DesktopMapAutoBakePanels",Content=L("Встраивать панели при запуске Slot","Embed panels when Slot starts"),
            IsChecked=p.AutoBakeWallpaperPanels,Foreground=StudioText,Margin=new Thickness(0,5,0,2)};
        box.Children.Add(auto);
        var feedback=GuideText("",11,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;box.Children.Add(feedback);
        Action sync=()=>{
            var ids=VisibleGlassPanels();bool active=bakedPanelState!=null;
            bool canGroup=ids.Length>0&&!ids.All(BakedPanelCurrent);
            box.Visibility=ShowIf(active||ids.Length>0||p.AutoBakeWallpaperPanels||!String.IsNullOrEmpty(feedback.Text));
            export.Visibility=ShowIf(ids.Length>0);export.IsEnabled=!bakedPanelBusy&&!bakedExportBusy;
            title.Text=active?L("Панели в обоях: ","Panels in wallpaper: ")+WallpaperPanelMembers(bakedPanelState).Count:
                L("Стеклянные панели на рабочем столе","Desktop glass panels");
            button.Visibility=ShowIf(active);
            button.IsEnabled=!bakedPanelBusy;
            embedAll.Visibility=ShowIf(canGroup);
            embedAll.IsEnabled=!bakedPanelBusy;
        };
        refresh=sync;sync();
        auto.Checked+=(s,e)=>{p.AutoBakeWallpaperPanels=true;Save();sync();};
        auto.Unchecked+=(s,e)=>{p.AutoBakeWallpaperPanels=false;bakedStartupTimer.Stop();Save();sync();};
        export.Click+=async(s,e)=>{
            if(bakedPanelBusy||bakedExportBusy)return;
            try{var task=SaveWallpaperWithPanels();sync();var message=await task;if(message!=null)feedback.Text=message;}
            catch(Exception){feedback.Text=L("Не удалось сохранить обои.","Could not save the wallpaper.");}
            finally{sync();}
        };
        button.Click+=(s,e)=>{feedback.Text=RemovePanelFromWallpaper()??"";sync();};
        embedAll.Click+=async(s,e)=>{
            if(bakedPanelBusy)return;
            feedback.Text=L("Подготавливаю стекло…","Rendering glass…");
            try{var work=BakeWallpaperPanels(VisibleGlassPanels(),true);sync();feedback.Text=await work;}
            catch(Exception){feedback.Text=L("Не удалось встроить панели.","Could not embed panels.");}
            finally{sync();}
        };
        return box;
    }
    void AddBakedPanelActions(StackPanel host,string id){
        var controls=new StackPanel{Margin=new Thickness(0,8,0,4)};
        controls.Children.Add(StudioTitle(L("Панель в обоях","Panel in wallpaper"),15));
        var caption=GuideText(L("Значки Windows остаются кликабельными. Работает со статичными обоями. Сначала сохрани настройки стеклянной панели.",
            "Windows icons stay clickable. Works with static wallpaper. Save the glass panel settings first."),11,StudioMuted);
        caption.TextWrapping=TextWrapping.Wrap;
        var feedback=GuideText("",11,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;
        Button apply=null,restore=null;
        Action refresh=()=>{
            bool active=BakedPanelCurrent(id);
            bool other=bakedPanelState!=null&&!active;
            apply.Visibility=ShowIf(!active);restore.Visibility=ShowIf(active);
            restore.Content=WallpaperPanelMembers(bakedPanelState).Count>1?L("Убрать все панели из обоев","Remove all panels from wallpaper"):
                L("Убрать из обоев","Remove from wallpaper");
            apply.IsEnabled=!other&&!bakedPanelBusy;restore.IsEnabled=!bakedPanelBusy;
            apply.ToolTip=other?L("Сначала выключи стекло на другой панели.","Turn off glass on the other panel first."):null;
        };
        apply=StudioButton(L("Встроить в обои","Embed in wallpaper"),async ()=>{
            if(bakedPanelBusy)return;
            feedback.Text=L("Готовлю копию обоев…","Rendering the wallpaper copy…");
            try{
                var task=BakeSelectedPanel(id);refresh();
                feedback.Text=await task;
            }catch(Exception){feedback.Text=L("Не удалось включить стекло. Исходные обои не удалены.","Could not enable glass. The original wallpaper was not deleted.");}
            finally{refresh();}
        });apply.Name="BakeDesktopGlassPanel";
        restore=StudioButton(L("Убрать из обоев","Remove from wallpaper"),()=>{
            if(bakedPanelBusy)return;
            if(!BakedPanelCurrent(id)){refresh();return;}
            feedback.Text=RemovePanelFromWallpaper()??L("Панель снова можно двигать и редактировать.",
                "The panel can be moved and edited again.");
            refresh();
        });restore.Name="RestoreDesktopGlassPanel";
        controls.Children.Add(caption);controls.Children.Add(apply);controls.Children.Add(restore);controls.Children.Add(feedback);
        refresh();
        controls.IsVisibleChanged+=(s,e)=>refresh();
        host.Children.Add(controls);
    }
}
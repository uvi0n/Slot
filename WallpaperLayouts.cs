using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    readonly HashSet<string> layoutAddedDraft=new HashSet<string>(StringComparer.Ordinal);
    string layoutWallpaperDraft,pendingPersonalMapSnapshot;
    bool stagingPersonalWallpaper;
    BitmapSource currentDesktopArt;
    string currentDesktopArtSource="";
    DateTime desktopArtReadAt;
    Task<DesktopArtwork> pendingDesktopArt;
    sealed class DesktopArtwork{
        public BitmapSource Bitmap;
        public string Source,EngineProject,WindowsFile;
    }
    const string NeutralLayoutKey="neutral";
    static string WallpaperSnapshotPath(string targetFolder,string key){
        if(String.IsNullOrEmpty(key)||!key.StartsWith("snapshot:",StringComparison.Ordinal))return null;
        Guid identifier;string value=key.Substring(9);
        if(!Guid.TryParseExact(value,"N",out identifier))return null;
        return Path.Combine(targetFolder,"layout-wallpapers",identifier.ToString("N")+".png");
    }
    static string WallpaperSnapshotFullPath(string root,string key){
        var preview=WallpaperSnapshotPath(root,key);
        return preview==null?null:Path.ChangeExtension(preview,"full.jpg");
    }
    static bool WriteFullWallpaperSnapshot(string root,string key,BitmapSource image){
        var path=WallpaperSnapshotFullPath(root,key);
        if(path==null||image==null||Math.Max(image.PixelWidth,image.PixelHeight)>3840||
            Math.Max(image.PixelWidth,image.PixelHeight)<=1280)return false;
        try{
            if(!DesktopWallpaperSource.NoReparsePoints(Path.GetDirectoryName(path))||!File.Exists(WallpaperSnapshotPath(root,key)))return false;
            var jpeg=new JpegBitmapEncoder{QualityLevel=93};
            jpeg.Frames.Add(BitmapFrame.Create(image));
            using(var bytes=new MemoryStream()){
                jpeg.Save(bytes);
                if(bytes.Length>24L*1024*1024)return false;
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    bytes.WriteTo(output);
            }
            return true;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(InvalidOperationException){}catch(ArgumentException){}
        return false;
    }
    static BitmapSource ReadSavedBackdrop(string root,string key){
        var path=WallpaperSnapshotPath(root,key);
        try{
            if(path==null||!File.Exists(path))return null;
            var file=new FileInfo(path);
            if(file.Length>8*1024*1024||(file.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var parent=file.Directory;
            if(parent==null||(parent.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                var header=new byte[24];
                if(stream.Read(header,0,header.Length)!=header.Length||
                    header[0]!=137||header[1]!=80||header[2]!=78||header[3]!=71||header[4]!=13||header[5]!=10||header[6]!=26||header[7]!=10||
                    header[12]!=73||header[13]!=72||header[14]!=68||header[15]!=82)return null;
                long width=((long)header[16]<<24)|((long)header[17]<<16)|((long)header[18]<<8)|header[19];
                long height=((long)header[20]<<24)|((long)header[21]<<16)|((long)header[22]<<8)|header[23];
                if(width<1||width>1280||height<1||height>1280)return null;
                stream.Position=0;
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var result=decoder.Frames[0];result.Freeze();return result;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}
        return null;
    }
    static string SaveWallpaperSnapshot(string root,BitmapSource input){
        if(input==null||input.PixelWidth<1||input.PixelHeight<1)return null;
        string key="snapshot:"+Guid.NewGuid().ToString("N");
        string path=WallpaperSnapshotPath(root,key);
        try{
            var parent=Directory.CreateDirectory(Path.GetDirectoryName(path));
            if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            double scale=Math.Min(1,1280.0/Math.Max(input.PixelWidth,input.PixelHeight));
            BitmapSource smaller=scale<.999?new TransformedBitmap(input,new ScaleTransform(scale,scale)):input;
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(smaller));
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(output);
            return key;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(InvalidOperationException){}
        return null;
    }
    string CurrentLayoutBackdrop {
        get{
            if(layoutWallpaperDraft!=null)return layoutWallpaperDraft;
            if(!String.IsNullOrWhiteSpace(p.StudioSelectedWallpaper))return p.StudioSelectedWallpaper;
            return p.StudioNeutralLayout?NeutralLayoutKey:"";
        }
    }
    Dictionary<string,string> WallpaperPresetKeys {
        get{
            if(p.LayoutPresetBackdrops==null)p.LayoutPresetBackdrops=new Dictionary<string,string>();
            return p.LayoutPresetBackdrops;
        }
    }
    void SetMapBackdrop(string key){
        p.StudioSelectedWallpaper=key??"";
        p.StudioNeutralLayout=p.StudioSelectedWallpaper==NeutralLayoutKey;
    }
    void RemoveUnreferencedWallpaper(string key){
        if(key==null||CurrentLayoutBackdrop==key||p.StudioSelectedWallpaper==key||WallpaperPresetKeys.Values.Contains(key)||slotHistory.HasBackdrop(key)||IsDesignSelfTest)return;
        foreach(var path in new[]{WallpaperSnapshotPath(folder,key),WallpaperSnapshotFullPath(folder,key)}){
            if(path==null)continue;
            try{
                var file=new FileInfo(path);
                if(file.Exists&&file.Directory!=null&&DesktopWallpaperSource.NoReparsePoints(path))file.Delete();
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    Dictionary<string,string> WallpaperPresetEnginePaths {
        get{
            if(p.LayoutPresetEnginePaths==null)p.LayoutPresetEnginePaths=new Dictionary<string,string>();
            return p.LayoutPresetEnginePaths;
        }
    }
    const int MaxWallpaperLayouts=64;
    string ValidateWallpaperLayoutName(string name,string replace,bool adding){
        if(name.Length<1||name.Length>32)return L("Введите имя от 1 до 32 символов.","Enter a name between 1 and 32 characters.");
        if(replace!=null&&!p.LayoutPresets.ContainsKey(replace))return L("Пресет не найден.","Preset not found.");
        if(p.LayoutPresets.Keys.Any(k=>k!=replace&&String.Equals(k,name,StringComparison.OrdinalIgnoreCase)))
            return L("Такое имя уже есть.","That name is already in use.");
        if(adding&&p.LayoutPresets.Count>=MaxWallpaperLayouts)return L("Можно сохранить до 64 пресетов.","You can save up to 64 presets.");
        return null;
    }
    void RemoveWallpaperLayoutEntry(string name){
        if(name==null)return;
        p.LayoutPresets.Remove(name);WallpaperPresetKeys.Remove(name);WallpaperPresetEnginePaths.Remove(name);
    }
    void SetWallpaperLayoutEntry(string name,Dictionary<string,StudioCoordinate> layout,string backdrop,string engine){
        if(name==null)return;
        p.LayoutPresets[name]=layout;
        if(!String.IsNullOrEmpty(backdrop))WallpaperPresetKeys[name]=backdrop;
        if(!String.IsNullOrEmpty(engine)&&!String.IsNullOrEmpty(backdrop))WallpaperPresetEnginePaths[name]=engine;
    }
    string WriteWallpaperLayout(string oldName,string newName,Dictionary<string,StudioCoordinate> layout,string backdrop,string engine){
        Dictionary<string,StudioCoordinate> old=null;
        string oldBackdrop=null,oldEngine=null;
        if(oldName!=null){
            if(!p.LayoutPresets.TryGetValue(oldName,out old))return L("Пресет не найден.","Preset not found.");
            WallpaperPresetKeys.TryGetValue(oldName,out oldBackdrop);WallpaperPresetEnginePaths.TryGetValue(oldName,out oldEngine);
        }
        RemoveWallpaperLayoutEntry(oldName);
        SetWallpaperLayoutEntry(newName,layout,backdrop,engine);
        if(!IsDesignSelfTest&&!SaveProfile()){
            RemoveWallpaperLayoutEntry(newName);SetWallpaperLayoutEntry(oldName,old,oldBackdrop,oldEngine);
            RemoveUnreferencedWallpaper(backdrop);
            return L("Не удалось сохранить изменения пресета.","Could not save preset changes.");
        }
        RemoveUnreferencedWallpaper(oldBackdrop);
        return null;
    }
    string RenameOrCopyWallpaperLayout(string source,string name,bool copy){
        Dictionary<string,StudioCoordinate> layout;
        if(source==null||!p.LayoutPresets.TryGetValue(source,out layout)||layout==null)
            return L("Выберите сохранённый пресет.","Select a saved preset.");
        name=(name??"").Trim();
        var error=ValidateWallpaperLayoutName(name,copy?null:source,copy);
        if(error!=null)return error;
        if(!copy&&source==name)return null;
        string backdrop,engine;WallpaperPresetKeys.TryGetValue(source,out backdrop);WallpaperPresetEnginePaths.TryGetValue(source,out engine);
        var snapshot=copy?layout.Where(entry=>entry.Value!=null).ToDictionary(entry=>entry.Key,entry=>new StudioCoordinate{
            X=entry.Value.X,Y=entry.Value.Y,Width=entry.Value.Width,Height=entry.Value.Height}):layout;
        return WriteWallpaperLayout(copy?null:source,name,snapshot,backdrop,engine);
    }
    bool CanApplySlot12PresetWallpaper(string name){
        string key;
        return !String.IsNullOrEmpty(name)&&WallpaperPresetKeys.TryGetValue(name,out key)&&
            !String.IsNullOrEmpty(key)&&key!=NeutralLayoutKey;
    }
    async Task<DesktopWallpaperInstallResult> ApplySlot12PresetWallpaper(string name){
        if(!CanApplySlot12PresetWallpaper(name)||IsDesignPreview)return new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.InvalidImage);
        string project;
        if(WallpaperPresetEnginePaths.TryGetValue(name,out project)&&!String.IsNullOrEmpty(project))
            return await DesktopWallpaperInstall.ApplyWallpaperEngineProjectAsync(project);
        var key=WallpaperPresetKeys[name];var card=FindWallpaperCard(key);
        if(card!=null&&card.Category=="animated")
            return await DesktopWallpaperInstall.ApplyBuiltInAnimatedAsync(
                DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),1920,1080),card.TintC);
        var full=WallpaperSnapshotFullPath(folder,key);
        if(full!=null&&DesktopWallpaperSource.SafeFile(full,Path.GetDirectoryName(full))){
            var original=await DesktopWallpaperInstall.ApplyLocalImageAsync(full);
            if(original.Status!=DesktopWallpaperInstallStatus.InvalidImage)return original;
        }
        var image=card!=null&&card.Category=="static"?DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),3840,2160):ReadSavedBackdrop(folder,key);
        return image==null?new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.InvalidImage):await DesktopWallpaperInstall.ApplyBitmapAsync(image);
    }
    bool Slot12PresetUsesEngine(string name){
        string key;
        if(!WallpaperPresetKeys.TryGetValue(name,out key))return false;
        var card=FindWallpaperCard(key);return WallpaperPresetEnginePaths.ContainsKey(name)||card!=null&&card.Category=="animated";
    }
    sealed class PresetArtworkCapture {
        public string Key,EngineProject;
    }
    // Read the active wallpaper at the moment of an explicit save. The map cache
    // is only for painting and must never leak an old Windows image or engine path
    // into the preset. The static source is copied, not stored as a personal path.
    static async Task<PresetArtworkCapture> CaptureFreshPresetArtwork(string root,Func<Task<DesktopArtwork>> read){
        var artwork=await read().ConfigureAwait(false);
        if(artwork==null||artwork.Bitmap==null||!artwork.Bitmap.IsFrozen)return null;
        return await Task.Run(()=>{
            var key=SaveWallpaperSnapshot(root,artwork.Bitmap);
            if(key==null)return null;
            if(artwork.Source=="windows"&&!String.IsNullOrEmpty(artwork.WindowsFile)){
                try{WriteFullWallpaperSnapshot(root,key,DesktopWallpaperSource.ReadPreviewImage(artwork.WindowsFile,3840));}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}catch(FileFormatException){}catch(InvalidOperationException){}
            }
            return new PresetArtworkCapture{Key=key,EngineProject=artwork.EngineProject};
        }).ConfigureAwait(false);
    }
    string CaptureMapBackdrop(){
        var key=CurrentLayoutBackdrop;
        if(!String.IsNullOrEmpty(key)){
            var card=FindWallpaperCard(key);
            if(key==NeutralLayoutKey||card!=null&&card.Category!="preset"||ReadSavedBackdrop(folder,key)!=null)return key;
            return null;
        }
        return null;
    }
    // Save an independent map copy; removing the item from the personal
    // gallery must not break a preset or the existing desktop map.
    static string CreatePersonalWallpaperSnapshot(string root,string key){
        var image=ReadSlotPersonalWallpaper(root,key,3840);
        if(image==null)return null;
        var snapshot=SaveWallpaperSnapshot(root,image);
        if(snapshot!=null)WriteFullWallpaperSnapshot(root,snapshot,image);
        return snapshot;
    }
    async Task<bool> StagePersonalWallpaperBackdropAsync(string key){
        if(IsDesignSelfTest||IsDesignPreview||fullscreenPaused||stagingPersonalWallpaper)return false;
        stagingPersonalWallpaper=true;
        var caller=studioContent.Content;
        string snapshot=null;
        try{
            snapshot=await Task.Run(()=>CreatePersonalWallpaperSnapshot(folder,key));
            if(snapshot==null||quitting||!ReferenceEquals(studioContent.Content,caller)||fullscreenPaused)return false;
            var old=pendingPersonalMapSnapshot;
            layoutWallpaperDraft=pendingPersonalMapSnapshot=snapshot;
            snapshot=null;
            RemoveUnreferencedWallpaper(old);
            layoutSidebarSection=1;
            ShowStudioPlacements();
            return true;
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        finally{RemoveUnreferencedWallpaper(snapshot);stagingPersonalWallpaper=false;}
    }
    void DiscardPersonalMapSnapshot(){
        var old=pendingPersonalMapSnapshot;
        pendingPersonalMapSnapshot=null;
        RemoveUnreferencedWallpaper(old);
    }
    bool DesktopMapVisible(string id){return p.Layout[id].Visible||layoutAddedDraft.Contains(id);}
    bool StageWidgetOnMap(string id){
        Placement pos;
        if(!p.Layout.TryGetValue(id,out pos)||!tiles.ContainsKey(id)||pos.Locked)return false;
        if(!pos.Visible)layoutAddedDraft.Add(id);
        return true;
    }
    void RevealReadyLayoutWidgets(string[] additions){
        // Apply in one batch. Staging and rendering templates never show a desktop window.
        foreach(string id in additions){
            Placement pos;if(!p.Layout.TryGetValue(id,out pos)||pos.Visible||pos.Locked||!tiles.ContainsKey(id))continue;
            pos.Visible=true;if(!IsDesignSelfTest&&!WidgetsSuppressed)tiles[id].Show();Sync(id);
        }
        if(additions.Length>0){Filter();Tick();UpdatePlayer();}
    }
    void SetLibraryWallpaper(WallpaperCardSpec entry){
        if(entry==null||entry.Category=="preset")return;
        layoutWallpaperDraft=entry.Key;layoutSidebarSection=2;
        ShowStudioPlacements();
    }
    void OpenWallpaperPreset(string key){
        var entry=FindWallpaperCard(key);
        if(entry==null||entry.Category!="preset")return;
        Rect bounds=RealLayoutBounds();
        Rect work=SystemParameters.WorkArea;
        work.Intersect(bounds);
        if(work.IsEmpty||work.Width<360||work.Height<280)work=bounds;
        StageReadyWallpaperPreset(key,entry.BackdropKey,work,bounds);layoutSidebarSection=1;
        ShowStudioPlacements();
    }
    void StageReadyWallpaperPreset(string key,string backdrop,Rect work,Rect bounds){
        ClearDesktopDraft();
        var art=FindWallpaperCard(backdrop);
        if(art!=null&&art.Category!="preset")layoutWallpaperDraft=art.Key;
        string[] ids;double[][] slots;
        if(key=="music"){
            ids=new[]{"music","clock"};
            slots=new[]{new[]{.05,.08,.29,.45},new[]{.74,.07,.20,.14}};
        }else if(key=="night"){
            ids=new[]{"music","textnote","weather"};
            slots=new[]{new[]{.05,.10,.27,.39},new[]{.70,.11,.24,.31},new[]{.05,.55,.23,.17}};
        }else if(key=="stream"){
            ids=new[]{"music","s12-mixer","clock"};
            slots=new[]{new[]{.05,.08,.28,.40},new[]{.69,.29,.26,.39},new[]{.69,.08,.26,.15}};
        }else if(key=="economy"){
            ids=new[]{"markets","clock","weather"};
            slots=new[]{new[]{.05,.10,.34,.50},new[]{.70,.08,.25,.16},new[]{.70,.33,.25,.24}};
        }else if(key=="work"){
            ids=new[]{"tasks","calendar","clock"};
            slots=new[]{new[]{.05,.08,.26,.35},new[]{.66,.28,.29,.36},new[]{.74,.07,.20,.14}};
        }else{
            ids=new[]{"clock","weather"};
            slots=new[]{new[]{.05,.07,.21,.14},new[]{.05,.25,.21,.20}};
        }
        for(int i=0;i<ids.Length;i++){
            string id=ids[i];if(!StageWidgetOnMap(id))continue;
            var f=slots[i];
            SetDesktopSizeDraft(id,new Size(Bound(work.Width*f[2],200,440),Bound(work.Height*f[3],108,430)));
            var target=new Point(work.Left+work.Width*f[0],work.Top+work.Height*f[1]);
            SetLayoutDraft(id,DesktopWidgetMapPoint(id,bounds,target,layoutSnapGrid));
        }
    }
    async Task<DesktopArtwork> ReadMapDesktopArtwork(bool fresh=false){
        var engine=await DesktopWallpaperSource.TryGetBackdropAsync(fresh).ConfigureAwait(false);
        if(engine!=null&&engine.Preview!=null)return new DesktopArtwork{Bitmap=engine.Preview,Source=engine.IsAnimated==false?"engine-static":"engine",EngineProject=engine.ProjectPath};
        return await Task.Run(delegate{
            try{
                var path=LocalWallpaperFile();
                if(path!=null){
                    var photo=Still(path,1280);
                    if(photo!=null)return new DesktopArtwork{Bitmap=photo,Source="windows",WindowsFile=path};
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}
            return new DesktopArtwork();
        }).ConfigureAwait(false);
    }
    async Task LoadMapDesktopArtwork(bool refresh,Action repaint){
        if(IsDesignSelfTest||IsDesignPreview||fullscreenPaused)return;
        if(pendingDesktopArt==null){
            if(!refresh&&(DateTime.UtcNow-desktopArtReadAt).TotalSeconds<15)return;
            pendingDesktopArt=ReadMapDesktopArtwork();
        }
        var task=pendingDesktopArt;
        try{
            var artwork=await task;
            if(!ReferenceEquals(task,pendingDesktopArt)&&pendingDesktopArt!=null)return;
            currentDesktopArt=artwork.Bitmap;currentDesktopArtSource=artwork.Source;
        }catch(Exception){currentDesktopArt=null;currentDesktopArtSource="";}
        finally{
            if(ReferenceEquals(task,pendingDesktopArt)){pendingDesktopArt=null;desktopArtReadAt=DateTime.UtcNow;}
        }
        if(repaint!=null)repaint();
    }
    void PaintWallpaperMap(Border layer,TextBlock source){
        layer.Child=null;layer.Background=StudioNeutral;
        string key=CurrentLayoutBackdrop;var card=FindWallpaperCard(key);
        if(key==NeutralLayoutKey){source.Text=L("Нейтральный фон","Neutral background");return;}
        if(card!=null&&card.Category!="preset"){
            layer.Child=WallpaperCardArt(card,p.StudioMotion&&SystemParameters.ClientAreaAnimation&&!IsDesignSelfTest);
            source.Text=L(card.TitleRu,card.TitleEn);
            return;
        }
        var image=String.IsNullOrEmpty(key)?currentDesktopArt:ReadSavedBackdrop(folder,key);
        if(image!=null){layer.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};}
        source.Text=!String.IsNullOrEmpty(key)?
            image==null?L("Сохранённые обои недоступны","Saved wallpaper unavailable"):L("Сохранённый фон","Saved wallpaper"):
            currentDesktopArtSource=="engine"?L("Wallpaper Engine · статичное превью","Wallpaper Engine · static preview"):
            currentDesktopArtSource=="engine-static"?L("Wallpaper Engine · изображение","Wallpaper Engine · image"):
            currentDesktopArtSource=="windows"?L("Обои Windows","Windows wallpaper"):L("Обои не найдены · нейтральный фон","No wallpaper found · neutral background");
    }
    void CheckWallpaperLayoutRoute(){
        var savedWallpaper=p.StudioSelectedWallpaper;bool neutral=p.StudioNeutralLayout;
        var hidden=p.Layout["music"];bool visible=hidden.Visible,locked=hidden.Locked;
        hidden.Visible=false;hidden.Locked=false;
        try{
            SetMapBackdrop("graphite");
            var work=new Rect(-1000,-140,1200,820);
            StageReadyWallpaperPreset("music","aurora",work,work);
            CheckStudio(CurrentLayoutBackdrop=="aurora"&&layoutAddedDraft.Contains("music")&&!hidden.Visible&&LayoutTilePoint("music").X<0,
                "Ready wallpapers stage matching widgets without opening them");
            ClearDesktopDraft();
            CheckStudio(CurrentLayoutBackdrop=="graphite"&&!hidden.Visible,"Discards restore the previous wallpaper and never show staged widgets");
            layoutWallpaperDraft=NeutralLayoutKey;
            CommitLayoutDraft();
            CheckStudio(p.StudioNeutralLayout&&CurrentLayoutBackdrop==NeutralLayoutKey,"Backdrop-only drafts apply without requiring widget changes");
            SetMapBackdrop("shore");
            string with="Волна",without="Чисто";
            CheckStudio(RememberLayout(with,true)==null&&RememberLayout(without,false)==null&&WallpaperPresetKeys[with]=="shore"&&!WallpaperPresetKeys.ContainsKey(without),
                "Presets can save their own wallpaper or leave it unchanged");
            SetMapBackdrop("graphite");
            CheckStudio(PreviewLayout(with,work)&&CurrentLayoutBackdrop=="shore","Attached preset stages its saved wallpaper");
            CheckStudio(PreviewLayout(without,work)&&CurrentLayoutBackdrop=="graphite","A layout without wallpaper preserves the current background");
            const string renamed="Волна 2",copy="Волна копия";
            WallpaperPresetEnginePaths[with]=@"C:\fixture\project.json";
            CheckStudio(RenameOrCopyWallpaperLayout(with,without,false)!=null&&p.LayoutPresets.ContainsKey(with)&&
                RenameOrCopyWallpaperLayout(with,renamed,false)==null&&!WallpaperPresetKeys.ContainsKey(with)&&!WallpaperPresetEnginePaths.ContainsKey(with)&&
                WallpaperPresetKeys[renamed]=="shore"&&WallpaperPresetEnginePaths[renamed]==@"C:\fixture\project.json",
                "Renaming rejects a conflicting name and moves both wallpaper references");
            CheckStudio(RenameOrCopyWallpaperLayout(renamed,copy,true)==null&&WallpaperPresetEnginePaths[copy]==WallpaperPresetEnginePaths[renamed]&&
                WallpaperPresetKeys[copy]==WallpaperPresetKeys[renamed]&&!ReferenceEquals(p.LayoutPresets[copy].Values.First(),p.LayoutPresets[renamed].Values.First()),
                "Duplicating a preset preserves its live wallpaper and independent widget coordinates");
            CheckStudio(RememberLayout(renamed,false,renamed)==null&&!WallpaperPresetKeys.ContainsKey(renamed)&&!WallpaperPresetEnginePaths.ContainsKey(renamed)&&
                WallpaperPresetKeys.ContainsKey(copy)&&WriteWallpaperLayout(copy,null,null,null,null)==null&&!WallpaperPresetEnginePaths.ContainsKey(copy),
                "Explicit replacement removes stale attachments without touching copies, and deletion clears engine metadata");
            RemoveWallpaperLayoutEntry(renamed);RemoveWallpaperLayoutEntry(without);
            var clock=p.Layout["clock"];var clockTile=tiles["clock"];
            double oldX=clock.X,oldY=clock.Y,oldLeft=clockTile.Left,oldTop=clockTile.Top;
            bool oldVisible=clock.Visible,oldLocked=clock.Locked;
            const string backup="Backup fixture";
            try{
                var bounds=RealLayoutBounds();
                var home=new Point(bounds.Left-800,bounds.Top+120);
                var projected=LiveDisplayWidgetPosition(LayoutTileSize("clock"),home);
                clock.Visible=true;clock.Locked=false;clock.X=home.X;clock.Y=home.Y;
                clockTile.Left=projected.X;clockTile.Top=projected.Y;
                SetLayoutDraft("clock",new Point(projected.X+42,projected.Y));
                CheckStudio(RememberLayout(backup,committedOnly:true)==null&&p.LayoutPresets[backup]["clock"].X==home.X&&
                    !WallpaperPresetKeys.ContainsKey(backup),
                    "A layout backup uses committed home positions, not drafts, projected positions or wallpaper");
                ClearDesktopDraft();
                clock.X=projected.X;clock.Y=projected.Y;
                CheckStudio(PreviewLayout(backup,bounds)&&layoutPresetHomes.Contains("clock")&&layoutDraft["clock"]==home&&
                    LayoutTilePoint("clock")==LiveDisplayWidgetPosition(LayoutTileSize("clock"),home),
                    "Preview projects a disconnected home without replacing the saved position");
                CommitLayoutDraft();
                CheckStudio(clock.X==home.X&&clock.Y==home.Y&&!layoutPresetHomes.Any(),
                    "Applying a backup restores the original monitor coordinates");
            }finally{
                ClearDesktopDraft();RemoveWallpaperLayoutEntry(backup);
                clock.X=oldX;clock.Y=oldY;clock.Visible=oldVisible;clock.Locked=oldLocked;
                clockTile.Left=oldLeft;clockTile.Top=oldTop;
            }
        }finally{
            ClearDesktopDraft();hidden.Visible=visible;hidden.Locked=locked;
            p.StudioSelectedWallpaper=savedWallpaper;p.StudioNeutralLayout=neutral;
        }
    }
    void CheckWallpaperLayoutStorage(string root){
        string special=WallpaperSnapshotPath(root,"snapshot:../../would-traverse");
        CheckStudio(special==null&&WallpaperSnapshotPath(root,"https://outside.test/wallpaper.png")==null,"Only generated local wallpaper IDs can form a path");
        var testBitmap=BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,new byte[]{
            18,9,4,255,41,21,5,255,52,22,6,255,33,23,7,255
        },8);
        var key=SaveWallpaperSnapshot(root,testBitmap);
        CheckStudio(key!=null&&ReadSavedBackdrop(root,key).PixelWidth==2,"An attached layout stores a bounded local wallpaper image");
        CheckStudio(ReadSavedBackdrop(root,"snapshot:"+Guid.NewGuid().ToString("N"))==null,"An old layout or missing snapshot never needs an external file");
        var folderPath=WallpaperSnapshotPath(root,key);
        var fullImage=BitmapSource.Create(1920,24,96,96,PixelFormats.Bgr32,null,new byte[1920*24*4],1920*4);
        var fullPath=WallpaperSnapshotFullPath(root,key);
        CheckStudio(fullPath!=null&&WallpaperSnapshotFullPath(root,"snapshot:../outside")==null&&
            !WriteFullWallpaperSnapshot(root,key,testBitmap)&&WriteFullWallpaperSnapshot(root,key,fullImage)&&
            DesktopWallpaperSource.ReadPreviewImage(fullPath,3840).PixelWidth==1920&&ReadSavedBackdrop(root,key).PixelWidth==2,
            "The original wallpaper survives in a separate high-resolution copy; the small preview and legacy key still work");
        var cache=Path.Combine(root,"fixture-wallpaper-cache");Directory.CreateDirectory(cache);
        var active=Path.Combine(cache,new String('a',64)+".png");var recent=Path.Combine(cache,new String('b',64)+".png");
        var old=Path.Combine(cache,new String('c',32)+".png");var personal=Path.Combine(cache,"personal.png");
        foreach(var file in new[]{active,recent,old,personal})File.WriteAllBytes(file,new byte[40]);
        File.SetLastWriteTimeUtc(recent,new DateTime(2020,1,2,0,0,0,DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(old,new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc));
        DesktopWallpaperInstall.TrimManagedWallpapers(cache,active,80,2);
        CheckStudio(File.Exists(active)&&File.Exists(recent)&&!File.Exists(old)&&File.Exists(personal)&&File.Exists(fullPath),
            "Wallpaper cache retains the active and newest image while leaving non-cache files and original preset copies alone");
        var fresh=BitmapSource.Create(3,2,96,96,PixelFormats.Bgra32,null,new byte[24],12);fresh.Freeze();
        int reads=0;
        var capture=CaptureFreshPresetArtwork(root,()=>{
            reads++;return Task.FromResult(new DesktopArtwork{Bitmap=fresh,Source="engine",EngineProject=@"C:\fixture\new\project.json"});
        }).GetAwaiter().GetResult();
        var missing=CaptureFreshPresetArtwork(root,()=>Task.FromResult(new DesktopArtwork())).GetAwaiter().GetResult();
        CheckStudio(reads==1&&capture!=null&&ReadSavedBackdrop(root,capture.Key).PixelWidth==3&&
            capture.EngineProject==@"C:\fixture\new\project.json"&&missing==null,
            "Explicit preset capture stores the fresh image and matching project; a missing image is not replaced by a stale one");
        File.Delete(WallpaperSnapshotPath(root,capture.Key));
        if(fullPath!=null&&File.Exists(fullPath))File.Delete(fullPath);
        if(folderPath!=null)File.Delete(folderPath);
    }
}

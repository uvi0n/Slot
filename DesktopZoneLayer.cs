using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;


public partial class Desk {
    // Keep Explorer in charge of its own icons, drag targets and wallpaper. The Slot
    // window remains a geometry/appearance model; a passive child displays only its art.
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    const string CanvasIconsFlag="canvas-below-icons";
    const int ZoneLayered=0x80000,ZoneNoRedirection=0x200000,ZoneChild=0x40000000,ZoneDisabled=0x08000000;
    const int ZoneNoActivate=0x08000000;
    readonly Dictionary<Window,ZoneSurface> zoneSurfaces=new Dictionary<Window,ZoneSurface>();
    readonly Dictionary<Window,ZoneSurface[]> canvasOverhangs=new Dictionary<Window,ZoneSurface[]>();
    readonly DispatcherTimer zoneWatch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
    // Raised Explorer can blend a child on top of icon pixels even when the HWND
    // order is correct. Native shape exclusions leave the real icons untinted.
    static readonly Rect[] NoZoneIconRects=new Rect[0];
    Rect[] zoneIconRects=NoZoneIconRects;
    IntPtr zoneIconOwner;
    bool zoneIconLookupInFlight;
    [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32")] static extern int CombineRgn(IntPtr dest,IntPtr first,IntPtr second,int mode);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr window,IntPtr region,bool redraw);

    [StructLayout(LayoutKind.Sequential)] struct ZoneRect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct ZonePoint {public int X,Y;}
    [DllImport("user32",EntryPoint="GetWindowRect")] static extern bool ZoneWindowRect(IntPtr window,out ZoneRect rect);
    [DllImport("user32",EntryPoint="ScreenToClient")] static extern bool ZoneScreenToClient(IntPtr window,ref ZonePoint point);
    [DllImport("user32",EntryPoint="IsWindow")] static extern bool ZoneWindowExists(IntPtr window);
    [DllImport("user32")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);

    [StructLayout(LayoutKind.Sequential)] struct ZoneSize {public int Width,Height;}
    [StructLayout(LayoutKind.Sequential)] struct ZoneBitmapHeader {
        public uint Size;public int Width,Height;
        public ushort Planes,BitCount;
        public uint Compression,ImageSize;
        public int XPixelsPerMeter,YPixelsPerMeter;
        public uint ColorsUsed,ImportantColors;
    }
    [StructLayout(LayoutKind.Sequential)] struct ZoneBlend {public byte Operation,Flags,Opacity,AlphaFormat;}
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowEx(int exStyle,string cls,string title,int style,int x,int y,int width,int height,
        IntPtr parent,IntPtr menu,IntPtr instance,IntPtr parameter);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32",SetLastError=true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr destination,IntPtr position,ref ZoneSize size,IntPtr source,ref ZonePoint origin,uint color,ref ZoneBlend blend,uint flags);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc,ref ZoneBitmapHeader info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr item);

    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);

    const uint ZoneColorKey=0x00ff00fe; // COLORREF: RGB(254,0,255)
    const int ZoneKeyPixel=0x00fe00ff; // DIB: BGRX
    [StructLayout(LayoutKind.Sequential)] struct ZonePaint {
        public IntPtr DC;
        public int Erase;
        public ZoneRect Rect;
        public int Restore,Update,A,B,C,D,E,F,G,H;
    }
    delegate IntPtr ZoneSubclass(IntPtr window,uint msg,IntPtr wp,IntPtr lp,UIntPtr id,UIntPtr data);
    [DllImport("comctl32",ExactSpelling=true)] static extern bool SetWindowSubclass(IntPtr window,ZoneSubclass hook,UIntPtr id,UIntPtr data);
    [DllImport("comctl32",ExactSpelling=true)] static extern bool RemoveWindowSubclass(IntPtr window,ZoneSubclass hook,UIntPtr id);
    [DllImport("comctl32",ExactSpelling=true)] static extern IntPtr DefSubclassProc(IntPtr window,uint msg,IntPtr wp,IntPtr lp);
    [DllImport("user32")] static extern IntPtr BeginPaint(IntPtr window,out ZonePaint paint);
    [DllImport("user32")] static extern bool EndPaint(IntPtr window,ref ZonePaint paint);
    [DllImport("user32")] static extern bool UpdateWindow(IntPtr window);
    [DllImport("user32")] static extern bool InvalidateRect(IntPtr window,IntPtr rect,bool erase);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
    [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr window,out uint key,out byte alpha,out uint flags);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr dest,int x,int y,int width,int height,IntPtr source,int sx,int sy,uint op);

    struct ZoneHost {
        public IntPtr Parent,Icons;
        public ZoneHost(IntPtr parent,IntPtr icons){Parent=parent;Icons=icons;}
    }
    sealed class ZoneSurface : IDisposable {
        public IntPtr Handle,Parent;
        public UIElement Visual;
        public TextBlock Caption;
        public Rect CaptionCutout=Rect.Empty;
        public ZoneSurface HeadingLayer,CaptionLayer;
        public bool SeparateCaptions;
        public bool Dirty=true;
        public void MarkDirty(){
            Dirty=true;if(HeadingLayer!=null)HeadingLayer.Dirty=true;if(CaptionLayer!=null)CaptionLayer.Dirty=true;
        }
        public void ClearCaptions(){
            if(HeadingLayer!=null){HeadingLayer.Dispose();HeadingLayer=null;}
            if(CaptionLayer!=null){CaptionLayer.Dispose();CaptionLayer=null;}
            if(SeparateCaptions){SeparateCaptions=false;Dirty=true;}
        }
        public int Width,Height;
        public bool PaintLayer;
        public byte PaintOpacity;
        public uint PaintCount;
        public Rect[] IconMaskSource;
        public ZoneRect IconMaskBounds;
        public bool HasIconCutouts;
        public ZoneSubclass Hook;
        public IntPtr DC,Dib,OldBitmap;
        public void FreeFrame(){
            if(DC!=IntPtr.Zero&&OldBitmap!=IntPtr.Zero)SelectObject(DC,OldBitmap);
            if(Dib!=IntPtr.Zero)DeleteObject(Dib);
            if(DC!=IntPtr.Zero)DeleteDC(DC);
            DC=Dib=OldBitmap=IntPtr.Zero;
        }
        public void Dispose(){
            ClearCaptions();
            var handle=Handle;Handle=IntPtr.Zero;
            if(ZoneWindowExists(handle)){
                if(Hook!=null)RemoveWindowSubclass(handle,Hook,new UIntPtr(1));
                DestroyWindow(handle);
            }
            Hook=null;FreeFrame();
        }
        public IntPtr PaintMessage(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp,UIntPtr id,UIntPtr data){
            if(msg==0x84)return new IntPtr(-1); // HTTRANSPARENT
            if(msg==0x14)return new IntPtr(1); // WM_ERASEBKGND; our buffer already contains the full panel.
            if(msg==0x0F){
                ZonePaint paint;var dc=BeginPaint(hwnd,out paint);
                try{if(dc!=IntPtr.Zero&&DC!=IntPtr.Zero)BitBlt(dc,0,0,Width,Height,DC,0,0,0x00cc0020);}
                finally{if(dc!=IntPtr.Zero){EndPaint(hwnd,ref paint);PaintCount++;}}
                return IntPtr.Zero;
            }
            if(msg==0x318){ // WM_PRINTCLIENT
                if(wp!=IntPtr.Zero&&DC!=IntPtr.Zero)BitBlt(wp,0,0,Width,Height,DC,0,0,0x00cc0020);return IntPtr.Zero;
            }
            return DefSubclassProc(hwnd,msg,wp,lp);
        }
    }

    static bool PanelPrefersIconLayer(Placement pos){
        bool enabled;
        return pos.Extra==null||pos.Extra.Flags==null||!pos.Extra.Flags.TryGetValue(CanvasIconsFlag,out enabled)||enabled;
    }
    static bool PanelBelowIcons(Placement pos){return !pos.AlwaysOnTop&&PanelPrefersIconLayer(pos);}
    // Explorer can hide or repaint a redirected child without destroying its HWND.
    // Revalidate the backing art separately from the captions, which are above the icons.
    static bool ZonePaintStateMatches(ZoneSurface zone){
        if(!zone.PaintLayer)return true;
        uint key,flags;byte opacity;
        return zone.DC!=IntPtr.Zero&&GetLayeredWindowAttributes(zone.Handle,out key,out opacity,out flags)&&
            key==ZoneColorKey&&flags==3&&opacity==zone.PaintOpacity;
    }
    static bool ZoneNativeVisible(ZoneSurface zone,IntPtr parent){
        int cloaked;
        return ZoneChildOf(zone.Handle,parent)&&IsWindowVisible(zone.Handle)&&
            (GameDwmFlag(zone.Handle,14,out cloaked,4)!=0||cloaked==0);
    }
    static bool ZoneBoundsEqual(ZoneRect a,ZoneRect b){
        return a.Left==b.Left&&a.Top==b.Top&&a.Right==b.Right&&a.Bottom==b.Bottom;
    }
    static bool ZoneCaptionReady(ZoneSurface layer,ZoneHost host){
        return layer==null||(!layer.Dirty&&ZoneNativeVisible(layer,host.Parent)&&ZonePaintStateMatches(layer)&&
            (host.Icons==IntPtr.Zero||IsZoneAboveIcons(layer.Handle,host.Icons)));
    }
    static bool ZoneFrameReady(ZoneSurface zone,ZoneHost host,IntPtr after,ZoneRect bounds){
        ZoneRect actual;
        return !zone.Dirty&&zone.Parent==host.Parent&&ZoneNativeVisible(zone,host.Parent)&&
            GetWindow(zone.Handle,3)==after&&ZoneWindowRect(zone.Handle,out actual)&&ZoneBoundsEqual(actual,bounds)&&
            ZonePaintStateMatches(zone);
    }
    static void RepaintRedirectedZone(ZoneSurface zone){
        if(zone==null||!zone.PaintLayer||zone.DC==IntPtr.Zero||!IsWindowVisible(zone.Handle))return;
        InvalidateRect(zone.Handle,IntPtr.Zero,false);UpdateWindow(zone.Handle);
    }
    // Request only geometry; never enumerate names, paths, or item images.
    // UI Automation runs off Slot's UI thread and only while a raised panel is active.
    static Rect[] ReadZoneIconRects(IntPtr list){
        if(!IsWindowVisible(list))return NoZoneIconRects;
        try{
            var element=AutomationElement.FromHandle(list);
            var condition=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem);
            var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
            cache.Add(AutomationElement.BoundingRectangleProperty);
            System.Windows.Automation.AutomationElementCollection items;
            using(cache.Activate())items=element.FindAll(TreeScope.Children,condition);
            var rects=new List<Rect>(Math.Min(items.Count,512));
            for(int i=0;i<Math.Min(items.Count,512);i++){
                var r=items[i].Cached.BoundingRectangle;
                if(!r.IsEmpty&&r.Width>=8&&r.Height>=8&&r.Width<=640&&r.Height<=640&&
                    !Double.IsNaN(r.X)&&!Double.IsNaN(r.Y)&&!Double.IsInfinity(r.X)&&!Double.IsInfinity(r.Y))
                    rects.Add(r);
            }
            return rects.Count==0?NoZoneIconRects:rects.OrderBy(r=>r.X).ThenBy(r=>r.Y).ToArray();
        }catch(ElementNotAvailableException){}catch(InvalidOperationException){}catch(COMException){}
        return null;
    }
    // Work in Explorer's physical screen coordinates. No desktop capture, reading files,
    // shell thumbnail extraction, or cross-process memory. Unknown shapes stay protected.
    static Rect[] ReadZoneIconMasks(IntPtr list,Rect[] panels=null){
        var items=ReadZoneIconRects(list);
        if(items==null||items.Length==0)return items;
        if(panels!=null&&!items.Any(item=>panels.Any(p=>p.IntersectsWith(item))))return items;
        var snapshot=CaptureDesktopPreviewIcons(()=>false,true,panels);
        if(snapshot==null||snapshot.Icons==null||snapshot.Icons.Length==0)return items;
        var masks=new List<Rect>(items.Length*14);
        var matched=MatchZoneIcons(items,snapshot.Icons);
        for(int item=0;item<items.Length;item++){
            var bounds=items[item];
            var pick=matched[item];
            Rect art=Rect.Empty;
            if(pick!=null)art=new Rect(pick.Pixel,new Size(pick.Size,pick.Size));
            if(pick==null||art.Top<bounds.Top-4||art.Bottom>bounds.Bottom||art.Left<bounds.Left-4||art.Right>bounds.Right+4){
                masks.Add(bounds);continue;
            }
            var raster=ZoneAlphaSpans(pick.Image,art);
            if(raster==null){
                art.Inflate(2,2);masks.Add(art);art.Inflate(-2,-2);
            }else{
                masks.AddRange(raster);
                // The system image list does not include Explorer shortcut/sync overlays.
                var overlay=Math.Max(11,(int)Math.Ceiling(pick.Size*.4));
                masks.Add(new Rect(art.Left-1,art.Bottom-overlay,overlay+2,overlay+2));
            }
            // Explorer bounds include a complete grid cell for many icon layouts. Protect
            // a separate tight label band rather than clearing the column beside the icon.

            if(!String.IsNullOrEmpty(pick.Label)){
                var labelTop=Math.Min(art.Bottom-1,bounds.Bottom-1);
                var band=new Rect(bounds.Left,labelTop,bounds.Width,bounds.Bottom-labelTop+2);
                Rect[] letters=null;
                try{
                    double dpi=Math.Max(1,Math.Min(2.5,GetDpiForWindow(list)/96.0));
                    letters=ZoneLabelSpans(pick.Label,band,dpi);
                }catch(ArgumentException){} catch(EntryPointNotFoundException){}
                if(letters==null)masks.Add(band);
                else masks.AddRange(letters);
            }
        }
        return masks.ToArray();
    }

    // Draw the label off-screen, using the system icon font, so the mask follows
    // letters and their shadow rather than clearing the entire label rectangle.
    // Match each Explorer item at most once. Overlapping UIA bounds can
    // both contain the same icon centre, including when two items coincide.
    static DesktopPreviewIcon[] MatchZoneIcons(Rect[] bounds,DesktopPreviewIcon[] icons){
        var choices=new int[bounds.Length][];
        var owner=Enumerable.Repeat(-1,icons.Length).ToArray();
        for(int i=0;i<bounds.Length;i++){
            Rect b=bounds[i];
            choices[i]=Enumerable.Range(0,icons.Length).Where(j=>{
                var p=icons[j];
                return b.Contains(p.Pixel.X+p.Size/2.0,p.Pixel.Y+p.Size/2.0)&&
                    p.Pixel.X>=b.Left-4&&p.Pixel.Y>=b.Top-4&&
                    p.Pixel.X+p.Size<=b.Right+4&&p.Pixel.Y+p.Size<=b.Bottom;
            }).OrderBy(j=>{
                var p=icons[j];var dx=p.Pixel.X+p.Size/2.0-(b.Left+b.Width/2.0);
                var dy=p.Pixel.Y-b.Top;
                return dx*dx+dy*dy;
            }).ThenBy(j=>j).ToArray();
        }
        foreach(int i in Enumerable.Range(0,bounds.Length).OrderBy(n=>choices[n].Length))
            MatchZoneIcon(i,choices,owner,new bool[icons.Length]);
        var result=new DesktopPreviewIcon[bounds.Length];
        for(int i=0;i<owner.Length;i++)if(owner[i]>=0)result[owner[i]]=icons[i];
        return result;
    }
    static bool MatchZoneIcon(int item,int[][] choices,int[] owner,bool[] visited){
        foreach(var icon in choices[item]){
            if(!visited[icon]&&owner[icon]<0){owner[icon]=item;return true;}
        }
        foreach(var icon in choices[item]){
            if(visited[icon])continue;
            visited[icon]=true;
            if(MatchZoneIcon(owner[icon],choices,owner,visited)){owner[icon]=item;return true;}
        }
        return false;
    }
    [DllImport("gdi32")] static extern bool PtInRegion(IntPtr region,int x,int y);
    static bool SubtractZoneIconMask(IntPtr region,int left,int top,int right,int bottom){
        var hole=CreateRectRgn(left,top,right,bottom);
        if(hole==IntPtr.Zero)return false;
        try{return CombineRgn(region,region,hole,4)!=0;} // RGN_DIFF
        finally{DeleteObject(hole);}
    }
    static void RunZoneOverlapSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        var report=new List<string>();
        try{
            var a=new DesktopPreviewIcon{Pixel=new Point(16,12),Size=24};
            var b=new DesktopPreviewIcon{Pixel=new Point(25,16),Size=24};
            var shared=new Rect(10,9,47,85);
            var pair=MatchZoneIcons(new[]{shared,shared},new[]{a,b});
            if(pair.Count(i=>i==a)!=1||pair.Count(i=>i==b)!=1)
                throw new InvalidOperationException("Identical accessibility bounds reused a single icon");
            pair=MatchZoneIcons(new[]{shared,new Rect(9,8,31,76)},new[]{a,b});
            if(pair[0]!=b||pair[1]!=a)
                throw new InvalidOperationException("Overlapping bounds took the only match of a neighboring icon");
            report.Add("PASS overlapping and identical Explorer bounds preserve distinct icons");
            var artBounds=new Rect(60,40,30,30);
            var labelOnly=new[]{new Rect(45,82,19,15)};
            if(!DesktopIconAreaIntersects(artBounds,82,100,labelOnly,true)||
                DesktopIconAreaIntersects(artBounds,82,100,labelOnly,false)||
                DesktopIconAreaIntersects(artBounds,82,100,new[]{new Rect(500,500,40,40)},true))
                throw new InvalidOperationException("Label-only overlap was dropped or a distant icon was enumerated");
            report.Add("PASS label-only panel intersection retains the icon source");
            var left=ZoneLabelSpans("One long label",new Rect(10,48,100,34),1);
            var right=ZoneLabelSpans("Two long labels",new Rect(48,52,100,34),1);
            if(left==null||right==null||!left.Any(x=>right.Any(y=>x.IntersectsWith(y)&&Rect.Intersect(x,y).Width>0&&Rect.Intersect(x,y).Height>0)))
                throw new InvalidOperationException("Fixture labels must overlap");
            var masks=left.Concat(right).Concat(new[]{new Rect(30,40,15,12),new Rect(37,44,10,15)}).ToArray();
            foreach(var order in new[]{masks,masks.Reverse().ToArray()}){
                var region=CreateRectRgn(0,0,180,100);
                if(region==IntPtr.Zero)throw new InvalidOperationException("Could not allocate test region");
                try{
                    foreach(var r in order)if(!SubtractZoneIconMask(region,(int)r.Left,(int)r.Top,(int)r.Right,(int)r.Bottom))
                        throw new InvalidOperationException("Native region subtraction failed");
                    int visible=0,protectedPixels=0;
                    for(int y=0;y<100;y++)for(int x=0;x<180;x++){
                        bool expected=masks.Any(r=>r.Contains(x+.5,y+.5));
                        if(expected==PtInRegion(region,x,y))throw new InvalidOperationException("Overlap depends on mask order or erased background");
                        if(expected)protectedPixels++;else visible++;
                    }
                    if(protectedPixels<100||visible<10000)throw new InvalidOperationException("Unrepresentative coverage");
                }finally{DeleteObject(region);}
            }
            report.Add("PASS overlapping icon and label masks protect their union regardless of order, leaving other glass intact");
        }catch(Exception e){report.Add("FAIL: "+e.Message);Environment.ExitCode=1;}
        finally{System.IO.File.WriteAllLines(path,report);}
    }
    static Rect[] ZoneLabelSpans(string label,Rect band,double dpi){
        int width=(int)Math.Ceiling(band.Width),height=(int)Math.Ceiling(band.Height);
        if(width<14||height<11||width>640||height>192||label.Length>512||
            label.IndexOfAny(new[]{'\r','\n','\t'})>=0)return null;
        var typeface=new Typeface(SystemFonts.IconFontFamily,SystemFonts.IconFontStyle,
            SystemFonts.IconFontWeight,FontStretches.Normal);
        var text=new FormattedText(label,System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,typeface,SystemFonts.IconFontSize*dpi,Brushes.White,1);
        text.MaxTextWidth=Math.Max(8,width-6*dpi);
        text.MaxLineCount=Math.Min(2,Math.Max(1,(int)Math.Round((height-3*dpi)/(SystemFonts.IconFontSize*dpi*1.18))));
        text.TextAlignment=TextAlignment.Center;
        text.Trimming=TextTrimming.CharacterEllipsis;
        if(text.Height>height+1)return null;
        var visual=new DrawingVisual();
        RenderOptions.SetClearTypeHint(visual,ClearTypeHint.Auto);
        using(var dc=visual.RenderOpen())dc.DrawText(text,new Point((width-text.MaxTextWidth)/2,Math.Max(0,height-text.Height-3*dpi)));
        var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        target.Render(visual);
        int stride=width*4;
        var pixel=new byte[stride*height];target.CopyPixels(pixel,stride,0);
        var mask=new bool[width*height];int count=0,pad=Math.Max(3,(int)Math.Ceiling(dpi*1.35));
        for(int y=0;y<height;y++)for(int x=0;x<width;x++){
            if(pixel[y*stride+x*4+3]<8)continue;
            count++;
            // Explorer's hinting and shadow may extend further above and to the
            // right than the WPF raster. Feather the tolerance as a rounded shape
            // so blank corners and margins still show the panel.
            bool extra=dpi>=1.4&&dpi<=1.65&&text.Height<SystemFonts.IconFontSize*dpi*1.6; int upper=extra?pad+5:pad,right=extra?pad+6:pad;
            for(int j=Math.Max(0,y-upper);j<Math.Min(height,y+pad+2);j++)
                for(int i=Math.Max(0,x-pad);i<Math.Min(width,x+right+1);i++){
                    double dx=(i-x)/(double)(i>x?right:pad),dy=(j-y)/(double)(j<y?upper:pad+1);
                    if((!extra||dx*dx+dy*dy<=1.09) && (j>=3 || (i>=3 && i<width-3)))mask[j*width+i]=true;
                }
        }
        if(count==0||mask.Count(v=>v)>width*height*.8)return null;
        var result=new List<Rect>();
        for(int y=0;y<height;y++)for(int x=0;x<width;){
            if(!mask[y*width+x]){x++;continue;}
            int start=x;
            while(x<width&&mask[y*width+x])x++;
            result.Add(new Rect(band.Left+start,band.Top+y,x-start,1));
        }
        return result.ToArray();
    }
    static void RunZoneLabelMaskSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        var report=new List<string>();
        try{
            foreach(double scale in new[]{1.0,1.25,1.5,2.0}){
                foreach(string label in new[]{"Test Folder","\u0415\u0413\u042d \u0440\u0443\u0441","Slot \u2014 \u043f\u0440\u043e\u0435\u043a\u0442 \u0438 \u0434\u043e\u043a\u0443\u043c\u0435\u043d\u0442\u044b"}){
                    var box=new Rect(-100,150,Math.Ceiling(95*scale),Math.Ceiling(32*scale));
                    var mask=ZoneLabelSpans(label,box,scale);
                    if(mask==null||mask.Length<4||mask.Any(r=>!box.Contains(r))||
                        mask.Sum(r=>r.Width*r.Height)>box.Width*box.Height*.78||
                        mask.Any(r=>r.Contains(box.Left+1,box.Top+1)))
                        throw new InvalidOperationException("Label mask must preserve blank pixels and protect glyphs at scale "+scale+"; glyph count "+label.Length+"; coverage "+(mask==null?-1:mask.Sum(r=>r.Width*r.Height)/(box.Width*box.Height))+"; corner masked "+(mask!=null&&mask.Any(r=>r.Contains(box.Left+1,box.Top+1))));
                }
                report.Add("PASS Latin, Cyrillic and wrapped label masks preserve background at scale "+scale);
            }
            if(ZoneLabelSpans("bad\nlabel",new Rect(0,0,50,24),1)!=null)
                throw new InvalidOperationException("Unsupported label should keep safe fallback");
            report.Add("PASS unsupported labels keep safe fallback");
        }catch(Exception e){report.Add("FAIL: "+e.Message);Environment.ExitCode=1;}
        finally{System.IO.File.WriteAllLines(path,report);}
    }
    static Rect[] ZoneAlphaSpans(BitmapSource image,Rect art){
        if(image==null||image.PixelWidth<8||image.PixelHeight<8||image.PixelWidth>256||image.PixelHeight>256)return null;
        var source=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
        int sx=source.PixelWidth,sy=source.PixelHeight, stride=sx*4;
        var data=new byte[stride*sy];source.CopyPixels(data,stride,0);
        int width=(int)art.Width,height=(int)art.Height;
        int pad=2,side=width+2*pad;
        var mask=new bool[side*(height+2*pad)];
        int solid=0;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++){
            if(data[(y*sy/height)*stride+4*(x*sx/width)+3]<4)continue;
            solid++;
            for(int dy=0;dy<=2*pad;dy++)for(int dx=0;dx<=2*pad;dx++)
                mask[(y+dy)*side+x+dx]=true;
        }
        if(solid<width*height/12||solid>width*height*.97)return null;
        var spans=new List<Rect>();
        for(int y=0;y<height+2*pad;y++)for(int x=0;x<side;){
            if(!mask[y*side+x]){x++;continue;}
            var left=x;while(x<side&&mask[y*side+x])x++;
            if(spans.Count>0){
                var previous=spans[spans.Count-1];
                if(previous.X==art.Left-pad+left&&previous.Width==x-left&&previous.Bottom==art.Top-pad+y){
                    previous.Height++;spans[spans.Count-1]=previous;continue;
                }
            }
            spans.Add(new Rect(art.Left-pad+left,art.Top-pad+y,x-left,1));
        }
        return spans.ToArray();
    }
    void RequestZoneIconRects(IntPtr list,bool refresh){
        bool changed=zoneIconOwner!=list;
        if(changed){zoneIconOwner=list;zoneIconRects=NoZoneIconRects;}
        if(list==IntPtr.Zero||(!changed&&!refresh)||zoneIconLookupInFlight||quitting||WidgetsSuppressed)return;
        var areas=new List<Rect>();
        foreach(var pair in zoneSurfaces){
            ZoneRect region;
            if(ZoneWindowRect(new WindowInteropHelper(pair.Key).Handle,out region)&&region.Right>region.Left&&region.Bottom>region.Top){
                var expanded=new Rect(region.Left,region.Top,region.Right-region.Left,region.Bottom-region.Top);
                // Keep moving panels immediately covered, including their separate heading/caption.
                expanded.Inflate(320,320);areas.Add(expanded);
            }
        }
        if(areas.Count==0)return;
        zoneIconLookupInFlight=true;
        var worker=new System.Threading.Thread(()=>{
          Rect[] masks=null;
          try{masks=ReadZoneIconMasks(list,areas.ToArray());}catch(Exception){}
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(()=>{
                zoneIconLookupInFlight=false;
                if(quitting||WidgetsSuppressed||zoneIconOwner!=list)return;
                var rects=masks;
                if(rects!=null&&!zoneIconRects.SequenceEqual(rects)){zoneIconRects=rects;QueueDesktopSync();}
            }),DispatcherPriority.Background);
        }){IsBackground=true,Name="Slot Desktop Icon Geometry"};
        worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
    }
    static bool ApplyZoneIconCutouts(ZoneSurface zone,ZoneRect bounds,Rect[] iconRects){
        if(Object.ReferenceEquals(zone.IconMaskSource,iconRects)&&ZoneBoundsEqual(zone.IconMaskBounds,bounds))return true;
        var panel=new Rect(bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top);
        IntPtr full=IntPtr.Zero;
        try{
            foreach(var icon in iconRects){
                var crop=Rect.Intersect(panel,icon);
                if(crop.IsEmpty||crop.Width<=0||crop.Height<=0)continue;
                if(full==IntPtr.Zero){
                    full=CreateRectRgn(0,0,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top);
                    if(full==IntPtr.Zero)return false;
                }
                if(!SubtractZoneIconMask(full,Math.Max(0,(int)Math.Floor(crop.Left-bounds.Left)),
                    Math.Max(0,(int)Math.Floor(crop.Top-bounds.Top)),(int)Math.Ceiling(crop.Right-bounds.Left),
                    (int)Math.Ceiling(crop.Bottom-bounds.Top)))return false;
            }
            bool masked=full!=IntPtr.Zero;
            if(masked||zone.HasIconCutouts){
                if(SetWindowRgn(zone.Handle,full,true)==0)return false;
                full=IntPtr.Zero; // Windows owns the region after success.
            }
            zone.HasIconCutouts=masked;zone.IconMaskSource=iconRects;zone.IconMaskBounds=bounds;
            return true;
        }finally{if(full!=IntPtr.Zero)DeleteObject(full);}
    }
    void ZoneWatchTick(){
        var host=FindZoneHost();if(host.Parent==IntPtr.Zero&&zoneSurfaces.Count==0)return;var after=host.Icons;
        RequestZoneIconRects(host.Icons,true);
        foreach(var entry in tiles){
            Placement pos;
            if(WidgetKind(entry.Key)!=CanvasPanelId||!entry.Value.IsVisible||entry.Value.WindowState==WindowState.Minimized||
                !p.Layout.TryGetValue(entry.Key,out pos)||!PanelBelowIcons(pos)||!pos.Visible)continue;
            ZoneSurface zone;ZoneRect bounds;
            if(!zoneSurfaces.TryGetValue(entry.Value,out zone)||
                !ZoneWindowRect(new WindowInteropHelper(entry.Value).Handle,out bounds)||!ZoneFrameReady(zone,host,after,bounds)||
                !ZoneCaptionReady(zone.HeadingLayer,host)||!ZoneCaptionReady(zone.CaptionLayer,host)){SyncDesktop();return;}
            // A valid HWND and buffer do not guarantee that Explorer still has the pixels.
            // Repaint the cached bitmap only; no WPF render or wallpaper sampling on this path.
            if(desktopMode)RepaintRedirectedZone(zone);
            after=zone.Handle;
        }
    }

    static bool ZoneChildOf(IntPtr child,IntPtr parent){
        return child!=IntPtr.Zero&&ZoneWindowExists(child)&&GetAncestor(child,1)==parent;
    }
    static IntPtr ZoneFindChild(IntPtr parent,string className,uint shellPid){
        var hwnd=GetTopWindow(parent);
        for(int i=0;i<256&&hwnd!=IntPtr.Zero;i++,hwnd=GetWindow(hwnd,2)){
            uint pid;
            if(DesktopWindowClass(hwnd)==className&&GetWindowThreadProcessId(hwnd,out pid)!=0&&pid==shellPid)return hwnd;
        }
        return IntPtr.Zero;
    }
    static ZoneHost FindZoneHost(){
        var shell=GetShellWindow();uint shellPid;
        if(!IsDesktop(shell)||GetWindowThreadProcessId(shell,out shellPid)==0)return new ZoneHost();
        var icons=ZoneFindChild(shell,"SHELLDLL_DefView",shellPid);
        if(icons!=IntPtr.Zero&&(GetWindowLong(shell,-20)&ZoneNoRedirection)!=0&&
            (GetWindowLong(icons,-20)&ZoneLayered)!=0){
            // The raised DefView is itself a full-screen redirected surface. DWM can
            // discard art underneath it even when the child accepts every WM_PAINT.
            // Inside DefView, insertion below the real icon list preserves the icon
            // hit targets but avoids the opaque outer surface. Never move Explorer's windows.
            var list=ZoneFindChild(icons,"SysListView32",shellPid);
            return list==IntPtr.Zero?new ZoneHost():new ZoneHost(icons,list);
        }
        // Classic shell: a separate wallpaper WorkerW can already be present behind the icon host.
        // Never send undocumented requests to create it or reorder any Explorer window.
        bool passedIcons=false;
        int scanned=0;
        for(var hwnd=GetTopWindow(IntPtr.Zero);hwnd!=IntPtr.Zero&&scanned++<512;hwnd=GetWindow(hwnd,2)){
            if(!IsDesktop(hwnd)||!IsWindowVisible(hwnd))continue;
            if(ZoneFindChild(hwnd,"SHELLDLL_DefView",shellPid)!=IntPtr.Zero){passedIcons=true;continue;}
            if(!passedIcons||DesktopWindowClass(hwnd)!="WorkerW")continue;
            ZoneRect bounds;
            if(ZoneWindowRect(hwnd,out bounds)&&bounds.Right-bounds.Left>=64&&bounds.Bottom-bounds.Top>=64)
                return new ZoneHost(hwnd,IntPtr.Zero);
        }
        return new ZoneHost();
    }
    static ZoneSurface CreateZoneSurface(ZoneHost host,UIElement visual){
        IntPtr prior=IntPtr.Zero;
        try{
            try{
                var dpi=GetWindowDpiAwarenessContext(host.Parent);
                if(dpi!=IntPtr.Zero)prior=SetThreadDpiAwarenessContext(dpi);
            }catch(EntryPointNotFoundException){}
            var handle=CreateWindowEx(ZoneLayered|ZoneNoActivate|CanvasMousePassthrough,"STATIC","",ZoneChild|ZoneDisabled,
                0,0,1,1,host.Parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(!ZoneChildOf(handle,host.Parent)||(GetWindowLong(handle,-20)&ZoneLayered)==0){
                if(handle!=IntPtr.Zero)DestroyWindow(handle);return null;
            }
            // The raised Windows 11 desktop can accept ULW yet omit its pixels from
            // composition. A redirected WM_PAINT child works in that same shell slot.
            var result=new ZoneSurface {Handle=handle,Parent=host.Parent,Visual=visual,PaintLayer=host.Icons!=IntPtr.Zero};
            if(result.PaintLayer){
                result.Hook=result.PaintMessage;
                if(!SetWindowSubclass(handle,result.Hook,new UIntPtr(1),UIntPtr.Zero)){result.Dispose();return null;}
            }
            return result;
        }finally{if(prior!=IntPtr.Zero)SetThreadDpiAwarenessContext(prior);}
    }

    // WPF's HwndSource per-pixel rendering is not supported on child HWNDs.
    // Send a real premultiplied-alpha frame to the native Explorer child instead.
    static BitmapSource RenderZoneFrame(UIElement visual,int width,int height){
        visual.UpdateLayout();
        if(visual.RenderSize.Width<=0||visual.RenderSize.Height<=0)return null;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            dc.DrawRectangle(new VisualBrush(visual){AutoLayoutContent=false,Stretch=Stretch.Fill},null,new Rect(0,0,width,height));
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(drawing);bitmap.Freeze();
        return bitmap;
    }
    static TextBlock ZonePanelLabel(FrameworkElement frame,string name){
        return DraftPreviewNodes(frame).OfType<TextBlock>().FirstOrDefault(t=>t.Name==name);
    }
    static BitmapSource RenderZoneSurfaceBitmap(ZoneSurface zone,int width,int height){
        if(!zone.SeparateCaptions)return RenderZoneFrame(zone.Visual,width,height);
        var frame=zone.Visual as Border;
        if(frame==null)return RenderZoneFrame(zone.Visual,width,height);
        var art=new Border {Background=frame.Background,BorderBrush=frame.BorderBrush,BorderThickness=frame.BorderThickness,
            CornerRadius=frame.CornerRadius};
        var size=frame.RenderSize;
        if(size.Width<=0||size.Height<=0)return null;
        art.Measure(size);art.Arrange(new Rect(new Point(),size));
        return RenderZoneFrame(art,width,height);
    }
    static BitmapSource RenderZoneCaptionBitmap(TextBlock text,int width,int height,Rect? omit=null){
        // Render the exact local layout box, not the glyph-only ink bounds. A VisualBrush
        // with its default viewbox stretches short aligned labels across the whole HWND.
        // Clone the caption so the real visual's element offset (used in ZoneCaptionBounds)
        // is not applied twice and its opacity remains independent of the panel's surface.
        var size=text.RenderSize;
        if(size.Width<=0||size.Height<=0)return null;
        var rect=new Rect(new Point(),size);
        var label=new TextBlock{Text=text.Text,Width=size.Width,Height=size.Height,
            Padding=text.Padding,FontFamily=text.FontFamily,FontSize=text.FontSize,FontWeight=text.FontWeight,
            FontStyle=text.FontStyle,FontStretch=text.FontStretch,Foreground=text.Foreground,
            TextAlignment=text.TextAlignment,TextWrapping=text.TextWrapping,TextTrimming=text.TextTrimming,
            TextDecorations=text.TextDecorations,Language=text.Language,FlowDirection=text.FlowDirection,
            LineHeight=text.LineHeight,LineStackingStrategy=text.LineStackingStrategy,ClipToBounds=true};
        TextOptions.SetTextFormattingMode(label,TextOptions.GetTextFormattingMode(text));
        label.Measure(size);label.Arrange(rect);label.UpdateLayout();
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            if(omit.HasValue&&!omit.Value.IsEmpty){
                var all=new RectangleGeometry(new Rect(0,0,width,height));
                dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude,all,new RectangleGeometry(omit.Value)));
            }
            dc.PushTransform(new ScaleTransform(width/size.Width,height/size.Height));
            dc.DrawRectangle(new VisualBrush(label){AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect,
                ViewportUnits=BrushMappingMode.Absolute,Viewport=rect,Stretch=Stretch.Fill,
                AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top},null,rect);
            dc.Pop();
            if(omit.HasValue&&!omit.Value.IsEmpty)dc.Pop();
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(drawing);bitmap.Freeze();return bitmap;
    }
    static void CheckZoneCaptionGeometry(){
        var label=new TextBlock{Text="\u041f\u0410\u041f\u041a\u0418",Width=448,FontFamily=new FontFamily("Segoe UI"),
            FontSize=24,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,Foreground=Brushes.White,
            Opacity=.77,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            Padding=new Thickness(9,0,9,0)};
        var drag=new TranslateTransform();label.RenderTransform=drag;
        var parent=new Border{Child=label};
        var size=new Size(480,130);parent.Measure(size);parent.Arrange(new Rect(new Point(),size));parent.UpdateLayout();
        var panel=new ZoneRect{Left=36,Top=62,Right=636,Bottom=225}; // roughly 125% DPI
        ZoneRect normal,moved;
        if(!ZoneCaptionBounds(parent,label,panel,out normal))throw new InvalidOperationException("Wide centered caption has no bounds.");
        drag.X=16;drag.Y=12;parent.UpdateLayout();
        if(!ZoneCaptionBounds(parent,label,panel,out moved)||moved.Left-normal.Left!=20||
            Math.Abs((moved.Top-normal.Top)-15)>1)
            throw new InvalidOperationException("Desktop caption does not follow its single element offset: "+(moved.Left-normal.Left)+","+(moved.Top-normal.Top));
        int w=moved.Right-moved.Left,h=moved.Bottom-moved.Top;
        var bitmap=RenderZoneCaptionBitmap(label,w,h);
        byte[] pixels=new byte[w*h*4];bitmap.CopyPixels(pixels,w*4,0);
        int x0=w,x1=0,y0=h,y1=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int i=(y*w+x)*4;
            if(pixels[i+3]<172||pixels[i+2]<172)continue;
            x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
        }
        int inkWidth=x1-x0+1,inkHeight=y1-y0+1;
        if(inkWidth<w*.12||inkWidth>w*.34||inkHeight<h*.32||inkHeight>h*.88||
            Math.Abs((x0+x1)*.5-w*.5)>3||inkWidth/(double)inkHeight<3.2||inkWidth/(double)inkHeight>6.8||
            label.Opacity!=.77)
            throw new InvalidOperationException("Caption local glyph size, aspect or center changed: "+inkWidth+"x"+inkHeight+
                " in "+w+"x"+h+"; center "+((x0+x1)*.5)+", expected "+(w*.5)+".");
        var masked=RenderZoneCaptionBitmap(label,w,h,new Rect(w/2,0,w-w/2,h));
        masked.CopyPixels(pixels,w*4,0);
        bool hasUncovered=false;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int alpha=pixels[(y*w+x)*4+3];
            if(x>=w/2&&alpha!=0)throw new InvalidOperationException("Overflow caption double paints the panel area.");
            if(x<w/2&&alpha>100)hasUncovered=true;
        }
        if(!hasUncovered)throw new InvalidOperationException("Caption mask removed the visible outside half.");
    }
    static bool ZoneCaptionBounds(Border frame,TextBlock text,ZoneRect panel,out ZoneRect bounds){
        bounds=new ZoneRect();
        double w=frame.RenderSize.Width,h=frame.RenderSize.Height;
        if(text==null||text.Visibility!=Visibility.Visible||text.Opacity<.01||
            String.IsNullOrWhiteSpace(text.Text)||w<=0||h<=0||text.RenderSize.Width<=0||text.RenderSize.Height<=0)return false;
        Rect local=text.TransformToAncestor(frame).TransformBounds(new Rect(new Point(),text.RenderSize));
        double sx=(panel.Right-panel.Left)/w,sy=(panel.Bottom-panel.Top)/h;
        if(local.IsEmpty||sx<=0||sy<=0)return false;
        bounds.Left=panel.Left+(int)Math.Floor(local.Left*sx);bounds.Top=panel.Top+(int)Math.Floor(local.Top*sy);
        bounds.Right=panel.Left+(int)Math.Ceiling(local.Right*sx);bounds.Bottom=panel.Top+(int)Math.Ceiling(local.Bottom*sy);
        return bounds.Right>bounds.Left&&bounds.Bottom>bounds.Top;
    }
    static bool PositionZoneCaption(ZoneHost host,Border frame,TextBlock text,ZoneRect panel,ref ZoneSurface layer,IntPtr classicPanel=default(IntPtr)){
        ZoneRect bounds;
        if(!ZoneCaptionBounds(frame,text,panel,out bounds)){
            if(layer!=null){layer.Dispose();layer=null;}return true;
        }
        if(layer!=null&&(!ZoneChildOf(layer.Handle,host.Parent)||layer.Caption!=text)){layer.Dispose();layer=null;}
        if(layer==null){
            layer=CreateZoneSurface(host,text);
            if(layer==null)return false;
            layer.Caption=text;
        }
        // HWND_TOP is only within this Explorer parent; no topmost/activation or
        // reordering Explorer itself. Both WS_DISABLED and transparent hit testing apply.
        if(classicPanel!=IntPtr.Zero){
            var prev=GetWindow(classicPanel,3);
            return PositionZoneSurface(layer,prev==layer.Handle?GetWindow(layer.Handle,3):prev,bounds);
        }
        var after=IsZoneAboveIcons(layer.Handle,host.Icons)?GetWindow(layer.Handle,3):IntPtr.Zero;
        if(!PositionZoneSurface(layer,after,bounds))return false;
        return IsZoneAboveIcons(layer.Handle,host.Icons);
    }
    static bool IsZoneAboveIcons(IntPtr needle,IntPtr icons){
        if(icons==IntPtr.Zero)return false;
        int checkedWindows=0;
        for(var handle=GetWindow(icons,3);handle!=IntPtr.Zero&&checkedWindows++<256;handle=GetWindow(handle,3))
            if(handle==needle)return true;
        return false;
    }
    static byte ConvertZonePaintPixels(byte[] pixels,int alphaCutoff=16){
        var histogram=new int[256];alphaCutoff=Math.Max(1,Math.Min(255,alphaCutoff));
        int maxAlpha=0;
        for(int i=3;i<pixels.Length;i+=4)maxAlpha=Math.Max(maxAlpha,pixels[i]);
        if(maxAlpha>0&&maxAlpha<alphaCutoff)alphaCutoff=Math.Max(1,maxAlpha/2);
        for(int i=0;i<pixels.Length;i+=4){
            int alpha=pixels[i+3];
            if(alpha<alphaCutoff){
                pixels[i]=255;pixels[i+1]=0;pixels[i+2]=254;pixels[i+3]=0;continue;
            }
            histogram[alpha]++;
            int b=Math.Min(255,(pixels[i]*255+alpha/2)/alpha),g=Math.Min(255,(pixels[i+1]*255+alpha/2)/alpha);
            int r=Math.Min(255,(pixels[i+2]*255+alpha/2)/alpha);
            if((r<<16|g<<8|b)==ZoneKeyPixel)r=253;
            pixels[i]=(byte)b;pixels[i+1]=(byte)g;pixels[i+2]=(byte)r;pixels[i+3]=0;
        }
        int mode=255;
        for(int a=254;a>=alphaCutoff;a--)if(histogram[a]>histogram[mode])mode=a;
        return (byte)mode;
    }
    static bool SubmitZoneFrame(ZoneSurface zone,int width,int height){
        if(!zone.Dirty&&zone.Width==width&&zone.Height==height)return true;
        IntPtr dc=IntPtr.Zero,dib=IntPtr.Zero,prior=IntPtr.Zero;
        try{
            var bitmap=zone.Caption==null?RenderZoneSurfaceBitmap(zone,width,height):RenderZoneCaptionBitmap(zone.Caption,width,height,zone.CaptionCutout);
            if(bitmap==null)return false;
            dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero)return false;
            var header=new ZoneBitmapHeader{Size=40,Width=width,Height=-height,Planes=1,BitCount=32};
            IntPtr bits;dib=CreateDIBSection(dc,ref header,0,out bits,IntPtr.Zero,0);
            if(dib==IntPtr.Zero||bits==IntPtr.Zero)return false;
            prior=SelectObject(dc,dib);
            if(prior==IntPtr.Zero||prior==new IntPtr(-1))return false;
            int stride=width*4;
            if(zone.PaintLayer){
                var data=new byte[stride*height];
                bitmap.CopyPixels(data,stride,0);
                byte opacity=ConvertZonePaintPixels(data,zone.Caption==null?16:110);
                if(zone.Caption!=null)opacity=(byte)Math.Round(opacity*Bound(zone.Caption.Opacity,0,1));
                Marshal.Copy(data,0,bits,data.Length);
                if(!SetLayeredWindowAttributes(zone.Handle,ZoneColorKey,opacity,3))return false;
                zone.FreeFrame();zone.DC=dc;zone.Dib=dib;zone.OldBitmap=prior;
                dc=dib=prior=IntPtr.Zero;
                zone.Width=width;zone.Height=height;zone.PaintOpacity=opacity;zone.Dirty=false;
                InvalidateRect(zone.Handle,IntPtr.Zero,false);return true;
            }
            bitmap.CopyPixels(Int32Rect.Empty,bits,stride*height,stride);
            var extent=new ZoneSize{Width=width,Height=height};var source=new ZonePoint();
            var blend=new ZoneBlend{Opacity=zone.Caption==null?(byte)255:(byte)Math.Round(Bound(zone.Caption.Opacity,0,1)*255),AlphaFormat=1}; // AC_SRC_OVER | AC_SRC_ALPHA
            if(!UpdateLayeredWindow(zone.Handle,IntPtr.Zero,IntPtr.Zero,ref extent,dc,ref source,0,ref blend,2))return false; // ULW_ALPHA
            zone.Width=width;zone.Height=height;zone.Dirty=false;
            return true;
        }catch(InvalidOperationException){return false;}
        finally{
            if(prior!=IntPtr.Zero&&prior!=new IntPtr(-1))SelectObject(dc,prior);
            if(dib!=IntPtr.Zero)DeleteObject(dib);
            if(dc!=IntPtr.Zero)DeleteDC(dc);
        }
    }

    void InvalidateZonePanel(Window window){
        ZoneSurface surface;
        if(zoneSurfaces.TryGetValue(window,out surface))surface.MarkDirty();
        ZoneSurface[] outside;
        if(canvasOverhangs.TryGetValue(window,out outside))foreach(var layer in outside)if(layer!=null)layer.MarkDirty();
        QueueDesktopSync();
    }
    static bool ZoneSpills(ZoneRect label,ZoneRect panel){
        return label.Left<panel.Left||label.Top<panel.Top||label.Right>panel.Right||label.Bottom>panel.Bottom;
    }
    static Rect ZoneCaptionCutout(ZoneRect label,ZoneRect panel){
        var area=new Rect(panel.Left-label.Left,panel.Top-label.Top,panel.Right-panel.Left,panel.Bottom-panel.Top);
        area.Intersect(new Rect(0,0,label.Right-label.Left,label.Bottom-label.Top));
        return area;
    }
    void RemoveCanvasOverhang(Window widget){
        ZoneSurface[] layers;
        if(!canvasOverhangs.TryGetValue(widget,out layers))return;
        canvasOverhangs.Remove(widget);
        foreach(var layer in layers)if(layer!=null)layer.Dispose();
    }
    static void DisposeCaptionLayer(ref ZoneSurface layer){
        if(layer!=null){layer.Dispose();layer=null;}
    }
    static bool PositionFloatingCanvasCaption(IntPtr owner,Border frame,TextBlock text,ZoneRect panel,ref ZoneSurface layer){
        ZoneRect bounds;
        if(!ZoneCaptionBounds(frame,text,panel,out bounds)||!ZoneSpills(bounds,panel)){
            DisposeCaptionLayer(ref layer);return true;
        }
        if(layer!=null&&(!ZoneWindowExists(layer.Handle)||layer.Parent!=owner||layer.Caption!=text))DisposeCaptionLayer(ref layer);
        if(layer==null){
            const int popup=unchecked((int)0x80000000),toolWindow=0x80;
            var hwnd=CreateWindowEx(ZoneLayered|ZoneNoActivate|CanvasMousePassthrough|toolWindow,
                "STATIC","",popup|ZoneDisabled,0,0,1,1,owner,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(hwnd==IntPtr.Zero||GetWindow(hwnd,4)!=owner){
                if(hwnd!=IntPtr.Zero)DestroyWindow(hwnd);return false;
            }
            layer=new ZoneSurface{Handle=hwnd,Parent=owner,Caption=text};
        }
        var cutout=ZoneCaptionCutout(bounds,panel);
        if(layer.CaptionCutout!=cutout){layer.CaptionCutout=cutout;layer.Dirty=true;}
        if(!SubmitZoneFrame(layer,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top))return false;
        // Never pin the caption independently: it is owned by the widget and placed
        // immediately over it, with the same depth and click-through enabled.
        var preceding=GetWindow(owner,3);
        if(preceding==layer.Handle)preceding=GetWindow(layer.Handle,3);
        return SetWindowPos(layer.Handle,preceding,bounds.Left,bounds.Top,bounds.Right-bounds.Left,bounds.Bottom-bounds.Top,0x0010|0x0040);
    }
    void SyncCanvasOverhang(string id,Window widget,Placement model,IntPtr hwnd){
        if(WidgetKind(id)!=CanvasPanelId)return;
        var frame=widget.Content as Border;ZoneRect panel;
        if(frame==null||!model.Visible||!widget.IsVisible||WidgetsSuppressed||hwnd==IntPtr.Zero||IsIconic(hwnd)||
            !HasOutsidePanelCaption(model)||!ZoneWindowRect(hwnd,out panel)){
            RemoveCanvasOverhang(widget);return;
        }
        frame.UpdateLayout();
        ZoneSurface[] layers;
        if(!canvasOverhangs.TryGetValue(widget,out layers))canvasOverhangs[widget]=layers=new ZoneSurface[2];
        if(!PositionFloatingCanvasCaption(hwnd,frame,ZonePanelLabel(frame,"CanvasHeading"),panel,ref layers[0])||
            !PositionFloatingCanvasCaption(hwnd,frame,ZonePanelLabel(frame,"CanvasCaption"),panel,ref layers[1]))
            RemoveCanvasOverhang(widget);
    }

    static bool PositionZoneSurface(ZoneSurface zone,IntPtr after,ZoneRect bounds){
        var hwnd=zone.Handle;
        var origin=new ZonePoint {X=bounds.Left,Y=bounds.Top};
        if(!ZoneScreenToClient(zone.Parent,ref origin))return false;
        int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
        if(width<=0||height<=0||width>16384||height>16384||(long)width*height>16000000)return false;
        if(!zone.Dirty&&!ZonePaintStateMatches(zone)){
            if(zone.DC!=IntPtr.Zero){
                if(!SetLayeredWindowAttributes(hwnd,ZoneColorKey,zone.PaintOpacity,3))return false;
                InvalidateRect(hwnd,IntPtr.Zero,false);
            }else zone.Dirty=true;
        }
        if(!SubmitZoneFrame(zone,width,height))return false;
        ZoneRect previous;
        bool positioned=GetWindow(hwnd,3)==after&&ZoneNativeVisible(zone,zone.Parent)&&
            ZoneWindowRect(hwnd,out previous)&&ZoneBoundsEqual(previous,bounds);
        if(!positioned){
            if(!SetWindowPos(hwnd,after,origin.X,origin.Y,width,height,0x0010|0x0040))return false;
            RepaintRedirectedZone(zone);
        }else if(zone.PaintLayer)UpdateWindow(hwnd);
        return ZoneNativeVisible(zone,zone.Parent);
    }
    void RemoveZoneSurface(Window window){
        ZoneSurface old;
        if(!zoneSurfaces.TryGetValue(window,out old))return;
        zoneSurfaces.Remove(window);old.Dispose();
        window.Opacity=1;
        SwitchStyle(window);
    }
    bool SyncZonePanel(string id,Window window,Placement pos,ZoneHost host,ref IntPtr after){
        if(WidgetKind(id)!=CanvasPanelId)return false;
        if(!PanelBelowIcons(pos)||!pos.Visible||!window.IsVisible||window.WindowState==WindowState.Minimized||
            WidgetsSuppressed||host.Parent==IntPtr.Zero){
            RemoveZoneSurface(window);RefreshWidgetPointerSurface(id,window,pos);return false;
        }
        ZoneRect bounds;
        if(!ZoneWindowRect(new WindowInteropHelper(window).Handle,out bounds)){RemoveZoneSurface(window);return false;}
        var visual=(UIElement)window.Content;ZoneSurface surface;
        if(zoneSurfaces.TryGetValue(window,out surface)&&
            (surface.Parent!=host.Parent||!ZoneChildOf(surface.Handle,host.Parent)||
             !Object.ReferenceEquals(surface.Visual,visual))){
            RemoveZoneSurface(window);surface=null;
        }
        if(surface==null){
            surface=CreateZoneSurface(host,visual);
            if(surface==null)return false;
            zoneSurfaces.Add(window,surface);
        }
        var frame=visual as Border;
        if(frame!=null&&(host.Icons!=IntPtr.Zero||HasOutsidePanelCaption(pos))){
            frame.UpdateLayout();
            try{
                var heading=ZonePanelLabel(frame,"CanvasHeading");var caption=ZonePanelLabel(frame,"CanvasCaption");
                var classicPanel=host.Icons==IntPtr.Zero?surface.Handle:IntPtr.Zero;
                bool split=PositionZoneCaption(host,frame,heading,bounds,ref surface.HeadingLayer,classicPanel)&&
                    PositionZoneCaption(host,frame,caption,bounds,ref surface.CaptionLayer,classicPanel);
                if(split){
                    bool separate=surface.HeadingLayer!=null||surface.CaptionLayer!=null;
                    if(surface.SeparateCaptions!=separate){surface.SeparateCaptions=separate;surface.Dirty=true;}
                }else surface.ClearCaptions();
            }catch(InvalidOperationException){surface.ClearCaptions();}
            catch(ArgumentException){surface.ClearCaptions();}
        }else surface.ClearCaptions();
        RequestZoneIconRects(host.Icons,false);
        if(!PositionZoneSurface(surface,after,bounds)||!ApplyZoneIconCutouts(surface,bounds,host.Icons==IntPtr.Zero?NoZoneIconRects:zoneIconRects)){
            RemoveZoneSurface(window);RefreshWidgetPointerSurface(id,window,pos);return false;
        }
        foreach(var labelLayer in new[]{surface.HeadingLayer,surface.CaptionLayer}){
            ZoneRect labelBounds;
            if(labelLayer!=null&&ZoneWindowRect(labelLayer.Handle,out labelBounds))
                ApplyZoneIconCutouts(labelLayer,labelBounds,host.Icons==IntPtr.Zero?NoZoneIconRects:zoneIconRects);
        }
        after=surface.Handle;
        RemoveCanvasOverhang(window);
        if(window.Topmost)window.Topmost=false;
        if(window.Opacity!=0){window.Opacity=0;SwitchStyle(window);RefreshWidgetPointerSurface(id,window,pos);}
        return true;
    }
    static void RunNativeZoneSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        Window original=null;
        try{
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            CheckZoneCaptionGeometry();
            var host=FindZoneHost();
            if(host.Parent==IntPtr.Zero)throw new InvalidOperationException("No compatible Explorer desktop in this session.");
            // Exercise the same native surface used by a panel, without reading or changing the profile.
            var art=new Border {Background=new SolidColorBrush(Color.FromArgb(179,31,119,197))};
            original=new Window {ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,Opacity=0,Width=40,Height=32,Left=24,Top=24,Content=art,Background=Brushes.Transparent};
            original.Show();original.UpdateLayout();
            using(var zone=CreateZoneSurface(host,art)){
                if(zone==null)throw new InvalidOperationException("The native child surface was not layered.");
                ZoneRect bounds;
                if(!ZoneWindowRect(new WindowInteropHelper(original).Handle,out bounds)||!PositionZoneSurface(zone,host.Icons,bounds))
                    throw new InvalidOperationException("Could not place surface on shell desktop.");
                var handle=zone.Handle;
                if(!ZoneChildOf(handle,host.Parent)||GetWindow(handle,3)!=host.Icons||
                    (GetWindowLong(handle,-20)&(ZoneLayered|CanvasMousePassthrough))!=(ZoneLayered|CanvasMousePassthrough))
                    throw new InvalidOperationException("Icon depth or mouse passthrough not preserved.");
                if(!ZoneFrameReady(zone,host,host.Icons,bounds)||zone.Width!=bounds.Right-bounds.Left||zone.Height!=bounds.Bottom-bounds.Top)
                    throw new InvalidOperationException("Native layered window never accepted a frame.");
                int originalWidth=zone.Width,originalHeight=zone.Height;
                ShowWindow(handle,0);
                if(ZoneFrameReady(zone,host,host.Icons,bounds)||!PositionZoneSurface(zone,host.Icons,bounds)||
                    !ZoneFrameReady(zone,host,host.Icons,bounds)||zone.Width!=originalWidth||zone.Height!=originalHeight)
                    throw new InvalidOperationException("A still-valid Explorer child must recover from being hidden.");
                if(zone.PaintLayer){
                    uint paints=zone.PaintCount;
                    if(!SetLayeredWindowAttributes(handle,ZoneColorKey,0,3)||ZoneFrameReady(zone,host,host.Icons,bounds)||
                        !PositionZoneSurface(zone,host.Icons,bounds)||!ZoneFrameReady(zone,host,host.Icons,bounds))
                        throw new InvalidOperationException("A zeroed Explorer surface must recover its saved alpha.");
                    RepaintRedirectedZone(zone);
                    if(zone.PaintCount<=paints)throw new InvalidOperationException("The compositor repaint never used the cached bitmap.");
                    var faint=new byte[]{2,1,1,5,0,0,0,0,1,2,2,5};
                    if(ConvertZonePaintPixels(faint)!=5||faint[4]!=255||faint[6]!=254)
                        throw new InvalidOperationException("Low-alpha panel fills must remain visible and zero alpha must still pass through.");
                }
                if(host.Icons!=IntPtr.Zero){
                    var caption=new TextBlock{Text="Slot",FontSize=12,Foreground=Brushes.White,Opacity=.77};
                    art.Child=caption;art.UpdateLayout();
                    uint captionKey,captionFlags;byte captionAlpha;
                    try{
                        var captionBitmap=RenderZoneCaptionBitmap(caption,40,32);
                        byte[] labels=new byte[40*32*4];captionBitmap.CopyPixels(labels,40*4,0);
                        var glyph=Enumerable.Range(0,40*32).FirstOrDefault(i=>labels[4*i+3]>175&&labels[4*i+2]>175);
                        if(glyph==0||caption.Opacity!=.77)
                            throw new InvalidOperationException("Caption bitmap must contain the bright glyph and leave model opacity intact.");
                        zone.SeparateCaptions=true;
                        byte[] underGlyph=new byte[4];
                        RenderZoneSurfaceBitmap(zone,40,32).CopyPixels(new Int32Rect(glyph%40,glyph/40,1,1),underGlyph,4,0);
                        if(underGlyph[3]!=179||underGlyph[2]<20||underGlyph[2]>24)
                            throw new InvalidOperationException("Glass is separate from the bright caption pixels.");
                        if(!PositionZoneCaption(host,art,caption,bounds,ref zone.HeadingLayer)||zone.HeadingLayer==null||
                            !IsZoneAboveIcons(zone.HeadingLayer.Handle,host.Icons)||
                            (GetWindowLong(zone.HeadingLayer.Handle,-20)&(ZoneLayered|ZoneNoActivate|CanvasMousePassthrough))!=(ZoneLayered|ZoneNoActivate|CanvasMousePassthrough)||
                            (GetWindowLong(zone.HeadingLayer.Handle,-16)&ZoneDisabled)==0||
                            !GetLayeredWindowAttributes(zone.HeadingLayer.Handle,out captionKey,out captionAlpha,out captionFlags)||
                            captionKey!=ZoneColorKey||captionAlpha!=196||captionFlags!=3)
                            throw new InvalidOperationException("Caption must clear icons without intercepting input or sharing the panel alpha.");
                    }finally{zone.ClearCaptions();art.Child=null;art.UpdateLayout();}
                    uint key,flags;byte alpha;
                    if(!zone.PaintLayer||zone.DC==IntPtr.Zero||!GetLayeredWindowAttributes(handle,out key,out alpha,out flags)||
                        key!=ZoneColorKey||alpha!=179||flags!=3)
                        throw new InvalidOperationException("Raised desktop must use a painted, keyed translucent child.");
                    var sample=new byte[]{0,0,0,0,138,84,22,179,255,0,254,255};
                    if(ConvertZonePaintPixels(sample)!=255||sample[0]!=255||sample[2]!=254||sample[6]<31||sample[6]>32||sample[10]==254)
                        throw new InvalidOperationException("Color key, unpremultiplication or collision handling failed.");
                }
                // Check the exact WPF bitmap used by the native transfer while the source window is invisible.
                byte[] pixel=new byte[4];
                RenderZoneFrame(art,40,32).CopyPixels(new Int32Rect(16,12,1,1),pixel,4,0);
                if(pixel[3]<170||pixel[3]>190||pixel[0]<130||pixel[0]>144)
                    throw new InvalidOperationException("Panel lost its visible color or transparency.");
                art.Background=new SolidColorBrush(Color.FromArgb(141,199,62,11));zone.Dirty=true;
                if(!PositionZoneSurface(zone,host.Icons,bounds)||zone.Dirty)
                    throw new InvalidOperationException("Native layered window did not accept a replacement frame.");
                RenderZoneFrame(art,40,32).CopyPixels(new Int32Rect(16,12,1,1),pixel,4,0);
                if(pixel[3]!=141||pixel[2]<106||pixel[2]>113)
                    throw new InvalidOperationException("Panel colors stopped updating after the first native submission.");
                int shellLeft=bounds.Left;
                bounds.Left+=11;bounds.Right+=11;
                ZoneRect moved;
                if(!PositionZoneSurface(zone,host.Icons,bounds)||!ZoneWindowRect(handle,out moved)||moved.Left!=shellLeft+11)
                    throw new InvalidOperationException("Panel position did not follow its source.");
            }
            var ordinary=new Window{ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,Opacity=0,Width=40,Height=32,Left=24,Top=24,Background=Brushes.Transparent};
            try{
                ordinary.Show();
                var appHwnd=new WindowInteropHelper(ordinary).Handle;
                var widgetHwnd=new WindowInteropHelper(original).Handle;
                // Recreate old behavior (topmost on Explorer focus), then apply the real depth policy.
                original.Topmost=true;
                var desktopFocus=WidgetDesktopMode(true,false,true,false);
                original.Topmost=WidgetTopmost(false,original.IsVisible,false);
                if(!desktopFocus||original.Topmost||!PlaceWidgetBelow(widgetHwnd,appHwnd)||
                    GetWindow(widgetHwnd,3)!=appHwnd||(GetWindowLong(widgetHwnd,-20)&WidgetExTopmost)!=0)
                    throw new InvalidOperationException("Clicking Explorer must leave an unpinned widget behind a normal app.");
                ZoneSurface overflow=null;
                var overflowLabel=new TextBlock{Text="Slot",FontSize=12,Foreground=Brushes.White,Opacity=.8,
                    RenderTransform=new TranslateTransform(0,-24)};
                art.Child=overflowLabel;art.UpdateLayout();
                try{
                    ZoneRect fixture;ZoneRect windowBounds;
                    if(!ZoneWindowRect(widgetHwnd,out fixture))throw new InvalidOperationException("Missing workshop fixture bounds.");
                    fixture.Left-=20000;fixture.Right-=20000; // offscreen to keep the live desktop unchanged
                    if(!PositionFloatingCanvasCaption(widgetHwnd,art,overflowLabel,fixture,ref overflow)||overflow==null||
                        !ZoneWindowRect(overflow.Handle,out windowBounds)||windowBounds.Top>=fixture.Top||
                        (GetWindowLong(overflow.Handle,-20)&(ZoneLayered|ZoneNoActivate|CanvasMousePassthrough|WidgetExTopmost))!=
                            (ZoneLayered|ZoneNoActivate|CanvasMousePassthrough)||GetWindow(overflow.Handle,4)!=widgetHwnd||
                        !IsAboveDesktopSurface(appHwnd,overflow.Handle))
                        throw new InvalidOperationException("Outside caption must follow its owner without overtaking foreground apps.");
                }finally{DisposeCaptionLayer(ref overflow);art.Child=null;}
                // Surrogate for Explorer moving its desktop surface ahead of an ordinary widget.
                // No key injection, foreground activation, or changes to the real desktop are needed.
                var previousForeground=GetForegroundWindow();
                ShowWindow(widgetHwnd,7); // SW_SHOWMINNOACTIVE
                if(!IsIconic(widgetHwnd))throw new InvalidOperationException("Win+D fixture did not minimize.");
                RestoreDesktopWidget(widgetHwnd);
                if(IsIconic(widgetHwnd)||!IsWindowVisible(widgetHwnd)||GetForegroundWindow()!=previousForeground)
                    throw new InvalidOperationException("Desktop restore must show the widget without taking focus.");
                ShowWindow(widgetHwnd,0); // shell-side hide, independent of WPF Visibility
                if(IsWindowVisible(widgetHwnd))throw new InvalidOperationException("Win+D fixture did not hide.");
                RestoreDesktopWidget(widgetHwnd);
                if(IsIconic(widgetHwnd)||!IsWindowVisible(widgetHwnd)||GetForegroundWindow()!=previousForeground)
                    throw new InvalidOperationException("A shell-hidden widget must recover without taking focus.");
                if(!PlaceWidgetBelow(widgetHwnd,appHwnd))throw new InvalidOperationException("Could not stage the raised desktop fixture.");
                original.Topmost=WidgetTopmost(false,true,false,DesktopOnlyWidgetLift(true,IntPtr.Zero));
                if(!IsAboveDesktopSurface(widgetHwnd,appHwnd)||(GetWindowLong(widgetHwnd,-20)&WidgetExTopmost)==0||GetForegroundWindow()!=previousForeground)
                    throw new InvalidOperationException("Show Desktop must temporarily lift the widget past the shell without taking focus.");
                original.Topmost=WidgetTopmost(false,true,false,DesktopOnlyWidgetLift(true,appHwnd));
                if(!PlaceWidgetBelow(widgetHwnd,appHwnd)||GetWindow(widgetHwnd,3)!=appHwnd||(GetWindowLong(widgetHwnd,-20)&WidgetExTopmost)!=0)
                    throw new InvalidOperationException("A returning app must cover an unpinned widget again.");
            }finally{ordinary.Close();}
            System.IO.File.WriteAllText(path,"PASS actual Explorer icon layer, native redirected paint, color key, independent above-icon caption alpha and mouse passthrough (raised desktop), frame submissions, child hide and alpha recovery, cached repaints, faint and clear pixels, movement and Win+D native minimize, no-activate restore, and widget/app depth, including captions outside the panel");
        }catch(Exception e){
            System.IO.File.WriteAllText(path,"FAIL "+e);
            Environment.ExitCode=1;
        }finally{if(original!=null)original.Close();}
    }
    void WatchZoneWindow(string id,Window window){
        if(WidgetKind(id)!=CanvasPanelId||IsDesignSelfTest)return;
        window.LocationChanged+=(s,e)=>QueueDesktopSync();
        window.SizeChanged+=(s,e)=>QueueDesktopSync();
        window.IsVisibleChanged+=(s,e)=>{if(!window.IsVisible){RemoveZoneSurface(window);RemoveCanvasOverhang(window);}};
        window.Closed+=(s,e)=>{RemoveZoneSurface(window);RemoveCanvasOverhang(window);};
    }

    [DllImport("user32")] static extern IntPtr WindowFromPoint(ZonePoint p);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("user32",EntryPoint="GetDC")] static extern IntPtr CompositionDC(IntPtr hwnd);
    [DllImport("user32",EntryPoint="ReleaseDC")] static extern int ReleaseCompositionDC(IntPtr hwnd,IntPtr dc);
    static bool IsClearDesktopTestPoint(ZonePoint at){
        var hwnd=WindowFromPoint(at);
        var root=hwnd==IntPtr.Zero?IntPtr.Zero:GetAncestor(hwnd,2);
        return IsDesktop(root);
    }
    static void ZoneCompositorWait(){
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(220)};
        timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);DwmFlush();
    }
    static System.Drawing.Color CompositedPixel(ZonePoint at){
        using(var b=new System.Drawing.Bitmap(1,1,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
            using(var g=System.Drawing.Graphics.FromImage(b)){
                var screen=CompositionDC(IntPtr.Zero);
                if(screen==IntPtr.Zero)throw new InvalidOperationException("No screen DC");
                var target=g.GetHdc();
                try{if(!BitBlt(target,0,0,1,1,screen,at.X,at.Y,0x40cc0020))throw new InvalidOperationException("No composited test pixel");}
                finally{g.ReleaseHdc(target);ReleaseCompositionDC(IntPtr.Zero,screen);}
            }
            return b.GetPixel(0,0);
        }
    }
    static ZonePoint ChooseZoneTestPoint(){
        foreach(var display in System.Windows.Forms.Screen.AllScreens){
            var work=display.WorkingArea;
            for(int y=work.Top+75;y<work.Bottom-40;y+=47)for(int x=work.Right-55;x>work.Left+40;x-=53){
                var center=new ZonePoint{X=x,Y=y};
                if(IsClearDesktopTestPoint(new ZonePoint{X=x-17,Y=y-11})&&
                    IsClearDesktopTestPoint(center)&&IsClearDesktopTestPoint(new ZonePoint{X=x+17,Y=y+11}))
                    return center;
            }
        }
        throw new InvalidOperationException("No uncovered part of the Windows desktop; keep a corner visible during this test.");
    }
    static bool ZoneNearPixel(System.Drawing.Color measured,Color expected,int tolerance){
        return Math.Abs(measured.R-expected.R)<=tolerance&&Math.Abs(measured.G-expected.G)<=tolerance&&
            Math.Abs(measured.B-expected.B)<=tolerance;
    }
    static Color ZoneBlendColor(Color fg,System.Drawing.Color bg,double a){
        return Color.FromRgb((byte)Math.Round(fg.R*a+bg.R*(1-a)),(byte)Math.Round(fg.G*a+bg.G*(1-a)),(byte)Math.Round(fg.B*a+bg.B*(1-a)));
    }
    // A native handle can pass every z-order/paint check and still be absent from
    // the composed desktop. Sample only synthetic fixture pixels, never screenshots.
    static void RunZoneCompositorSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        var report=new List<string>();
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var host=FindZoneHost();
            if(host.Parent==IntPtr.Zero)throw new InvalidOperationException("No compatible shell host");
            if(host.Icons!=IntPtr.Zero&&(DesktopWindowClass(host.Parent)!="SHELLDLL_DefView"||DesktopWindowClass(host.Icons)!="SysListView32"))
                throw new InvalidOperationException("The panel must be inside Explorer's raised icon view, not behind its full-screen surface.");
            var point=ChooseZoneTestPoint();
            var bounds=new ZoneRect{Left=point.X-20,Top=point.Y-14,Right=point.X+20,Bottom=point.Y+14};
            var baseline=CompositedPixel(point);
            var art=new Border{Width=40,Height=28};
            art.Measure(new Size(40,28));art.Arrange(new Rect(0,0,40,28));
            var green=Color.FromRgb(19,237,97);
            var red=Color.FromRgb(241,35,132);
            using(var zone=CreateZoneSurface(host,art)){
                if(zone==null)throw new InvalidOperationException("No native panel");
                Action<Brush,Color,int,string> check=(brush,tone,tolerance,phase)=>{
                    art.Background=brush;zone.MarkDirty();
                    if(!PositionZoneSurface(zone,host.Icons,bounds)||!ZoneFrameReady(zone,host,host.Icons,bounds))
                        throw new InvalidOperationException("Native placement failed: "+phase);
                    RepaintRedirectedZone(zone);ZoneCompositorWait();
                    if(!IsClearDesktopTestPoint(point)||WindowFromPoint(point)==zone.Handle)
                        throw new InvalidOperationException("Desktop was covered or the panel intercepted clicks.");
                    var sample=CompositedPixel(point);
                    if(!ZoneNearPixel(sample,tone,tolerance))throw new InvalidOperationException("Composited pixel incorrect: "+phase+" "+sample.ToArgb().ToString("X"));
                    report.Add("PASS "+phase);
                };
                check(new SolidColorBrush(green),green,6,"solid background visible below icons");
                check(new SolidColorBrush(red),red,6,"live background color change");
                ShowWindow(zone.Handle,0);ZoneCompositorWait();
                check(new SolidColorBrush(green),green,6,"background reappears after hide and show");
                var glass=new Placement{Material="Стекло",MaterialOpacity=.55};
                check(DesktopPanelGlassFill(new SolidColorBrush(red),glass,true),ZoneBlendColor(red,baseline,.55),12,"clean glass alpha on actual desktop");
                check(Brushes.Transparent,Color.FromRgb(baseline.R,baseline.G,baseline.B),9,"fully clear mode is still clear");
                check(new SolidColorBrush(green),green,6,"switch from clear back to solid");
                if(host.Icons!=IntPtr.Zero){
                    var label=new TextBlock{Text="Slot",Foreground=Brushes.White,FontSize=18,FontWeight=FontWeights.Bold};
                    art.Child=label;art.Measure(new Size(40,28));art.Arrange(new Rect(0,0,40,28));
                    var labelRaster=RenderZoneCaptionBitmap(label,40,28);
                    var data=new byte[40*28*4];labelRaster.CopyPixels(data,40*4,0);
                    var pixel=Enumerable.Range(0,40*28).First(i=>data[i*4+3]>245);
                    if(!PositionZoneCaption(host,art,label,bounds,ref zone.HeadingLayer)||zone.HeadingLayer==null||
                        !IsZoneAboveIcons(zone.HeadingLayer.Handle,host.Icons))
                        throw new InvalidOperationException("Label did not attach above icons");
                    ZoneCompositorWait();
                    var whiteAt=new ZonePoint{X=bounds.Left+pixel%40,Y=bounds.Top+pixel/40};
                    if(!ZoneNearPixel(CompositedPixel(whiteAt),Colors.White,20))throw new InvalidOperationException("Caption not present in the composed desktop");
                    report.Add("PASS caption visible above icon list while the background stays below it");
                }
            }
        }catch(Exception e){report.Add("FAIL: "+e.Message);Environment.ExitCode=1;}
        finally{System.IO.File.WriteAllLines(path,report);}
    }



    static void RunZoneIconMaskSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        var report=new List<string>();
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var host=FindZoneHost();
            if(host.Icons==IntPtr.Zero)throw new InvalidOperationException("No raised shell icon list to validate.");
            var icons=ReadZoneIconRects(host.Icons);
            var masks=ReadZoneIconMasks(host.Icons);
            if(icons==null||icons.Length==0)throw new InvalidOperationException("Explorer returned no icon geometry.");
            Rect icon=Rect.Empty;ZonePoint border=new ZonePoint(),formerHole=new ZonePoint();
            foreach(var r in icons){
                if(masks.Count(m=>m.IntersectsWith(r))<4)continue; // Require real alpha scanlines, not just a small fallback box.
                int cx=(int)(r.Left+r.Width/2),cy=(int)(r.Top+Math.Min(26,r.Height/3));
                var outer=new ZonePoint{X=(int)Math.Floor(r.Left)-5,Y=cy};
                if(icons.Any(other=>other.Contains(outer.X,outer.Y))||!IsClearDesktopTestPoint(outer)||
                    !IsClearDesktopTestPoint(new ZonePoint{X=cx,Y=cy}))continue;
                var hole=new ZonePoint{X=(int)r.Left+4,Y=(int)r.Top+6};
                if(masks.Any(m=>m.Contains(hole.X,hole.Y))||!IsClearDesktopTestPoint(hole))continue;
                icon=r;border=outer;formerHole=hole;break;
            }
            if(icon.IsEmpty)throw new InvalidOperationException("Leave a desktop icon with a cached silhouette visible for this check.");
            int left=(int)Math.Floor(icon.Left)-10,top=(int)Math.Floor(icon.Top)-7,right=(int)Math.Ceiling(icon.Right)+8,bottom=(int)Math.Ceiling(icon.Bottom)+7;
            var bounds=new ZoneRect{Left=left,Top=top,Right=right,Bottom=bottom};
            var protectedPoints=new List<ZonePoint>();
            for(int y=(int)icon.Top+8;y<icon.Bottom-5;y+=7)for(int x=(int)icon.Left+8;x<icon.Right-5;x+=9){
                var p=new ZonePoint{X=x,Y=y};
                if(masks.Any(m=>m.Contains(p.X+.5,p.Y+.5))&&IsClearDesktopTestPoint(p))protectedPoints.Add(p);
            }
            if(protectedPoints.Count<16)throw new InvalidOperationException("The selected icon was partially covered by another app.");
            var before=protectedPoints.Select(CompositedPixel).ToArray();
            var cornerBefore=CompositedPixel(formerHole);var borderBefore=CompositedPixel(border);
            var labelGap=new ZonePoint();bool haveLabelGap=false;
            for(int y=Math.Max((int)icon.Top+26,(int)icon.Bottom-30);y<(int)icon.Bottom-4&&!haveLabelGap;y++)
                for(int x=(int)(icon.Left+icon.Width*.24);x<(int)(icon.Right-icon.Width*.24);x++){
                    if(masks.Any(m=>m.Contains(x+.5,y+.5)))continue;
                    var pt=new ZonePoint{X=x,Y=y};
                    if(!IsClearDesktopTestPoint(pt))continue;
                    labelGap=pt;haveLabelGap=true;break;
                }
            if(!haveLabelGap)throw new InvalidOperationException("No clear pixel within the former label rectangle");
            var labelGapBefore=CompositedPixel(labelGap);
            var color=Color.FromRgb(19,237,97);
            var art=new Border {Width=right-left,Height=bottom-top,Background=new SolidColorBrush(color)};
            art.Measure(new Size(art.Width,art.Height));art.Arrange(new Rect(0,0,art.Width,art.Height));
            using(var zone=CreateZoneSurface(host,art)){
                if(zone==null||!PositionZoneSurface(zone,host.Icons,bounds)||!ApplyZoneIconCutouts(zone,bounds,masks))
                    throw new InvalidOperationException("The icon-preserving panel could not be positioned.");
                ZoneCompositorWait();
                var after=protectedPoints.Select(CompositedPixel).ToArray();
                var matched=after.Where((px,i)=>ZoneNearPixel(px,Color.FromRgb(before[i].R,before[i].G,before[i].B),2)).Count();
                if(matched<after.Length*0.98||CompositedPixel(border).G<=borderBefore.G+20)
                    throw new InvalidOperationException("Real icon protection failed: "+matched+"/"+after.Length+
                        ", outside color="+CompositedPixel(border).ToArgb().ToString("X"));
                if(CompositedPixel(formerHole).G<=cornerBefore.G+20)throw new InvalidOperationException("The old cutout corner still hides the panel.");
                report.Add("PASS old icon cell corner now shows the panel uninterrupted; "+icon+" / "+masks.Count(m=>m.IntersectsWith(icon))+" mask bands");
                if(CompositedPixel(labelGap).G<=labelGapBefore.G+20)
                    throw new InvalidOperationException("Background is still missing inside the former label rectangle.");
                report.Add("PASS former label rectangle now shows the panel between the glyph masks");
                report.Add("PASS real icon and label remain untinted: "+matched+"/"+after.Length+" screen sample pixels; panel stays visible around them");
                if(protectedPoints.Any(point=>WindowFromPoint(point)==zone.Handle))throw new InvalidOperationException("The panel intercepted an icon.");
                if(!ApplyZoneIconCutouts(zone,bounds,NoZoneIconRects))throw new InvalidOperationException("Cannot clear former icon footprint.");
                ZoneCompositorWait();
                var now=protectedPoints.Select(CompositedPixel).ToArray();
                if(now.Where((px,i)=>px.ToArgb()!=before[i].ToArgb()).Count()<now.Length/3)
                    throw new InvalidOperationException("Negative control failed: the old unprotected panel should tint the icon.");
                report.Add("PASS negative control shows the old overlay darkens the real icon");
                if(!ApplyZoneIconCutouts(zone,bounds,masks))throw new InvalidOperationException("Cannot refresh icon footprint.");
                ZoneCompositorWait();
                now=protectedPoints.Select(CompositedPixel).ToArray();
                if(now.Where((px,i)=>ZoneNearPixel(px,Color.FromRgb(before[i].R,before[i].G,before[i].B),2)).Count()<now.Length*0.98)
                    throw new InvalidOperationException("Protection did not follow changing icon geometry.");
                report.Add("PASS exclusions refresh when icons move without intercepting clicks");
            }
        }catch(Exception e){report.Add("FAIL: "+e.Message);Environment.ExitCode=1;}
        finally{System.IO.File.WriteAllLines(path,report);}
    }

}

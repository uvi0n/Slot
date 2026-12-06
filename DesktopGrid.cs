using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

public partial class Desk {
    readonly Dictionary<string,Size> layoutSizeDraft=new Dictionary<string,Size>();
    readonly List<string> layoutSelection=new List<string>();
    bool layoutExpanded,layoutShowGrid,layoutSnapGrid=true,layoutSnapEdges=true;
    double layoutMapZoom=1;
    const double DesktopEdgeTolerancePixels=7;
    int layoutGridStep=16,layoutSidebarSection;
    readonly HashSet<string> layoutPresetHomes=new HashSet<string>(StringComparer.Ordinal);

    bool DesktopWidgetCanArrange(string id){
        Placement pos;
        return id!=null&&tiles.ContainsKey(id)&&p.Layout.TryGetValue(id,out pos)&&DesktopMapVisible(id)&&!pos.Locked;
    }
    void SetDesktopSelection(string id,bool selected){
        if(!selected){layoutSelection.Remove(id);return;}
        if(DesktopWidgetCanArrange(id)&&!layoutSelection.Contains(id))layoutSelection.Add(id);
    }
    void ClearDesktopDraft(){
        layoutDraft.Clear();layoutPresetHomes.Clear();layoutSizeDraft.Clear();layoutAddedDraft.Clear();layoutWallpaperDraft=null;DiscardPersonalMapSnapshot();
    }
    int DesktopDraftCount(){return layoutDraft.Keys.Union(layoutSizeDraft.Keys).Union(layoutAddedDraft).Count()+(layoutWallpaperDraft!=null?1:0);}
    void ForgetDesktopWidgetDraft(string id){
        layoutDraft.Remove(id);layoutPresetHomes.Remove(id);layoutSizeDraft.Remove(id);layoutSelection.Remove(id);layoutAddedDraft.Remove(id);
    }
    bool DesktopAnyPending(string id){return layoutDraft.ContainsKey(id)||layoutSizeDraft.ContainsKey(id)||layoutAddedDraft.Contains(id);}
    static bool ValidDesktopDimension(double d){return !Double.IsNaN(d)&&!Double.IsInfinity(d)&&d>0;}
    bool SetDesktopSizeDraft(string id,Size requested){
        if(!DesktopWidgetCanArrange(id)||!ValidDesktopDimension(requested.Width)||!ValidDesktopDimension(requested.Height))return false;
        var tile=tiles[id];
        var size=new Size(Math.Max(tile.MinWidth,Math.Min(tile.MaxWidth,requested.Width)),Math.Max(tile.MinHeight,Math.Min(tile.MaxHeight,requested.Height)));
        var actual=LayoutLiveTileSize(id);
        if(Math.Abs(actual.Width-size.Width)<.0001&&Math.Abs(actual.Height-size.Height)<.0001)return layoutSizeDraft.Remove(id);
        layoutSizeDraft[id]=size;return true;
    }
    static double DesktopSnap(double value,double origin,int step){
        return origin+Math.Round((value-origin)/Math.Max(1,step),MidpointRounding.AwayFromZero)*Math.Max(1,step);
    }
    static Point GridSnappedPoint(Point desired,Rect area,int step){
        return new Point(DesktopSnap(desired.X,area.Left,step),DesktopSnap(desired.Y,area.Top,step));
    }
    static double DesktopPositionInRange(double desired,double min,double max,double origin,int step,bool snap){
        double choice=Bound(desired,min,max);
        if(!snap||max<=min)return choice;
        var first=origin+Math.Ceiling((min-origin)/step)*step;
        var last=origin+Math.Floor((max-origin)/step)*step;
        return first>last?choice:Bound(DesktopSnap(choice,origin,step),first,last);
    }
    Point DesktopWidgetMapPoint(string id,Rect area,Point desired,bool snap){
        var size=LayoutTileSize(id);
        if(!snap)return LimitTilePosition(area,size,desired);
        double xGrip=Math.Min(36,Math.Min(size.Width,area.Width)),yGrip=Math.Min(36,Math.Min(size.Height,area.Height));
        double x=DesktopPositionInRange(desired.X,area.Left+xGrip-size.Width,area.Right-xGrip,area.Left,layoutGridStep,true);
        double y=DesktopPositionInRange(desired.Y,area.Top+yGrip-size.Height,area.Bottom-yGrip,area.Top,layoutGridStep,true);
        return new Point(x,y);
    }
    struct DesktopEdgeMatch {
        public readonly double Offset;
        public readonly double? Guide;
        public DesktopEdgeMatch(double offset,double? guide){Offset=offset;Guide=guide;}
    }
    static DesktopEdgeMatch NearestDesktopEdge(IEnumerable<Rect> group,IEnumerable<Rect> references,double offset,double crossOffset,
        double minimum,double maximum,double tolerance,double crossTolerance,bool horizontal){
        double best=tolerance+.00001,choice=offset;
        double? guide=null;
        foreach(var moving in group)foreach(var fixedBox in references){
            double movingCrossStart=(horizontal?moving.Top:moving.Left)+crossOffset,movingCrossEnd=(horizontal?moving.Bottom:moving.Right)+crossOffset;
            double fixedCrossStart=horizontal?fixedBox.Top:fixedBox.Left,fixedCrossEnd=horizontal?fixedBox.Bottom:fixedBox.Right;
            if(movingCrossStart>fixedCrossEnd+crossTolerance||movingCrossEnd<fixedCrossStart-crossTolerance)continue;
            double a=horizontal?moving.Left:moving.Top,b=horizontal?moving.Right:moving.Bottom;
            double c=horizontal?fixedBox.Left:fixedBox.Top,d=horizontal?fixedBox.Right:fixedBox.Bottom;
            foreach(double source in new[]{a,b})foreach(double target in new[]{c,d}){
                double snapped=target-source,distance=Math.Abs(snapped-offset);
                if(snapped<minimum-.00001||snapped>maximum+.00001||distance>=best)continue;
                best=distance;choice=snapped;guide=target;
            }
        }
        return new DesktopEdgeMatch(choice,guide);
    }
    static double DesktopDragOffset(DesktopEdgeMatch edge,double originPosition,double min,double max,double virtualOrigin,int step,bool snapGrid){
        if(edge.Guide.HasValue)return edge.Offset;
        return DesktopPositionInRange(originPosition+edge.Offset,originPosition+min,originPosition+max,virtualOrigin,step,snapGrid)-originPosition;
    }
    struct DesktopDisplay {
        public readonly Rect Bounds,Work;
        public DesktopDisplay(Rect bounds,Rect work){Bounds=bounds;Work=work;}
    }
    static DesktopDisplay[] GetDesktopDisplays(Rect area){
        try{
            var screens=System.Windows.Forms.Screen.AllScreens.Select(s=>new{Bounds=s.Bounds,Work=s.WorkingArea}).ToArray();
            if(screens.Length>0){
                int left=screens.Min(x=>x.Bounds.Left),top=screens.Min(x=>x.Bounds.Top);
                int right=screens.Max(x=>x.Bounds.Right),bottom=screens.Max(x=>x.Bounds.Bottom);
                if(right>left&&bottom>top){
                    double x=area.Width/(right-left),y=area.Height/(bottom-top);
                    Func<System.Drawing.Rectangle,Rect> convert=r=>new Rect(area.Left+(r.Left-left)*x,area.Top+(r.Top-top)*y,r.Width*x,r.Height*y);
                    return screens.Select(screen=>{
                        var bounds=convert(screen.Bounds);var work=Rect.Intersect(bounds,convert(screen.Work));
                        return new DesktopDisplay(bounds,work.IsEmpty||work.Width<1||work.Height<1?bounds:work);
                    }).ToArray();
                }
            }
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return new[]{new DesktopDisplay(area,area)};
    }
    static Rect[] DesktopMonitorRects(Rect area){return GetDesktopDisplays(area).Select(d=>d.Bounds).ToArray();}
    static bool FiniteDesktopPoint(Point at){return !Double.IsNaN(at.X)&&!Double.IsInfinity(at.X)&&!Double.IsNaN(at.Y)&&!Double.IsInfinity(at.Y);}
    static bool DesktopHomeVisible(Point home,Size size,DesktopDisplay[] displays){
        if(!FiniteDesktopPoint(home))return false;
        var box=new Rect(home,size);
        return displays.Any(d=>{
            var seen=Rect.Intersect(box,d.Bounds);
            return !seen.IsEmpty&&seen.Width+.01>=Math.Min(36,Math.Min(size.Width,d.Bounds.Width))
                &&seen.Height+.01>=Math.Min(36,Math.Min(size.Height,d.Bounds.Height));
        });
    }
    static double DesktopDistance(Point a,Point b){double x=a.X-b.X,y=a.Y-b.Y;return x*x+y*y;}
    static Point ProjectIntoWork(Point point,Size size,Rect area){
        return new Point(Bound(point.X,area.Left,Math.Max(area.Left,area.Right-size.Width)),
            Bound(point.Y,area.Top,Math.Max(area.Top,area.Bottom-size.Height)));
    }
    static Point TemporaryDesktopWidgetPosition(Point home,Size size,DesktopDisplay[] displays,IEnumerable<Rect> occupied){
        if(DesktopHomeVisible(home,size,displays))return home;
        if(!FiniteDesktopPoint(home))home=displays[0].Work.TopLeft;
        var center=home+new Vector(size.Width*.5,size.Height*.5);
        var work=displays.OrderBy(d=>DesktopDistance(center,ProjectIntoWork(center,new Size(0,0),d.Bounds))).First().Work;
        var initial=ProjectIntoWork(home,size,work);
        var occupiedHere=occupied.Where(x=>x.IntersectsWith(work)).ToArray();
        // Keep surviving widgets in place. Find a nearby free slot if several cards land on the same display edge.
        var xs=new List<double>{initial.X,work.Left,work.Right-size.Width};
        var ys=new List<double>{initial.Y,work.Top,work.Bottom-size.Height};
        foreach(var box in occupiedHere){
            xs.Add(box.Left-size.Width-10);xs.Add(box.Right+10);
            ys.Add(box.Top-size.Height-10);ys.Add(box.Bottom+10);
        }
        var best=initial;double overlap=Double.PositiveInfinity,distance=Double.PositiveInfinity;
        foreach(double x in xs.Distinct())foreach(double y in ys.Distinct()){
            var at=ProjectIntoWork(new Point(x,y),size,work);
            var proposed=new Rect(at,size);
            double covered=0;
            foreach(var box in occupiedHere){
                var cross=Rect.Intersect(proposed,box);if(!cross.IsEmpty)covered+=cross.Width*cross.Height;
                if(covered>overlap)break;
            }
            double distanceHere=DesktopDistance(at,initial);
            if(covered<overlap||(covered==overlap&&distanceHere<distance)){
                best=at;overlap=covered;distance=distanceHere;
            }
        }
        return best;
    }
    Point LiveDisplayWidgetPosition(Size size,Point home){
        return TemporaryDesktopWidgetPosition(home,size,GetDesktopDisplays(RealLayoutBounds()),new Rect[0]);
    }
    DispatcherTimer displayLayoutTimer;
    void StartDisplayLayoutWatch(){
        if(IsDesignSelfTest||displayLayoutTimer!=null)return;
        displayLayoutTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(300)};
        displayLayoutTimer.Tick+=(s,e)=>{if(Mouse.Captured!=null)return;displayLayoutTimer.Stop();RefreshDisplayWidgetPositions(true);};
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=QueueDisplayLayoutRefresh;
        Closed+=(s,e)=>StopDisplayLayoutWatch();
        RefreshDisplayWidgetPositions(false);
    }
    void StopDisplayLayoutWatch(){
        if(displayLayoutTimer==null)return;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=QueueDisplayLayoutRefresh;
        displayLayoutTimer.Stop();displayLayoutTimer=null;
    }
    void ScheduleDisplayLayoutRefresh(){
        if(quitting||displayLayoutTimer==null)return;
        displayLayoutTimer.Stop();displayLayoutTimer.Start();
    }
    void QueueDisplayLayoutRefresh(object sender,EventArgs args){
        if(Dispatcher.HasShutdownStarted)return;
        Dispatcher.BeginInvoke(new Action(ScheduleDisplayLayoutRefresh),DispatcherPriority.Background);
    }
    void RefreshDisplayWidgetPositions(bool refreshMap){
        var displays=GetDesktopDisplays(RealLayoutBounds());
        var tracked=tiles.Where(x=>p.Layout.ContainsKey(x.Key)).Select(x=>new{
            Tile=x.Value,Home=new Point(p.Layout[x.Key].X,p.Layout[x.Key].Y),
            Size=LayoutLiveTileSize(x.Key),Visible=p.Layout[x.Key].Visible
        }).ToArray();
        var occupied=tracked.Where(x=>x.Visible&&DesktopHomeVisible(x.Home,x.Size,displays)).Select(x=>new Rect(x.Home,x.Size)).ToList();
        foreach(var item in tracked.OrderByDescending(x=>x.Visible).ThenBy(x=>x.Home.Y).ThenBy(x=>x.Home.X)){
            bool atHome=DesktopHomeVisible(item.Home,item.Size,displays);
            var next=atHome?item.Home:TemporaryDesktopWidgetPosition(item.Home,item.Size,displays,occupied);
            if(Math.Abs(item.Tile.Left-next.X)>.01||Double.IsNaN(item.Tile.Left))item.Tile.Left=next.X;
            if(Math.Abs(item.Tile.Top-next.Y)>.01||Double.IsNaN(item.Tile.Top))item.Tile.Top=next.Y;
            if(item.Visible&&!atHome)occupied.Add(new Rect(next,item.Size));
        }
        // Rebuild the map's captured coordinate area after the monitor topology changes; keep drafts.
        if(refreshMap&&refreshPlacementPage!=null&&studioSection=="Мои виджеты"&&editor==null)ShowStudioPlacements();
        QueueDesktopSync();
    }
    Point? MoveDesktopSelection(string anchor,Dictionary<string,Point> original,Rect area,Vector offset,
        Rect[] monitors,double horizontalPixelsPerUnit,double verticalPixelsPerUnit){
        if(!original.ContainsKey(anchor))return null;
        var ids=original.Keys.Where(DesktopWidgetCanArrange).ToArray();
        if(ids.Length==0)return null;
        var at=original[anchor];
        var minX=ids.Max(id=>{var size=LayoutTileSize(id);return area.Left+Math.Min(36,Math.Min(size.Width,area.Width))-size.Width-original[id].X;});
        var maxX=ids.Min(id=>{var size=LayoutTileSize(id);return area.Right-Math.Min(36,Math.Min(size.Width,area.Width))-original[id].X;});
        var minY=ids.Max(id=>{var size=LayoutTileSize(id);return area.Top+Math.Min(36,Math.Min(size.Height,area.Height))-size.Height-original[id].Y;});
        var maxY=ids.Min(id=>{var size=LayoutTileSize(id);return area.Bottom-Math.Min(36,Math.Min(size.Height,area.Height))-original[id].Y;});
        if(maxX<minX||maxY<minY)return null;
        var matchX=new DesktopEdgeMatch(offset.X,null);var matchY=new DesktopEdgeMatch(offset.Y,null);
        if(layoutSnapEdges){
            var group=ids.Select(id=>new Rect(original[id],LayoutTileSize(id))).ToArray();
            var candidates=tiles.Keys.Where(id=>DesktopMapVisible(id)&&!original.ContainsKey(id)).Select(id=>new Rect(LayoutTilePoint(id),LayoutTileSize(id)))
                .Concat(monitors??new[]{area}).ToArray();
            double tx=DesktopEdgeTolerancePixels/Math.Max(.02,horizontalPixelsPerUnit),ty=DesktopEdgeTolerancePixels/Math.Max(.02,verticalPixelsPerUnit);
            matchX=NearestDesktopEdge(group,candidates,offset.X,offset.Y,minX,maxX,tx,ty,true);
            matchY=NearestDesktopEdge(group,candidates,offset.Y,matchX.Offset,minY,maxY,ty,tx,false);
        }
        double dx=DesktopDragOffset(matchX,at.X,minX,maxX,area.Left,layoutGridStep,layoutSnapGrid);
        double dy=DesktopDragOffset(matchY,at.Y,minY,maxY,area.Top,layoutGridStep,layoutSnapGrid);
        foreach(string id in ids)SetLayoutDraft(id,new Point(original[id].X+dx,original[id].Y+dy));
        return matchX.Guide.HasValue||matchY.Guide.HasValue?new Point(matchX.Guide??Double.NaN,matchY.Guide??Double.NaN):(Point?)null;
    }
    static Point DesktopZoomAnchor(Point pointer,Size oldView,Size oldMap,Point scroll,Size newView,Size newMap){
        double oldPadX=Math.Max(0,(oldView.Width-oldMap.Width)*.5),oldPadY=Math.Max(0,(oldView.Height-oldMap.Height)*.5);
        double newPadX=Math.Max(0,(newView.Width-newMap.Width)*.5),newPadY=Math.Max(0,(newView.Height-newMap.Height)*.5);
        double x=(pointer.X+scroll.X-oldPadX)/Math.Max(1,oldMap.Width),y=(pointer.Y+scroll.Y-oldPadY)/Math.Max(1,oldMap.Height);
        return new Point(Bound(newPadX+x*newMap.Width-pointer.X,0,Math.Max(0,newMap.Width-newView.Width)),
            Bound(newPadY+y*newMap.Height-pointer.Y,0,Math.Max(0,newMap.Height-newView.Height)));
    }
    enum DesktopPanGesture { None, Background, Explicit }
    static bool IsDesktopPanBackground(object source,Canvas map,Grid center){
        return ReferenceEquals(source,map)||ReferenceEquals(source,center);
    }
    static DesktopPanGesture DesktopMapPanGesture(MouseButton button,bool space,ModifierKeys modifiers,bool background,bool canScroll){
        if(!canScroll)return DesktopPanGesture.None;
        if(button==MouseButton.Middle||(button==MouseButton.Left&&space&&(modifiers&ModifierKeys.Control)==0))
            return DesktopPanGesture.Explicit;
        if(button==MouseButton.Left&&background&&modifiers==ModifierKeys.None)return DesktopPanGesture.Background;
        return DesktopPanGesture.None;
    }
    static bool DesktopPanPastThreshold(Vector delta,bool horizontal,bool vertical){
        return (horizontal&&Math.Abs(delta.X)>=SystemParameters.MinimumHorizontalDragDistance)||
            (vertical&&Math.Abs(delta.Y)>=SystemParameters.MinimumVerticalDragDistance);
    }
    static Point DesktopPanScrollOffset(Point start,Vector delta,double width,double height){
        return new Point(Bound(start.X-delta.X,0,width),Bound(start.Y-delta.Y,0,height));
    }
    ScrollViewer CreateDesktopMapViewport(Canvas map,Size size,Action<double> scaleChanged,out Action<double> centerZoom){
        var transform=new ScaleTransform(1,1);map.LayoutTransform=transform;map.HorizontalAlignment=HorizontalAlignment.Center;map.VerticalAlignment=VerticalAlignment.Center;
        var center=new Grid{Background=StudioNeutral};center.Children.Add(map);
        var scroll=new ScrollViewer{Name="DesktopMapViewport",Content=center,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
            CanContentScroll=false,Focusable=true,PanningMode=PanningMode.None};
        double fit=1;bool sizing=false,zooming=false;double cachedWidth=0,cachedHeight=0;
        Func<Size> view=()=>new Size(scroll.ViewportWidth>0?scroll.ViewportWidth:Math.Max(0,scroll.ActualWidth),
            scroll.ViewportHeight>0?scroll.ViewportHeight:Math.Max(0,scroll.ActualHeight));
        Action rescale=()=>{
            var viewport=view();if(viewport.Width<=2||viewport.Height<=2)return;
            cachedWidth=viewport.Width;cachedHeight=viewport.Height;
            center.MinWidth=viewport.Width;center.MinHeight=viewport.Height;
            fit=Math.Min(viewport.Width/size.Width,viewport.Height/size.Height);
            double scale=Math.Max(.04,fit*layoutMapZoom);
            if(Math.Abs(transform.ScaleX-scale)>.0005){transform.ScaleX=transform.ScaleY=scale;scaleChanged(scale);}
        };
        Action enqueue=()=>{
            if(sizing||zooming)return;sizing=true;
            scroll.Dispatcher.BeginInvoke(new Action(()=>{sizing=false;rescale();}),DispatcherPriority.Loaded);
        };
        scroll.SizeChanged+=(sender,args)=>enqueue();scroll.Loaded+=(sender,args)=>enqueue();
        scroll.ScrollChanged+=(sender,args)=>{
            if(Math.Abs(args.ViewportWidth-cachedWidth)>.5||Math.Abs(args.ViewportHeight-cachedHeight)>.5)enqueue();
        };
        Action<double,Point> doZoom=(requested,pointer)=>{
            double next=Bound(requested,.67,6);
            if(Math.Abs(next-layoutMapZoom)<.00001)return;
            var oldView=view();double oldScale=transform.ScaleX;var oldOffset=new Point(scroll.HorizontalOffset,scroll.VerticalOffset);
            layoutMapZoom=next;zooming=true;
            try{
                if(oldView.Width>2&&oldView.Height>2){
                    rescale();scroll.UpdateLayout();rescale();scroll.UpdateLayout();
                    var newView=view();double newScale=transform.ScaleX;
                    var anchored=DesktopZoomAnchor(pointer,oldView,new Size(size.Width*oldScale,size.Height*oldScale),oldOffset,
                        newView,new Size(size.Width*newScale,size.Height*newScale));
                    scroll.ScrollToHorizontalOffset(anchored.X);scroll.ScrollToVerticalOffset(anchored.Y);
                }
                else scaleChanged(oldScale);
            }finally{zooming=false;enqueue();}
        };
        centerZoom=target=>{var viewport=view();doZoom(target,new Point(viewport.Width*.5,viewport.Height*.5));};
        scroll.PreviewMouseWheel+=(sender,args)=>{
            if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            doZoom(layoutMapZoom*Math.Pow(1.24,args.Delta/120.0),args.GetPosition(scroll));args.Handled=true;
        };
        bool panning=false,pending=false,space=false;MouseButton panButton=MouseButton.Middle;
        Point panStart=new Point(),panOffset=new Point();
        Func<bool> scrolls=()=>scroll.ScrollableWidth>.5||scroll.ScrollableHeight>.5;
        Action finish=()=>{
            pending=false;if(!panning)return;
            panning=false;scroll.Cursor=null;if(scroll.IsMouseCaptured)scroll.ReleaseMouseCapture();
        };
        Func<bool> start=()=>{
            pending=false;
            if(Mouse.Captured!=null&&!scroll.IsMouseCaptured)return false;
            if(!scroll.CaptureMouse())return false;
            panning=true;scroll.Focus();scroll.Cursor=Cursors.SizeAll;return true;
        };
        System.Windows.Automation.AutomationProperties.SetHelpText(scroll,L(
            "При увеличении перетаскивайте пустой фон мышью. Также работает средняя кнопка или пробел + перетаскивание.",
            "When zoomed in, drag empty background to pan. Middle mouse or Space + drag also works."));
        scroll.QueryCursor+=(sender,args)=>{
            if(panning||!scrolls()||Keyboard.Modifiers!=ModifierKeys.None||
                !IsDesktopPanBackground(args.OriginalSource,map,center))return;
            args.Cursor=Cursors.Hand;args.Handled=true;
        };
        scroll.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Space&&(Keyboard.Modifiers&ModifierKeys.Control)==0){space=true;args.Handled=true;}};
        scroll.PreviewKeyUp+=(sender,args)=>{if(args.Key==Key.Space)space=false;};
        scroll.LostKeyboardFocus+=(sender,args)=>{if(!scroll.IsKeyboardFocusWithin)space=false;};
        scroll.PreviewMouseDown+=(sender,args)=>{
            if(panning||pending)return;
            var gesture=DesktopMapPanGesture(args.ChangedButton,space||Keyboard.IsKeyDown(Key.Space),Keyboard.Modifiers,
                IsDesktopPanBackground(args.OriginalSource,map,center),scrolls());
            if(gesture==DesktopPanGesture.None)return;
            panButton=args.ChangedButton;panStart=args.GetPosition(scroll);panOffset=new Point(scroll.HorizontalOffset,scroll.VerticalOffset);
            if(gesture==DesktopPanGesture.Background)pending=true; // Leave a normal empty-space click untouched.
            else if(start())args.Handled=true;
        };
        scroll.PreviewMouseMove+=(sender,args)=>{
            if(!panning&&!pending)return;
            if((panButton==MouseButton.Middle?args.MiddleButton:args.LeftButton)!=MouseButtonState.Pressed){finish();return;}
            var delta=args.GetPosition(scroll)-panStart;
            if(pending&&(!DesktopPanPastThreshold(delta,scroll.ScrollableWidth>.5,scroll.ScrollableHeight>.5)||!start()))return;
            var at=DesktopPanScrollOffset(panOffset,delta,scroll.ScrollableWidth,scroll.ScrollableHeight);
            scroll.ScrollToHorizontalOffset(at.X);scroll.ScrollToVerticalOffset(at.Y);args.Handled=true;
        };
        scroll.PreviewMouseUp+=(sender,args)=>{
            if((pending||panning)&&args.ChangedButton==panButton){if(panning)args.Handled=true;finish();}
        };
        scroll.MouseLeave+=(sender,args)=>{if(!panning)pending=false;};
        scroll.LostMouseCapture+=(sender,args)=>{if(ReferenceEquals(args.OriginalSource,scroll)){pending=panning=false;scroll.Cursor=null;}};
        scroll.Unloaded+=(sender,args)=>{space=false;finish();};
        return scroll;
    }
    static int DesktopGridCommandMinimum(string command){return command=="snap"?1:command=="space-x"||command=="space-y"?3:2;}
    static Point[] DistributeDesktopSpacing(Rect area,Rect[] widgets,bool horizontal){
        if(widgets.Length<3)return null;
        var order=Enumerable.Range(0,widgets.Length).OrderBy(i=>horizontal?widgets[i].Left:widgets[i].Top).ToArray();
        double begin=horizontal?area.Left:area.Top,end=horizontal?area.Right:area.Bottom;
        double needed=widgets.Sum(b=>horizontal?b.Width:b.Height);
        if(needed>end-begin)return null;
        double first=horizontal?widgets[order[0]].Left:widgets[order[0]].Top;
        double last=widgets.Max(box=>horizontal?box.Right:box.Bottom);
        // Hold both outside edges when possible. For an overlapping group expand only as much as needed.
        double extent=Bound(last-first,needed,end-begin);
        double start=Bound(first,begin,end-extent);
        double gap=(extent-needed)/(order.Length-1);
        var result=new Point[widgets.Length];
        foreach(int i in order){
            var box=widgets[i];
            result[i]=horizontal?new Point(start,box.Top):new Point(box.Left,start);
            start+=(horizontal?box.Width:box.Height)+gap;
        }
        return result;
    }
    static bool TryDesktopDimension(string text,out double value){
        return (Double.TryParse((text??"").Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out value)||
            Double.TryParse((text??"").Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value))&&ValidDesktopDimension(value);
    }
    int ApplyDesktopGroupSize(string[] group,Rect area,double? width,double? height){
        if(group.Length==0||(!width.HasValue&&!height.HasValue))return 0;
        var sizes=new Size[group.Length];
        for(int i=0;i<group.Length;i++){
            string id=group[i];if(!DesktopWidgetCanArrange(id))return 0;
            var tile=tiles[id];var existing=LayoutTileSize(id);
            double w=width??existing.Width,h=height??existing.Height;
            if(!ValidDesktopDimension(w)||!ValidDesktopDimension(h)||
                w<tile.MinWidth||w>tile.MaxWidth||h<tile.MinHeight||h>tile.MaxHeight)return 0;
            sizes[i]=new Size(w,h);
        }
        // Validate the whole group before applying any draft, so a failed size is atomic.
        for(int i=0;i<group.Length;i++){
            string id=group[i];SetDesktopSizeDraft(id,sizes[i]);
            SetLayoutDraft(id,LimitTilePosition(area,sizes[i],LayoutTilePoint(id)));
        }
        return group.Length;
    }
    int ApplyDesktopGridCommand(string command,Rect area){
        string[] group=layoutSelection.Where(DesktopWidgetCanArrange).ToArray();
        if(group.Length<DesktopGridCommandMinimum(command))return 0;
        if(command=="space-x"||command=="space-y"){
            bool across=command=="space-x";
            var points=DistributeDesktopSpacing(area,group.Select(id=>new Rect(LayoutTilePoint(id),LayoutTileSize(id))).ToArray(),across);
            if(points==null)return 0;
            // Do not quantize one widget at a time; it would break equal visual gaps.
            for(int i=0;i<points.Length;i++)SetLayoutDraft(group[i],points[i]);
            return group.Length;
        }
        var leader=LayoutTilePoint(group[0]);var leaderSize=LayoutTileSize(group[0]);
        bool horizontal=command=="left";
        if(command=="snap"){
            foreach(var id in group)SetLayoutDraft(id,DesktopWidgetMapPoint(id,area,LayoutTilePoint(id),true));
            return group.Length;
        }
        if(command=="left"||command=="top"){
            double line=horizontal?leader.X:leader.Y;
            // Keep the first widget fixed, and do not round explicit alignment to the drag grid.
            var points=group.Select(id=>{
                var current=LayoutTilePoint(id);
                return LimitTilePosition(area,LayoutTileSize(id),horizontal?new Point(line,current.Y):new Point(current.X,line));
            }).ToArray();
            if(points.Any(point=>Math.Abs((horizontal?point.X:point.Y)-line)>.0001))return 0;
            for(int i=1;i<group.Length;i++)SetLayoutDraft(group[i],points[i]);
        }else if(command=="width"||command=="height"||command=="size"){
            return ApplyDesktopGroupSize(group,area,command=="height"?(double?)null:leaderSize.Width,
                command=="width"?(double?)null:leaderSize.Height);
        }else return 0;
        return group.Length;
    }
    static Rect DesktopMapWidgetBounds(Rect area,Size map,Point position,Size size){
        double scale=map.Width/area.Width;
        return new Rect((position.X-area.Left)*scale,(position.Y-area.Top)*scale,size.Width*scale,size.Height*scale);
    }
    static string[] DesktopMapBackToFront(string[] active,IEnumerable<string> frontToBack,Func<string,bool> pinned){
        var order=frontToBack.Reverse().Distinct().Select((id,index)=>new{id,index}).ToDictionary(x=>x.id,x=>x.index);
        return active.OrderBy(pinned).ThenBy(id=>order.ContainsKey(id)?order[id]+1:0).ToArray();
    }
    string[] DesktopMapBackToFront(string[] active){
        var handles=new Dictionary<IntPtr,string>();
        if(!IsDesignSelfTest){
            foreach(var id in active){
                var tile=tiles[id];
                if(!tile.IsVisible)continue;
                var handle=new System.Windows.Interop.WindowInteropHelper(tile).Handle;
                if(handle!=IntPtr.Zero)handles[handle]=id;
            }
        }
        var frontToBack=new List<string>();
        if(handles.Count>0){
            var hwnd=GetTopWindow(IntPtr.Zero);
            for(int i=0;i<512&&hwnd!=IntPtr.Zero&&frontToBack.Count<handles.Count;i++){
                string id;if(handles.TryGetValue(hwnd,out id))frontToBack.Add(id);
                var next=GetWindow(hwnd,2);if(next==hwnd)break;hwnd=next;
            }
        }
        return DesktopMapBackToFront(active,frontToBack,id=>p.Layout[id].AlwaysOnTop);
    }
    static Brush DesktopGridInk(Size map,Rect area,int step,double zoom){
        double unit=map.Width/area.Width;
        var ink=new DrawingGroup();double weight=1/Math.Max(.17,zoom);
        var subtle=new Pen(ColorBrush("#9698AEC4"),.7*weight);var strong=new Pen(ColorBrush("#CDE5F2FB"),.9*weight);
        using(var dc=ink.Open()){
            int stride=step*4;
            if(unit*step*zoom>=5){
                for(int i=step;i<area.Width;i+=step){double x=i*unit;dc.DrawLine(i%stride==0?strong:subtle,new Point(x,0),new Point(x,map.Height));}
                for(int i=step;i<area.Height;i+=step){double y=i*unit;dc.DrawLine(i%stride==0?strong:subtle,new Point(0,y),new Point(map.Width,y));}
            }else{
                for(int i=stride;i<area.Width;i+=stride){double x=i*unit;dc.DrawLine(strong,new Point(x,0),new Point(x,map.Height));}
                for(int i=stride;i<area.Height;i+=stride){double y=i*unit;dc.DrawLine(strong,new Point(0,y),new Point(map.Width,y));}
            }
        }
        ink.Freeze();
        var drawing=new DrawingBrush(ink){Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top,
            Viewbox=new Rect(0,0,map.Width,map.Height),ViewboxUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,map.Width,map.Height),ViewportUnits=BrushMappingMode.Absolute};
        drawing.Freeze();return drawing;
    }
    static void CheckDesktopDisplayRestore(){
        var left=new DesktopDisplay(new Rect(-1280,-240,1280,960),new Rect(-1280,-240,1280,920));
        var right=new DesktopDisplay(new Rect(0,0,1920,1080),new Rect(0,0,1920,1032));
        var upper=new DesktopDisplay(new Rect(1600,-900,900,900),new Rect(1600,-900,900,880));
        var connected=new[]{left,right,upper};
        var remaining=new[]{right,upper};
        var home=new Point(-900,150);var size=new Size(220,100);var durable=new Point(0,150);
        var blocker=new Rect(durable,size);
        var rescued=TemporaryDesktopWidgetPosition(home,size,remaining,new[]{blocker});
        CheckStudio(right.Work.Contains(new Rect(rescued,size))&&!new Rect(rescued,size).IntersectsWith(blocker),
            "A disconnected negative-coordinate monitor relocates its widget temporarily into a free work-area slot");
        CheckStudio(TemporaryDesktopWidgetPosition(durable,size,remaining,new[]{new Rect(rescued,size)})==durable&&
            TemporaryDesktopWidgetPosition(home,size,connected,new[]{blocker})==home,
            "Surviving screen locations stay put and reconnecting returns the widget to its saved home");
        var inGap=new Point(750,-450);var tucked=new Point(-184,-298);
        CheckStudio(!DesktopHomeVisible(inGap,size,connected)&&
            DesktopHomeVisible(TemporaryDesktopWidgetPosition(inGap,size,connected,new Rect[0]),size,connected)&&
            DesktopHomeVisible(tucked,size,connected),
            "L-shaped monitor gaps do not count as a screen while a reachable tucked widget stays put");
    }
    void CheckDesktopArrangementEnglish(){
        var arrangement=StudioTestChildren(studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopArrangementBar");
        CheckStudio(StudioTestChildren(arrangement).OfType<Button>().Any(b=>Equals(b.Content,"Match first size"))&&
            StudioTestChildren(arrangement).OfType<Button>().Any(b=>Equals(b.Content,"Set size"))&&
            StudioTestChildren(arrangement).OfType<TextBox>().Any(b=>b.Name=="DesktopExactWidth"&&
                System.Windows.Automation.AutomationProperties.GetName(b)=="Width"),
            "English arrangement commands and exact field accessibility labels");
    }
    void CheckDesktopGrid(Action captureArrangement=null){
        ShowStudioPlacements();
        var dock=StudioTestChildren(studioContent).OfType<Border>().Single(x=>x.Name=="DesktopMapSidebar");
        var bounds=DesktopMapWidgetBounds(new Rect(0,0,2560,1440),new Size(720,405),new Point(1700,-53),new Size(913,298));
        CheckStudio(bounds.Top<0&&bounds.Bottom>0&&bounds.Right>720&&bounds.Height>80,
            "Tucked clock keeps its true geometry and the map crops only the area outside the screen");
        CheckStudio(DesktopMapBackToFront(new[]{"music","clock","weather","pinned"},new[]{"music","weather","clock"},id=>id=="pinned")
            .SequenceEqual(new[]{"clock","weather","music","pinned"}),"The map mirrors overlapping widget window order and puts pinned widgets on top");
        var overlay=StudioTestChildren(studioContent).OfType<Border>().Single(x=>x.Name=="DesktopMapGrid");
        var expand=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapExpand");
        var toolsPanel=StudioTestChildren(studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopMapAdvancedTools");
        var tools=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapToolsToggle");
        var iconToggle=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapIconsToggle");
        var icons=StudioTestChildren(studioContent).OfType<Canvas>().Single(x=>x.Name=="DesktopMapIconsLayer");
        CheckStudio(icons.Visibility==Visibility.Collapsed&&!icons.IsHitTestVisible&&icons.Children.Count==0,
            "Desktop icons default to off and cannot intercept pointer events");
        iconToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(icons.Visibility==Visibility.Visible&&icons.Children.OfType<TextBlock>().Any(x=>x.Text=="Example folder")&&
            icons.Children.OfType<Image>().Any(x=>x.Source!=null),"Toggling the icon layer paints synthetic icon assets and display names");
        iconToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(icons.Visibility==Visibility.Collapsed&&icons.Children.Count==0,"Hiding icons disposes all rendered icon and name elements");
        var desktopIconArea=new Rect(-1920,-1080,4480,2520);
        var iconMap=DesktopIconMapBounds(desktopIconArea,new Size(896,504),new Rect(-1420,-580,48,48));
        CheckStudio(Math.Abs(iconMap.X-100)<.01&&Math.Abs(iconMap.Y-100)<.01&&Math.Abs(iconMap.Width-9.6)<.01,
            "Desktop icon geometry accounts for negative monitor offsets and map resizing");
        var aboveIcons=new Button();var belowIcons=new Button();var passiveIconLayer=new Canvas();
        SetDesktopPreviewLayerOrder(passiveIconLayer,new[]{aboveIcons,belowIcons},button=>button==belowIcons);
        CheckStudio(Panel.GetZIndex(belowIcons)<Panel.GetZIndex(passiveIconLayer)&&Panel.GetZIndex(passiveIconLayer)<Panel.GetZIndex(aboveIcons),
            "Icon preview layer is over under-icons panels and under normal widgets");
        var apply=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapApply");
        var discard=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapDiscard");
        CheckStudio(toolsPanel.Visibility==Visibility.Collapsed&&apply.Visibility==ShowIf(DesktopDraftCount()>0)&&discard.Visibility==apply.Visibility,
            "Desktop map starts with a compact toolbar and only shows commit actions for a draft");
        tools.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(toolsPanel.Visibility==Visibility.Visible&&StudioTestChildren(toolsPanel).OfType<Button>().Count(x=>x.Name.StartsWith("DesktopGridCommand_"))==3,
            "Advanced map tools are accessible from one toggle");
        var gridToggle=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopGridVisible");
        var magnet=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopGridMagnet");
        bool beforeExpanded=layoutExpanded,beforeGrid=layoutShowGrid,beforeSnap=layoutSnapGrid;
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(dock.Visibility==(beforeExpanded?Visibility.Visible:Visibility.Collapsed)&&
            StudioTestChildren(studioContent).OfType<Button>().Any(x=>x.Name=="DesktopGridCommand_width"),"Expanded desktop map leaves its layout actions available");
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        tools.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(toolsPanel.Visibility==Visibility.Collapsed&&StudioTestChildren(studioContent).OfType<Border>().Contains(dock),
            "Closing tools keeps the existing widgets sidebar in place");
        gridToggle.IsChecked=true;magnet.IsChecked=false;
        CheckStudio(overlay.Visibility==Visibility.Visible&&overlay.Background is DrawingBrush&&!layoutSnapGrid,"Grid visibility and drag magnet are independent");
        gridToggle.IsChecked=beforeGrid;magnet.IsChecked=beforeSnap;
        var viewer=StudioTestChildren(studioContent).OfType<ScrollViewer>().Single(x=>x.Name=="DesktopMapViewport");
        var zoom=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapZoomIn");
        var fit=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapZoomFit");
        var edgeToggle=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopEdgeMagnet");
        double savedZoom=layoutMapZoom;bool savedEdges=layoutSnapEdges;
        layoutMapZoom=1;zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(layoutMapZoom>1&&viewer.HorizontalScrollBarVisibility==ScrollBarVisibility.Auto&&viewer.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,
            "My Widgets zoom controls use a pannable viewport");
        fit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CheckStudio(layoutMapZoom==1,"Fit resets the zoom ratio");
        edgeToggle.IsChecked=false;CheckStudio(!layoutSnapEdges&&layoutSnapGrid==beforeSnap,"Edge snap can be turned off separately");
        edgeToggle.IsChecked=savedEdges;layoutMapZoom=savedZoom;
        var panCenter=(Grid)viewer.Content;var panMap=(Canvas)panCenter.Children[0];
        var hitMap=new Canvas{Width=120,Height=100,Background=Brushes.Black};
        var hitCenter=new Grid{Width=150,Height=130,Background=Brushes.Black};hitCenter.Children.Add(hitMap);
        hitMap.Children.Add(new Border{Width=120,Height=100,Background=Brushes.Gray,IsHitTestVisible=false});
        var widgetTarget=new Button{Width=35,Height=30};Canvas.SetLeft(widgetTarget,12);Canvas.SetTop(widgetTarget,12);hitMap.Children.Add(widgetTarget);
        var hitThumbStyle=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb));
        var hitThumbBorder=new FrameworkElementFactory(typeof(Border));hitThumbBorder.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        hitThumbStyle.VisualTree=hitThumbBorder;
        var resizeTarget=new System.Windows.Controls.Primitives.Thumb{Width=20,Height=20,Template=hitThumbStyle};
        Canvas.SetLeft(resizeTarget,70);Canvas.SetTop(resizeTarget,12);hitMap.Children.Add(resizeTarget);
        hitCenter.Measure(new Size(150,130));hitCenter.Arrange(new Rect(0,0,150,130));
        // This fixture is intentionally not shown. Use WPF visual hit testing and skip
        // passive visuals, since InputHitTest requires a presented (visible) tree.
        Func<Point,object> hit=point=>{
            object result=null;
            VisualTreeHelper.HitTest(hitMap,o=>o is UIElement&&!((UIElement)o).IsHitTestVisible?
                HitTestFilterBehavior.ContinueSkipSelfAndChildren:HitTestFilterBehavior.Continue,
                target=>{result=target.VisualHit;return HitTestResultBehavior.Stop;},new PointHitTestParameters(point));
            return result;
        };
        var emptyHit=hit(new Point(18,70));var widgetHit=hit(new Point(21,21));var resizeHit=hit(new Point(78,20));
        CheckStudio(IsDesktopPanBackground(panMap,panMap,panCenter)&&IsDesktopPanBackground(panCenter,panMap,panCenter)&&
            IsDesktopPanBackground(emptyHit,hitMap,hitCenter)&&widgetHit!=null&&!IsDesktopPanBackground(widgetHit,hitMap,hitCenter)&&
            resizeHit!=null&&!IsDesktopPanBackground(resizeHit,hitMap,hitCenter)&&
            !IsDesktopPanBackground(new System.Windows.Controls.Primitives.ScrollBar(),panMap,panCenter),"WPF hits confirm only map background/padding qualify, not widget, resize handle or scrollbar: "+emptyHit+" / "+widgetHit+" / "+resizeHit);
        CheckStudio(DesktopMapPanGesture(MouseButton.Left,false,ModifierKeys.None,true,true)==DesktopPanGesture.Background&&
            DesktopMapPanGesture(MouseButton.Left,false,ModifierKeys.None,false,true)==DesktopPanGesture.None&&
            DesktopMapPanGesture(MouseButton.Left,false,ModifierKeys.Control,true,true)==DesktopPanGesture.None&&
            DesktopMapPanGesture(MouseButton.Left,false,ModifierKeys.None,true,false)==DesktopPanGesture.None&&
            DesktopMapPanGesture(MouseButton.Middle,false,ModifierKeys.None,false,true)==DesktopPanGesture.Explicit&&
            DesktopMapPanGesture(MouseButton.Left,true,ModifierKeys.None,false,true)==DesktopPanGesture.Explicit,
            "Plain dragging requires blank scrollable space; widget selection and existing explicit gestures are preserved");
        CheckStudio(!DesktopPanPastThreshold(new Vector(.1,.1),true,true)&&
            !DesktopPanPastThreshold(new Vector(50,0),false,true)&&
            DesktopPanPastThreshold(new Vector(0,SystemParameters.MinimumVerticalDragDistance+1),false,true)&&
            DesktopPanScrollOffset(new Point(40,25),new Vector(17,-120),100,90)==new Point(23,90),
            "An empty click or motion on a non-scrollable axis does not pan; real drag moves content and clamps to the viewport");
        var pan=DesktopZoomAnchor(new Point(123,68),new Size(300,200),new Size(300,150),new Point(),new Size(300,200),new Size(600,300));
        CheckStudio(Math.Abs(pan.X-123)<.0001&&Math.Abs(pan.Y-18)<.0001,"Zoom keeps the same point under the cursor across centering and scroll offsets");
        var moving=new[]{new Rect(-960,-40,120,56)};var targets=new[]{new Rect(-784,-45,60,55)};
        var direct=NearestDesktopEdge(moving,targets,53,0,-200,300,DesktopEdgeTolerancePixels,DesktopEdgeTolerancePixels,true);
        CheckStudio(direct.Guide==-784&&direct.Offset==56&&DesktopDragOffset(direct,-960,-200,300,-1280,16,true)==56,
            "A widget edge snaps exactly on negative coordinates without subsequent grid rounding");
        foreach(double scale in new[]{.5,2.0}){
            double tolerance=DesktopEdgeTolerancePixels/scale;
            var near=NearestDesktopEdge(moving,targets,56+3/scale,0,-200,300,tolerance,tolerance,true);
            var far=NearestDesktopEdge(moving,targets,56+11/scale,0,-200,300,tolerance,tolerance,true);
            CheckStudio(near.Guide==-784&&far.Guide==null,"Edge attraction is measured in screen pixels at any zoom");
        }
        var remote=NearestDesktopEdge(moving,new[]{new Rect(-784,300,60,55)},53,0,-200,300,7,7,true);
        CheckStudio(remote.Guide==null,"Unrelated widget edges far away on the other axis do not magnetize");
        var area=new Rect(-1280,-160,3200,1320);
        CheckDesktopDisplayRestore();
        var spacing=new[]{new Rect(50,20,110,40),new Rect(-900,10,120,60),new Rect(420,210,90,75)};
        var spaced=DistributeDesktopSpacing(area,spacing,true);
        CheckStudio(spaced!=null&&spaced[1].X==-900&&Math.Abs(spaced[2].X-420)<.0001&&spaced[0].Y==20&&
            Math.Abs((spaced[0].X-spaced[1].X-spacing[1].Width)-(spaced[2].X-spaced[0].X-spacing[0].Width))<.0001,
            "Distribution keeps outside edges and makes visual gaps identical for unequal widths, without moving the other axis");
        var vertical=DistributeDesktopSpacing(area,spacing,false);
        CheckStudio(vertical!=null&&vertical[1].Y==10&&Math.Abs(vertical[2].Y-210)<.0001&&vertical[0].X==50&&
            Math.Abs((vertical[0].Y-vertical[1].Y-spacing[1].Height)-(vertical[2].Y-vertical[0].Y-spacing[0].Height))<.0001,
            "Vertical distribution preserves X and equalizes gaps among differently sized widgets");
        CheckStudio(DistributeDesktopSpacing(new Rect(0,0,90,50),spacing,true)==null&&DesktopGridCommandMinimum("space-y")==3,
            "Distribution refuses impossible spans or fewer than three widgets");

        var at=GridSnappedPoint(new Point(-877,-101),area,16);
        CheckStudio(at==new Point(-880,-96),"Desktop magnet measures from the negative virtual origin");
        var first=p.Layout["clock"];var second=p.Layout["weather"];
        bool firstVisible=first.Visible,secondVisible=second.Visible,firstLocked=first.Locked,secondLocked=second.Locked;
        var beforeFirst=LayoutLiveTileSize("clock");var beforeSecond=LayoutLiveTileSize("weather");
        var oldMoves=layoutDraft.ToArray();var oldSizes=layoutSizeDraft.ToArray();var oldSelection=layoutSelection.ToArray();
        bool oldSnap=layoutSnapGrid;
        try{
            ClearDesktopDraft();layoutSelection.Clear();layoutSnapGrid=true;
            first.Visible=second.Visible=true;first.Locked=second.Locked=false;
            SetLayoutDraft("clock",new Point(-877,110));SetLayoutDraft("weather",new Point(240,330));
            SetDesktopSelection("clock",true);SetDesktopSelection("weather",true);
            ShowStudioPlacements();
            var arrangement=StudioTestChildren(studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopArrangementBar");
            var advanced=StudioTestChildren(studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopMapAdvancedTools");
            var widthBox=StudioTestChildren(arrangement).OfType<TextBox>().Single(x=>x.Name=="DesktopExactWidth");
            var heightBox=StudioTestChildren(arrangement).OfType<TextBox>().Single(x=>x.Name=="DesktopExactHeight");
            var setSize=StudioTestChildren(arrangement).OfType<Button>().Single(x=>x.Name=="DesktopExactSizeStage");
            var match=StudioTestChildren(arrangement).OfType<Button>().Single(x=>x.Name=="DesktopGridCommand_size");
            CheckStudio(arrangement.Visibility==Visibility.Visible&&advanced.Visibility==Visibility.Collapsed&&match.IsEnabled&&
                StudioTestChildren(arrangement).OfType<TextBlock>().Any(x=>x.Text.Contains(L("Образец: ","Reference: ")+DisplayName("clock"))),
                "Selecting two widgets exposes exact sizing and identifies the first reference without opening advanced tools");
            var width=Math.Max(tiles["clock"].MinWidth,tiles["weather"].MinWidth)+39.25;
            var height=Math.Max(tiles["clock"].MinHeight,tiles["weather"].MinHeight)+39.25;
            widthBox.Text=width.ToString(CultureInfo.InvariantCulture);heightBox.Text=height.ToString(CultureInfo.InvariantCulture);
            setSize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(LayoutTileSize("clock")==new Size(width,height)&&LayoutTileSize("weather")==new Size(width,height)&&
                LayoutLiveTileSize("clock")==beforeFirst&&LayoutLiveTileSize("weather")==beforeSecond,
                "Exact size UI previews both widgets but leaves live windows unchanged until Apply");
            SetDesktopSizeDraft("weather",new Size(width+15,height+15));
            match.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(LayoutTileSize("clock")==new Size(width,height)&&LayoutTileSize("weather")==new Size(width,height),
                "Match first size button restores equal width and height in one step");
            if(captureArrangement!=null){
                var actualDesktop=RealLayoutBounds();
                var mapX=actualDesktop.Left+actualDesktop.Width*.25;
                var mapY=actualDesktop.Top+actualDesktop.Height*.2;
                SetLayoutDraft("clock",new Point(mapX,mapY));
                SetLayoutDraft("weather",new Point(mapX,mapY+Math.Max(height+18,actualDesktop.Height*.18)));
                ShowStudioPlacements();
                captureArrangement();
            }
            SetLayoutDraft("clock",new Point(-877,110));SetLayoutDraft("weather",new Point(240,330));
            var start=new[]{"clock","weather"}.ToDictionary(id=>id,LayoutTilePoint);
            layoutSnapEdges=false;
            MoveDesktopSelection("clock",start,area,new Vector(32,32),new[]{area},1,1);
            CheckStudio((LayoutTilePoint("weather")-LayoutTilePoint("clock"))==(start["weather"]-start["clock"]),
                "Group drag keeps offsets rather than separately rounding widgets");
            layoutSnapEdges=savedEdges;
            SetLayoutDraft("clock",start["clock"]);SetLayoutDraft("weather",start["weather"]);
            CheckStudio(ApplyDesktopGridCommand("left",area)==2&&LayoutTilePoint("clock").X==-877&&LayoutTilePoint("weather").X==-877,
                "Align left uses the first selected widget and keeps both coordinates identical");
            CheckStudio(ApplyDesktopGridCommand("top",area)==2&&LayoutTilePoint("clock").Y==LayoutTilePoint("weather").Y,
                "Align top works across negative and positive desktop positions");
            var common=new Size(Math.Max(tiles["clock"].MinWidth,tiles["weather"].MinWidth)+31.25,
                Math.Max(tiles["clock"].MinHeight,tiles["weather"].MinHeight)+31.25);
            SetDesktopSizeDraft("clock",common);
            CheckStudio(ApplyDesktopGridCommand("size",area)==2&&LayoutTileSize("clock")==common&&LayoutTileSize("weather")==common,
                "Match size copies both reference dimensions exactly, without drag-grid rounding");
            var manual=new Size(common.Width+16.25,common.Height+11.25);
            CheckStudio(ApplyDesktopGroupSize(new[]{"clock","weather"},area,manual.Width,manual.Height)==2&&
                LayoutTileSize("clock")==manual&&LayoutTileSize("weather")==manual,
                "Manual group dimensions preserve exact values for both widgets");
            CheckStudio(ApplyDesktopGroupSize(new[]{"clock","weather"},area,1,1)==0&&LayoutTileSize("clock")==manual&&LayoutTileSize("weather")==manual,
                "An unsupported dimension leaves the entire draft unchanged");
            double number;
            CheckStudio(TryDesktopDimension("301.25",out number)&&number==301.25&&!TryDesktopDimension("NaN",out number)&&!TryDesktopDimension("0",out number),
                "Exact dimensions reject nonfinite and zero input");
            CheckStudio(LayoutLiveTileSize("clock")==beforeFirst&&LayoutLiveTileSize("weather")==beforeSecond,
                "Size commands are staged without changing the desktop");
            second.Locked=true;CheckStudio(ApplyDesktopGridCommand("left",area)==0&&!SetDesktopSizeDraft("weather",new Size(600,400)),
                "Group commands ignore locked widgets");
        }finally{
            first.Visible=firstVisible;first.Locked=firstLocked;second.Visible=secondVisible;second.Locked=secondLocked;
            ClearDesktopDraft();foreach(var pair in oldMoves)layoutDraft[pair.Key]=pair.Value;foreach(var pair in oldSizes)layoutSizeDraft[pair.Key]=pair.Value;
            layoutSelection.Clear();layoutSelection.AddRange(oldSelection);layoutSnapGrid=oldSnap;layoutMapZoom=savedZoom;layoutSnapEdges=savedEdges;
        }
    }
}

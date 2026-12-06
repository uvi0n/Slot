using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Web.Script.Serialization;

public partial class Desk {
    static readonly ControlTemplate buttonSkin=(ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='surface' CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='#50677A' BorderThickness='1' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Background' Value='#426375'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Background' Value='#244454'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='surface' Property='BorderBrush' Value='#A3F0DB'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static void Glyph(Button b,string label,string data){
        var path=new System.Windows.Shapes.Path {Data=Geometry.Parse(data),Stroke=Brushes.White,StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Stretch=Stretch.Uniform,Width=15,Height=15};
        b.Content=path;b.Width=36;b.Height=32;b.Padding=new Thickness(7);b.ToolTip=label;AutomationProperties.SetName(b,label);
    }
    const string playShape="M4,2 L14,8 4,14 Z",pauseShape="M5,2 L5,14 M11,2 L11,14";
    static bool InteractiveResizeTarget(DependencyObject target){
        while(target!=null){
            if(target is System.Windows.Controls.Primitives.ButtonBase||target is System.Windows.Controls.Primitives.Thumb||target is Slider||
               target is System.Windows.Controls.Primitives.TextBoxBase||target is InkCanvas||target is DrawingInput)return true;
            if(target is Window)return false;
            if(target is FrameworkContentElement)target=((FrameworkContentElement)target).Parent;
            else if(target is Visual||target is System.Windows.Media.Media3D.Visual3D)target=VisualTreeHelper.GetParent(target);
            else return false;
        }
        return false;
    }
    static Point LimitTilePosition(Rect screen,Size size,Point proposed){
        // Keep a small handle visible on all four sides, including above the desktop.
        double xGrip=Math.Min(36,Math.Min(size.Width,screen.Width)),yGrip=Math.Min(36,Math.Min(size.Height,screen.Height));
        double left=Double.IsNaN(proposed.X)?screen.Left:proposed.X;
        double top=Double.IsNaN(proposed.Y)?screen.Top:proposed.Y;
        return new Point(Bound(left,screen.Left+xGrip-size.Width,screen.Right-xGrip),
            Bound(top,screen.Top+yGrip-size.Height,screen.Bottom-yGrip));
    }
    // Layered WPF windows pass input through pixels whose composed alpha is zero.
    // A one-byte alpha floor preserves a visually transparent surface while editing.
    static readonly SolidColorBrush widgetDragBackdrop=CreateWidgetDragBackdrop();
    static SolidColorBrush CreateWidgetDragBackdrop(){
        var brush=new SolidColorBrush(Color.FromArgb(1,0,0,0));brush.Freeze();return brush;
    }
    static void RefreshWidgetPointerSurface(string id,Window window,Placement pos){
        var next=pos.Locked?Brushes.Transparent:widgetDragBackdrop;
        if(!ReferenceEquals(window.Background,next))window.Background=next;
        RefreshCanvasDecorationPointer(id,window,pos);
    }
    static Point ResizeEdgeDirections(Point local,Size bounds){
        double left=Math.Max(0,local.X),right=Math.Max(0,bounds.Width-local.X);
        double top=Math.Max(0,local.Y),bottom=Math.Max(0,bounds.Height-local.Y);
        bool corner=Math.Min(left,right)<=23&&Math.Min(top,bottom)<=23;
        double grip=corner?23:10;
        return new Point(left<=grip?-1:right<=grip?1:0,top<=grip?-1:bottom<=grip?1:0);
    }
    sealed class LiveWidgetMove {
        public readonly Window Window;
        public readonly Placement Placement;
        public readonly Point Before,After;
        public LiveWidgetMove(Window window,Placement placement,Point before,Point after){
            Window=window;Placement=placement;Before=before;After=after;
        }
    }
    LiveWidgetMove latestLiveWidgetMove;
    static Point LiveDesktopDragPoint(Rect area,Size size,Point start,Point proposed,Rect[] neighbors,
        int step,bool snapGrid,bool snapEdges,bool bypass){
        var bounded=LimitTilePosition(area,size,proposed);
        if(bypass||!snapGrid&&!snapEdges)return bounded;
        var delta=bounded-start;
        var moving=new[]{new Rect(start,size)};
        double gx=Math.Min(36,Math.Min(size.Width,area.Width)),gy=Math.Min(36,Math.Min(size.Height,area.Height));
        double minX=area.Left+gx-size.Width-start.X,maxX=area.Right-gx-start.X;
        double minY=area.Top+gy-size.Height-start.Y,maxY=area.Bottom-gy-start.Y;
        var x=snapEdges&&neighbors.Length>0?NearestDesktopEdge(moving,neighbors,delta.X,delta.Y,minX,maxX,8,16,true):new DesktopEdgeMatch(delta.X,null);
        double snappedX=DesktopDragOffset(x,start.X,minX,maxX,area.Left,step,snapGrid);
        var y=snapEdges&&neighbors.Length>0?NearestDesktopEdge(moving,neighbors,delta.Y,snappedX,minY,maxY,8,16,false):new DesktopEdgeMatch(delta.Y,null);
        return new Point(start.X+snappedX,
            start.Y+DesktopDragOffset(y,start.Y,minY,maxY,area.Top,step,snapGrid));
    }
    Rect[] LiveDesktopDragNeighbors(Window moving){
        var result=new List<Rect>();
        foreach(var entry in tiles){
            var other=entry.Value;
            Placement placement;
            if(ReferenceEquals(other,moving)||!p.Layout.TryGetValue(entry.Key,out placement)||placement==null||!placement.Visible||
                !other.IsVisible||other.WindowState==WindowState.Minimized||!ValidDesktopDimension(other.ActualWidth)||!ValidDesktopDimension(other.ActualHeight))continue;
            var at=new Point(other.Left,other.Top);
            if(FiniteDesktopPoint(at))result.Add(new Rect(at,new Size(other.ActualWidth,other.ActualHeight)));
        }
        return result.ToArray();
    }
    static bool LiveWidgetMoveStillApplies(LiveWidgetMove move,Window live,Placement placement){
        return move!=null&&ReferenceEquals(move.Window,live)&&ReferenceEquals(move.Placement,placement)&&placement!=null&&
            placement.Visible&&!placement.Locked&&new Point(placement.X,placement.Y)==move.After;
    }
    bool CanUndoLiveWidgetMove(){
        var move=latestLiveWidgetMove;
        return move!=null&&tiles.Any(entry=>{
            Placement placement;
            return ReferenceEquals(entry.Value,move.Window)&&p.Layout.TryGetValue(entry.Key,out placement)&&
                LiveWidgetMoveStillApplies(move,entry.Value,placement);
        });
    }
    void UndoLiveWidgetMove(){
        if(!CanUndoLiveWidgetMove())return;
        var move=latestLiveWidgetMove;latestLiveWidgetMove=null;
        move.Placement.X=move.Before.X;move.Placement.Y=move.Before.Y;
        // The saved home can belong to a display that is currently disconnected.
        // Project only the live window; keep the exact saved position for reconnect.
        var live=LiveDisplayWidgetPosition(new Size(Math.Max(1,move.Window.ActualWidth),Math.Max(1,move.Window.ActualHeight)),move.Before);
        move.Window.Left=live.X;move.Window.Top=live.Y;
        Save();
        if(refreshPlacementPage!=null)refreshPlacementPage();
    }
    void AddLiveDesktopMoveMenu(ContextMenu menu){
        if(menu==null)return;
        var options=new MenuItem{Header=L("Привязка при перетаскивании","Snap while dragging"),
            ToolTip=L("Удерживай Alt для свободного движения","Hold Alt to move freely"),Name="DesktopDragSnap"};
        var grid=new MenuItem{Header=L("К сетке","To grid"),IsCheckable=true,Name="DesktopDragSnapGrid"};
        var edges=new MenuItem{Header=L("К краям виджетов","To widget edges"),IsCheckable=true,Name="DesktopDragSnapEdges"};
        options.Items.Add(grid);options.Items.Add(edges);
        grid.Click+=(s,e)=>{p.DesktopSnapGrid=layoutSnapGrid=grid.IsChecked;Save();};
        edges.Click+=(s,e)=>{p.DesktopSnapEdges=layoutSnapEdges=edges.IsChecked;Save();};
        var undo=new MenuItem{Header=L("Отменить последнее перемещение","Undo last widget move"),Name="DesktopUndoLiveMove"};
        undo.Click+=(s,e)=>UndoLiveWidgetMove();
        menu.Opened+=(s,e)=>{grid.IsChecked=layoutSnapGrid;edges.IsChecked=layoutSnapEdges;undo.IsEnabled=CanUndoLiveWidgetMove();};
        menu.Items.Insert(1,options);menu.Items.Insert(2,undo);
    }
    void CheckLiveDesktopDrag(){
        var area=new Rect(-800,-200,1600,1000);var size=new Size(90,60);var start=new Point(-432,34);
        var neighbors=new[]{new Rect(-310,100,180,115)};
        CheckStudio(LiveDesktopDragPoint(area,size,start,new Point(-397,102),neighbors,16,true,true,false)==new Point(-400,100),
            "Live drag snaps exactly to neighboring edges before grid rounding");
        CheckStudio(LiveDesktopDragPoint(area,size,start,new Point(-397,102),neighbors,16,true,true,true)==new Point(-397,102),
            "Alt avoids both magnets for pixel-precise desktop dragging");
        CheckStudio(LiveDesktopDragPoint(area,size,start,new Point(-397,102),new[]{new Rect(-310,300,180,115)},16,true,true,false)==new Point(-400,104),
            "Distant widgets do not pull the live drag off grid");
        CheckStudio(LiveDesktopDragPoint(area,size,start,new Point(-390,102),new[]{new Rect(-278,100,180,115)},16,true,true,false)==new Point(-384,100),
            "The second axis can align after the first axis snaps onto the grid");
        CheckStudio(LiveDesktopDragPoint(area,size,start,new Point(-2000,-2000),neighbors,16,true,true,true)==new Point(-854,-224),
            "Even an unconstrained live drag retains a visible grip");
        var tile=tiles["clock"];var saved=p.Layout["clock"];var visible=saved.Visible;
        var originalHome=new Point(saved.X,saved.Y);var before=new Point(RealLayoutBounds().Right+100000,118);var after=originalHome+new Vector(17,19);
        var previous=latestLiveWidgetMove;var renderedBefore=new Point(tile.Left,tile.Top);
        try{
            saved.Visible=true;saved.X=after.X;saved.Y=after.Y;
            if(!saved.Locked){
                latestLiveWidgetMove=new LiveWidgetMove(tile,saved,before,after);
                CheckStudio(CanUndoLiveWidgetMove(),"Live move is eligible for a one-step undo");
                var menu=((Border)tile.Content).ContextMenu;
                var undo=menu.Items.OfType<MenuItem>().Single(x=>x.Name=="DesktopUndoLiveMove");
                CheckStudio(undo.Header.ToString()==L("Отменить последнее перемещение","Undo last widget move"),
                    "Desktop context menu exposes a localized move-only undo");
                undo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                CheckStudio(new Point(saved.X,saved.Y)==before&&latestLiveWidgetMove==null&&new Point(tile.Left,tile.Top)!=before,
                    "Live move undo restores the exact original saved home and takes only one step");
                var stale=new LiveWidgetMove(tile,saved,before,after);
                CheckStudio(!LiveWidgetMoveStillApplies(stale,tile,saved),"A later position change invalidates stale live undo");
            }
        }finally{saved.Visible=visible;saved.X=originalHome.X;saved.Y=originalHome.Y;latestLiveWidgetMove=previous;tile.Left=renderedBefore.X;tile.Top=renderedBefore.Y;}
    }
    void MoveWidget(Window window,Border surface,Placement placement){
        AddLiveDesktopMoveMenu(surface.ContextMenu);
        Point pointer=new Point(),position=new Point(),savedHome=new Point();Matrix toDips=Matrix.Identity;
        Rect[] neighbors=new Rect[0];Rect area=Rect.Empty;Size size=new Size();
        bool moved=false;
        window.MouseLeftButtonDown+=(sender,args)=>{
            if(placement.Locked||window.IsMouseCaptured||InteractiveResizeTarget(args.OriginalSource as DependencyObject))return;
            var presentation=PresentationSource.FromVisual(window);
            if(presentation==null||presentation.CompositionTarget==null)return;
            pointer=window.PointToScreen(args.GetPosition(window));position=new Point(window.Left,window.Top);
            toDips=presentation.CompositionTarget.TransformFromDevice;moved=false;
            if(!FiniteDesktopPoint(position))return;
            if(surface.CaptureMouse()){
                savedHome=new Point(placement.X,placement.Y);
                area=RealLayoutBounds();size=new Size(Math.Max(1,window.ActualWidth),Math.Max(1,window.ActualHeight));
                neighbors=LiveDesktopDragNeighbors(window);
                window.Cursor=Cursors.SizeAll;args.Handled=true;
            }
        };
        window.MouseMove+=(sender,args)=>{
            if(!surface.IsMouseCaptured)return;
            if(args.LeftButton!=MouseButtonState.Pressed||placement.Locked){surface.ReleaseMouseCapture();return;}
            var difference=toDips.Transform(window.PointToScreen(args.GetPosition(window))-pointer);
            if(!moved&&Math.Abs(difference.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(difference.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            moved=true;
            var next=LiveDesktopDragPoint(area,size,position,position+difference,neighbors,layoutGridStep,
                layoutSnapGrid,layoutSnapEdges,(Keyboard.Modifiers&ModifierKeys.Alt)!=0);
            if(window.Left!=next.X)window.Left=next.X;
            if(window.Top!=next.Y)window.Top=next.Y;
            window.Cursor=Cursors.SizeAll;args.Handled=true;
        };
        window.MouseLeftButtonUp+=(sender,args)=>{
            if(surface.IsMouseCaptured){surface.ReleaseMouseCapture();args.Handled=true;}
        };
        surface.LostMouseCapture+=(sender,args)=>{
            if(!ReferenceEquals(args.OriginalSource,surface))return;
            window.Cursor=null;
            if(moved){
                moved=false;
                var next=new Point(window.Left,window.Top);
                if(next!=position&&FiniteDesktopPoint(next)){
                    placement.X=next.X;placement.Y=next.Y;
                    latestLiveWidgetMove=new LiveWidgetMove(window,placement,savedHome,next);
                    Save();
                    if(refreshPlacementPage!=null)refreshPlacementPage();
                }
            }
            neighbors=new Rect[0];
        };
        surface.Unloaded+=(sender,args)=>{if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();};
    }
    void ResizeEdges(string id,Window w,Border shell,Placement pos){
        int x=0,y=0;Point start=new Point();double width=0,height=0,left=0,top=0;bool resizing=false;
        Action<Point> edges=delegate(Point pt){
            var side=ResizeEdgeDirections(pt,new Size(w.ActualWidth,w.ActualHeight));
            x=(int)side.X;y=(int)side.Y;
        };
        w.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(!w.IsMouseCaptured){
                if(pos.Locked||InteractiveResizeTarget(e.OriginalSource as DependencyObject)){w.Cursor=null;return;}edges(e.GetPosition(w));w.Cursor=x*y>0?Cursors.SizeNWSE:x*y<0?Cursors.SizeNESW:x!=0?Cursors.SizeWE:y!=0?Cursors.SizeNS:null;return;
            }
            if(!resizing)return;
            var now=w.PointToScreen(e.GetPosition(w));var delta=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(new Vector(now.X-start.X,now.Y-start.Y));
            if(Math.Abs(delta.X)+Math.Abs(delta.Y)<.5)return;
            if(WidgetKind(id)=="pulse"&&PulseUsesAnyFit(pos)){
                MakePulseSizeManual(pos);shell.Padding=new Thickness(20,12,20,14);
            }
            w.SizeToContent=SizeToContent.Manual;
            pos.Width=w.Width=Math.Max(w.MinWidth,width+x*delta.X);pos.Height=w.Height=Math.Max(w.MinHeight,height+y*delta.Y);
            if(x<0)w.Left=left+width-w.Width;if(y<0)w.Top=top+height-w.Height;
            e.Handled=true;
        };
        w.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if(pos.Locked||InteractiveResizeTarget(e.OriginalSource as DependencyObject))return;
            edges(e.GetPosition(w));if(x==0&&y==0)return;
            start=w.PointToScreen(e.GetPosition(w));width=w.ActualWidth;height=w.ActualHeight;left=w.Left;top=w.Top;resizing=w.CaptureMouse();e.Handled=resizing;
        };
        w.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(w.IsMouseCaptured){w.ReleaseMouseCapture();e.Handled=true;}};
        w.LostMouseCapture+=delegate(object sender,MouseEventArgs e){
            if(e.OriginalSource!=w||!resizing)return;
            resizing=false;
            // Relative edge movement preserves a saved home on a temporarily detached display.
            pos.X+=w.Left-left;pos.Y+=w.Top-top;Save();
        };
    }
    class Place {public long id{get;set;}public string name{get;set;}public string country{get;set;}public string admin1{get;set;}public string timezone{get;set;}public double latitude{get;set;}public double longitude{get;set;}public string caption;public override string ToString(){return caption;}}
    class PlaceList {public Place[] results{get;set;}}
    static async Task<Place[]> Places(string query,string lang){
        string url="https://geocoding-api.open-meteo.com/v1/search?count=8&language="+lang+"&name="+Uri.EscapeDataString(query);
        try{
            var data=await http.GetStringAsync(url);
            return new JavaScriptSerializer().Deserialize<PlaceList>(data).results??new Place[0];
        }catch(System.Net.Http.HttpRequestException){return null;}
        catch(TaskCanceledException){return null;}
    }
    Func<Place> CitySearch(Window w,StackPanel panel,TextBox input){
        var list=new ListBox {MaxHeight=155,Visibility=Visibility.Collapsed};panel.Children.Add(list);
        var hint=Label(p.Zone??"",12,Brushes.DarkSlateGray);panel.Children.Add(hint);
        var debounce=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};int revision=0;bool selecting=false;Place chosen=null;
        input.TextChanged+=delegate{if(selecting)return;revision++;chosen=null;debounce.Stop();list.Visibility=Visibility.Collapsed;hint.Text="";if(input.Text.Trim().Length>=2)debounce.Start();};
        debounce.Tick+=async delegate{
            debounce.Stop();int current=revision;string query=input.Text.Trim();hint.Text=L("Поиск…","Searching…");
            try{
                var hits=await Task.WhenAll(Places(query,"ru"),Places(query,"en"));if(current!=revision)return;
                var choices=new List<Place>();
                if(hits.All(a=>a==null)){hint.Text=L("Поиск недоступен. Проверьте подключение к сети.","Search is unavailable. Check your internet connection.");return;}
                foreach(var g in hits.Where(a=>a!=null).SelectMany(a=>a).GroupBy(t=>t.id)){
                    var t=g.First();t.caption=String.Join(" / ",g.Select(k=>k.name).Distinct())+"\n"+String.Join(" · ",new[]{t.admin1,t.country,t.timezone}.Where(v=>!String.IsNullOrEmpty(v)));choices.Add(t);
                }
                list.ItemsSource=choices;list.Visibility=ShowIf(choices.Count>0);hint.Text=choices.Count>0?L("Выберите город из списка","Choose a city from the list"):L("Совпадений нет","No matches");
            }catch(Exception){if(current==revision)hint.Text=L("Поиск недоступен. Измените запрос, чтобы повторить.","Search is unavailable. Edit the query to try again.");}
        };
        list.SelectionChanged+=delegate{var hit=list.SelectedItem as Place;if(hit==null)return;chosen=hit;selecting=true;input.Text=hit.name;selecting=false;list.Visibility=Visibility.Collapsed;hint.Text=hit.timezone;};
        w.Closed+=delegate{revision++;debounce.Stop();};return delegate{return chosen;};
    }
}

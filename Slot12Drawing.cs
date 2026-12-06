using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    const string DrawingKind="s12-drawing";
    const int DrawingMaxStrokes=160,DrawingMaxPoints=18000,DrawingMaxStrokePoints=2048,DrawingHistoryDepth=25,DrawingMaxBytes=80000;
    const uint DrawingMagic=0x31444c53; // SLD1: bounded, data-only vector format.
    readonly Dictionary<string,DrawingBoardState> drawingBoards=new Dictionary<string,DrawingBoardState>(StringComparer.Ordinal);
    const string DrawingHideDivider="drawing-hide-divider",DrawingHideToolbar="drawing-hide-toolbar";
    static readonly Color[] DrawingColors={
        Colors.Black,Color.FromRgb(86,88,92),Color.FromRgb(155,20,45),Color.FromRgb(234,49,60),Color.FromRgb(255,125,94),
        Color.FromRgb(255,209,113),Color.FromRgb(44,175,105),Color.FromRgb(22,169,215),Color.FromRgb(61,74,190),Color.FromRgb(145,74,172),
        Colors.White,Color.FromRgb(208,209,211),Color.FromRgb(188,129,96),Color.FromRgb(255,135,161),Color.FromRgb(245,193,51),
        Color.FromRgb(243,229,172),Color.FromRgb(120,237,182),Color.FromRgb(112,210,255),Color.FromRgb(117,151,187),Color.FromRgb(185,151,255)};
    static readonly Brush DrawingRibbonFill=ColorBrush("#242628"),DrawingRibbonLine=ColorBrush("#414449"),
        DrawingRibbonText=ColorBrush("#D4D6D9"),DrawingRibbonFocus=ColorBrush("#40BFF6"),DrawingRibbonSelected=ColorBrush("#263F4B");
    static readonly ControlTemplate DrawingFlatButton=(ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>"+
        "<Border Name='Face' CornerRadius='3' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'"+
        " BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>"+
        "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Face' Property='Background' Value='#363A3F'/></Trigger>"+
        "<Trigger Property='IsPressed' Value='True'><Setter TargetName='Face' Property='Background' Value='#41515A'/></Trigger>"+
        "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Face' Property='BorderBrush' Value='#40BFF6'/></Trigger>"+
        "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='Face' Property='Opacity' Value='.35'/></Trigger>"+
        "</ControlTemplate.Triggers></ControlTemplate>");
    enum DrawingTool { Pencil,Brush,Eraser,Picker,Line,Rectangle,Ellipse,Triangle,Diamond,Arrow,Text }
    struct DrawingPoint {
        public ushort X,Y;
        public DrawingPoint(ushort x,ushort y){X=x;Y=y;}
        public Point Scale(double w,double h){return new Point(X/65535d*w,Y/65535d*h);}
        public static DrawingPoint From(Point pt,double w,double h){
            return new DrawingPoint((ushort)Math.Round(Bound(pt.X/w,0,1)*65535),(ushort)Math.Round(Bound(pt.Y/h,0,1)*65535));
        }
    }
    sealed class DrawingMark {
        public readonly Color Color;
        public readonly byte Width;
        public readonly DrawingPoint[] Points;
        public readonly ushort Left,Top,Right,Bottom;
        public DrawingMark(Color color,byte width,DrawingPoint[] points){
            Color=color;Width=width;Points=points;
            Left=Top=UInt16.MaxValue;
            foreach(var point in points){
                Left=Math.Min(Left,point.X);Top=Math.Min(Top,point.Y);Right=Math.Max(Right,point.X);Bottom=Math.Max(Bottom,point.Y);
            }
        }
    }
    sealed class DrawingBoardState {
        public DrawingMark[] Marks=new DrawingMark[0];
        readonly List<DrawingMark[]> undo=new List<DrawingMark[]>(),redo=new List<DrawingMark[]>();
        public bool CanUndo{get{return undo.Count>0;}}
        public bool CanRedo{get{return redo.Count>0;}}
        public Color Ink=Colors.White,PreviousInk=Colors.Black;
        public DrawingTool LastShape=DrawingTool.Rectangle;
        public void SetInk(Color next){
            if(Ink!=next){PreviousInk=Ink;Ink=next;}
        }
        public byte Width=4;
        public DrawingTool Tool=DrawingTool.Brush;
        public string Text="";
        public bool CanAdd{get{return Marks.Length<DrawingMaxStrokes&&PointCount<DrawingMaxPoints;}}
        public int PointCount{get{return Marks.Sum(mark=>mark.Points.Length);}}
        public void Commit(DrawingMark[] before,DrawingMark[] after){
            if(Object.ReferenceEquals(before,after))return;
            undo.Add(before);if(undo.Count>DrawingHistoryDepth)undo.RemoveAt(0);redo.Clear();Marks=after;
        }
        public void Step(bool forward){
            var from=forward?redo:undo;var to=forward?undo:redo;
            if(from.Count==0)return;
            to.Add(Marks);Marks=from[from.Count-1];from.RemoveAt(from.Count-1);
        }
    }
    static string DrawingPath(string root,string id){
        return String.Equals(WidgetKind(id),DrawingKind,StringComparison.Ordinal)
            ?Path.Combine(root,"drawings",id+".ink"):null;
    }
    static DrawingMark[] DecodeDrawing(Stream source){
        if(source.Length<6||source.Length>DrawingMaxBytes)return null;
        try{
            using(var reader=new BinaryReader(source)){
                if(reader.ReadUInt32()!=DrawingMagic)return null;
                int count=reader.ReadUInt16(),points=0;if(count>DrawingMaxStrokes)return null;
                var result=new DrawingMark[count];
                for(int i=0;i<count;i++){
                    var color=Color.FromArgb(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                    byte width=reader.ReadByte();int length=reader.ReadUInt16();points+=length;
                    if(color.A!=255||width<1||width>24||length<1||length>DrawingMaxStrokePoints||points>DrawingMaxPoints||
                        source.Length-source.Position<length*4)return null;
                    var line=new DrawingPoint[length];
                    for(int j=0;j<length;j++)line[j]=new DrawingPoint(reader.ReadUInt16(),reader.ReadUInt16());
                    result[i]=new DrawingMark(color,width,line);
                }
                return source.Position==source.Length?result:null;
            }
        }catch(IOException){return null;}
    }
    static void EncodeDrawing(Stream target,DrawingMark[] drawing){
        using(var writer=new BinaryWriter(target)){
            writer.Write(DrawingMagic);writer.Write((ushort)drawing.Length);
            foreach(var stroke in drawing){
                writer.Write(stroke.Color.A);writer.Write(stroke.Color.R);writer.Write(stroke.Color.G);writer.Write(stroke.Color.B);
                writer.Write(stroke.Width);writer.Write((ushort)stroke.Points.Length);
                foreach(var pt in stroke.Points){writer.Write(pt.X);writer.Write(pt.Y);}
            }
        }
    }
    static DrawingMark[] ReadDrawing(string path){
        if(path==null||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return null;
        try{using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))return DecodeDrawing(input);}
        catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    static bool WriteDrawing(string path,DrawingMark[] drawing){
        if(path==null)return false;
        string directory=Path.GetDirectoryName(path),temp=null;
        try{
            var profileDir=Path.GetDirectoryName(directory);
            if(!DesktopWallpaperSource.NoReparsePoints(Path.GetDirectoryName(profileDir)))return false;
            if(Directory.Exists(profileDir)&&!DesktopWallpaperSource.NoReparsePoints(profileDir))return false;
            Directory.CreateDirectory(profileDir);
            if(Directory.Exists(directory)&&!DesktopWallpaperSource.NoReparsePoints(directory))return false;
            Directory.CreateDirectory(directory);
            if(!DesktopWallpaperSource.NoReparsePoints(directory)||(File.Exists(path)&&!DesktopWallpaperSource.NoReparsePoints(path)))return false;
            temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            using(var target=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))EncodeDrawing(target,drawing);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);temp=null;
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    sealed class DrawingInput : FrameworkElement {
        readonly DrawingBoardState board;
        readonly bool demo;
        DrawingMark[] before,erased,painted;
        DrawingGroup baseGeometry;
        Size paintedSize;
        readonly List<DrawingPoint> pending=new List<DrawingPoint>();
        Point start,last,lastInk;
        DrawingTool gestureTool;
        Color gestureInk;
        byte gestureWidth;
        bool active,erasing,stylusGesture;
        int maximumForMark;
        public Action Picked,NeedsText;
        public Action Changed,Limited;
        public DrawingInput(DrawingBoardState state,bool preview){
            board=state;demo=preview;Name="SlotDrawingCanvas";ClipToBounds=true;

            IsHitTestVisible=!demo;Focusable=!demo;Cursor=Cursors.Cross;
            MouseLeftButtonDown+=StartInk;MouseMove+=DragInk;MouseLeftButtonUp+=StopInk;
            StylusDown+=StartStylus;StylusMove+=DragStylus;StylusUp+=StopStylus;
            LostMouseCapture+=(sender,args)=>{if(!stylusGesture)Finish();};
            LostStylusCapture+=(sender,args)=>{if(stylusGesture)Finish();};
            Unloaded+=(sender,args)=>{Finish();if(IsMouseCaptured)ReleaseMouseCapture();if(IsStylusCaptured)ReleaseStylusCapture();};
        }
        public static void PaintMark(DrawingContext dc,Color color,byte width,IList<DrawingPoint> points,Size canvas){
            if(points.Count==0)return;
            var brush=new SolidColorBrush(color);brush.Freeze();
            var first=points[0].Scale(canvas.Width,canvas.Height);
            if(points.Count==1){dc.DrawEllipse(brush,null,first,width*.5,width*.5);return;}
            var pen=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};pen.Freeze();
            var shape=new StreamGeometry();
            using(var builder=shape.Open()){
                builder.BeginFigure(first,false,false);
                // Midpoint quadratics smooth hand motion without changing the saved vector format.
                // Repeated nodes, used by polygons, keep their exact sharp corners.
                Point prior=first;
                for(int i=1;i<points.Count;i++){
                    var current=points[i].Scale(canvas.Width,canvas.Height);
                    var midpoint=new Point((prior.X+current.X)*.5,(prior.Y+current.Y)*.5);
                    builder.QuadraticBezierTo(prior,midpoint,true,true);prior=current;
                }
                builder.LineTo(prior,true,false);
            }
            shape.Freeze();dc.DrawGeometry(null,pen,shape);
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            var view=RenderSize;
            if(view.Width<=0||view.Height<=0)return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(view));
            var marks=erased??board.Marks;
            if(baseGeometry==null||!Object.ReferenceEquals(painted,marks)||paintedSize!=view){
                baseGeometry=new DrawingGroup();
                using(var group=baseGeometry.Open())foreach(var mark in marks)PaintMark(group,mark.Color,mark.Width,mark.Points,view);
                baseGeometry.Freeze();painted=marks;paintedSize=view;
            }
            dc.DrawDrawing(baseGeometry);
            if(active&&!erasing)PaintMark(dc,gestureInk,gestureWidth,pending,view);
        }
        static bool MarkHits(DrawingMark mark,Point probe,Size view){
            double radius=7+mark.Width*.5,limit=radius*radius;
            if(probe.X+radius<mark.Left/65535d*view.Width||probe.X-radius>mark.Right/65535d*view.Width||
                probe.Y+radius<mark.Top/65535d*view.Height||probe.Y-radius>mark.Bottom/65535d*view.Height)return false;
            var last=mark.Points[0].Scale(view.Width,view.Height);
            if((probe-last).LengthSquared<=limit)return true;
            for(int i=1;i<mark.Points.Length;i++){
                var current=mark.Points[i].Scale(view.Width,view.Height);var segment=current-last;
                double length=segment.LengthSquared,projection=length<=0?0:Bound(Vector.Multiply(probe-last,segment)/length,0,1);
                if((probe-(last+segment*projection)).LengthSquared<=limit)return true;
                last=current;
            }
            return false;
        }
        void Erase(Point pt){
            var remaining=erased.Where(mark=>!MarkHits(mark,pt,RenderSize)).ToArray();
            if(remaining.Length!=erased.Length)erased=remaining;
        }
        static bool Freehand(DrawingTool tool){return tool==DrawingTool.Pencil||tool==DrawingTool.Brush;}
        static Point[] Shape(DrawingTool tool,Point a,Point b){
            if(tool==DrawingTool.Line)return new[]{a,b};
            var box=new Rect(a,b);double left=box.Left,top=box.Top,right=box.Right,bottom=box.Bottom;
            var center=new Point((left+right)*.5,(top+bottom)*.5);
            if(tool==DrawingTool.Ellipse)return Enumerable.Range(0,49).Select(i=>{
                double angle=i*Math.PI/24;return new Point(center.X+Math.Cos(angle)*box.Width*.5,center.Y+Math.Sin(angle)*box.Height*.5);
            }).ToArray();
            Point[] corners;
            if(tool==DrawingTool.Rectangle)corners=new[]{new Point(left,top),new Point(right,top),new Point(right,bottom),new Point(left,bottom),new Point(left,top)};
            else if(tool==DrawingTool.Triangle)corners=new[]{new Point(center.X,top),new Point(right,bottom),new Point(left,bottom),new Point(center.X,top)};
            else if(tool==DrawingTool.Diamond)corners=new[]{new Point(center.X,top),new Point(right,center.Y),new Point(center.X,bottom),new Point(left,center.Y),new Point(center.X,top)};
            else if(tool==DrawingTool.Arrow){
                var direction=b-a;double distance=direction.Length;
                if(distance<1)return new[]{a};
                direction.Normalize();var perpendicular=new Vector(-direction.Y,direction.X);double tip=Bound(distance*.32,4,22);
                corners=new[]{a,b,b-direction*tip+perpendicular*(tip*.57),b,b-direction*tip-perpendicular*(tip*.57)};
            }else return new[]{a,b};
            return corners.SelectMany(point=>new[]{point,point}).ToArray();
        }
        Point Clamp(Point sample){return new Point(Bound(sample.X,0,ActualWidth),Bound(sample.Y,0,ActualHeight));}
        void AddPending(Point sample){
            if(pending.Count>=maximumForMark){if(Limited!=null)Limited();return;}
            var pt=DrawingPoint.From(sample,ActualWidth,ActualHeight);
            if(pending.Count!=0&&pending[pending.Count-1].X==pt.X&&pending[pending.Count-1].Y==pt.Y)return;
            pending.Add(pt);
        }
        void Sample(Point sample,bool exactEnd=false){
            sample=Clamp(sample);
            if(erasing){
                var delta=sample-last;int steps=Math.Min(96,Math.Max(1,(int)Math.Ceiling(delta.Length/4)));
                for(int i=1;i<=steps;i++)Erase(last+delta*(i/(double)steps));
            }else if(Freehand(gestureTool)){
                if(pending.Count==0){AddPending(sample);lastInk=sample;}
                else{
                    // Interpolate gaps in irregular mouse events and retain actual coalesced pen points.
                    // Dense, short steps preserve consistent lines without locking a busy dispatcher.
                    var delta=sample-lastInk;
                    int steps=Math.Min(96,(int)Math.Floor(delta.Length/2));
                    var origin=lastInk;
                    if(steps>0)for(int i=1;i<=steps&&pending.Count<maximumForMark;i++){
                        AddPending(origin+delta*(i/(double)steps));lastInk=origin+delta*(i/(double)steps);
                    }
                    if(exactEnd&&pending.Count<maximumForMark){AddPending(sample);lastInk=sample;}
                    if(pending.Count>=maximumForMark&&Limited!=null)Limited();
                }
            }else{
                pending.Clear();foreach(var pt in Shape(gestureTool,start,sample).Take(maximumForMark))
                    pending.Add(DrawingPoint.From(Clamp(pt),ActualWidth,ActualHeight));
            }
            last=sample;InvalidateVisual();
        }
        public bool Begin(Point point){
            if(demo||active||ActualWidth<1||ActualHeight<1)return false;
            if(board.Tool==DrawingTool.Picker){
                var source=board.Marks.Reverse().FirstOrDefault(mark=>MarkHits(mark,point,RenderSize));
                if(source!=null){board.SetInk(source.Color);board.Tool=DrawingTool.Brush;if(Picked!=null)Picked();}
                return false;
            }
            if(board.Tool==DrawingTool.Text){PlaceText(point);return false;}
            gestureTool=board.Tool;erasing=gestureTool==DrawingTool.Eraser;
            if(!erasing&&!board.CanAdd){if(Limited!=null)Limited();return false;}
            gestureInk=board.Ink;gestureWidth=gestureTool==DrawingTool.Pencil?(byte)1:board.Width;
            before=board.Marks;erased=erasing?before:null;pending.Clear();
            maximumForMark=Math.Min(DrawingMaxStrokePoints,DrawingMaxPoints-board.PointCount);
            active=true;last=start=Clamp(point);Sample(start);
            return true;
        }
        public void AddPoint(Point pt,bool end=false){if(active)Sample(pt,end);}
        void StartInk(object sender,MouseButtonEventArgs e){
            if(stylusGesture||demo)return;
            e.Handled=true;
            if(Begin(e.GetPosition(this))){Focus();if(!CaptureMouse())Finish();}
        }
        void DragInk(object sender,MouseEventArgs e){
            if(!active||stylusGesture)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Finish();if(IsMouseCaptured)ReleaseMouseCapture();return;}
            Sample(e.GetPosition(this));e.Handled=true;
        }
        void StopInk(object sender,MouseButtonEventArgs e){
            if(!active||stylusGesture)return;
            Sample(e.GetPosition(this),true);Finish();if(IsMouseCaptured)ReleaseMouseCapture();e.Handled=true;
        }
        void ReadStylus(StylusEventArgs e,bool end){
            var points=e.GetStylusPoints(this);
            for(int i=0;i<points.Count;i++)Sample(points[i].ToPoint(),end&&i==points.Count-1);
        }
        void StartStylus(object sender,StylusDownEventArgs e){
            if(demo||active)return;
            e.Handled=true;
            if(Begin(e.GetPosition(this))){
                stylusGesture=true;Focus();
                if(!CaptureStylus()){Finish();return;}
                ReadStylus(e,false);
            }
        }
        void DragStylus(object sender,StylusEventArgs e){
            if(!active||!stylusGesture)return;
            ReadStylus(e,false);e.Handled=true;
        }
        void StopStylus(object sender,StylusEventArgs e){
            if(!active||!stylusGesture)return;
            ReadStylus(e,true);Finish();if(IsStylusCaptured)ReleaseStylusCapture();e.Handled=true;
        }
        void PlaceText(Point pt){
            string content=(board.Text??"").Trim();
            if(content.Length==0){if(NeedsText!=null)NeedsText();return;}
            if(!board.CanAdd){if(Limited!=null)Limited();return;}
            var origin=Clamp(pt);
            var formatted=new FormattedText(content,UiCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),Bound(14+board.Width,15,36),Brushes.Black,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var path=formatted.BuildGeometry(origin).GetFlattenedPathGeometry(.55,ToleranceType.Absolute);
            var contours=new List<DrawingMark>();
            int capacity=DrawingMaxPoints-board.PointCount;
            foreach(var figure in path.Figures){
                var points=new List<Point>{figure.StartPoint};
                foreach(var segment in figure.Segments){
                    var line=segment as LineSegment;var poly=segment as PolyLineSegment;
                    if(line!=null)points.Add(line.Point);else if(poly!=null)points.AddRange(poly.Points);
                }
                if(figure.IsClosed)points.Add(figure.StartPoint);
                if(points.Count<2)continue;
                if(points.Count>DrawingMaxStrokePoints||points.Count>capacity||board.Marks.Length+contours.Count>=DrawingMaxStrokes){
                    if(Limited!=null)Limited();return; // Preserve one atomic undo, never place half a word.
                }
                capacity-=points.Count;
                contours.Add(new DrawingMark(board.Ink,(byte)Math.Min(3,Math.Max(1,board.Width/3)),
                    points.Select(x=>DrawingPoint.From(Clamp(x),ActualWidth,ActualHeight)).ToArray()));
            }
            if(contours.Count==0)return;
            board.Commit(board.Marks,board.Marks.Concat(contours).ToArray());InvalidateVisual();
            if(Changed!=null)Changed();
        }
        public void Finish(){
            if(!active)return;
            active=false;stylusGesture=false;
            var after=erasing?erased:pending.Count==0?before:
                before.Concat(new[]{new DrawingMark(gestureInk,gestureWidth,pending.ToArray())}).ToArray();
            bool changed=!ReferenceEquals(before,after);
            board.Commit(before,after);before=erased=null;pending.Clear();InvalidateVisual();
            if(changed&&Changed!=null)Changed();
        }
    }
    void RegisterSlot12Drawing(Dictionary<string,Slot12Card> cards){
        cards[DrawingKind]=new Slot12Card{Id=DrawingKind,Ru="Доска для рисования",En="Drawing board",Icon="✎",Width=442,Height=268,
            DescriptionRu="Рисуй прямо на рабочем столе. Штрихи сохраняются только на этом ПК.",
            DescriptionEn="Draw directly on the desktop. Strokes stay on this PC.",
            Build=BuildDrawingBoard,Preview=draft=>DrawingBoardView(draft,null,true),
            Options=DrawingBoardOptions};
    }
    void DrawingBoardOptions(StackPanel host,Placement draft,Action redraw){
        var toolbar=Option(host,L("Показывать панель инструментов","Show the toolbar"),!CanvasFlag(draft,DrawingHideToolbar));
        toolbar.Name="DrawingToolbarVisibilityToggle";
        RoutedEventHandler show=(sender,args)=>{draft.Extra.Flags[DrawingHideToolbar]=toolbar.IsChecked!=true;if(redraw!=null)redraw();};
        toolbar.Checked+=show;toolbar.Unchecked+=show;
        var divider=Option(host,L("Разделительная линия под инструментами","Divider under the toolbar"),!CanvasFlag(draft,DrawingHideDivider));
        divider.Name="DrawingToolbarDividerToggle";
        RoutedEventHandler change=(sender,args)=>{draft.Extra.Flags[DrawingHideDivider]=divider.IsChecked!=true;if(redraw!=null)redraw();};
        divider.Checked+=change;divider.Unchecked+=change;
        host.Children.Add(GuideText(L("Инструменты находятся внутри доски. Для инструмента «Текст» впиши надпись и нажми на холст.",
            "The tools are inside the board. With the Text tool, type a label and click the canvas."),12,StudioMuted));
    }
    void BuildDrawingBoard(StackPanel host,Placement pos){
        var id=p.Layout.FirstOrDefault(entry=>Object.ReferenceEquals(entry.Value,pos)).Key;
        host.Children.Add(DrawingBoardView(pos,id,IsDesignPreview||IsDesignSelfTest||id==null));
    }
    static DrawingMark[] DemoDrawing(){
        var mist=Color.FromRgb(112,210,255);var sun=Color.FromRgb(255,209,113);
        var landscape=Enumerable.Range(0,81).Select(i=>DrawingPoint.From(new Point(.08+i*.011,.72+.085*Math.Sin(i*.165)+.04*Math.Sin(i*.33)),1,1)).ToArray();
        var circle=Enumerable.Range(0,35).Select(i=>DrawingPoint.From(new Point(.66+.075*Math.Cos(i*Math.PI/17),.36+.13*Math.Sin(i*Math.PI/17)),1,1)).ToArray();
        return new[]{new DrawingMark(mist,4,landscape),new DrawingMark(sun,4,circle)};
    }
    FrameworkElement DrawingBoardView(Placement pos,string id,bool demo){
        DrawingBoardState board;
        string path=demo?null:DrawingPath(folder,id);
        if(demo)board=new DrawingBoardState{Marks=DemoDrawing()};
        else if(!drawingBoards.TryGetValue(id,out board)){
            foreach(var old in drawingBoards.Keys.Where(key=>!p.Layout.ContainsKey(key)).ToArray())drawingBoards.Remove(old);
            board=new DrawingBoardState{Marks=ReadDrawing(path)??new DrawingMark[0]};drawingBoards[id]=board;
        }
        var grid=new Grid{Name="SlotDrawingBoard",ClipToBounds=true,Height=demo?176:222};
        var frame=new Border{Child=grid,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
            BorderBrush=ColorBrush("#546F85"),Background=ColorBrush("#3823364B"),ClipToBounds=true};
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var tools=new WrapPanel{Name="DrawingToolbar",Margin=new Thickness(3,0,3,1)};
        var compact=new StackPanel{Name="DrawingCompactToolbar",Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed,Margin=new Thickness(4,0,4,0)};
        var ribbonBody=new Grid();ribbonBody.Children.Add(tools);ribbonBody.Children.Add(compact);
        var ribbon=new Border{Name="DrawingRibbonSurface",Child=ribbonBody,Background=DrawingRibbonFill,Padding=new Thickness(0,2,0,0)};
        grid.Children.Add(MarkWidgetMoveRole(ribbon,"widget-controls"));
        var divider=new Border{Name="DrawingToolbarDivider",Height=1,
            Background=DrawingRibbonLine,Visibility=ShowIf(!CanvasFlag(pos,DrawingHideDivider)),IsHitTestVisible=false};
        Grid.SetRow(divider,1);grid.Children.Add(divider);
        var textInput=new TextBox{Name="DrawingTextInput",MaxLength=32,Visibility=Visibility.Collapsed,
            Margin=new Thickness(5,2,5,4),Text=board.Text,ToolTip=L("Впиши надпись и нажми на холст","Type a label and click the canvas")};
        AutomationProperties.SetName(textInput,L("Контурный текст","Outline text"));
        textInput.TextChanged+=(sender,args)=>board.Text=textInput.Text;
        Grid.SetRow(textInput,2);grid.Children.Add(textInput);
        var canvas=new DrawingInput(board,demo);
        AutomationProperties.SetName(canvas,L("Полотно для рисования","Drawing canvas"));
        var surround=new Border{Child=canvas,Background=Brushes.Transparent,ClipToBounds=true,Padding=new Thickness(3)};
        Grid.SetRow(surround,3);grid.Children.Add(MarkWidgetMoveRole(surround,"widget-graphic"));
        var status=Label("",10,StudioMuted);status.Margin=new Thickness(4,0,4,2);status.Visibility=Visibility.Collapsed;
        status.TextWrapping=TextWrapping.Wrap;Grid.SetRow(status,4);grid.Children.Add(MarkWidgetMoveRole(status,"widget-status"));
        Action<string> announce=message=>{status.Text=message;status.Visibility=ShowIf(!String.IsNullOrEmpty(message));};
        Action save=()=>{if(!demo)announce(WriteDrawing(path,board.Marks)?"":
            L("Не удалось сохранить рисунок. Он пока открыт на доске.","Couldn't save the drawing. It is still open on the board."));};
        canvas.Limited=()=>announce(L("Доска заполнена. Сотри часть штрихов, чтобы продолжить.","The board is full. Erase some strokes to keep drawing."));
        Action sync=null;
        Action<bool> history=forward=>{canvas.Finish();board.Step(forward);canvas.InvalidateVisual();save();if(sync!=null)sync();};
        var drawing=DrawingRibbonGroup(tools,"DrawingGroupTools",L("Инструменты","Tools"),true);
        var brushes=DrawingRibbonGroup(tools,"DrawingGroupBrushes",L("Кисти","Brushes"));
        var shapes=DrawingRibbonGroup(tools,"DrawingGroupShapes",L("Фигуры","Shapes"));
        var actions=DrawingRibbonGroup(tools,"DrawingGroupActions",L("Действия","Actions"));
        var colors=DrawingRibbonGroup(tools,"DrawingGroupColors",L("Цвета","Colors"));
        var penGrid=new UniformGrid{Columns=2,Rows=2,Width=44,Height=38};drawing.Children.Add(penGrid);
        const string eraserIcon="M2,9 L8,3 Q9,2 10,3 L14,7 Q15,8 14,9 L9,14 6,14 2,10 Z M5,6 L12,12";
        const string moreIcon="M3,8 L3.2,8 M8,8 L8.2,8 M13,8 L13.2,8";
        const string pencilIcon="M2,13 L3,10 11,2 14,5 6,13 2,14 Z M9,4 L12,7";
        const string brushIcon="M5,2 L12,2 12,7 Q11,11 8.5,15 Q6,11 5,7 Z M5,6 L12,6 M7,3 L7,6 M9,3 L9,6 M11,3 L11,6";
        const string rectangleIcon="M2,3 L14,3 14,13 2,13 Z";
        const string paletteIcon="M8,2 C14,2 16,9 12,10 L10,10 Q8,10 9,12 Q10,15 7,14 C0,14 0,2 8,2 Z M4,7 L4.5,7 M6,4.5 L6.5,4.5 M9,4.5 L9.5,4.5 M12,6.5 L12.5,6.5";
        var traced=new Dictionary<DrawingTool,Button>();
        Action<DrawingTool> select=tool=>{
            canvas.Finish();board.Tool=tool;
            if(sync!=null)sync();
            if(tool==DrawingTool.Text&&!demo)textInput.Focus();
        };
        Action<DrawingTool,string,string,Brush> addTool=(tool,caption,geometry,ink)=>{
            var button=DrawingButton(penGrid,caption,geometry,()=>select(tool),ink);
            button.Name="DrawingTool"+tool;traced[tool]=MarkWidgetMoveRole(button,IndexedMoveRole("widget-action-",(int)tool));
        };
        addTool(DrawingTool.Pencil,L("Карандаш","Pencil"),pencilIcon,ColorBrush("#FFD69B"));
        addTool(DrawingTool.Text,L("Контурный текст","Outline text"),"M2,14 L8,2 14,14 M5,10 L11,10",DrawingRibbonText);
        addTool(DrawingTool.Eraser,L("Ластик: убрать штрих","Eraser: remove stroke"),eraserIcon,ColorBrush("#FFC0B4"));
        addTool(DrawingTool.Picker,L("Пипетка: взять цвет со штриха","Eyedropper: pick a stroke color"),
            "M3,10 L9,4 M8,3 L13,8 M4,12 L2,14 2,11 9,4 M9,4 L11,2 Q13,1 14,2 Q15,3 14,5 L12,7 6,13 4,12",ColorBrush("#8ED9F8"));

        var brushButton=DrawingDropButton(brushes,"DrawingToolBrush",L("Кисть и толщина","Brush and size"),brushIcon,31);
        traced[DrawingTool.Brush]=MarkWidgetMoveRole(brushButton,IndexedMoveRole("widget-action-",1));
        var brushMenu=DrawingPanelMenu(brushButton,"DrawingBrushMenu");
        foreach(byte width in new byte[]{2,4,7,12,18,24}){
            byte choice=width;
            var item=DrawingMenuItem(brushMenu,width+" px",brushIcon,()=>{
                board.Width=choice;select(DrawingTool.Brush);
            });
            item.Name="DrawingBrushSize"+width;
        }
        var brushLabel=new TextBlock{Foreground=DrawingRibbonText,FontSize=8,Margin=new Thickness(1,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        ((StackPanel)((StackPanel)brushButton.Content).Children[1]).Children.Insert(0,brushLabel);
        var shapeButton=DrawingDropButton(shapes,"DrawingShapeMenuButton",L("Выбрать фигуру","Choose a shape"),rectangleIcon,33);
        MarkWidgetMoveRole(shapeButton,IndexedMoveRole("widget-action-",4));
        var shapeMenu=DrawingPanelMenu(shapeButton,"DrawingShapesMenu");
        var shapeIcons=new Dictionary<DrawingTool,string>();
        Action<DrawingTool,string,string> addShape=(tool,name,geometry)=>{
            shapeIcons[tool]=geometry;
            var item=DrawingMenuItem(shapeMenu,name,geometry,()=>{board.LastShape=tool;select(tool);});
            item.Name="DrawingTool"+tool;
        };
        addShape(DrawingTool.Line,L("Линия","Line"),"M2,13 L14,3");
        addShape(DrawingTool.Rectangle,L("Прямоугольник","Rectangle"),rectangleIcon);
        addShape(DrawingTool.Ellipse,L("Овал","Ellipse"),"M2,8 C2,1.3 14,1.3 14,8 C14,14.7 2,14.7 2,8 Z");
        addShape(DrawingTool.Triangle,L("Треугольник","Triangle"),"M8,3 L14,13 2,13 Z");
        addShape(DrawingTool.Diamond,L("Ромб","Diamond"),"M8,2 L14,8 8,14 2,8 Z");
        addShape(DrawingTool.Arrow,L("Стрелка","Arrow"),"M2,8 L14,8 M10,4 L14,8 10,12");
        // Current and previous colors are usable swatches, not decorative duplicates.
        var colorRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        colors.Children.Add(colorRow);
        var pair=new StackPanel{Margin=new Thickness(0,0,4,0)};colorRow.Children.Add(pair);
        var spots=new UniformGrid{Columns=10,Rows=2,VerticalAlignment=VerticalAlignment.Center};colorRow.Children.Add(spots);
        Action<Color> setInk=ink=>{
            board.SetInk(ink);
            if(board.Tool==DrawingTool.Eraser||board.Tool==DrawingTool.Picker)board.Tool=DrawingTool.Brush;
            if(sync!=null)sync();
        };
        var current=new Border{Name="DrawingCurrentColor",Width=14,Height=14,CornerRadius=new CornerRadius(8),
            BorderBrush=DrawingRibbonFocus,BorderThickness=new Thickness(1),Margin=new Thickness(2,2,2,0)};
        pair.Children.Add(current);
        var previous=DrawingControl(pair,"DrawingPreviousColor",L("Вернуть предыдущий цвет","Switch to previous color"),16,16,()=>setInk(board.PreviousInk));
        var lastColor=new Border{Width=11,Height=11,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=DrawingRibbonLine};
        previous.Content=lastColor;
        string[] labels={
            L("Чёрный","Black"),L("Серый","Gray"),L("Бордовый","Burgundy"),L("Красный","Red"),L("Коралловый","Coral"),
            L("Тёплый жёлтый","Warm yellow"),L("Зелёный","Green"),L("Бирюзовый","Cyan"),L("Синий","Blue"),L("Фиолетовый","Purple"),
            L("Белый","White"),L("Светло-серый","Light gray"),L("Песочный","Sand"),L("Розовый","Pink"),L("Жёлтый","Yellow"),
            L("Кремовый","Cream"),L("Мятный","Mint"),L("Голубой","Sky blue"),L("Серо-синий","Slate blue"),L("Лавандовый","Lavender")};
        var swatches=new List<Border>();
        for(int i=0;i<DrawingColors.Length;i++){
            int choice=i;
            var button=DrawingControl(spots,"DrawingSwatch"+i,labels[i],13,16,()=>setInk(DrawingColors[choice]));
            var swatch=new Border{Width=10,Height=10,Background=FrozenTone(DrawingColors[i]),
                CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=DrawingRibbonLine};
            button.Content=swatch;swatches.Add(swatch);
            int indexed=i<8?14+i:24+i;
            MarkWidgetMoveRole(button,IndexedMoveRole("widget-action-",indexed));
        }
        var palette=DrawingButton(colorRow,L("Свой цвет","Custom color"),paletteIcon,()=>{},ColorBrush("#A6D8F4"));
        palette.Width=21;palette.Height=27;palette.Name="DrawingCustomColor";palette.Margin=new Thickness(3,0,0,0);
        palette.VerticalAlignment=VerticalAlignment.Center;
        MarkWidgetMoveRole(palette,IndexedMoveRole("widget-action-",22));
        var colorFields=new StackPanel{Width=326,Margin=new Thickness(9,2,9,7)};
        var custom=new TextBox{Name="DrawingColorInput",Margin=new Thickness(0,6,0,3),MaxLength=36,
            ToolTip=L("Введите HEX или RGB","Enter HEX or RGB")};
        AutomationProperties.SetName(custom,L("Цвет кисти HEX или RGB","Brush color HEX or RGB"));
        var colorPopup=new Popup{Name="DrawingColorPopup",PlacementTarget=palette,Placement=PlacementMode.Bottom,AllowsTransparency=true,StaysOpen=false,VerticalOffset=4,
            Child=new Border{Background=DrawingRibbonFill,BorderBrush=DrawingRibbonLine,CornerRadius=new CornerRadius(6),
                BorderThickness=new Thickness(1),Child=colorFields}};
        grid.Children.Add(colorPopup);
        custom.TextChanged+=(sender,args)=>{
            if(!colorPopup.IsOpen)return;
            var hex=NormalizeColorInput(custom.Text);
            if(hex!=null)setInk(ColorBrush(hex).Color);
        };
        custom.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter&&NormalizeColorInput(custom.Text)!=null){colorPopup.IsOpen=false;args.Handled=true;}};
        Action<Button> openColor=anchor=>{
            if(colorPopup.IsOpen){colorPopup.IsOpen=false;return;}
            colorPopup.PlacementTarget=anchor;
            custom.Text=ColorHex(board.Ink);
            if(colorFields.Children.Count==0){
                colorFields.Children.Add(custom);StudioColorPicker(colorFields,custom,()=>colorPopup.IsOpen=false,()=>FrozenTone(board.Ink));
            }
            colorPopup.IsOpen=true;
        };
        palette.Click+=(s,e)=>openColor(palette);
        grid.Unloaded+=(s,e)=>colorPopup.IsOpen=false;

        var actionGrid=new UniformGrid{Columns=2,Rows=2,Width=43,Height=38};actions.Children.Add(actionGrid);
        var undo=DrawingButton(actionGrid,L("Отменить","Undo"),"M6,3 L2,7 6,11 M2,7 L10,7 Q14,7 14,11 L14,13",()=>history(false),DrawingRibbonText);
        var redo=DrawingButton(actionGrid,L("Повторить","Redo"),"M10,3 L14,7 10,11 M14,7 L6,7 Q2,7 2,11 L2,13",()=>history(true),DrawingRibbonText);
        undo.Name="DrawingUndo";redo.Name="DrawingRedo";
        MarkWidgetMoveRole(undo,IndexedMoveRole("widget-action-",11));MarkWidgetMoveRole(redo,IndexedMoveRole("widget-action-",12));
        var clear=DrawingButton(actionGrid,L("Очистить доску (можно отменить)","Clear board (can undo)"),"M3,5 L13,5 M6,5 L6,3 10,3 10,5 M4,5 L5,14 11,14 12,5 M7,7 L7,12 M9,7 L9,12",()=>{
            canvas.Finish();if(board.Marks.Length==0)return;board.Commit(board.Marks,new DrawingMark[0]);canvas.InvalidateVisual();save();if(sync!=null)sync();
        },DrawingRibbonText);
        clear.Name="DrawingClear";MarkWidgetMoveRole(clear,IndexedMoveRole("widget-action-",13));
        var compactBrush=DrawingButton(compact,L("Кисть","Brush"),brushIcon,()=>select(DrawingTool.Brush),DrawingRibbonText);
        var compactEraser=DrawingButton(compact,L("Ластик","Eraser"),eraserIcon,()=>select(DrawingTool.Eraser),ColorBrush("#FFC0B4"));
        var compactColor=DrawingControl(compact,"DrawingCompactColor",L("Текущий цвет кисти: изменить","Current brush color: change"),34,30,()=>{});
        var compactInk=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=DrawingRibbonFocus};
        compactColor.Content=compactInk;compactColor.Click+=(s,e)=>openColor(compactColor);
        compactBrush.Name="DrawingCompactBrush";compactEraser.Name="DrawingCompactEraser";
        var more=DrawingButton(compact,L("Ещё","More"),moreIcon,()=>{},DrawingRibbonText);
        more.Name="DrawingCompactMore";
        foreach(var b in new[]{compactBrush,compactEraser,more}){b.Width=34;b.Height=30;}
        more.Content=new TextBlock{Text=L("Ещё","More"),FontSize=10};
        var extraMenu=DrawingPanelMenu(more,"DrawingCompactMoreMenu");
        Action<Button> invoke=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Action<MenuItem> invokeMenu=m=>m.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var overflowPencil=DrawingMenuItem(extraMenu,L("Карандаш","Pencil"),pencilIcon,()=>select(DrawingTool.Pencil));
        var overflowPicker=DrawingMenuItem(extraMenu,L("Пипетка","Eyedropper"),
            "M3,10 L9,4 M8,3 L13,8 M4,12 L2,14 2,11 9,4 M9,4 L11,2 Q13,1 14,2 Q15,3 14,5 L12,7 6,13 4,12",()=>select(DrawingTool.Picker));
        var overflowText=DrawingMenuItem(extraMenu,L("Контурный текст","Outline text"),"M2,14 L8,2 14,14 M5,10 L11,10",()=>select(DrawingTool.Text));
        Func<string,MenuItem> overflowGroup=label=>{
            var group=new MenuItem{Header=label,Foreground=DrawingRibbonText,Background=DrawingRibbonFill};extraMenu.Items.Add(group);return group;
        };
        Action<MenuItem,ContextMenu> copyMenu=(target,source)=>{
            foreach(var prior in source.Items.OfType<MenuItem>()){
                var action=prior;
                var entry=new MenuItem{Name=prior.Name,Header=prior.Header,IsCheckable=true,Foreground=DrawingRibbonText,Background=DrawingRibbonFill};
                entry.Click+=(sender,args)=>invokeMenu(action);target.Items.Add(entry);
            }
        };
        var overflowSizes=overflowGroup(L("Толщина кисти","Brush size"));copyMenu(overflowSizes,brushMenu);
        var overflowShapes=overflowGroup(L("Фигуры","Shapes"));copyMenu(overflowShapes,shapeMenu);
        var overflowColors=overflowGroup(L("Палитра","Palette"));
        for(int i=0;i<DrawingColors.Length;i++){
            int choice=i;
            var entry=new MenuItem{Header=labels[i],IsCheckable=true,Foreground=DrawingRibbonText,Background=DrawingRibbonFill,
                Icon=new Border{Width=12,Height=12,Background=FrozenTone(DrawingColors[i]),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=DrawingRibbonLine}};
            entry.Click+=(sender,args)=>setInk(DrawingColors[choice]);overflowColors.Items.Add(entry);
        }
        var previousColor=new MenuItem{Header=L("Предыдущий цвет","Previous color"),Foreground=DrawingRibbonText,Background=DrawingRibbonFill};
        previousColor.Click+=(sender,args)=>setInk(board.PreviousInk);overflowColors.Items.Add(previousColor);
        extraMenu.Items.Add(new Separator());
        var overflowUndo=DrawingMenuItem(extraMenu,L("Отменить","Undo"),"M6,3 L2,7 6,11 M2,7 L10,7 Q14,7 14,11 L14,13",()=>invoke(undo));
        var overflowRedo=DrawingMenuItem(extraMenu,L("Повторить","Redo"),"M10,3 L14,7 10,11 M14,7 L6,7 Q2,7 2,11 L2,13",()=>invoke(redo));
        var overflowClear=DrawingMenuItem(extraMenu,L("Очистить доску (можно отменить)","Clear board (can undo)"),"M3,5 L13,5 M4,5 L5,14 11,14 12,5",()=>invoke(clear));
        foreach(var item in new[]{overflowUndo,overflowRedo,overflowClear})item.IsCheckable=false;
        var restore=new Grid{Name="DrawingRestoreToolbarHost",VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,4,4,0)};
        Grid.SetRow(restore,3);grid.Children.Add(restore);
        var restoreButton=DrawingButton(restore,L("Показать инструменты","Show tools"),"M2,4 L14,4 M2,8 L14,8 M2,12 L14,12",()=>{},DrawingRibbonText);
        restoreButton.Name="DrawingShowToolbar";restoreButton.Width=26;restoreButton.Height=24;restoreButton.Background=DrawingRibbonFill;
        Action fitTools=()=>{};
        Action<bool> setToolbarHidden=hidden=>{
            pos.Extra.Flags[DrawingHideToolbar]=hidden;
            fitTools();
            if(sync!=null)sync();
            if(!demo)Save();
        };
        restoreButton.Click+=(sender,args)=>setToolbarHidden(false);
        var hideButton=DrawingButton(actionGrid,L("Скрыть инструменты","Hide tools"),"M2,6 L8,11 14,6",()=>setToolbarHidden(true),DrawingRibbonText);
        hideButton.Name="DrawingHideToolbar";
        var menuHide=DrawingMenuItem(extraMenu,L("Скрыть инструменты","Hide tools"),"M2,6 L8,11 14,6",()=>setToolbarHidden(true));menuHide.IsCheckable=false;
        menuHide.Name="DrawingCompactHideToolbar";
        tools.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
        var fullToolbarWidth=tools.DesiredSize.Width+1;
        fitTools=()=>{
            bool hidden=CanvasFlag(pos,DrawingHideToolbar);
            bool narrow=grid.ActualWidth>0&&grid.ActualWidth<fullToolbarWidth;
            ribbon.Visibility=ShowIf(!hidden);tools.Visibility=ShowIf(!hidden&&!narrow);compact.Visibility=ShowIf(!hidden&&narrow);
            divider.Visibility=ShowIf(!hidden&&!CanvasFlag(pos,DrawingHideDivider));restore.Visibility=ShowIf(hidden);
            if(hidden){extraMenu.IsOpen=false;colorPopup.IsOpen=false;}
            else if(colorPopup.IsOpen&&colorPopup.PlacementTarget!=(narrow?compactColor:palette))colorPopup.IsOpen=false;
            if(!narrow)extraMenu.IsOpen=false;
        };
        grid.SizeChanged+=(sender,args)=>fitTools();
        canvas.Picked=()=>{if(sync!=null)sync();};
        canvas.NeedsText=()=>{textInput.Focus();announce(L("Сначала впиши надпись под инструментами.","Type your label under the tools first."));};
        sync=()=>{
            foreach(var entry in traced)DrawingSelected(entry.Value,board.Tool==entry.Key);
            DrawingSelected(shapeButton,shapeIcons.ContainsKey(board.Tool));
            var shapeGlyph=(System.Windows.Shapes.Path)((StackPanel)shapeButton.Content).Children[0];
            string selectedShape=shapeIcons[board.LastShape];
            if(!Equals(shapeGlyph.Tag,selectedShape)){shapeGlyph.Data=Geometry.Parse(selectedShape);shapeGlyph.Tag=selectedShape;}
            brushLabel.Text=board.Width.ToString(UiCulture);
            foreach(var item in brushMenu.Items.OfType<MenuItem>())item.IsChecked=item.Name=="DrawingBrushSize"+board.Width;
            foreach(var item in shapeMenu.Items.OfType<MenuItem>())item.IsChecked=item.Name=="DrawingTool"+board.LastShape;
            current.Background=FrozenTone(board.Ink);lastColor.Background=FrozenTone(board.PreviousInk);
            canvas.Cursor=board.Tool==DrawingTool.Text?Cursors.IBeam:board.Tool==DrawingTool.Eraser?Cursors.Arrow:Cursors.Cross;
            textInput.Visibility=ShowIf(board.Tool==DrawingTool.Text&&!CanvasFlag(pos,DrawingHideToolbar));
            compactInk.Background=current.Background;
            DrawingSelected(compactBrush,board.Tool==DrawingTool.Brush);DrawingSelected(compactEraser,board.Tool==DrawingTool.Eraser);
            overflowPencil.IsChecked=board.Tool==DrawingTool.Pencil;overflowPicker.IsChecked=board.Tool==DrawingTool.Picker;overflowText.IsChecked=board.Tool==DrawingTool.Text;
            foreach(var item in overflowSizes.Items.OfType<MenuItem>())item.IsChecked=item.Name=="DrawingBrushSize"+board.Width;
            foreach(var item in overflowShapes.Items.OfType<MenuItem>())item.IsChecked=item.Name=="DrawingTool"+board.LastShape;
            for(int i=0;i<DrawingColors.Length;i++)((MenuItem)overflowColors.Items[i]).IsChecked=board.Ink==DrawingColors[i];
            overflowUndo.IsEnabled=board.CanUndo;overflowRedo.IsEnabled=board.CanRedo;overflowClear.IsEnabled=board.Marks.Length>0;
            undo.IsEnabled=board.CanUndo;redo.IsEnabled=board.CanRedo;clear.IsEnabled=board.Marks.Length>0;
            for(int i=0;i<swatches.Count;i++){
                bool selected=board.Ink==DrawingColors[i];
                swatches[i].BorderBrush=selected?DrawingRibbonFocus:DrawingRibbonLine;
                swatches[i].BorderThickness=new Thickness(selected?1.5:1);
            }
        };
        fitTools();sync();canvas.Changed=()=>{save();sync();};
        grid.PreviewKeyDown+=(sender,args)=>{
            if(demo||textInput.IsKeyboardFocusWithin||(Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            if(args.Key==Key.Z){history((Keyboard.Modifiers&ModifierKeys.Shift)!=0);args.Handled=true;}
            else if(args.Key==Key.Y){history(true);args.Handled=true;}
        };
        if(demo){ribbon.IsHitTestVisible=false;restore.IsHitTestVisible=false;foreach(var button in DraftPreviewNodes(grid).OfType<Button>())button.Focusable=false;}
        else{
            Border shell=null;StackPanel content=null;
            Action fit=()=>{
                if(shell!=null&&content!=null&&shell.ActualHeight>0){
                    double room=shell.ActualHeight-shell.Padding.Top-shell.Padding.Bottom-shell.BorderThickness.Top-shell.BorderThickness.Bottom;
                    double height=Math.Max(54,Math.Min(1200,room/Math.Max(.05,ContentZoom(content))-3));
                    if(Math.Abs(grid.Height-height)>.9)grid.Height=height;
                }
            };
            SizeChangedEventHandler sizeChanged=(sender,args)=>fit();
            grid.Loaded+=(sender,args)=>{
                var window=Window.GetWindow(grid);shell=window==null?null:window.Content as Border;
                content=shell==null?null:shell.Child as StackPanel;if(shell!=null)shell.SizeChanged+=sizeChanged;fit();
            };
            grid.Unloaded+=(sender,args)=>{if(shell!=null)shell.SizeChanged-=sizeChanged;shell=null;content=null;};
        }
        frame.Name="SlotDrawingBoard";
        grid.Name="DrawingRibbonGrid";
        return frame;
    }
    static Border DrawingRibbonSection(WrapPanel ribbon,string name,string heading,bool first,StackPanel content){
        var section=new Grid();section.RowDefinitions.Add(new RowDefinition{Height=new GridLength(39)});
        section.RowDefinitions.Add(new RowDefinition{Height=new GridLength(13)});
        section.Children.Add(content);
        var label=new TextBlock{Text=heading,FontSize=8.5,Foreground=DrawingRibbonText,HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        Grid.SetRow(label,1);section.Children.Add(label);
        var wrap=new Border{Name=name,Child=section,Padding=new Thickness(5,0,5,0),
            BorderBrush=DrawingRibbonLine,BorderThickness=new Thickness(first?0:1,0,0,0),Margin=new Thickness(0,0,0,1)};
        ribbon.Children.Add(wrap);
        return wrap;
    }
    static StackPanel DrawingRibbonGroup(WrapPanel ribbon,string name,string heading,bool first=false){
        var content=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        DrawingRibbonSection(ribbon,name,heading,first,content);
        return content;
    }
    static Button DrawingControl(Panel host,string name,string caption,double width,double height,Action action){
        var button=new Button{Name=name,Template=DrawingFlatButton,Background=Brushes.Transparent,Foreground=DrawingRibbonText,
            BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(1),Padding=new Thickness(0),Width=width,Height=height,
            ToolTip=caption,Cursor=Cursors.Hand};
        AutomationProperties.SetName(button,caption);button.Click+=(s,e)=>action();host.Children.Add(button);return button;
    }
    static System.Windows.Shapes.Path DrawingGlyph(string geometry,Brush ink,double size){
        var shape=new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),Stroke=ink,Width=size,Height=size,
            Stretch=Stretch.Uniform,StrokeThickness=1.35,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,HorizontalAlignment=HorizontalAlignment.Center};
        return shape;
    }
    static Button DrawingButton(Panel host,string caption,string geometry,Action action,Brush ink){
        var b=DrawingControl(host,"",caption,21,19,action);
        b.Content=DrawingGlyph(geometry,ink,13);return b;
    }
    static Button DrawingDropButton(Panel host,string name,string caption,string geometry,double width){
        var b=DrawingControl(host,name,caption,width,36,()=>{});
        var icons=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        icons.Children.Add(DrawingGlyph(geometry,DrawingRibbonText,15));
        var extras=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,3,0,0)};
        extras.Children.Add(DrawingGlyph("M1,3 L5,7 9,3",DrawingRibbonText,6));
        icons.Children.Add(extras);b.Content=icons;
        return b;
    }
    static ContextMenu DrawingPanelMenu(Button anchor,string name){
        var menu=new ContextMenu{Name=name,PlacementTarget=anchor,Placement=PlacementMode.Bottom,
            Background=DrawingRibbonFill,Foreground=DrawingRibbonText,BorderBrush=DrawingRibbonLine};
        anchor.ContextMenu=menu;
        anchor.Click+=(s,e)=>menu.IsOpen=!menu.IsOpen;
        return menu;
    }
    static MenuItem DrawingMenuItem(ContextMenu menu,string caption,string geometry,Action click){
        var item=new MenuItem{Header=caption,Foreground=DrawingRibbonText,Icon=DrawingGlyph(geometry,DrawingRibbonText,14),
            Background=DrawingRibbonFill,IsCheckable=true};
        item.Click+=(s,e)=>click();menu.Items.Add(item);return item;
    }
    static void DrawingSelected(Button button,bool selected){
        button.Background=selected?DrawingRibbonSelected:Brushes.Transparent;
        button.BorderBrush=selected?DrawingRibbonFocus:Brushes.Transparent;
        AutomationProperties.SetItemStatus(button,selected?L("Выбрано","Selected"):"");
    }
    void CheckSlot12Drawing(){
        var demo=DemoDrawing();
        byte[] raw;using(var stream=new MemoryStream()){EncodeDrawing(stream,demo);raw=stream.ToArray();}
        var read=DecodeDrawing(new MemoryStream(raw));
        CheckStudio(read!=null&&read.Length==2&&read[0].Color==demo[0].Color&&read[0].Points[4].X==demo[0].Points[4].X&&
            DecodeDrawing(new MemoryStream(raw.Take(raw.Length-1).ToArray()))==null&&
            DecodeDrawing(new MemoryStream(new byte[DrawingMaxBytes+1]))==null,
            "Drawing format round-trips real strokes and rejects damaged or oversized data");
        var scratch=Path.Combine(Path.GetTempPath(),"Slot-Drawing-Fixture-"+Guid.NewGuid().ToString("N"));
        var drawingFile=DrawingPath(scratch,DrawingKind);
        try{
            CheckStudio(WriteDrawing(drawingFile,demo)&&ReadDrawing(drawingFile).Length==2&&
                WriteDrawing(drawingFile,new DrawingMark[0])&&ReadDrawing(drawingFile).Length==0,
                "Drawing files create and atomically replace an isolated local board");
        }finally{
            if(File.Exists(drawingFile))File.Delete(drawingFile);
            var fixtureDirectory=Path.GetDirectoryName(drawingFile);if(Directory.Exists(fixtureDirectory))Directory.Delete(fixtureDirectory);
            if(Directory.Exists(scratch))Directory.Delete(scratch);
        }
        var state=new DrawingBoardState();var blank=state.Marks;
        state.Commit(blank,demo);state.Step(false);
        CheckStudio(state.Marks.Length==0&&state.CanRedo,"Drawing undo restores the exact earlier canvas");
        state.Step(true);CheckStudio(state.Marks.Length==2&&state.CanUndo,"Drawing redo restores the recorded strokes");
        var sample=DrawingPoint.From(new Point(120,40),240,160).Scale(480,320);
        CheckStudio(Math.Abs(sample.X-240)<.01&&Math.Abs(sample.Y-80)<.01&&DrawingPath(folder,"s12-drawing~../../elsewhere")==null,
            "Drawing resizes normalized points and rejects paths not derived from widget IDs");
        var strokes=new DrawingBoardState{Tool=DrawingTool.Brush};
        var fixture=new DrawingInput(strokes,false);
        fixture.Measure(new Size(300,120));fixture.Arrange(new Rect(0,0,300,120));fixture.UpdateLayout();
        CheckStudio(fixture.Begin(new Point(18,30)),"Board stroke starts inside its interactive canvas");
        fixture.AddPoint(new Point(250,30),true);fixture.Finish();
        CheckStudio(strokes.Marks.Length==1&&strokes.Marks[0].Points.Length>80&&strokes.CanUndo,
            "Uneven mouse reports interpolate a continuous, single undoable stroke");
        var strokeVisual=new DrawingVisual();
        var stroke=strokes.Marks[0];
        using(var dc=strokeVisual.RenderOpen())DrawingInput.PaintMark(dc,stroke.Color,stroke.Width,stroke.Points,new Size(300,120));
        var strokePicture=new RenderTargetBitmap(300,120,96,96,PixelFormats.Pbgra32);strokePicture.Render(strokeVisual);
        var strokePixels=new byte[300*120*4];strokePicture.CopyPixels(strokePixels,300*4,0);
        CheckStudio(Enumerable.Range(20,224).All(i=>strokePixels[(30*300+i)*4+3]>245),"Fast freehand movement renders no gaps");
        foreach(var shape in new[]{DrawingTool.Line,DrawingTool.Rectangle,DrawingTool.Ellipse,DrawingTool.Triangle,DrawingTool.Diamond,DrawingTool.Arrow}){
            strokes.Tool=shape;int count=strokes.Marks.Length;
            fixture.Begin(new Point(20,42));fixture.AddPoint(new Point(220,108),true);fixture.Finish();
            CheckStudio(strokes.Marks.Length==count+1&&strokes.Marks[count].Points.Length>1,"Each ribbon shape produces a real mark");
        }
        var prior=strokes.Marks;
        strokes.Tool=DrawingTool.Text;strokes.Text="Slot";fixture.Begin(new Point(80,40));
        CheckStudio(strokes.Marks.Length>prior.Length,"Text tool produces real vector contours");
        strokes.Step(false);CheckStudio(ReferenceEquals(strokes.Marks,prior),"Text insertion undoes atomically");
        strokes.Tool=DrawingTool.Eraser;fixture.Begin(new Point(140,30));fixture.Finish();
        CheckStudio(strokes.Marks.Length==prior.Length-1,"Eraser removes the sampled stroke without changing nearby shapes");
        byte[] ribbonRaw;using(var encoded=new MemoryStream()){EncodeDrawing(encoded,strokes.Marks);ribbonRaw=encoded.ToArray();}
        CheckStudio(DecodeDrawing(new MemoryStream(ribbonRaw)).Length==strokes.Marks.Length,
            "New tools still write the compatible SLD1 vector format");
        var draft=new Placement();
        var preview=Slot12Preview(DrawingKind,draft);
        var outer=(Border)preview;
        var inside=DraftPreviewNodes(outer).ToArray();
        var visibleTools=inside.OfType<Button>().Where(x=>x.Name.StartsWith("DrawingTool",StringComparison.Ordinal)).ToArray();
        var shapesButton=inside.OfType<Button>().Single(x=>x.Name=="DrawingShapeMenuButton");
        var brushButton=inside.OfType<Button>().Single(x=>x.Name=="DrawingToolBrush");
        CheckStudio(inside.Single(x=>x.Name=="DrawingRibbonSurface").IsDescendantOf(outer)&&
            inside.Single(x=>x.Name=="DrawingToolbarDivider").Visibility==Visibility.Visible&&
            inside.OfType<Border>().Count(x=>x.Name.StartsWith("DrawingGroup",StringComparison.Ordinal))==5&&
            visibleTools.Length==5&&shapesButton.ContextMenu.Items.Count==6&&brushButton.ContextMenu.Items.Count==6&&
            inside.OfType<Button>().Count(x=>x.Name.StartsWith("DrawingSwatch",StringComparison.Ordinal))==20,
            "Paint-style flat ribbon keeps all tools, shapes and brushes, plus an expanded color palette");
        var selectedBefore=brushButton.BorderBrush;
        ((MenuItem)shapesButton.ContextMenu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        CheckStudio(selectedBefore==DrawingRibbonFocus&&brushButton.BorderBrush==Brushes.Transparent&&
            shapesButton.BorderBrush==DrawingRibbonFocus&&((MenuItem)shapesButton.ContextMenu.Items[2]).IsChecked,
            "Shape dropdown selects the real tool and shows it as selected");
        ((MenuItem)brushButton.ContextMenu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        CheckStudio(brushButton.BorderBrush==DrawingRibbonFocus&&((MenuItem)brushButton.ContextMenu.Items[4]).IsChecked,
            "Brush dropdown switches back and remembers the chosen width");
        var inkMarker=(Border)inside.Single(x=>x.Name=="DrawingCurrentColor");
        inside.OfType<Button>().Single(x=>x.Name=="DrawingSwatch3").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(((SolidColorBrush)inkMarker.Background).Color==DrawingColors[3],"Clicking a palette chip sets the current paint color");
        inside.OfType<Button>().Single(x=>x.Name=="DrawingPreviousColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(((SolidColorBrush)inkMarker.Background).Color==Colors.White,"Previous color chip swaps the real brush color");
        var settings=new StackPanel();DrawingBoardOptions(settings,draft,null);
        settings.Children.OfType<CheckBox>().Single(x=>x.Name=="DrawingToolbarDividerToggle").IsChecked=false;
        var clean=Slot12Preview(DrawingKind,draft.Draft());
        CheckStudio(((Grid)((Border)clean).Child).Children.OfType<Border>().Single(x=>x.Name=="DrawingToolbarDivider").Visibility==Visibility.Collapsed,
            "Editor can remove the ribbon divider and preserve the setting");
        Action<double> sizeRibbon=width=>{
            preview.Measure(new Size(width,176));preview.Arrange(new Rect(0,0,width,176));preview.UpdateLayout();
        };
        var groups=inside.OfType<Border>().Where(x=>x.Name.StartsWith("DrawingGroup",StringComparison.Ordinal)).ToArray();
        sizeRibbon(402);
        CheckStudio(groups.Select(x=>Math.Round(x.TranslatePoint(new Point(),preview).Y)).Distinct().Count()==1,
            "The default drawing ribbon fits one continuous Paint-style row");
        sizeRibbon(240);
        var ribbon=(Border)inside.Single(x=>x.Name=="DrawingRibbonSurface");
        var ribbonBody=(Grid)ribbon.Child;
        var compactToolbar=ribbonBody.Children.OfType<StackPanel>().Single(x=>x.Name=="DrawingCompactToolbar");
        var restoreHost=((Grid)outer.Child).Children.OfType<Grid>().Single(x=>x.Name=="DrawingRestoreToolbarHost");
        var moreButton=compactToolbar.Children.OfType<Button>().Single(x=>x.Name=="DrawingCompactMore");
        CheckStudio(compactToolbar.Visibility==Visibility.Visible&&compactToolbar.Children.Count==4&&
            ribbonBody.Children.OfType<WrapPanel>().Single().Visibility==Visibility.Collapsed&&
            moreButton.ContextMenu.Items.OfType<MenuItem>().Any(x=>x.Items.Count==21),
            "Narrow widget keeps brush, eraser and color, and moves all actions to More");
        var canvas=inside.OfType<DrawingInput>().Single();
        var menuHide=moreButton.ContextMenu.Items.OfType<MenuItem>().Single(x=>x.Name=="DrawingCompactHideToolbar");
        menuHide.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        CheckStudio(CanvasFlag(draft,DrawingHideToolbar)&&inside.Single(x=>x.Name=="DrawingRibbonSurface").Visibility==Visibility.Collapsed&&
            restoreHost.Visibility==Visibility.Visible&&DraftPreviewNodes(outer).OfType<DrawingInput>().Single()==canvas,
            "Hiding tools leaves the same canvas and shows the restore control");
        restoreHost.Children.OfType<Button>().Single(x=>x.Name=="DrawingShowToolbar").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(!CanvasFlag(draft,DrawingHideToolbar)&&compactToolbar.Visibility==Visibility.Visible&&
            ((SolidColorBrush)inkMarker.Background).Color==Colors.White,"Restoring tools keeps the brush state");
        settings.Children.OfType<CheckBox>().Single(x=>x.Name=="DrawingToolbarVisibilityToggle").IsChecked=false;
        var storedDraft=json.Deserialize<Placement>(json.Serialize(draft));
        var hidden=Slot12Preview(DrawingKind,storedDraft);
        CheckStudio(CanvasFlag(storedDraft,DrawingHideToolbar)&&((Grid)((Border)hidden).Child).Children.OfType<Border>()
            .Single(x=>x.Name=="DrawingRibbonSurface").Visibility==Visibility.Collapsed,
            "The Settings switch persists hidden tools across new windows");
        settings.Children.OfType<CheckBox>().Single(x=>x.Name=="DrawingToolbarVisibilityToggle").IsChecked=true;
        sizeRibbon(330);
        var picture=new RenderTargetBitmap(330,164,96,96,PixelFormats.Pbgra32);picture.Render(preview);
        var pixels=new byte[330*164*4];picture.CopyPixels(pixels,330*4,0);
        bool hasInk=false;
        for(int i=0;i<pixels.Length;i+=4)if(pixels[i]>200&&pixels[i+1]>150&&pixels[i+2]<135&&pixels[i+3]>200){hasInk=true;break;}
        CheckStudio(hasInk&&preview.Name=="SlotDrawingBoard","Drawing board production preview renders colored vector ink");
    }
}

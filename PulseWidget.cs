using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public sealed class PulseOptions {
    public bool ShowCpu=true,ShowGpu=true,ShowRam=true,ShowTemperature=true;
    public bool ShowCpuTemperature,ShowBoardTemperature,ShowVram,ShowSystemDisk,ShowUptime;
    public bool ShowCpuFan,ShowGpuFan,ShowCpuPower,ShowGpuPower,ShowSsdTemp;
    public int LayoutMode;
    public bool HideHeading,HideGauges,KeepManualSize,FitWidthOnly;
    public int GaugeLength=100;
    public int[] MetricOrder;
    public int[] HiddenParts;
    public bool PartVisible(int metric,int bit){return HiddenParts==null||metric<0||metric>=HiddenParts.Length||(HiddenParts[metric]&bit)==0;}
    public void SetPart(int metric,int bit,bool visible){
        if(metric<0||metric>=14)return;
        if(HiddenParts==null)HiddenParts=new int[14];else if(HiddenParts.Length!=14)Array.Resize(ref HiddenParts,14);
        HiddenParts[metric]=visible?HiddenParts[metric]&~bit:HiddenParts[metric]|bit;
    }
    public PulseOptions Copy(){
        var x=(PulseOptions)MemberwiseClone();
        if(MetricOrder!=null)x.MetricOrder=(int[])MetricOrder.Clone();
        if(HiddenParts!=null)x.HiddenParts=(int[])HiddenParts.Clone();
        return x;
    }
    public bool Shows(int index){
        switch(index){
            case 0:return ShowCpu;case 1:return ShowGpu;case 2:return ShowRam;case 3:return ShowTemperature;
            case 4:return ShowCpuTemperature;case 5:return ShowBoardTemperature;case 6:return ShowVram;case 7:return ShowSystemDisk;
            case 8:return ShowUptime;case 9:return ShowCpuFan;case 10:return ShowGpuFan;
            case 11:return ShowCpuPower;case 12:return ShowGpuPower;case 13:return ShowSsdTemp;default:return false;
        }
    }
    public void Set(int index,bool value){
        switch(index){
            case 0:ShowCpu=value;break;case 1:ShowGpu=value;break;case 2:ShowRam=value;break;case 3:ShowTemperature=value;break;
            case 4:ShowCpuTemperature=value;break;case 5:ShowBoardTemperature=value;break;case 6:ShowVram=value;break;
            case 7:ShowSystemDisk=value;break;case 8:ShowUptime=value;break;
            case 9:ShowCpuFan=value;break;case 10:ShowGpuFan=value;break;case 11:ShowCpuPower=value;break;
            case 12:ShowGpuPower=value;break;case 13:ShowSsdTemp=value;break;
        }
    }
}

public partial class Desk {
    const int PulseMetricCount=14;
    static readonly string[] PulseMetrics={"cpu","gpu","ram","gpu-temp","cpu-temp","board-temp","vram","disk-free","uptime","cpu-fan","gpu-fan","cpu-power","gpu-power","ssd-temp"};
    readonly PulseReader pulseReader=new PulseReader();
    double?[] pulseSnapshot=new double?[PulseMetricCount];
    ulong pulseMemoryUsed,pulseMemoryTotal,pulseVramUsed,pulseVramTotal;
    double? pulseCpuTemperature,pulseBoardTemperature;
    double?[] pulseExternal=new double?[PulseMetricCount];
    readonly Queue<double?[]> pulseTrend=new Queue<double?[]>();
    double?[][] pulseTrendFrame=new double?[0][];
    sealed class PulseView {public StackPanel Host;public TextBlock Heading;public PulseRow[] Rows;public int[] Order;public int Mode=-1;}
    readonly Dictionary<string,PulseView> pulseViews=new Dictionary<string,PulseView>();
    PulseOptions pulseInspectorOptions;
    bool pulseThermalBusy;
    DateTime pulseThermalNext;
    readonly Dictionary<Window,double> pulseMinimumHeights=new Dictionary<Window,double>();
    static readonly string[] PulseDefaultColors={"#FF72DBBD","#FF8BB9FD","#FFC4ADFA","#FFFFC985","#FFFFC985","#FFFFC985","#FF8BB9FD","#FFC4ADFA","#FF72DBBD","#FF72DBBD","#FF8BB9FD","#FFFFC985","#FFC4ADFA","#FFFFC985"};
    Action repaintPulseInspector;
    long nextPulseSample;
    bool pulseSampling;
    sealed class PulseRow {
        public DockPanel Panel;
        public TextBlock Label,Value;
        public PulseGauge Gauge;
    }
    sealed class PulseGauge : FrameworkElement {
        Brush fill,rail;
        double?[] history;double ceiling;
        double? ratio;
        int lengthPercent=100;
        public double? Ratio{get{return ratio;}}
        public int LengthPercent{get{return lengthPercent;}}
        public void SetLength(int percent){
            percent=CleanPulseGaugeLength(percent);
            if(percent==lengthPercent)return;
            lengthPercent=percent;InvalidateVisual();
        }
        public void Set(double? value,Brush accent,Brush track){
            var next=PulseFraction(value);
            if(ratio==next&&ReferenceEquals(fill,accent)&&ReferenceEquals(rail,track))return;
            ratio=next;fill=accent;rail=track;InvalidateVisual();
        }
        public void SetHistory(double?[] trace,double maximum){
            if(Object.ReferenceEquals(history,trace)&&maximum==ceiling)return;
            history=trace;ceiling=maximum;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            var width=ActualWidth*lengthPercent/100.0;var height=ActualHeight;
            if(width<1||height<1)return;
            if(history!=null&&ceiling>0){
                dc.DrawRoundedRectangle(rail,null,new Rect(0,height-2,width,1),.5,.5);
                var pen=new Pen(fill,1.35);
                Point? prev=null;
                for(int n=0;n<history.Length;n++){
                    var v=history[n];if(!v.HasValue){prev=null;continue;}
                    var point=new Point(width*n/Math.Max(1,history.Length-1),height-2-Math.Max(0,Math.Min(1,v.Value/ceiling))*(height-4));
                    if(prev.HasValue)dc.DrawLine(pen,prev.Value,point);else dc.DrawEllipse(fill,null,point,1.35,1.35);
                    prev=point;
                }
                return;
            }
            double radius=height/2;
            dc.DrawRoundedRectangle(rail,null,new Rect(0,0,width,height),radius,radius);
            if(ratio.HasValue&&ratio.Value>0){
                double length=width*ratio.Value;
                dc.DrawRoundedRectangle(fill,null,new Rect(0,0,length,height),Math.Min(radius,length/2),radius);
            }
        }
    }
    static int CleanPulseGaugeLength(int length){return Math.Max(15,Math.Min(100,length));}
    static double? PulseFraction(double? value){
        return value.HasValue&&!Double.IsNaN(value.Value)&&!Double.IsInfinity(value.Value)?
            (double?)Math.Max(0,Math.Min(1,value.Value/100.0)):null;
    }
    static string PulseRamDetail(ulong used,ulong total){
        const double gib=1024.0*1024*1024;
        if(total==0||used>total)return null;
        return String.Format(UiCulture,L("Используется {0:0.#} из {1:0.#} ГиБ","{0:0.#} of {1:0.#} GiB used"),used/gib,total/gib);
    }
    static string PulseShortLabel(int i){
        switch(i){
            case 0:return "CPU";case 1:return "GPU";case 2:return L("ОЗУ","RAM");case 3:return L("Темп. GPU","GPU temp");
            case 4:return L("Темп. CPU","CPU temp");case 5:return L("Плата","Board");case 6:return "VRAM";
            case 7:return L("Диск","Disk");
            case 9:return L("Вент. CPU","CPU fan");case 10:return L("Вент. GPU","GPU fan");
            case 11:return L("Мощн. CPU","CPU power");case 12:return L("Мощн. GPU","GPU power");case 13:return L("Темп. SSD","SSD temp");default:return L("Аптайм","Uptime");
        }
    }

    static PulseOptions PulseSettings(Placement pos){return pos.Pulse??(pos.Pulse=new PulseOptions());}
    static string PulseMetricLabel(int i){
        switch(i){
            case 0:return L("Процессор","CPU");case 1:return L("Видеокарта","GPU");case 2:return L("Оперативная память","Memory");
            case 3:return L("Температура GPU","GPU temperature");case 4:return L("Температура CPU","CPU temperature");
            case 5:return L("Температура материнской платы","Motherboard temperature");case 6:return L("Видеопамять NVIDIA","NVIDIA video memory");
            case 7:return L("Свободно на системном диске","Free on system drive");
            case 9:return L("Вентилятор CPU","CPU fan");case 10:return L("Вентиляторы GPU","GPU fans");
            case 11:return L("Мощность CPU","CPU package power");case 12:return L("Мощность GPU","GPU package power");
            case 13:return L("Температура SSD","SSD temperature");default:return L("С последнего запуска Windows","Windows uptime");
        }
    }
    static string FormatPulseValue(int i,double? value){
        if(!value.HasValue||Double.IsNaN(value.Value)||Double.IsInfinity(value.Value))return "—";
        if(i==8){
            var minutes=(int)Math.Max(0,Math.Min(52560000,value.Value));
            if(minutes>=1440)return String.Format(UiCulture,L("{0} д {1} ч","{0} d {1} h"),minutes/1440,minutes/60%24);
            return String.Format(UiCulture,L("{0} ч {1:00} м","{0} h {1:00} m"),minutes/60,minutes%60);
        }
        if(i==7)return Math.Round(value.Value).ToString("0",UiCulture)+L(" ГиБ"," GiB");
        return Math.Round(value.Value).ToString("0",UiCulture)+(i>=3&&i<=5||i==13?" °C":
            i==9||i==10?L(" об/мин"," RPM"):i==11||i==12?L(" Вт"," W"):"%");
    }
    string PulseBlockValue(string metric){
        int i=Array.IndexOf(PulseMetrics,metric);
        return i<0?"—":FormatPulseValue(i,PulseReading(i,null));
    }
    double? PulseReading(int i,double?[] sample){
        if(sample!=null)return i<sample.Length?sample[i]:null;
        return i==4?pulseCpuTemperature:i==5?pulseBoardTemperature:i>=9?pulseExternal[i]:pulseSnapshot[i];
    }
    static bool PulseGaugeSupported(PulseOptions settings,int i){
        return settings.LayoutMode==2?i!=8:settings.LayoutMode!=1&&(i<3||i==6);
    }
    static bool PulseUsesCompactSizing(Placement pos){
        var settings=PulseSettings(pos);
        return !settings.KeepManualSize&&!settings.FitWidthOnly&&(settings.HideGauges||
            !Enumerable.Range(0,PulseMetricCount).Any(i=>settings.Shows(i)&&settings.PartVisible(i,4)&&PulseGaugeSupported(settings,i)));
    }
    static bool PulseUsesWidthFit(Placement pos){return PulseSettings(pos).FitWidthOnly;}
    static bool PulseUsesAnyFit(Placement pos){return PulseUsesWidthFit(pos)||PulseUsesCompactSizing(pos);}
    static void MakePulseSizeManual(Placement pos){var settings=PulseSettings(pos);settings.FitWidthOnly=false;settings.KeepManualSize=true;}
    static double PulseWidthFitZoom(Placement pos){
        var fallback=StudioStartingSize("pulse");
        return ResponsiveTileZoom("pulse",pos,pos.Width>0?pos.Width:fallback.Width,pos.Height>0?pos.Height:fallback.Height,false);
    }
    static void TogglePulseQuickSize(Placement pos){
        var settings=PulseSettings(pos);
        if(PulseUsesCompactSizing(pos))settings.KeepManualSize=true;
        else{
            settings.FitWidthOnly=false;
            settings.KeepManualSize=false;
            settings.HideGauges=true;
        }
    }
    void AddPulseQuickSizeMenu(ContextMenu menu,Placement pos,Action apply){
        var item=new MenuItem{Name="PulseQuickSize"};
        Action label=()=>item.Header=PulseUsesCompactSizing(pos)?L("Вернуть ручной размер","Restore manual size"):
            L("Ужать под текст","Fit to text");
        label();
        menu.Opened+=delegate{label();};
        item.Click+=delegate{TogglePulseQuickSize(pos);label();apply();};
        menu.Items.Add(item);
        var width=new MenuItem{Name="PulseFitWidth"};
        Action widthLabel=()=>width.Header=PulseUsesWidthFit(pos)?L("Вернуть прежнюю ширину","Restore previous width"):
            L("Убрать пустоту справа","Trim empty space on the right");
        Action labels=()=>{label();widthLabel();};
        widthLabel();menu.Opened+=delegate{widthLabel();};
        width.Click+=delegate{
            if(PulseUsesWidthFit(pos))MakePulseSizeManual(pos);
            else PulseSettings(pos).FitWidthOnly=true;
            labels();apply();
        };
        menu.Items.Add(width);
    }
    static void SetPulseWindowSizing(Window host,Border frame,Placement pos,Size starting,double originalMinHeight){
        if(PulseUsesWidthFit(pos)){
            var padding=new Thickness(20,12,20,14);
            if(frame.Padding!=padding)frame.Padding=padding;
            if(host.SizeToContent!=SizeToContent.Width){host.SizeToContent=SizeToContent.Width;host.Width=Double.NaN;}
            var height=Math.Max(host.MinHeight,pos.Height>0?pos.Height:starting.Height);
            if(Double.IsNaN(host.Height)||Math.Abs(host.Height-height)>.5)host.Height=height;
        }else if(PulseUsesCompactSizing(pos)){
            if(Math.Abs(host.MinHeight-originalMinHeight)>.5)host.MinHeight=originalMinHeight;
            var padding=new Thickness(14,10,14,10);
            if(frame.Padding!=padding)frame.Padding=padding;
            if(host.SizeToContent!=SizeToContent.WidthAndHeight){
                host.SizeToContent=SizeToContent.WidthAndHeight;
                host.Width=Double.NaN;host.Height=Double.NaN;
            }
        }else if(host.SizeToContent==SizeToContent.WidthAndHeight||host.SizeToContent==SizeToContent.Width){
            frame.Padding=new Thickness(20,12,20,14);
            host.SizeToContent=SizeToContent.Manual;
            host.Width=Math.Max(host.MinWidth,pos.Width>0?pos.Width:starting.Width);
            host.Height=Math.Max(host.MinHeight,pos.Height>0?pos.Height:starting.Height);
        }
    }
    void PulseFitEnabledRows(Placement pos,TextBlock heading){
        var host=Window.GetWindow(heading);
        if(host==null||!tiles.ContainsValue(host))return;
        double original;
        if(!pulseMinimumHeights.TryGetValue(host,out original)){
            original=host.MinHeight;pulseMinimumHeights[host]=original;
            host.Closed+=(sender,args)=>pulseMinimumHeights.Remove(host);
        }
        var frame=host.Content as Border;
        if(frame==null)return;
        SetPulseWindowSizing(host,frame,pos,StudioStartingSize("pulse"),original);
        if(PulseUsesCompactSizing(pos))return;
        int count=Enumerable.Range(0,PulseMetricCount).Count(PulseSettings(pos).Shows);
        double minimum=count<=4?original:Math.Max(original,70+(PulseSettings(pos).LayoutMode==1?26*Math.Ceiling(count/2.0):PulseSettings(pos).LayoutMode==2?32:25)* (PulseSettings(pos).LayoutMode==1?1:count));
        if(Math.Abs(host.MinHeight-minimum)>.5)host.MinHeight=minimum;
    }
    PulseRow NewPulseRow(StackPanel owner,int i){
        var row=new PulseRow{
            Panel=new DockPanel{Name="PulseMetric"+i,Margin=new Thickness(0,3,0,2),MinHeight=18},
            Label=Label(PulseShortLabel(i),11,StudioText),
            Value=Label("",14,StudioText),
            Gauge=new PulseGauge{Name="PulseGauge"+i,Height=6,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0)}
        };
        row.Label.Margin=new Thickness(0);row.Value.Margin=new Thickness(0);row.Label.MinWidth=59;row.Label.VerticalAlignment=VerticalAlignment.Center;
        row.Value.FontWeight=FontWeights.SemiBold;row.Value.MinWidth=53;row.Value.TextAlignment=TextAlignment.Right;
        row.Value.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(row.Label,Dock.Left);DockPanel.SetDock(row.Value,Dock.Right);
        row.Panel.Children.Add(MarkWidgetMoveRole(row.Label,IndexedMoveRole("widget-label-",i)));row.Panel.Children.Add(MarkWidgetMoveRole(row.Value,IndexedMoveRole("widget-value-",i)));row.Panel.Children.Add(MarkWidgetMoveRole(row.Gauge,IndexedMoveRole("widget-detail-",i)));
        owner.Children.Add(row.Panel);
        return row;
    }
    void PaintPulseRows(Placement pos,TextBlock heading,PulseRow[] rows,double?[] sample=null) {
        var settings=PulseSettings(pos);
        bool compactFit=PulseUsesCompactSizing(pos);
        heading.Text=L("Пульс ПК","PC pulse");heading.Visibility=ShowIf(!settings.HideHeading);
        heading.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        int i=0;
        foreach(var row in rows){
            row.Panel.Visibility=settings.Shows(i)?Visibility.Visible:Visibility.Collapsed;
            row.Label.Text=PulseShortLabel(i);
            row.Label.Foreground=WidgetBrush(pos,"pulse-labels",WidgetBrush(pos,PulseMetrics[i]+"-label",WidgetBrush(pos,"text",ThemeWidgetInk(pos))));
            row.Label.Visibility=ShowIf(settings.PartVisible(i,1));row.Value.Visibility=ShowIf(settings.PartVisible(i,2));
            var reading=PulseReading(i,sample);
            row.Value.Text=i==6&&sample==null&&pulseVramTotal>0?String.Format(UiCulture,L("{0:0.#} / {1:0.#} ГиБ","{0:0.#} / {1:0.#} GiB"),
                pulseVramUsed/1073741824.0,pulseVramTotal/1073741824.0):FormatPulseValue(i,reading);
            var accent=WidgetBrush(pos,PulseMetrics[i],ColorBrush(PulseDefaultColors[i]));
            row.Value.Foreground=WidgetBrush(pos,"pulse-values",accent);
            bool bars=i<3||i==6;bool graph=settings.LayoutMode==2&&i!=8;
            bool supportsGauge=PulseGaugeSupported(settings,i);
            bool compact=compactFit||settings.HideGauges||supportsGauge&&!settings.PartVisible(i,4);
            var graphBrush=WidgetBrush(pos,"pulse-gauges",WidgetBrush(pos,PulseMetrics[i]+"-graph",accent));
            string trackTone=WidgetColor(pos,"unified-ink")??WidgetColor(pos,"pulse-gauges");
            var rail=trackTone!=null&&trackTone.Length==7?ColorBrush("#36"+trackTone.Substring(1)):ColorBrush("#36737F90");
            row.Gauge.Visibility=ShowIf(!compact&&supportsGauge);
            row.Gauge.Height=graph?18:6;
            row.Gauge.MinWidth=PulseUsesWidthFit(pos)?48:0;
            row.Gauge.SetLength(settings.GaugeLength);
            DockPanel.SetDock(row.Value,compact?Dock.Left:Dock.Right);
            row.Value.TextAlignment=compact?TextAlignment.Left:TextAlignment.Right;
            row.Value.MinWidth=(compactFit||PulseUsesWidthFit(pos))&&i==6?83:settings.LayoutMode==1?0:53;
            row.Value.Margin=compact&&settings.PartVisible(i,1)?new Thickness(8,0,0,0):new Thickness(0);
            row.Gauge.Set(bars?reading:null,graphBrush,rail);
            var series=graph&&sample==null?pulseTrendFrame.Select(frame=>frame[i]).ToArray():null;
            double top=100;
            if(i>=7&&i!=8&&i!=13&&series!=null)
                top=Math.Max(1,series.Where(n=>n.HasValue).Select(n=>n.Value).DefaultIfEmpty(1).Max())*1.12;
            row.Gauge.SetHistory(graph?series??new double?[0]:null,top);
            var help=!reading.HasValue?(i==4||i==5?L("Нет показаний. Нужен запущенный Libre Hardware Monitor или Open Hardware Monitor с подходящим датчиком.",
                "No reading. Run Libre Hardware Monitor or Open Hardware Monitor with a supported sensor."):
                L("Нет данных от устройства","No reading from the device")):
                i==2&&sample==null?PulseRamDetail(pulseMemoryUsed,pulseMemoryTotal):
                i==1?L("Загрузка самого занятого графического движка","Utilization of the busiest graphics engine"):
                i==3?L("Температура самого горячего доступного датчика NVIDIA","Temperature of the hottest available NVIDIA sensor"):
                i==6?L("Выделенная видеопамять наиболее заполненной NVIDIA-карты","Dedicated video memory of the busiest NVIDIA card by memory usage"):null;
            row.Panel.ToolTip=help??PulseMetricLabel(i);
            System.Windows.Automation.AutomationProperties.SetName(row.Panel,PulseMetricLabel(i)+": "+row.Value.Text);
            i++;
        }
        if(sample==null)PulseFitEnabledRows(pos,heading);
    }
    static int[] PulseOrdered(PulseOptions settings){
        return (settings.MetricOrder??new int[0]).Take(PulseMetricCount).Where(x=>x>=0&&x<PulseMetricCount)
            .Concat(Enumerable.Range(0,PulseMetricCount)).Distinct().ToArray();
    }
    void ArrangePulseView(PulseView view,PulseOptions cfg){
        int mode=Math.Max(0,Math.Min(2,cfg.LayoutMode));int[] order=PulseOrdered(cfg);
        if(mode==view.Mode&&view.Order!=null&&view.Order.SequenceEqual(order))return;
        foreach(var row in view.Rows){
            var parent=row.Panel.Parent as Panel;if(parent!=null)parent.Children.Remove(row.Panel);
        }
        while(view.Host.Children.Count>1)view.Host.Children.RemoveAt(1);
        Panel rowsHost=view.Host;
        if(mode==1){
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
            view.Host.Children.Add(grid);rowsHost=grid;
        }
        foreach(int i in order){
            view.Rows[i].Panel.Margin=mode==1?new Thickness(4,4,4,4):new Thickness(0,3,0,2);
            view.Rows[i].Label.MinWidth=mode==1?0:59;
            view.Rows[i].Label.TextTrimming=TextTrimming.CharacterEllipsis;
            view.Rows[i].Value.MinWidth=mode==1?0:53;
            rowsHost.Children.Add(view.Rows[i].Panel);
        }
        view.Mode=mode;view.Order=order;
    }
    PulseView MakePulseView(StackPanel host,Placement pos,bool preview){
        var view=new PulseView{Host=host,Heading=StudioTitle(L("Пульс ПК","PC pulse"),16),Rows=new PulseRow[PulseMetricCount]};
        if(preview)MarkDraftRole(view.Heading,"heading text");
        host.Children.Add(MarkWidgetMoveRole(view.Heading,"widget-heading"));
        for(int i=0;i<PulseMetricCount;i++){
            var row=view.Rows[i]=NewPulseRow(host,i);
            if(preview){
                MarkDraftRole(row.Label,PulseMetrics[i]+"-label text");
                MarkDraftRole(row.Value,PulseMetrics[i]+" accent");
                MarkDraftRole(row.Gauge,PulseMetrics[i]+"-graph accent");
            }
        }
        ArrangePulseView(view,PulseSettings(pos));return view;
    }
    void BuildPulseWidget(StackPanel host,Placement pos){BuildPulseWidgetFor("pulse",host,pos);}
    void BuildPulseWidgetFor(string id,StackPanel host,Placement pos){
        var view=MakePulseView(host,pos,false);pulseViews[id]=view;
        host.Unloaded+=delegate{PulseView current;if(pulseViews.TryGetValue(id,out current)&&Object.ReferenceEquals(current,view))pulseViews.Remove(id);};
        PaintPulseRows(pos,view.Heading,view.Rows);
    }
    void PaintPulseWidget(Placement pos){PaintPulseWidgetFor("pulse",pos);}
    void PaintPulseWidgetFor(string id,Placement pos){
        PulseView view;if(!pulseViews.TryGetValue(id,out view))return;
        ArrangePulseView(view,PulseSettings(pos));PaintPulseRows(pos,view.Heading,view.Rows);
    }
    FrameworkElement PulseWidgetPreview(Placement draft,double?[] sample=null){
        var body=new StackPanel{Width=PulseUsesCompactSizing(draft)?Double.NaN:PulseSettings(draft).LayoutMode==1?278:235};
        var view=MakePulseView(body,draft,true);PaintPulseRows(draft,view.Heading,view.Rows,sample);return body;
    }
    void AddPulseOptions(StackPanel box,Placement draft,Action redraw){
        var options=PulseSettings(draft);
        var group=new StackPanel();
        box.Children.Add(group);
        var extras=new StackPanel();
        for(int i=0;i<PulseMetricCount;i++){
            int index=i;
            var input=new CheckBox{Name="PulseShowMetric"+index,Content=PulseMetricLabel(index),IsChecked=options.Shows(index),Foreground=StudioText,Margin=new Thickness(0,4,0,4)};
            input.Checked+=delegate{options.Set(index,true);redraw();if(index>=4)RefreshPulseReadings();};
            input.Unchecked+=delegate{options.Set(index,false);redraw();};
            (i<4?group:extras).Children.Add(input);
        }
        extras.Children.Add(GuideText(L("В Libre Hardware Monitor 0.9.6 включите Options → Log Sensors. Неизвестные показания отмечаются прочерком.",
            "In Libre Hardware Monitor 0.9.6, turn on Options → Log Sensors. Missing readings show a dash."),11,StudioMuted));
        const string releasePage="https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6";
        var download=StudioButton(L("Скачать Libre Hardware Monitor ↗","Download Libre Hardware Monitor ↗"),()=>{
            if(!IsDesignSelfTest&&!IsDesignPreview)OpenDeskLink(releasePage);
        });
        download.Name="PulseSensorProviderDownload";
        download.ToolTip=L("Откроется официальный релиз на GitHub. Slot ничего не устанавливает.",
            "Opens the official GitHub release. Slot does not install anything.");
        var access=new WrapPanel{Margin=new Thickness(0,5,0,0)};
        access.Children.Add(download);extras.Children.Add(access);
        AddCompanionSetupGuide(extras,access,"PulseSetupGuide","LibreHardwareMonitor",new[]{
            new[]{L("Скачай архив","Download the ZIP"),L("На странице релиза 0.9.6 открой Assets и скачай LibreHardwareMonitor.zip. Не выбирай Source code.","On release 0.9.6, open Assets and choose LibreHardwareMonitor.zip, not Source code.")},
            new[]{L("Распакуй и запусти","Extract and open"),L(@"Распакуй все файлы в %LOCALAPPDATA%\Programs\LibreHardwareMonitor-0.9.6 так, чтобы LibreHardwareMonitor.exe лежал прямо в этой папке, без вложенной папки. Запусти его и проверь, что сам монитор показывает температуры.","Extract all files to %LOCALAPPDATA%\\Programs\\LibreHardwareMonitor-0.9.6 with LibreHardwareMonitor.exe directly inside that folder. Open it and make sure it shows temperatures.")},
            new[]{L("Включи запись показаний","Enable sensor logging"),L("В LibreHardwareMonitor включи Options → Log Sensors. Оставь монитор запущенным. Slot читает свежий локальный журнал, ничего отправлять или включать веб-сервер не нужно.","In LibreHardwareMonitor, turn on Options → Log Sensors and leave the monitor running. Slot reads the fresh local log; there is no need to enable the web server or upload anything.")},
            new[]{L("Настрой «Пульс ПК»","Set up PC Pulse"),L("В настройках виджета раскрой «Дополнительные датчики», включи температуру процессора и платы и сохрани настройки. Подожди следующий опрос. Если остались прочерки, проверь, что журнал CSV обновляется в папке программы и что монитор видит нужный датчик.","Open More sensors in the widget settings, enable the CPU and motherboard temperatures and save. Wait for the next refresh. If a dash remains, check that the CSV log is updating and that the monitor sees that sensor.")}
        });
        group.Children.Add(new Expander{Header=L("Дополнительные датчики","More sensors"),Content=extras,Foreground=StudioText,Margin=new Thickness(0,6,0,0),
            IsExpanded=Enumerable.Range(4,PulseMetricCount-4).Any(options.Shows)});
        var layout=new ComboBox{ItemsSource=new[]{L("Список","List"),L("Две колонки","Two columns"),L("Графики","Trend lines")},
            SelectedIndex=Math.Max(0,Math.Min(2,options.LayoutMode)),Margin=new Thickness(0,4,0,8)};
        layout.SelectionChanged+=delegate{if(layout.SelectedIndex>=0){options.LayoutMode=layout.SelectedIndex;redraw();}};
        group.Children.Add(GuideText(L("Компоновка","Layout"),12,StudioText));group.Children.Add(layout);
        var gaugesBox=new StackPanel{Margin=new Thickness(0,4,0,8)};
        group.Children.Add(new Expander{Header=L("Полоски и графики","Bars and graphs"),Content=gaugesBox,Foreground=StudioText,IsExpanded=true});
        var showGauges=new CheckBox{Name="PulseShowGauges",Content=L("Показывать полоски и графики","Show bars and graphs"),IsChecked=!options.HideGauges,Foreground=StudioText};
        gaugesBox.Children.Add(showGauges);
        var fit=new CheckBox{Name="PulseFitText",Content=L("Подгонять размер под текст","Fit the widget to text"),
            IsChecked=!options.KeepManualSize,Foreground=StudioText,Margin=new Thickness(0,5,0,0)};
        fit.ToolTip=L("Когда нет полосок, рамка сжимается до текста. Ручное изменение размера выключает подгонку.",
            "With no bars, the frame fits the text. Manually resizing turns this off.");
        fit.Checked+=delegate{options.KeepManualSize=false;redraw();};
        fit.Unchecked+=delegate{options.KeepManualSize=true;redraw();};
        gaugesBox.Children.Add(fit);
        var lengthText=GuideText("",11,StudioText);lengthText.Margin=new Thickness(0,5,0,0);gaugesBox.Children.Add(lengthText);
        var length=new Slider{Name="PulseGaugeLength",Minimum=15,Maximum=100,Value=CleanPulseGaugeLength(options.GaugeLength),
            TickFrequency=1,IsSnapToTickEnabled=true,IsEnabled=!options.HideGauges,Margin=new Thickness(0,3,0,5)};
        System.Windows.Automation.AutomationProperties.SetName(length,L("Длина полосок и графиков","Bar and graph length"));
        gaugesBox.Children.Add(length);
        Action showLength=()=>lengthText.Text=L("Длина: ","Length: ")+CleanPulseGaugeLength(options.GaugeLength)+"%";
        showLength();
        length.ValueChanged+=delegate{options.GaugeLength=CleanPulseGaugeLength((int)Math.Round(length.Value));showLength();redraw();};
        showGauges.Checked+=delegate{options.HideGauges=false;length.IsEnabled=true;redraw();};
        showGauges.Unchecked+=delegate{options.HideGauges=true;length.IsEnabled=false;redraw();};
        gaugesBox.Children.Add(GuideText(L("Без полосок значения сдвигаются к названиям. Отдельную полоску можно скрыть в «Порядок и части».",
            "Without bars, values move next to labels. Hide a single bar under Order and parts."),11,StudioMuted));
        var parts=new StackPanel();group.Children.Add(new Expander{Header=L("Порядок и элементы","Order and parts"),Content=parts,Foreground=StudioText});
        var titleToggle=new CheckBox{Content=L("Заголовок","Heading"),IsChecked=!options.HideHeading,Foreground=StudioText};
        titleToggle.Checked+=delegate{options.HideHeading=false;redraw();};titleToggle.Unchecked+=delegate{options.HideHeading=true;redraw();};
        parts.Children.Add(titleToggle);
        var picker=new ComboBox{Margin=new Thickness(0,5,0,4)};parts.Children.Add(picker);
        Action<int> fill=index=>{
            var order=PulseOrdered(options);picker.ItemsSource=order.Select(PulseMetricLabel).ToArray();
            picker.SelectedIndex=Math.Max(0,Array.IndexOf(order,index));
        };
        fill(0);
        var toggles=new StackPanel();parts.Children.Add(toggles);
        Action choose=()=>{
            int at=picker.SelectedIndex;if(at<0)return;int metric=PulseOrdered(options)[at];toggles.Children.Clear();
            foreach(int flag in new[]{1,2,4}){
                int bit=flag;var check=new CheckBox{Content=flag==1?L("Подпись","Label"):flag==2?L("Значение","Value"):L("График / шкала","Graph / bar"),
                    Foreground=StudioText,IsChecked=options.PartVisible(metric,flag),Margin=new Thickness(0,2,0,2)};
                check.Checked+=delegate{options.SetPart(metric,bit,true);redraw();};check.Unchecked+=delegate{options.SetPart(metric,bit,false);redraw();};
                toggles.Children.Add(check);
            }
        };
        picker.SelectionChanged+=delegate{choose();};choose();
        var orderButtons=new WrapPanel();parts.Children.Add(orderButtons);
        foreach(int direction in new[]{-1,1}){
            int delta=direction;orderButtons.Children.Add(StudioButton(delta<0?L("Выше","Move up"):L("Ниже","Move down"),()=>{
                int at=picker.SelectedIndex;var order=PulseOrdered(options);int target=at+delta;
                if(at<0||target<0||target>=order.Length)return;
                int item=order[at];order[at]=order[target];order[target]=item;options.MetricOrder=order;fill(item);redraw();
            }));
        }
        Action repaint=()=>redraw();
        var refresh=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
        refresh.Tick+=delegate{if(IsVisible)RefreshPulseReadings();};
        group.Loaded+=delegate{
            repaintPulseInspector=repaint;pulseInspectorOptions=options;
            if(!IsDesignSelfTest){RefreshPulseReadings();refresh.Start();}
        };
        group.Unloaded+=delegate{refresh.Stop();if(repaintPulseInspector==repaint){repaintPulseInspector=null;pulseInspectorOptions=null;}};
    }
    bool PulseExtraRequested(int index){
        return pulseInspectorOptions!=null&&IsVisible&&pulseInspectorOptions.Shows(index)||
            !studioFocus&&WidgetInstances("pulse").Any(id=>p.Layout[id].Visible&&PulseSettings(p.Layout[id]).Shows(index));
    }
    void RepaintPulseReadings(){
        PaintReplicaReadouts("pulse");
        if(!studioFocus)foreach(var id in pulseViews.Keys.ToArray()){
            Placement live;if(p.Layout.TryGetValue(id,out live)&&live.Visible)PaintPulseWidgetFor(id,live);
        }
        if(repaintPulseInspector!=null)repaintPulseInspector();
        RefreshCustomWidgetReadouts();
    }
    void RefreshPulseThermals(){
        if(pulseThermalBusy||DateTime.UtcNow<pulseThermalNext||!(PulseExtraRequested(4)||PulseExtraRequested(5)||Enumerable.Range(9,5).Any(PulseExtraRequested)))return;
        pulseThermalBusy=true;
        ThreadPool.QueueUserWorkItem(delegate{
            Tuple<double?,double?> result;var extra=new double?[PulseMetricCount];
            try{result=ReadPulseThermals(extra);}
            catch(Exception){result=Tuple.Create<double?,double?>(null,null);}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseThermalBusy=false;
                pulseThermalNext=DateTime.UtcNow.AddSeconds(result.Item1.HasValue||result.Item2.HasValue?10:60);
                if(quitting||fullscreenPaused)return;
                if(pulseCpuTemperature==result.Item1&&pulseBoardTemperature==result.Item2&&pulseExternal.SequenceEqual(extra))return;
                pulseCpuTemperature=result.Item1;pulseBoardTemperature=result.Item2;pulseExternal=extra;RepaintPulseReadings();
            }),DispatcherPriority.Background);
        });
    }
    void RefreshPulseReadings(){
        if(quitting||fullscreenPaused||IsDesignSelfTest||IsDesignPreview)return;
        RefreshPulseThermals();
        if(pulseSampling||System.Diagnostics.Stopwatch.GetTimestamp()<nextPulseSample)return;
        bool vram=PulseExtraRequested(6),disk=PulseExtraRequested(7),uptime=PulseExtraRequested(8);
        nextPulseSample=System.Diagnostics.Stopwatch.GetTimestamp()+2*System.Diagnostics.Stopwatch.Frequency;
        pulseSampling=true;
        ThreadPool.QueueUserWorkItem(delegate{
            double?[] next;
            ulong memoryUsed=0,memoryTotal=0,vramUsed=0,vramTotal=0;
            try{next=pulseReader.Read(vram,disk,uptime,out memoryUsed,out memoryTotal,out vramUsed,out vramTotal);}
            catch(Exception){next=new double?[PulseMetricCount];}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseSampling=false;
                if(quitting||fullscreenPaused)return;
                bool changed=pulseMemoryUsed!=memoryUsed||pulseMemoryTotal!=memoryTotal||pulseVramUsed!=vramUsed||pulseVramTotal!=vramTotal;
                pulseMemoryUsed=memoryUsed;pulseMemoryTotal=memoryTotal;pulseVramUsed=vramUsed;pulseVramTotal=vramTotal;
                for(int i=0;i<PulseMetricCount;i++)if(next[i].HasValue!=pulseSnapshot[i].HasValue||
                    (next[i].HasValue&&Math.Round(next[i].Value)!=Math.Round(pulseSnapshot[i].Value))){changed=true;break;}
                bool trend=pulseInspectorOptions!=null&&pulseInspectorOptions.LayoutMode==2||
                    pulseViews.Keys.Any(id=>p.Layout.ContainsKey(id)&&p.Layout[id].Visible&&PulseSettings(p.Layout[id]).LayoutMode==2);
                if(trend){
                    var reading=(double?[])next.Clone();reading[4]=pulseCpuTemperature;reading[5]=pulseBoardTemperature;
                    for(int i=9;i<PulseMetricCount;i++)reading[i]=pulseExternal[i];
                    pulseTrend.Enqueue(reading);while(pulseTrend.Count>48)pulseTrend.Dequeue();
                    pulseTrendFrame=pulseTrend.ToArray();
                }else if(pulseTrend.Count>0){pulseTrend.Clear();pulseTrendFrame=new double?[0][];}
                if(!changed&&!trend)return;
                pulseSnapshot=next;RepaintPulseReadings();
            }),System.Windows.Threading.DispatcherPriority.Background);
        });
    }
    void CheckPulseWidget(){
        var values=PickPulseThermals(new[]{
            new PulseTemperatureInput("/intelcpu/0/temperature/1","CPU Core #1",73),
            new PulseTemperatureInput("/intelcpu/0/temperature/5","CPU Package",64),
            new PulseTemperatureInput("/lpc/chip/temperature/2","Motherboard",41),
            new PulseTemperatureInput("/lpc/chip/temperature/3","AUX",96),
            new PulseTemperatureInput("/lpc/chip/temperature/4","CPU",91),
            new PulseTemperatureInput("/gpu-nvidia/0/temperature/0","CPU Package",99),
            new PulseTemperatureInput("/intelcpu/0/temperature/9","CPU Package",Double.NaN)
        });
        var logNow=new DateTime(2026,12,5,12,30,1);
        const string logIds=",/intelcpu/0/temperature/0,/lpc/nct6687d/temperature/1,/lpc/nct6687d/temperature/2";
        const string logNames="Time,\"CPU Package\",\"System\",\"Not a sensor, ignore\"";
        var extras=new double?[PulseMetricCount];
        ParsePulseLog(",/lpc/io/0/fan/0,/intelcpu/0/power/0,/gpu-nvidia/0/power/0,/nvme/0/temperature/0","Time,CPU Fan,CPU Package,GPU Package,Composite Temperature",
            "12/05/2026 12:30:00,1400,45,91,36",logNow,extras);
        CheckStudio(extras[9]==1400&&extras[11]==45&&extras[12]==91&&extras[13]==36,"Only known local hardware sensors are selected");
        var custom=new PulseOptions{LayoutMode=1,MetricOrder=new[]{4,4,-1,1}};
        custom.SetPart(4,1,false);
        var config=json.Deserialize<PulseOptions>(json.Serialize(custom.Copy()));
        CheckStudio(PulseOrdered(config).Take(3).SequenceEqual(new[]{4,1,0})&&!config.PartVisible(4,1)&&config.PartVisible(4,2),
            "Pulse layout, row order and independent parts round-trip");
        var logSample=ParsePulseLog(logIds,logNames,"12/05/2026 12:30:00,46,39.5,120",logNow);
        CheckStudio(logSample.Item1==46&&logSample.Item2==39.5&&
            !ParsePulseLog(logIds,logNames,"12/05/2026 12:20:00,46,39.5,120",logNow).Item1.HasValue&&
            !ParsePulseLog(logIds,logNames,"12/05/2026 12:30:00,46",logNow).Item1.HasValue,
            "Pulse accepts full fresh Libre Hardware Monitor CSV rows and rejects stale or partial rows");
        var amd=PickPulseThermals(new[]{new PulseTemperatureInput("/amd17cpu/0/temperature/0","Core (Tctl/Tdie)",59)});
        CheckStudio(values.Item1==64&&values.Item2==41&&amd.Item1==59&&!amd.Item2.HasValue&&
            !PickPulseThermals(new[]{new PulseTemperatureInput("/lpc/chip/temperature/0","CPU",61)}).Item1.HasValue,
            "CPU package and named motherboard readings never use GPU or ambiguous auxiliary temperatures");
        var extra=new PulseOptions();
        CheckStudio(!extra.ShowCpuTemperature&&!extra.ShowSystemDisk,"Existing compact Pulse layouts keep their original four rows");
        extra.Set(4,true);extra.Set(6,true);extra.Set(8,true);
        var saved=json.Deserialize<PulseOptions>(json.Serialize(extra.Copy()));
        CheckStudio(saved.Shows(4)&&saved.Shows(6)&&saved.Shows(8)&&!saved.Shows(5)&&FormatPulseValue(4,64)=="64 °C"&&
            FormatPulseValue(7,222).StartsWith("222 ")&&FormatPulseValue(8,78).Contains("18"),
            "Extra Pulse sensors are independent, persistent and use meaningful units");
        CheckStudio(PulseReader.CpuPercent(20,30,40)==(100.0*50/70)&&!PulseReader.CpuPercent(1,0,0).HasValue&&
            !PulseReader.CpuPercent(50,10,5).HasValue,"PC pulse reports CPU deltas only when valid");
        var p0=new Placement();var cfg=PulseSettings(p0);var box=new StackPanel();AddPulseOptions(box,p0,()=>{});
        ((CheckBox)((StackPanel)box.Children[0]).Children[1]).IsChecked=false;
        CheckStudio(StudioTestChildren(box).OfType<Button>().Any(button=>button.Name=="PulseSensorProviderDownload"&&button.ToolTip!=null),
            "Additional Pulse sensors give a clear link to the hardware monitor release without auto-installation");
        CheckCompanionSetupGuide(box,"PulseSetupGuide","Log Sensors");
        var copy=json.Deserialize<PulseOptions>(json.Serialize(cfg.Copy()));
        var preview=(StackPanel)PulseWidgetPreview(p0);
        CheckStudio(StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="cpu accent")&&
            StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="heading text"),"Pulse preview selects individual metric and heading colors");
        CheckStudio(!copy.ShowGpu&&copy.ShowCpu&&((DockPanel)preview.Children[2]).Visibility==Visibility.Collapsed&&
            FormatPulseValue(3,null)=="—","PC pulse preserves individual metric toggles and missing-data state");
        var demo=(StackPanel)PulseWidgetPreview(new Placement(),new double?[]{62,41,0,null});
        var gauges=StudioTestChildren(demo).OfType<PulseGauge>().ToArray();
        CheckStudio(gauges.Length==PulseMetricCount&&gauges[0].Ratio==.62&&gauges[1].Ratio==.41&&gauges[2].Ratio==0&&
            gauges[3].Ratio==null&&gauges[3].Visibility==Visibility.Collapsed&&PulseFraction(null)==null&&PulseFraction(Double.NaN)==null&&
            PulseFraction(1000)==1&&PulseRamDetail(8UL<<30,16UL<<30).Contains("8")&&PulseRamDetail(3,2)==null,
            "Pulse load gauges reflect measured percentages, preserve zero, and do not invent missing or temperature percentages");
        var styled=new Placement();
        styled.Look.Colors["cpu-label"]="#111111";
        styled.Look.Colors["cpu"]="#222222";
        styled.Look.Colors["pulse-labels"]="#44AA77";
        styled.Look.Colors["pulse-values"]="#9988CC";
        styled.Pulse.GaugeLength=40;
        var body=new StackPanel();
        var view=MakePulseView(body,styled,true);
        PaintPulseRows(styled,view.Heading,view.Rows,new double?[]{38,62});
        CheckStudio(view.Rows.Take(2).All(row=>
            ((SolidColorBrush)row.Label.Foreground).Color==(Color)ColorConverter.ConvertFromString("#44AA77")&&
            ((SolidColorBrush)row.Value.Foreground).Color==(Color)ColorConverter.ConvertFromString("#9988CC")&&row.Gauge.LengthPercent==40),
            "Grouped Pulse colors override individual colors and bars honor their length");
        styled.Look.Colors["unified-ink"]="#DAAA22";
        PaintPulseRows(styled,view.Heading,view.Rows,new double?[]{38,62});
        CheckStudio(view.Rows.Take(2).All(row=>((SolidColorBrush)row.Label.Foreground).Color==((SolidColorBrush)row.Value.Foreground).Color&&
            ((SolidColorBrush)row.Value.Foreground).Color==(Color)ColorConverter.ConvertFromString("#DAAA22")),"One Pulse color takes precedence");
        styled.Look.Colors.Remove("unified-ink");styled.Look.Colors.Remove("pulse-values");
        styled.Pulse.SetPart(0,4,false);
        PaintPulseRows(styled,view.Heading,view.Rows,new double?[]{38,62});
        CheckStudio(view.Rows[0].Gauge.Visibility==Visibility.Collapsed&&DockPanel.GetDock(view.Rows[0].Value)==Dock.Left&&
            DockPanel.GetDock(view.Rows[1].Value)==Dock.Right&&((SolidColorBrush)view.Rows[0].Value.Foreground).Color==(Color)ColorConverter.ConvertFromString("#222222"),
            "A single hidden gauge moves only its value and resetting group colors restores individual styling");
        var controlBox=new StackPanel();AddPulseOptions(controlBox,styled,()=>{});
        StudioTestChildren(controlBox).OfType<Slider>().Single(x=>x.Name=="PulseGaugeLength").Value=52;
        StudioTestChildren(controlBox).OfType<CheckBox>().Single(x=>x.Name=="PulseShowGauges").IsChecked=false;
        var savedGauge=json.Deserialize<PulseOptions>(json.Serialize(styled.Pulse.Copy()));
        PaintPulseRows(styled,view.Heading,view.Rows,new double?[]{38,62});
        CheckStudio(savedGauge.HideGauges&&savedGauge.GaugeLength==52&&view.Rows.All(row=>row.Gauge.Visibility==Visibility.Collapsed&&DockPanel.GetDock(row.Value)==Dock.Left),
            "Hiding all gauges moves all values and persists the previous length");
        CheckStudio(DraftMatchesRole(view.Rows[0].Label,"pulse-labels")&&DraftMatchesRole(view.Rows[0].Value,"pulse-values"),"Pulse group roles highlight their corresponding preview elements");
        var compact=new Placement{Width=510,Height=510};compact.Pulse.HideGauges=true;
        var shell=new Border{Child=PulseWidgetPreview(compact,new double?[]{38,62,69,55})};
        var win=new Window{Content=shell,Width=510,Height=510,MinWidth=160,MinHeight=48,SizeToContent=SizeToContent.Manual};
        SetPulseWindowSizing(win,shell,compact,new Size(310,174),48);
        shell.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
        CheckStudio(win.SizeToContent==SizeToContent.WidthAndHeight&&Double.IsNaN(win.Width)&&Double.IsNaN(win.Height)&&
            shell.DesiredSize.Width<300&&shell.DesiredSize.Height<190&&compact.Width==510&&compact.Height==510,
            "Text-only Pulse fits rendered content without overwriting manual saved dimensions");
        compact.Pulse.KeepManualSize=true;
        SetPulseWindowSizing(win,shell,compact,new Size(310,174),48);
        CheckStudio(win.SizeToContent==SizeToContent.Manual&&win.Width==510&&win.Height==510,
            "Opting out of compact fitting restores the manual size");
        var clicks=0;var quick=new ContextMenu();AddPulseQuickSizeMenu(quick,compact,()=>clicks++);
        var quickItem=quick.Items.OfType<MenuItem>().Single(x=>x.Name=="PulseQuickSize");
        CheckStudio(Equals(quickItem.Header,L("Ужать под текст","Fit to text")),"The Pulse shortcut is visible in the widget menu");
        quickItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        CheckStudio(PulseUsesCompactSizing(compact)&&compact.Width==510&&compact.Height==510&&clicks==1,"Quick fit keeps the manual dimensions");
        quickItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        CheckStudio(!PulseUsesCompactSizing(compact)&&clicks==2&&compact.Width==510&&compact.Height==510,"The same menu restores manual sizing");
        var trim=quick.Items.OfType<MenuItem>().Single(x=>x.Name=="PulseFitWidth");
        CheckStudio(Equals(trim.Header,L("Убрать пустоту справа","Trim empty space on the right")),"Pulse exposes right-only trimming in the context menu");
        compact.Pulse.ShowCpuTemperature=true;compact.Pulse.ShowBoardTemperature=true;compact.Pulse.ShowVram=true;
        var oldZoom=ResponsiveTileZoom("pulse",compact,510,510,false);
        trim.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var persisted=json.Deserialize<PulseOptions>(json.Serialize(compact.Pulse.Copy()));
        CheckStudio(persisted.FitWidthOnly&&!PulseUsesCompactSizing(compact)&&compact.Pulse.HideGauges&&clicks==3,
            "Right-only trim persists separately without changing enabled readings or gauges");
        var widthBody=PulseWidgetPreview(compact,new double?[]{38,62,69,55,49,42,45}) as StackPanel;
        widthBody.Width=Double.NaN;shell.Child=widthBody;
        SetPulseWindowSizing(win,shell,compact,new Size(310,174),48);
        SizeTileContent("pulse",win,shell,widthBody,compact);
        shell.Measure(new Size(Double.PositiveInfinity,510));
        CheckStudio(win.SizeToContent==SizeToContent.Width&&Double.IsNaN(win.Width)&&win.Height==510&&
            Math.Abs(ContentZoom(widthBody)-oldZoom)<.001&&shell.DesiredSize.Width<510&&
            compact.Width==510&&compact.Height==510,"Right-only trim narrows the frame without shrinking text or height");
        trim.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        SetPulseWindowSizing(win,shell,compact,new Size(310,174),48);
        CheckStudio(win.SizeToContent==SizeToContent.Manual&&win.Width==510&&win.Height==510&&clicks==4,
            "Right-only trim restores the saved width without changing the saved height");
    }

    sealed class PulseTemperatureInput {
        public readonly string Id,Name;
        public readonly double Value;
        public PulseTemperatureInput(string id,string name,double value){Id=(id??"").Trim().ToLowerInvariant();Name=(name??"").Trim().ToLowerInvariant();Value=value;}
    }
    static Tuple<double?,double?> PickPulseThermals(IEnumerable<PulseTemperatureInput> sensors){
        double? cpu=null,board=null;int priority=0;
        foreach(var sensor in sensors){
            if(Double.IsNaN(sensor.Value)||Double.IsInfinity(sensor.Value)||sensor.Value<=0||sensor.Value>150||
                sensor.Id.IndexOf("/temperature/",StringComparison.Ordinal)<0)continue;
            if(sensor.Id.StartsWith("/intelcpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amdcpu/",StringComparison.Ordinal)||
                sensor.Id.StartsWith("/amd17cpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amd10cpu/",StringComparison.Ordinal)||
                sensor.Id.StartsWith("/amd0fcpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amd19cpu/",StringComparison.Ordinal)){
                int rank=sensor.Name=="cpu package"?3:sensor.Name=="core (tctl/tdie)"||sensor.Name=="cpu (tctl/tdie)"||
                    sensor.Name=="core (tdie)"||sensor.Name=="cpu (tdie)"?2:
                    sensor.Name.StartsWith("cpu core #",StringComparison.Ordinal)||sensor.Name.StartsWith("core #",StringComparison.Ordinal)?1:0;
                if(rank>0&&(rank>priority||rank==priority&&(!cpu.HasValue||sensor.Value>cpu.Value))){
                    cpu=sensor.Value;priority=rank;
                }
            }else if(sensor.Id.StartsWith("/lpc/",StringComparison.Ordinal)&&
                (sensor.Name=="motherboard"||sensor.Name=="mainboard"||sensor.Name=="system"||sensor.Name=="system temperature")){
                if(!board.HasValue||sensor.Value>board.Value)board=sensor.Value;
            }
        }
        return Tuple.Create(cpu,board);
    }
    static string[] SplitPulseCsv(string row){
        var fields=new List<string>();var value=new System.Text.StringBuilder();bool quoted=false;
        foreach(char ch in row){
            if(ch=='"'){quoted=!quoted;continue;}
            if(ch==','&&!quoted){fields.Add(value.ToString());value.Clear();}
            else value.Append(ch);
        }
        if(quoted)return new string[0];
        fields.Add(value.ToString());return fields.ToArray();
    }
    static Tuple<double?,double?> ParsePulseLog(string ids,string names,string row,DateTime now,double?[] extra=null){
        var headings=SplitPulseCsv(ids);var labels=SplitPulseCsv(names);var values=SplitPulseCsv(row);
        DateTime sampled;
        if(headings.Length!=labels.Length||headings.Length!=values.Length||headings.Length<2||
            !DateTime.TryParseExact(values[0],"G",CultureInfo.InvariantCulture,DateTimeStyles.None,out sampled)||
            sampled>now.AddSeconds(5)||sampled<now.AddSeconds(-90))return Tuple.Create((double?)null,(double?)null);
        var sensors=new List<PulseTemperatureInput>();
        for(int i=1;i<headings.Length;i++){
            double val;
            if(Double.TryParse(values[i],NumberStyles.Float,CultureInfo.InvariantCulture,out val))
                if(!Double.IsNaN(val)&&!Double.IsInfinity(val)){
                    var sensor=new PulseTemperatureInput(headings[i],labels[i],val);
                    sensors.Add(sensor);
                    if(extra==null)continue;
                    int slot=-1;var id=sensor.Id;var name=sensor.Name;
                    if(id.Contains("/fan/")&&id.StartsWith("/lpc/")&&name=="cpu fan")slot=9;
                    if(id.Contains("/fan/")&&id.StartsWith("/gpu-")&&name.StartsWith("gpu fan"))slot=10;
                    if(id.Contains("/power/")&&id.Contains("cpu/")&&name=="cpu package")slot=11;
                    if(id.Contains("/power/")&&id.StartsWith("/gpu-")&&(name=="gpu package"||name=="gpu power"))slot=12;
                    if(id.Contains("/temperature/")&&(id.StartsWith("/nvme/")||id.StartsWith("/ssd/"))&&(name=="composite temperature"||name=="temperature"))slot=13;
                    if(slot>=0&&val>=0&&val<=(slot<=10?30000:slot<=12?2500:150)&&(slot!=13||val>0))
                        extra[slot]=Math.Max(extra[slot]??0,val);
                }
        }
        return PickPulseThermals(sensors);
    }
    static string ReadPulseLogChunk(FileStream stream,long offset,int count){
        var data=new byte[count];stream.Position=offset;int read=0;
        while(read<count){int next=stream.Read(data,read,count-read);if(next<=0)break;read+=next;}
        return System.Text.Encoding.UTF8.GetString(data,0,read).TrimStart('\ufeff');
    }
    static Tuple<double?,double?> ReadPulseLocalLog(double?[] extra=null){
        var missing=Tuple.Create((double?)null,(double?)null);
        try{
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","LibreHardwareMonitor-0.9.6");
            if(!Directory.Exists(folder))return missing;
            var now=DateTime.Now;
            var logs=Directory.EnumerateFiles(folder,"LibreHardwareMonitorLog-*.csv",SearchOption.TopDirectoryOnly).Take(256)
                .Select(p=>new FileInfo(p)).Where(f=>f.LastWriteTime>=now.AddSeconds(-90)&&(f.Attributes&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(f=>f.LastWriteTime).Take(4);
            foreach(var log in logs)try{
                using(var stream=new FileStream(log.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    const int cap=65536;
                    long size=stream.Length;
                    var header=ReadPulseLogChunk(stream,0,(int)Math.Min(size,cap)).Split('\n');
                    if(header.Length<3)continue;
                    var tail=ReadPulseLogChunk(stream,Math.Max(0,size-cap),(int)Math.Min(size,cap));
                    int end=tail.LastIndexOf('\n');
                    if(end<0)continue;
                    int start=end>0?tail.LastIndexOf('\n',end-1):-1;
                    if(start<0||start+1==end)continue;
                    var match=ParsePulseLog(header[0].TrimEnd('\r'),header[1].TrimEnd('\r'),
                        tail.Substring(start+1,end-start-1).TrimEnd('\r'),now,extra);
                    if(match.Item1.HasValue||match.Item2.HasValue||extra!=null&&extra.Any(x=>x.HasValue))return match;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return missing;
    }

    static Tuple<double?,double?> ReadPulseThermals(double?[] extra){
        var live=ReadPulseLocalLog(extra);
        double? cpu=live.Item1,board=live.Item2;
        if(cpu.HasValue&&board.HasValue)return live;
        foreach(var scope in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
            var sensors=new List<PulseTemperatureInput>();
            try{
                var options=new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromMilliseconds(850)};
                using(var query=new ManagementObjectSearcher(scope,"SELECT Name, Identifier, Value FROM Sensor WHERE SensorType='Temperature'",options))
                using(var result=query.Get()){
                    foreach(ManagementObject row in result)using(row){
                        if(sensors.Count>=160)break;
                        var value=row["Value"];
                        if(value is float||value is double)
                            sensors.Add(new PulseTemperatureInput(row["Identifier"] as string,row["Name"] as string,Convert.ToDouble(value,CultureInfo.InvariantCulture)));
                    }
                }
            }catch(ManagementException){}catch(System.Runtime.InteropServices.COMException){}catch(UnauthorizedAccessException){}
            var got=PickPulseThermals(sensors);
            if(!cpu.HasValue)cpu=got.Item1;
            if(!board.HasValue)board=got.Item2;
            if(cpu.HasValue&&board.HasValue)break;
        }
        return Tuple.Create(cpu,board);
    }

    sealed class PulseReader {
        [StructLayout(LayoutKind.Sequential)] struct FileTime {
            public uint Low,High;
            public ulong Value {get{return ((ulong)High<<32)|Low;}}
        }
        [StructLayout(LayoutKind.Sequential)] struct MemStat {
            public uint Size,Load;
            public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,ExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)] struct CounterItem {
            public IntPtr Name;
            public uint Status;
            public double Value;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStat data);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("pdh.dll")] static extern uint PdhOpenQuery(IntPtr data,IntPtr user,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint bytes,out uint count,IntPtr buffer);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr library,string function);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr library);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvCount(out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvHandle(uint index,out IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvTemp(IntPtr handle,uint sensor,out uint degrees);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvUsage(IntPtr handle,out Utilization usage);
        [StructLayout(LayoutKind.Sequential)] struct Utilization {public uint Gpu,Memory;}
        [StructLayout(LayoutKind.Sequential)] struct NvMem {public ulong Total,Free,Used;}
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvMemory(IntPtr handle,out NvMem data);

        ulong idleBefore,kernelBefore,userBefore;
        bool cpuPrimed;
        IntPtr query,counter;
        DateTime retryGpu;
        long lastRead;
        bool triedNv;
        readonly List<IntPtr> nvDevices=new List<IntPtr>();
        NvTemp temperature;
        NvUsage utilization;
        NvMemory videoMemory;
        static T NvSymbol<T>(IntPtr lib,string symbol) where T:class {
            IntPtr ptr=GetProcAddress(lib,symbol);return ptr==IntPtr.Zero?null:Marshal.GetDelegateForFunctionPointer(ptr,typeof(T)) as T;
        }
        void FindNv(){
            if(triedNv)return;
            triedNv=true;
            foreach(string path in new[]{Path.Combine(Environment.SystemDirectory,"nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvml.dll")}){
                if(!Path.IsPathRooted(path)||!File.Exists(path))continue;
                IntPtr lib=LoadLibraryExW(path,IntPtr.Zero,0x00000100U|0x00000800U);
                if(lib==IntPtr.Zero)continue;
                var init=NvSymbol<NvInit>(lib,"nvmlInit_v2");var shutdown=NvSymbol<NvInit>(lib,"nvmlShutdown");
                var count=NvSymbol<NvCount>(lib,"nvmlDeviceGetCount_v2");var handle=NvSymbol<NvHandle>(lib,"nvmlDeviceGetHandleByIndex_v2");
                if(init==null||shutdown==null||count==null||handle==null||init()!=0){FreeLibrary(lib);continue;}
                uint n;
                if(count(out n)==0)for(uint i=0;i<Math.Min(n,16U);i++){
                    IntPtr device;if(handle(i,out device)==0&&device!=IntPtr.Zero)nvDevices.Add(device);
                }
                temperature=NvSymbol<NvTemp>(lib,"nvmlDeviceGetTemperature");utilization=NvSymbol<NvUsage>(lib,"nvmlDeviceGetUtilizationRates");
                videoMemory=NvSymbol<NvMemory>(lib,"nvmlDeviceGetMemoryInfo");
                if(nvDevices.Count>0&&(temperature!=null||utilization!=null||videoMemory!=null))return; // Keep module loaded for its delegates.
                nvDevices.Clear();temperature=null;utilization=null;videoMemory=null;
                shutdown();FreeLibrary(lib);
            }
        }
        public static double? CpuPercent(ulong idle,ulong kernel,ulong user){
            double total=(double)kernel+user;
            return total<=0||idle>total?(double?)null:100.0*(total-idle)/total;
        }
        double? ReadCpu(){
            FileTime idle,kernel,user;
            if(!GetSystemTimes(out idle,out kernel,out user)){cpuPrimed=false;return null;}
            ulong a=idle.Value,b=kernel.Value,c=user.Value;
            double? result=cpuPrimed&&a>=idleBefore&&b>=kernelBefore&&c>=userBefore?CpuPercent(a-idleBefore,b-kernelBefore,c-userBefore):null;
            idleBefore=a;kernelBefore=b;userBefore=c;cpuPrimed=true;
            return result;
        }
        static double? ReadRam(out ulong used,out ulong total){
            used=total=0;
            var m=new MemStat{Size=(uint)Marshal.SizeOf(typeof(MemStat))};
            if(!GlobalMemoryStatusEx(ref m)||m.TotalPhysical==0||m.AvailablePhysical>m.TotalPhysical)return null;
            total=m.TotalPhysical;used=total-m.AvailablePhysical;
            return 100.0*used/total;
        }
        void ResetGpuQuery(){
            if(query!=IntPtr.Zero)PdhCloseQuery(query);
            query=IntPtr.Zero;counter=IntPtr.Zero;retryGpu=DateTime.UtcNow.AddSeconds(45);
        }
        double? ReadGpu(){
            if(query==IntPtr.Zero){
                if(DateTime.UtcNow<retryGpu)return null;
                if(PdhOpenQuery(IntPtr.Zero,IntPtr.Zero,out query)!=0||
                    PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out counter)!=0){ResetGpuQuery();return null;}
                if(PdhCollectQueryData(query)!=0)ResetGpuQuery();
                return null;
            }
            if(PdhCollectQueryData(query)!=0){ResetGpuQuery();return null;}
            uint bytes=0,count;
            if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,IntPtr.Zero)!=0x800007D2U||bytes==0||bytes>512*1024)return null;
            IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
            try{
                if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,buffer)!=0)return null;
                int stride=Marshal.SizeOf(typeof(CounterItem));var engines=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
                for(int i=0;i<count&&i<bytes/stride;i++){
                    var row=(CounterItem)Marshal.PtrToStructure(IntPtr.Add(buffer,i*stride),typeof(CounterItem));
                    if(row.Status>1||Double.IsNaN(row.Value)||Double.IsInfinity(row.Value)||row.Name==IntPtr.Zero)continue;
                    string name=Marshal.PtrToStringUni(row.Name);int keyStart=name.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                    if(keyStart<0)continue;
                    string engine=name.Substring(keyStart);double total;
                    engines.TryGetValue(engine,out total);
                    engines[engine]=Math.Min(100,total+Math.Max(0,row.Value));
                }
                double? busiest=null;foreach(double value in engines.Values)if(!busiest.HasValue||value>busiest.Value)busiest=value;
                return busiest;
            }finally{Marshal.FreeHGlobal(buffer);}
        }
        public double?[] Read(bool vram,bool disk,bool uptime,out ulong memoryUsed,out ulong memoryTotal,out ulong vramUsed,out ulong vramTotal){
            vramUsed=vramTotal=0;
            long tick=System.Diagnostics.Stopwatch.GetTimestamp();
            if(lastRead!=0&&tick-lastRead>12*System.Diagnostics.Stopwatch.Frequency){
                cpuPrimed=false;
                if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;counter=IntPtr.Zero;}
            }
            lastRead=tick;
            var next=new double?[PulseMetricCount];next[0]=ReadCpu();next[2]=ReadRam(out memoryUsed,out memoryTotal);next[1]=ReadGpu();
            FindNv();
            foreach(IntPtr device in nvDevices){
                uint value;
                if(temperature!=null&&temperature(device,0,out value)==0&&value<=150&&(!next[3].HasValue||value>next[3].Value))next[3]=value;
            }
            if(!next[1].HasValue&&utilization!=null)foreach(IntPtr device in nvDevices){
                Utilization use;
                if(utilization(device,out use)==0&&use.Gpu<=100&&(!next[1].HasValue||use.Gpu>next[1].Value))next[1]=use.Gpu;
            }
            if(vram&&videoMemory!=null){
                foreach(var device in nvDevices){
                    NvMem state;
                    if(videoMemory(device,out state)!=0||state.Total==0||state.Used>state.Total)continue;
                    var percent=100.0*state.Used/state.Total;
                    if(!next[6].HasValue||percent>next[6].Value){next[6]=percent;vramUsed=state.Used;vramTotal=state.Total;}
                }
            }
            if(disk)try{
                var root=Path.GetPathRoot(Environment.SystemDirectory);
                if(!String.IsNullOrEmpty(root)){
                    var drive=new DriveInfo(root);
                    if(drive.DriveType==DriveType.Fixed&&drive.IsReady)next[7]=drive.AvailableFreeSpace/1073741824.0;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            if(uptime)next[8]=Math.Floor(GetTickCount64()/60000.0);
            return next;
        }
    }
}

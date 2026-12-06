using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

public partial class Desk {
    const string SlotHomeSection="SlotHome";
    static readonly AppPalette slotDark=new AppPalette("InterfaceDark","Тёмная","#1B1C1E","#1E1F21","#242527","#393B3E","#F1F2F4","#A5A9B0","#81BDFF","#2D3845","#242527","#242527");
    static readonly AppPalette slotLight=new AppPalette("InterfaceLight","Светлая","#F5F6F8","#ECEFF3","#FFFFFF","#CCD2DB","#191E26","#505C6B","#235FA1","#DEEBF9","#FFFFFF","#F1F5F9");
    AppPalette EffectiveSlotInterface(){
        if(p.SlotInterface=="Light")return slotLight;
        if(p.SlotInterface=="Dark")return slotDark;
        return p.Theme=="Midnight"?slotDark:p.Theme=="Paper"?slotLight:Palette(p.Theme);
    }
    static bool lightInterfaceAccentNeedsContrast(AppPalette palette,Color accent){return (palette==slotLight||palette.Id=="Sorbet")&&WidgetColorContrast(accent,StudioBase.Color)<4.5;}
    void SetSlotInterface(string mode){
        var old=p.SlotInterface;p.SlotInterface=mode;
        if(!IsDesignSelfTest&&!SaveProfile())p.SlotInterface=old;
        ApplyAppPalette();Background=StudioBase;
    }
    FrameworkElement SlotInterfaceSelector(){
        var section=new StackPanel{Margin=new Thickness(0,12,0,10)};
        section.Children.Add(StudioTitle(L("Тема интерфейса","Interface theme"),15));
        var buttons=new WrapPanel{Margin=new Thickness(0,4,0,1)};
        section.Children.Add(buttons);
        Action refresh=()=>{};
        string[] labels={L("Тёмная","Dark"),L("Светлая","Light"),L("Из оформления","From style")};
        var modes=new[]{"Dark","Light",""};
        for(int i=0;i<3;i++){
            int index=i;
            var button=StudioButton(labels[index],()=>{SetSlotInterface(modes[index]);refresh();});
            button.Name="SlotInterface"+(index==2?"Style":modes[index]);button.Tag=modes[index];
            buttons.Children.Add(button);
        }
        refresh=()=>{foreach(Button button in buttons.Children){
            var effective=EffectiveSlotInterface();
            bool selected=(string)button.Tag=="Dark"?effective==slotDark:(string)button.Tag=="Light"?effective==slotLight:effective!=slotDark&&effective!=slotLight;
            button.Background=selected?StudioSelected:StudioPanel;
            AutomationProperties.SetItemStatus(button,selected?L("Выбрано","Selected"):"");
        }};
        refresh();
        return section;
    }
    static FrameworkElement SlotOverviewGlyph(string id,int size,Brush ink){
        string path;
        switch(id){
            case "clock":path="M 12 3 A 9 9 0 1 1 11.99 3 M 12 7 V 12 L 15 14";break;
            case "weather":path="M 6 18 A 4 4 0 1 1 6 10 A 5.5 5.5 0 0 1 16.5 11 A 3.5 3.5 0 1 1 18 18 Z";break;
            case "music":path="M 8 17 V 6 L 19 4 V 15 M 8 17 A 3 2 0 1 1 2 17 A 3 2 0 1 1 8 17 M 19 15 A 3 2 0 1 1 13 15 A 3 2 0 1 1 19 15";break;
            default:path="M 4 4 H 20 V 20 H 4 Z M 4 9 H 20 M 10 9 V 20";break;
        }
        return new Viewbox{Width=size,Height=size,Child=new Path{Data=Geometry.Parse(path),Stroke=ink,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,Width=24,Height=24}};
    }
    static Brush SlotOverviewLandscape(){
        var g=new DrawingGroup();
        using(var dc=g.Open()){
            var baseBrush=new LinearGradientBrush(ColorBrush("#111329").Color,ColorBrush("#6B5274").Color,90);
            dc.DrawRectangle(baseBrush,null,new Rect(0,0,1000,460));
            var halo=new RadialGradientBrush(ColorBrush("#45E9C6EB").Color,ColorBrush("#00E9C6EB").Color);
            dc.DrawEllipse(halo,null,new Point(725,125),125,125);
            dc.DrawEllipse(ColorBrush("#B5E9C6EB"),null,new Point(725,125),37,37);
            var art=new[]{
                new[]{"#464B75","M0,248 L105,170 183,211 263,116 341,218 397,183 472,235 568,155 641,206 708,150 818,231 903,195 1000,248V460H0Z"},
                new[]{"#373B67","M0,281 L111,238 205,286 315,216 399,280 473,254 562,284 666,236 748,277 873,200 960,237 1000,221V460H0Z"},
                new[]{"#262C51","M0,325 L145,278 243,326 358,276 494,322 565,302 649,260 739,320 813,307 1000,271V460H0Z"},
                new[]{"#1E2444","M0,378 L144,320 265,365 345,341 409,369 522,341 591,371 693,325 827,362 922,310 1000,343V460H0Z"},
                new[]{"#171E38","M0,409 L135,360 262,407 353,394 475,422 614,381 731,408 867,376 1000,408V460H0Z"}};
            foreach(var layer in art)dc.DrawGeometry(ColorBrush(layer[0]),null,Geometry.Parse(layer[1]));
        }
        g.Freeze();var b=new DrawingBrush(g){Stretch=Stretch.UniformToFill};b.Freeze();return b;
    }
    static readonly Lazy<Brush> slotOverviewLandscape=new Lazy<Brush>(SlotOverviewLandscape);
    readonly SolidColorBrush slotHomeBody=ColorBrush("#DC20212B");
    FrameworkElement HomeGlance(string id){
        var panel=new StackPanel();
        var primary=Caption("",id=="music"?13:26,Brushes.White,true);
        var secondary=Caption("",10,ColorBrush("#BCC3CF"),false);secondary.Margin=new Thickness(0,3,0,0);
        primary.TextTrimming=secondary.TextTrimming=TextTrimming.CharacterEllipsis;
        if(id=="music"){
            var line=new DockPanel{LastChildFill=true};
            var cover=new Image{Width=34,Height=34,Stretch=Stretch.UniformToFill,Margin=new Thickness(0,0,9,0),Source=Sample("Dynasty")};
            RenderOptions.SetBitmapScalingMode(cover,BitmapScalingMode.HighQuality);
            DockPanel.SetDock(cover,Dock.Left);line.Children.Add(cover);
            panel.Children.Add(line);var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};line.Children.Add(labels);
            labels.Children.Add(primary);labels.Children.Add(secondary);
            var bar=new ProgressBar{Minimum=0,Maximum=1,Value=0,Height=3,Margin=new Thickness(0,9,0,0),Foreground=StudioMint,Background=ColorBrush("#42FFFFFF"),IsHitTestVisible=false};panel.Children.Add(bar);
            Action refresh=()=>{
                primary.Text=String.IsNullOrWhiteSpace(status)?DisplayName(id):status;
                secondary.Text=performer??"";if(art!=null)cover.Source=art;else cover.Source=Sample("Dynasty");
                try{var current=presentedMedia; if(current!=null){var t=current.GetTimelineProperties();double span=(t.EndTime-t.StartTime).TotalSeconds;
                    bar.Value=span>0?Math.Max(0,Math.Min(1,(t.Position-t.StartTime).TotalSeconds/span)):0;}else bar.Value=0;}catch(System.Runtime.InteropServices.COMException){bar.Value=0;}
            };
            panel.Tag=refresh;refresh();
        }else{
            if(id=="weather"){
                var row=new StackPanel{Orientation=Orientation.Horizontal};
                var glyph=SlotOverviewGlyph("weather",15,Brushes.White);glyph.Margin=new Thickness(0,0,7,0);row.Children.Add(glyph);row.Children.Add(primary);panel.Children.Add(row);
            }else panel.Children.Add(primary);
            panel.Children.Add(secondary);
            Action refresh=()=>{
                if(id=="clock"){var now=DateTime.Now;primary.Text=now.ToString("HH:mm",UiCulture);secondary.Text=now.ToString("dddd, d MMMM",UiCulture);}
                else {primary.Text=String.IsNullOrWhiteSpace(p.Forecast)?"—":p.Forecast;secondary.Text=String.IsNullOrWhiteSpace(p.City)?L("Погода","Weather"):p.City;}
            };
            panel.Tag=refresh;refresh();
        }
        return new Border{Child=panel,Padding=new Thickness(12,9,12,9),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
            BorderBrush=ColorBrush("#40FFFFFF"),Background=slotHomeBody,Name="HomeGlance"+Char.ToUpperInvariant(id[0])+id.Substring(1)};
    }
    void ShowSlotHome(){
        if(editor!=null)editor.Close();
        var page=new DockPanel{Name="SlotOverviewPage",Background=StudioBase};
        var foot=new DockPanel{Margin=new Thickness(22,9,18,9)};
        var layouts=StudioButton(L("Раскладки","Layouts"),()=>{layoutSidebarSection=1;ShowStudioPlacements();});layouts.Name="SlotOverviewLayouts";
        DockPanel.SetDock(layouts,Dock.Right);foot.Children.Add(layouts);
        var footerStatus=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        footerStatus.Children.Add(new Ellipse{Width=6,Height=6,Fill=StudioGood,Margin=new Thickness(0,0,8,0)});
        footerStatus.Children.Add(Label(DesktopDraftCount()>0?L("Есть черновик раскладки","Layout draft available"):L("Текущая раскладка","Current layout"),11,StudioMuted));
        foot.Children.Add(footerStatus);
        var footBand=new Border{Name="SlotOverviewFooter",Background=StudioRail,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,1,0,0),Child=foot};
        DockPanel.SetDock(footBand,Dock.Bottom);page.Children.Add(footBand);
        var body=new StackPanel{Margin=new Thickness(22,18,18,17)};
        page.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var head=new DockPanel{Margin=new Thickness(0,0,0,4)};
        var add=StudioButton(L("+ Добавить","+ Add"),ShowStudioLibrary,true);add.Name="SlotOverviewAdd";add.Margin=new Thickness(9,0,0,0);
        DockPanel.SetDock(add,Dock.Right);head.Children.Add(add);head.Children.Add(StudioTitle(SectionName("Мои виджеты"),31));
        body.Children.Add(head);
        var desc=Label(L("Собери рабочий стол под себя.","Make your desktop your own."),12,StudioMuted);
        desc.Margin=new Thickness(0,1,0,16);body.Children.Add(desc);
        var artCanvas=new Grid{Background=slotOverviewLandscape.Value,ClipToBounds=true,Margin=new Thickness(0)};
        if(currentDesktopArt!=null)artCanvas.Background=new ImageBrush(currentDesktopArt){Stretch=Stretch.UniformToFill};
        var artFrame=new Border{Name="SlotOverviewPreview",Height=205,Child=artCanvas,CornerRadius=new CornerRadius(9),BorderBrush=StudioEdge,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,13)};
        var refreshers=new System.Collections.Generic.List<Action>();
        foreach(string id in new[]{"clock","weather","music"}){
            Placement placement;if(!p.Layout.TryGetValue(id,out placement)||!placement.Visible)continue;
            var card=(Border)HomeGlance(id);var panel=(StackPanel)card.Child;refreshers.Add((Action)panel.Tag);
            card.HorizontalAlignment=id=="weather"?HorizontalAlignment.Right:HorizontalAlignment.Left;
            card.VerticalAlignment=id=="music"?VerticalAlignment.Bottom:VerticalAlignment.Top;
            card.Width=id=="music"?213:id=="clock"?151:130;card.Margin=new Thickness(15);
            artCanvas.Children.Add(card);
        }
        var previewButton=new Button{Name="SlotOverviewEditLayout",Content=artFrame,Template=DesktopMapButton.Value,
            BorderBrush=StudioMint,HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=Cursors.Hand};
        AutomationProperties.SetName(previewButton,L("Открыть редактор раскладки","Open layout editor"));
        previewButton.ToolTip=L("Открыть редактор раскладки","Open layout editor");
        previewButton.Click+=(s,e)=>{layoutSidebarSection=0;ShowStudioPlacements();};body.Children.Add(previewButton);
        var active=tiles.Keys.Where(id=>p.Layout[id].Visible).OrderBy(id=>id=="clock"?0:id=="weather"?1:id=="music"?2:3).ToArray();
        var label=StudioTitle(L("На рабочем столе","On desktop")+" · "+active.Length,13);
        label.Margin=new Thickness(0,0,0,7);body.Children.Add(label);
        var cardsView=new UniformGrid{Columns=3};
        body.Children.Add(cardsView);
        foreach(var id in active){
            var idCopy=id;
            var box=new StackPanel();
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            var icon=SlotOverviewGlyph(WidgetKind(id),15,StudioMint);icon.Margin=new Thickness(0,0,7,0);row.Children.Add(icon);
            var caption=Caption(DisplayName(id),13,StudioText,true);caption.TextTrimming=TextTrimming.CharacterEllipsis;row.Children.Add(caption);box.Children.Add(row);
            var hint=Caption(WidgetKind(id)=="clock"?L("Время и дата","Time and date"):WidgetKind(id)=="weather"?L("Краткий прогноз","Local weather"):WidgetKind(id)=="music"?L("Плеер и обложка","Player and cover"):L("Настроить виджет","Configure widget"),10,StudioMuted,false);
            hint.TextTrimming=TextTrimming.CharacterEllipsis;hint.Margin=new Thickness(0,4,0,0);box.Children.Add(hint);
            var action=StudioButton("",()=>EditWidget(idCopy));
            action.Content=box;action.MinHeight=64;
            action.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='edge' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='8' Padding='12,7'><ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='Opacity' Value='.85'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='BorderThickness' Value='2'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
            action.BorderBrush=StudioEdge;action.Margin=new Thickness(0,0,8,8);action.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(action,DisplayName(idCopy));cardsView.Children.Add(action);
        }
        if(active.Length==0){var empty=Label(L("Пока нет виджетов. Добавь первый из библиотеки.","No desktop widgets yet. Add one from the library."),12,StudioMuted);empty.TextWrapping=TextWrapping.Wrap;body.Children.Add(empty);}
        var refreshTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        refreshTimer.Tick+=(s,e)=>{if(!IsVisible||fullscreenPaused)return;foreach(var refresh in refreshers)refresh();};
        page.Loaded+=(s,e)=>{if(!IsDesignSelfTest&&refreshers.Count>0)refreshTimer.Start();};
        page.Unloaded+=(s,e)=>refreshTimer.Stop();
        refreshPlacementPage=null;
        SetStudioSection(SlotHomeSection,page,false);
    }
    void CheckSlotOverview(Action measure,Action<string> capture){
        var old=p.SlotInterface;
        var ids=new[]{"clock","weather","music"};
        var visible=ids.Select(id=>p.Layout[id].Visible).ToArray();
        try{
            foreach(var id in ids)p.Layout[id].Visible=true;
            SetSlotInterface("Dark");ShowSlotHome();measure();
            var elements=StudioTestChildren(studioContent).ToArray();
            CheckStudio(elements.OfType<Button>().Any(b=>b.Name=="SlotOverviewAdd")&&elements.OfType<Border>().Any(b=>b.Name=="SlotOverviewFooter")&&
                elements.OfType<Border>().Count(b=>b.Name.StartsWith("HomeGlance",StringComparison.Ordinal))==3,"Slot overview mirrors visible widgets and keeps its footer");
            capture("42-overview-dark");
            SetSlotInterface("Light");measure();capture("43-overview-light");
            CheckStudio(StudioBase.Color==ColorBrush("#F5F6F8").Color&&new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Profile>(json.Serialize(p)).SlotInterface=="Light",
                "Light shell persists while widget themes stay independent");
            elements.OfType<Button>().Single(b=>b.Name=="SlotOverviewLayouts").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(studioSection=="Мои виджеты"&&layoutSidebarSection==1,"Overview layouts opens the existing editor with presets selected");
        }finally{
            for(int i=0;i<ids.Length;i++)p.Layout[ids[i]].Visible=visible[i];
            p.SlotInterface=old;ApplyAppPalette();ShowStudioLibrary();measure();
        }
    }
}


using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;

public sealed class WidgetLook {
    public string Font="",ClockLayout="classic",WeatherIconStyle="classic";
    public Dictionary<string,string> ElementFonts=new Dictionary<string,string>();
    public Dictionary<string,WidgetPartPosition> ElementPositions=new Dictionary<string,WidgetPartPosition>();
    public int LyricLines=2;
    public bool LyricKeepAll=true;
    public double MusicControlGap=6;
    public bool WaveOn=false,WaveReverse=false,WaveAudioReactive=false;
    public string WaveStyle="mirror",WaveSlot="right",WavePalette="classic";
    public double WaveWidth=75,WaveHeight=33,WaveX=0,WaveY=0,WaveDensity=30,WaveOpacity=85,WaveGain=1.35,WaveSmooth=46;
    public double LyricFontSize=13,LyricFadeMs=225,LyricHeight=0,LyricOffsetMs=0;
    public double MusicCoverRound=-1;
    public string LyricsStyle="fade",TransportStyle="spotify",VolumeAlignment="right",PlayerLayout="classic";
    public string MusicSourcePosition="default";
    public Dictionary<string,string> Colors=new Dictionary<string,string>();
    public Dictionary<string,bool> Parts=new Dictionary<string,bool>();
    public List<string> CalendarHolidays=new List<string>();
    public string CalendarTodayMarker="fill",CalendarView="month";
    public List<CalendarAgendaEntry> CalendarEvents=new List<CalendarAgendaEntry>();
    public WidgetLook Copy(){
        return new WidgetLook{Font=Font??"",ClockLayout=ClockLayout??"classic",WeatherIconStyle=WeatherIconStyle??"classic",ElementFonts=new Dictionary<string,string>(ElementFonts??new Dictionary<string,string>()),ElementPositions=Desk.CopyWidgetPartPositions(ElementPositions),MusicCoverRound=MusicCoverRound,MusicControlGap=MusicControlGap,WaveOn=WaveOn,WaveReverse=WaveReverse,WaveAudioReactive=WaveAudioReactive,WaveStyle=WaveStyle,WaveSlot=WaveSlot,WavePalette=WavePalette??"classic",WaveWidth=WaveWidth,WaveHeight=WaveHeight,WaveX=WaveX,WaveY=WaveY,WaveDensity=WaveDensity,WaveOpacity=WaveOpacity,WaveGain=WaveGain,WaveSmooth=WaveSmooth,LyricsStyle=LyricsStyle,LyricLines=LyricLines,LyricKeepAll=LyricKeepAll,LyricFontSize=LyricFontSize,LyricFadeMs=LyricFadeMs,LyricHeight=LyricHeight,LyricOffsetMs=LyricOffsetMs,TransportStyle=TransportStyle??"spotify",VolumeAlignment=VolumeAlignment??"right",PlayerLayout=PlayerLayout??"classic",MusicSourcePosition=MusicSourcePosition??"default",Colors=new Dictionary<string,string>(Colors??new Dictionary<string,string>()),Parts=new Dictionary<string,bool>(Parts??new Dictionary<string,bool>()),CalendarHolidays=new List<string>(CalendarHolidays??new List<string>()),CalendarTodayMarker=CalendarTodayMarker??"fill",CalendarView=CalendarView??"month",CalendarEvents=(CalendarEvents??new List<CalendarAgendaEntry>()).Where(x=>x!=null).Take(64).Select(x=>x.Copy()).ToList()};
    }
}
public partial class Desk {
    TextBlock clockDay,weatherCity,weatherUpdated,weatherZone;
    const string DefaultFont="По умолчанию";
    static CultureInfo widgetRussian { get { return UiCulture; } }
    static bool WidgetPart(Placement pos,string code){
        bool on;
        return pos==null||pos.Look==null||pos.Look.Parts==null||!pos.Look.Parts.TryGetValue(code,out on)||on;
    }
    static string WidgetColor(Placement pos,string code){
        string v;
        return pos!=null&&pos.Look!=null&&pos.Look.Colors!=null&&pos.Look.Colors.TryGetValue(code,out v)&&ValidAccent(v)?v:null;
    }
    static Brush WidgetBrush(Placement pos,string code,Brush fallback){
        bool foreground=code!="background"&&code!="border"&&code!="note-ink";
        string value=(foreground?WidgetColor(pos,"unified-ink"):null)??WidgetColor(pos,code);
        return value==null?fallback:ColorBrush(value);
    }
    static FontFamily WidgetFont(Placement pos,string fallback){
        string font=pos!=null&&pos.Look!=null?pos.Look.Font:null;
        return new FontFamily(String.IsNullOrWhiteSpace(font)||font==DefaultFont?fallback:font);
    }
    static readonly string[] clockLayoutKeys={"classic","weekday-hero","date-hero","time-hero","stencil"};
    static int ClockLayoutIndex(Placement pos){
        return Math.Max(0,Array.IndexOf(clockLayoutKeys,pos!=null&&pos.Look!=null?pos.Look.ClockLayout:null));
    }
    static string WidgetElementFontName(Placement pos,string role){
        string custom;
        return pos!=null&&pos.Look!=null&&pos.Look.ElementFonts!=null&&!String.IsNullOrEmpty(role)&&
            pos.Look.ElementFonts.TryGetValue(role,out custom)&&!String.IsNullOrWhiteSpace(custom)&&custom.Length<=120?custom:null;
    }
    static FontFamily WidgetElementFont(Placement pos,string role,string fallback){
        var custom=WidgetElementFontName(pos,role);
        if(custom!=null){
            try{return new FontFamily(custom);}catch(ArgumentException){}
        }
        if(role=="weekday"&&ClockLayoutIndex(pos)>0)return new FontFamily("Bahnschrift, Segoe UI");
        return WidgetFont(pos,fallback);
    }
    static string[][] VisualParts(string id){
        id=WidgetKind(id);
        if(id=="clock")return new[]{new[]{"time",L("Время","Time")},new[]{"weekday",L("День недели","Day of the week")},new[]{"date",L("Дата","Date")}};
        if(id=="weather")return new[]{new[]{"weather-icon",L("Значок погоды","Weather icon")},new[]{"city",L("Город","City")},new[]{"temperature",L("Температура","Temperature")},new[]{"updated",L("Время обновления","Last updated")},new[]{"zone",L("Часовой пояс","Time zone")}};
        if(id=="calendar")return new[]{new[]{"heading",L("Дата сверху","Date header")},new[]{"month-nav",L("Листание месяцев и заголовок","Month title and navigation")},new[]{"weekdays",L("Дни недели над сеткой","Weekday headers")}};
        if(IsNote(id))return id=="sketchnote"?new[]{new[]{"note-toolbar",L("Панель заметки","Note toolbar")},new[]{"note-text",L("Текст","Text")},new[]{"note-fold",L("Уголок стикера","Folded corner")},new[]{"note-ink",L("Рисунок","Drawing")}}:
            new[]{new[]{"note-toolbar",L("Панель заметки","Note toolbar")},new[]{"note-text",L("Текст","Text")},new[]{"note-fold",L("Уголок стикера","Folded corner")}};
        if(IsMedia(id))return new[]{new[]{"media-content",L("Фото, GIF или видео","Photo, GIF or video")},new[]{"media-placeholder",L("Заглушка без файла","Empty state")},new[]{"media-error",L("Сообщения об ошибках","Error messages")}};
        if(id=="music"||id=="markets"||IsUtilityWidget(id))return new string[0][];
        return new[]{new[]{"content",L("Содержимое конструктора","Builder content")}};
    }
    static string[][] VisualColors(string id){
        id=WidgetKind(id);
        var items=new List<string[]>{new[]{"text",L("Основной текст","Main text")},new[]{"accent",L("Доп. текст и акцент","Secondary text and accent")},new[]{"border",L("Рамка","Border")}};
        if(id=="clock")items.AddRange(new[]{new[]{"time",L("Цифры часов","Clock digits")},new[]{"weekday",L("День недели","Day of the week")},new[]{"date",L("Дата","Date")}});
        if(id=="weather")items.AddRange(new[]{new[]{"weather-icon",L("Значок погоды","Weather icon")},new[]{"city",L("Город","City")},new[]{"temperature",L("Температура","Temperature")},new[]{"updated",L("Время обновления","Last updated")},new[]{"zone",L("Часовой пояс","Time zone")}});
        if(id=="pulse"){
            items.AddRange(new[]{new[]{"pulse-labels",L("Все названия","All labels")},new[]{"pulse-values",L("Все значения","All values")},
                new[]{"pulse-gauges",L("Все полоски и графики","All bars and graphs")}});
            items.Add(new[]{"heading",L("Заголовок","Heading")});
            for(int i=0;i<PulseMetricCount;i++){
                string key=PulseMetrics[i], label=PulseMetricLabel(i);
                items.Add(new[]{key,label+L(" · значение"," · value")});
                items.Add(new[]{key+"-label",label+L(" · подпись"," · label")});
                if(i!=8)items.Add(new[]{key+"-graph",label+L(" · график"," · graph")});
            }
        }
        if(id=="launcher")items.AddRange(new[]{new[]{"heading",L("Заголовок","Heading")},new[]{"launcher-label",L("Подпись ярлыка","Shortcut label")},new[]{"launcher-icon",L("Значок ярлыка","Shortcut icon")}});
        if(id=="tasks")items.AddRange(new[]{new[]{"heading",L("Заголовок","Heading")},new[]{"tasks-text",L("Активные задачи","Active tasks")},new[]{"tasks-completed",L("Завершённые задачи","Completed tasks")},new[]{"tasks-progress",L("Прогресс","Progress")}});
        if(id=="markets")items.AddRange(new[]{new[]{"heading",L("Заголовок","Heading")},new[]{"market-code",L("Коды валют","Currency codes")},new[]{"market-value",L("Суммы","Amounts")},new[]{"market-status",L("Время обновления и статус","Update time and status")}});
        if(id=="calendar")items.AddRange(new[]{new[]{"heading",L("Дата сверху","Date header")},new[]{"month-nav",L("Заголовок месяца","Month title")},
            new[]{"weekdays",L("Подписи дней недели","Weekday labels")},new[]{"calendar-weekday",L("Будни","Workdays")},
            new[]{"calendar-weekend",L("Выходные","Weekends")},new[]{"calendar-holiday",L("Праздники","Holidays")},new[]{"calendar-neighbor",L("Соседние месяцы","Adjacent months")},
            new[]{"calendar-today",L("Сегодня","Today")},new[]{"calendar-today-marker",L("Цвет отметки сегодня","Today marker color")},new[]{"days",L("Все числа (базовый цвет)","All dates (base color)")}});
        if(id=="music")items.AddRange(new[]{new[]{"title",L("Название трека","Track title")},new[]{"artist",L("Исполнитель","Artist")},new[]{"player-name",L("Название плеера","Player name")},new[]{"transport",L("Громкость и базовый цвет значков","Volume and default icon color")},new[]{"timeline",L("Шкала и отметки времени","Progress bar and timestamps")},new[]{"lyrics",L("Активная строка текста трека","Current lyric line")},new[]{"lyrics-next",L("Следующая строка текста трека","Next lyric line")}});
        if(IsNote(id))items.AddRange(new[]{new[]{"note-text",L("Текст заметки","Note text")},new[]{"note-ink",L("Цвет нового штриха","New stroke color")}});
        return items.ToArray();
    }
    static readonly Lazy<string[]> installedWidgetFonts=new Lazy<string[]>(()=>new[]{"Segoe UI","Segoe UI Variable","Bahnschrift","Arial","Cascadia Mono","Consolas","Georgia","Verdana"}
        .Concat(Fonts.SystemFontFamilies.Select(f=>f.Source).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray());
    static readonly DataTemplate fontChoice=(DataTemplate)System.Windows.Markup.XamlReader.Parse(
        "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='{Binding}' FontFamily='{Binding}' Padding='2,3'/></DataTemplate>");
    Action<string> AddWidgetLook(StackPanel box,string id,Placement draft,Action redraw,Action<string> selectPreviewColor,out FrameworkElement fontSection,out Action refreshFromStyle){
        id=WidgetKind(id);
        if(draft.Look==null)draft.Look=new WidgetLook();
        var fontBody=new StackPanel();box.Children.Add(fontBody);fontSection=fontBody;
        string defaultFontLabel=L(DefaultFont,"Default");
        string inheritLabel=L("Общий шрифт / стиль","Widget font / style");
        var fontRoles=id=="clock"?new[]{new[]{"time",L("Цифры часов","Time digits")},new[]{"weekday",L("День недели","Weekday")},new[]{"date",L("Дата","Date")}}:
            id=="calendar"?new[]{new[]{"weekdays",L("Дни недели над сеткой","Weekday headers")},new[]{"month-nav",L("Месяц","Month")},new[]{"days",L("Числа","Dates")}}:new string[0][];
        Action refreshLayoutSample=()=>{};
        if(id=="clock"){
            fontBody.Children.Add(StudioTitle(L("Композиция часов","Clock layout"),15));
            var arrangement=new ComboBox{Name="ClockLayoutChoice",Margin=new Thickness(0,4,0,9),ItemsSource=new[]{
                L("Обычная","Classic"),L("Большой день недели","Big weekday"),
                L("Большой день недели · дата сверху","Big weekday · date above"),
                L("Большой день недели · время сверху","Big weekday · time above"),L("Трафарет · английский","Stencil · English")},SelectedIndex=ClockLayoutIndex(draft)};
            fontBody.Children.Add(arrangement);
            arrangement.SelectionChanged+=(sender,eventArgs)=>{
                if(arrangement.SelectedIndex>=0){draft.Look.ClockLayout=clockLayoutKeys[arrangement.SelectedIndex];refreshLayoutSample();redraw();}
            };
        }
        string activeFontRole=null,selected=defaultFontLabel;
        string[] all=null;
        fontBody.Children.Add(StudioTitle(L("Шрифт виджета","Widget font"),15));
        ComboBox targets=null;
        if(fontRoles.Length>0){
            targets=new ComboBox{Name="WidgetFontTarget",ItemsSource=new[]{L("Весь виджет","Whole widget")}.Concat(fontRoles.Select(x=>x[1])).ToArray(),
                SelectedIndex=0,Margin=new Thickness(0,4,0,3)};
            System.Windows.Automation.AutomationProperties.SetName(targets,L("Для какого элемента выбрать шрифт","Choose the element whose font to change"));
            fontBody.Children.Add(targets);
        }
        var searchFont=new TextBox{Name="WidgetFontSearch",Margin=new Thickness(0,6,0,3),ToolTip=L("Начните вводить название","Type part of a font name")};
        var searchHint=Label(L("Поиск по установленным шрифтам","Search installed fonts"),12,StudioMuted);
        searchHint.Margin=new Thickness(0,4,0,0);fontBody.Children.Add(searchHint);fontBody.Children.Add(searchFont);
        var fonts=new ComboBox{Name="WidgetFontChoice",ItemTemplate=fontChoice,Margin=new Thickness(0,3,0,7),IsTextSearchEnabled=true,MaxDropDownHeight=240};
        System.Windows.Automation.AutomationProperties.SetName(fonts,L("Выбрать шрифт","Choose a font"));fontBody.Children.Add(fonts);
        var fontSample=Label("",21,StudioText);
        var sampleFrame=StudioCard(fontSample,9);sampleFrame.Margin=new Thickness(0,0,0,12);fontBody.Children.Add(sampleFrame);
        var noMatch=Label(L("Шрифт не найден.","No matching fonts."),12,StudioMuted);noMatch.Visibility=Visibility.Collapsed;fontBody.Children.Insert(fontBody.Children.Count-1,noMatch);
        Action showSample=()=>{
            string fallback=WidgetTheme(draft)=="Pixel Arcade"?"Consolas":"Segoe UI";
            fontSample.FontFamily=activeFontRole==null?WidgetFont(draft,fallback):WidgetElementFont(draft,activeFontRole,fallback);
            fontSample.Text=activeFontRole=="weekday"?ClockWeekdayCaption(draft,new DateTime(2026,12,4)):
                activeFontRole=="time"?"18:48":activeFontRole=="date"?ClockDateCaption(draft,new DateTime(2026,12,4)):
                activeFontRole=="weekdays"?L("Пн · Ср · Пт","Mon · Wed · Fri"):activeFontRole=="month-nav"?L("Декабрь 2026","December 2026"):
                activeFontRole=="days"?"01 · 14 · 30":L("Аа Бб Вв · Aa Bb Cc · 12:45","Aa Bb Cc · Аа Бб Вв · 12:45");
        };
        refreshLayoutSample=showSample;
        bool filtering=false;
        Action applyFilter=()=>{
            string q=searchFont.Text.Trim();var hits=all.Where(name=>name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
            filtering=true;fonts.ItemsSource=hits;fonts.SelectedItem=selected;filtering=false;
            noMatch.Visibility=ShowIf(hits.Length==0);
        };
        Action refreshTarget=()=>{
            string fallback=activeFontRole==null?defaultFontLabel:inheritLabel;
            string saved=activeFontRole==null?draft.Look.Font:WidgetElementFontName(draft,activeFontRole);
            selected=String.IsNullOrWhiteSpace(saved)||saved==DefaultFont?fallback:saved;
            all=new[]{fallback}.Concat(installedWidgetFonts.Value).Concat(new[]{selected}).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
            applyFilter();showSample();
        };
        refreshTarget();
        if(targets!=null)targets.SelectionChanged+=(sender,eventArgs)=>{
            activeFontRole=targets.SelectedIndex<=0?null:fontRoles[targets.SelectedIndex-1][0];
            refreshTarget();
        };
        fonts.SelectionChanged+=(sender,eventArgs)=>{
            if(filtering||!(fonts.SelectedItem is string))return;selected=(string)fonts.SelectedItem;
            if(activeFontRole==null)draft.Look.Font=selected==defaultFontLabel?"":selected;
            else{
                if(draft.Look.ElementFonts==null)draft.Look.ElementFonts=new Dictionary<string,string>();
                if(selected==inheritLabel)draft.Look.ElementFonts.Remove(activeFontRole);else draft.Look.ElementFonts[activeFontRole]=selected;
            }
            showSample();redraw();
        };
        searchFont.TextChanged+=(sender,eventArgs)=>applyFilter();
        searchFont.KeyDown+=(sender,eventArgs)=>{
            if(eventArgs.Key!=System.Windows.Input.Key.Down && eventArgs.Key!=System.Windows.Input.Key.Enter)return;
            if(fonts.Items.Count==0)return;
            if(eventArgs.Key==System.Windows.Input.Key.Enter&&fonts.Items.Count==1)fonts.SelectedIndex=0;
            else{fonts.Focus();fonts.IsDropDownOpen=true;}
            eventArgs.Handled=true;
        };
        var body=new StackPanel();box.Children.Add(body);
        body.Children.Add(StudioTitle(L("Цвета элементов","Element colors"),15));
        var descriptors=VisualColors(id).Concat(new[]{new[]{"unified-ink",L("Общий цвет текста и значков","Shared text and icon color")}}).ToArray();
        var unifiedNote=Label("",12,StudioMuted);unifiedNote.TextWrapping=TextWrapping.Wrap;
        Action<string> clearColor=null;
        var resetShared=StudioButton(L("Сбросить общий цвет","Reset shared color"),()=>clearColor("unified-ink"));
        resetShared.Name="ResetSharedWidgetColor";resetShared.Visibility=Visibility.Collapsed;
        var role=new ComboBox{Name="WidgetColorRole",ItemsSource=descriptors.Select(x=>x[1]).ToArray(),SelectedIndex=0,Margin=new Thickness(0,6,0,6)};
        System.Windows.Automation.AutomationProperties.SetName(role,L("Выбрать элемент для настройки цвета","Choose an element to recolor"));
        var quickRoleColors=new List<Action>();
        if(id=="clock"||id=="calendar"){
            var choices=new WrapPanel{Name=id=="clock"?"ClockColorRoleQuickChoices":"CalendarColorRoleQuickChoices",Margin=new Thickness(0,4,0,1)};body.Children.Add(choices);
            var keys=id=="clock"?new[]{"time","weekday","date"}:new[]{"calendar-weekday","calendar-weekend","calendar-holiday","calendar-neighbor","calendar-today","calendar-today-marker","weekdays"};
            foreach(string roleKey in keys){
                string key=roleKey;int index=Array.FindIndex(descriptors,item=>item[0]==key);
                string name=descriptors[index][1];
                var button=StudioButton(name,()=>role.SelectedIndex=index);button.Tag=key;button.Padding=new Thickness(8,5,8,5);
                var content=new DockPanel();
                var sample=new Border{Width=13,Height=13,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,6,0),BorderBrush=StudioEdge,BorderThickness=new Thickness(1)};
                DockPanel.SetDock(sample,Dock.Left);content.Children.Add(sample);content.Children.Add(new TextBlock{Text=name});
                button.Content=content;System.Windows.Automation.AutomationProperties.SetName(button,name);choices.Children.Add(button);
                quickRoleColors.Add(()=>{
                    bool selectedRole=role.SelectedIndex==index;
                    button.Background=selectedRole?StudioSelected:StudioPanel;
                    button.FontWeight=selectedRole?FontWeights.SemiBold:FontWeights.Normal;
                    Brush fallback=key=="time"?WidgetBrush(draft,"text",ThemeWidgetInk(draft)):ThemeWidgetAccent(draft);
                    sample.Background=id=="calendar"?CalendarRoleSwatch(draft,key):WidgetBrush(draft,key,fallback);
                });
            }
        }
        if(id=="pulse"){
            var choices=new WrapPanel{Name="PulseColorRoleQuickChoices",Margin=new Thickness(0,4,0,1)};
            body.Children.Add(choices);
            foreach(string roleKey in new[]{"unified-ink","pulse-labels","pulse-values","pulse-gauges"}){
                string key=roleKey;int index=Array.FindIndex(descriptors,item=>item[0]==key);
                string title=key=="unified-ink"?L("Всё одним цветом","One color for all"):descriptors[index][1];
                var button=StudioButton(title,()=>role.SelectedIndex=index);
                button.Padding=new Thickness(8,5,8,5);button.Tag=key;choices.Children.Add(button);
                quickRoleColors.Add(()=>button.Background=role.SelectedIndex==index?StudioSelected:StudioPanel);
            }
            body.Children.Add(GuideText(L("Общий цвет перекрывает цвета групп. Цвет группы перекрывает отдельные цвета; очисти поле цвета, чтобы их вернуть.",
                "One color overrides the groups. A group overrides individual colors; clear the color field to restore them."),11,StudioMuted));
        }
        body.Children.Add(role);
        if(id=="calendar"){
            var calendarNote=Label(L("Цвета дат настраиваются отдельно. Праздничные даты добавляются в «Элементах». «Все числа» задаёт базовый цвет.",
                "Set a color for each kind of date. Add holiday dates in Elements. “All dates” sets the base."),11,StudioMuted);
            calendarNote.TextWrapping=TextWrapping.Wrap;body.Children.Add(calendarNote);
        }
        var sharedActions=new DockPanel();
        resetShared.Margin=new Thickness(7,0,0,0);DockPanel.SetDock(resetShared,Dock.Right);sharedActions.Children.Add(resetShared);
        sharedActions.Children.Add(StudioButton(L("Общий цвет","Shared color"),()=>role.SelectedIndex=descriptors.Length-1));
        body.Children.Add(sharedActions);
        body.Children.Add(unifiedNote);
        var colorField=new DockPanel{Margin=new Thickness(0,0,0,5)};body.Children.Add(colorField);
        var chip=new TextBox{Name="WidgetColorHex",ToolTip=L("#RRGGBB или rgb(29, 185, 84)","Use #RRGGBB or rgb(29, 185, 84)"),Text=WidgetColor(draft,"text")??""};colorField.Children.Add(chip);
        var swatch=AddStudioColorSwatch(colorField,chip,"WidgetColorSwatch");
        var colorStatus=Label("",12,StudioMuted);body.Children.Add(colorStatus);
        Button weekendRed=null;
        if(id=="calendar"){
            weekendRed=StudioButton(L("Красный для выходных","Red for weekends"),()=>{
                if(role.SelectedIndex>=0&&descriptors[role.SelectedIndex][0]=="calendar-weekend")chip.Text="#FF595E";
            });
            weekendRed.Name="CalendarWeekendQuickRed";weekendRed.Visibility=Visibility.Collapsed;
            weekendRed.ToolTip=L("Применяется только к датам выходных этого месяца","Applies only to weekend dates in the current month");
            body.Children.Add(weekendRed);
        }
        bool changing=false;
        Action paintSwatch=()=>{
            var value=NormalizeColorInput(chip.Text);string k=descriptors[Math.Max(0,role.SelectedIndex)][0];
            swatch.Background=id=="calendar"&&(k=="weekdays"||k=="days"||k.StartsWith("calendar-",StringComparison.Ordinal))?CalendarRoleSwatch(draft,k):
                value!=null?ColorBrush(value):k=="border"?StudioEdge:k=="text"?ThemeWidgetInk(draft):ThemeWidgetAccent(draft);
            if(weekendRed!=null)weekendRed.Visibility=ShowIf(k=="calendar-weekend");
            colorStatus.Text=value!=null?value:String.IsNullOrWhiteSpace(chip.Text)?L("Цвет темы","Theme color"):L("Пример: #1DB954 или rgb(29, 185, 84)","Example: #1DB954 or rgb(29, 185, 84)");
            bool unified=WidgetColor(draft,"unified-ink")!=null;
            unifiedNote.Text=unified?L("Общий цвет включён. Сбросьте его, чтобы вернуть отдельные цвета.","Shared color is on. Reset it to restore individual colors."):
                k=="unified-ink"?L("Один цвет для текста и значков; фон не меняется.","One color for text and icons; backgrounds stay the same."):"";
            unifiedNote.Visibility=ShowIf(unifiedNote.Text.Length>0);
            resetShared.Visibility=ShowIf(unified);
            foreach(var paint in quickRoleColors)paint();
        };
        chip.TextChanged+=(sender,eventArgs)=>{
            if(!changing&&role.SelectedIndex>=0){
                string k=descriptors[role.SelectedIndex][0],hex=NormalizeColorInput(chip.Text);
                if(String.IsNullOrWhiteSpace(chip.Text)){draft.Look.Colors.Remove(k);redraw();}
                else if(hex!=null){draft.Look.Colors[k]=hex;redraw();}
            }
            paintSwatch();
        };
        clearColor=key=>{
            if(String.IsNullOrEmpty(key))return;
            bool removed=draft.Look.Colors.Remove(key);
            if(role.SelectedIndex>=0&&descriptors[role.SelectedIndex][0]==key){changing=true;chip.Clear();changing=false;}
            paintSwatch();if(removed)redraw();
        };
        role.SelectionChanged+=(sender,eventArgs)=>{
            if(role.SelectedIndex<0)return;
            var key=descriptors[role.SelectedIndex][0];changing=true;chip.Text=WidgetColor(draft,key)??"";changing=false;
            paintSwatch();selectPreviewColor(key);
        };
        paintSwatch();body.Loaded+=(sender,args)=>{showSample();paintSwatch();};
        if(id=="calendar"){
            body.Children.Add(StudioTitle(L("Готовые цвета календаря","Ready-made calendar colors"),13));
            var schemes=new WrapPanel{Margin=new Thickness(0,2,0,5)};body.Children.Add(schemes);
            foreach(bool light in new[]{false,true}){
                bool onLight=light;
                var scheme=StudioButton(light?L("Для светлого фона","For light backgrounds"):L("Для тёмного фона","For dark backgrounds"),()=>{
                    ApplyCalendarColorScheme(draft,onLight);
                    changing=true;
                    try{chip.Text=role.SelectedIndex>=0?(WidgetColor(draft,descriptors[role.SelectedIndex][0])??""):"";}
                    finally{changing=false;}
                    paintSwatch();redraw();
                });
                scheme.Name=light?"CalendarLightColors":"CalendarDarkColors";
                scheme.ToolTip=L("Заменяет цвета дат и снимает общий цвет только у календаря. Фон и даты не меняются.",
                    "Replaces date colors and removes the calendar’s shared color. Background and dates stay the same.");
                schemes.Children.Add(scheme);
            }
        }
        var resetRole=StudioButton(L("Вернуть цвет темы","Reset to theme color"),()=>{if(role.SelectedIndex>=0)clearColor(descriptors[role.SelectedIndex][0]);});
        resetRole.Name="ResetSelectedWidgetColor";body.Children.Add(resetRole);
        refreshFromStyle=()=>{
            refreshTarget();
            changing=true;
            try{chip.Text=role.SelectedIndex>=0?(WidgetColor(draft,descriptors[role.SelectedIndex][0])??""):"";}
            finally{changing=false;}
            paintSwatch();
        };
        return key=>{int i=Array.FindIndex(descriptors,x=>x[0]==key);if(i>=0)role.SelectedIndex=i;};
    }
    static void ApplyCalendarColorScheme(Placement draft,bool light){
        string[] roles={"calendar-weekday","calendar-weekend","calendar-holiday","calendar-neighbor","calendar-today","weekdays"};
        string[] colors=light?new[]{"#1C2636","#BE3743","#8C5208","#687587","#111827","#485871"}:
            new[]{"#F5F7FC","#FF6B72","#F7BE75","#8EA0B5","#FFFFFF","#C2D0E0"};
        draft.Look.Colors.Remove("unified-ink");
        for(int i=0;i<roles.Length;i++)draft.Look.Colors[roles[i]]=colors[i];
    }
    void AddWidgetParts(StackPanel box,string id,Placement draft,Action redraw){
        var parts=VisualParts(id);if(parts.Length==0)return;
        var title=StudioTitle(L("Что показывать","Show these elements"),15);title.Margin=new Thickness(0,8,0,4);box.Children.Add(title);
        foreach(var part in parts){
            string code=part[0];var visible=Option(box,part[1],WidgetPart(draft,code));visible.Tag=code;
            Action refresh=()=>{draft.Look.Parts[code]=visible.IsChecked==true;redraw();};
            visible.Checked+=(s,e)=>refresh();visible.Unchecked+=(s,e)=>refresh();
        }
    }
    struct ClockTextExtent {
        public double Width,Height;
        public ClockTextExtent(double width,double height){Width=width;Height=height;}
    }
    static readonly Dictionary<Typeface,ClockTextExtent> clockNumberExtents=new Dictionary<Typeface,ClockTextExtent>();
    static readonly Dictionary<Typeface,ClockTextExtent[]> clockMetaExtents=new Dictionary<Typeface,ClockTextExtent[]>();
    static ClockTextExtent MeasureClockText(string value,Typeface font){
        var measurement=new FormattedText(value,UiCulture,FlowDirection.LeftToRight,font,100,Brushes.White);
        double width=measurement.WidthIncludingTrailingWhitespace+Math.Abs(measurement.OverhangLeading)+Math.Abs(measurement.OverhangTrailing);
        return new ClockTextExtent(width/100,Math.Max(measurement.Height,measurement.Extent)/100);
    }
    static ClockTextExtent ClockNumberExtent(Typeface font){
        ClockTextExtent extent;
        if(clockNumberExtents.TryGetValue(font,out extent))return extent;
        double digit=0,colon=0,height=0;
        foreach(char symbol in "0123456789:"){
            var measured=MeasureClockText(symbol.ToString(),font);
            if(symbol==':')colon=measured.Width;else digit=Math.Max(digit,measured.Width);
            height=Math.Max(height,measured.Height);
        }
        extent=new ClockTextExtent((digit*4+colon)*1.035,height*1.035);
        foreach(char symbol in "0123456789"){
            var run=MeasureClockText(""+symbol+symbol+":"+symbol+symbol,font);
            extent.Width=Math.Max(extent.Width,run.Width*1.035);extent.Height=Math.Max(extent.Height,run.Height*1.035);
        }
        clockNumberExtents[font]=extent;return extent;
    }
    static ClockTextExtent[] ClockMetaExtent(Typeface font){
        ClockTextExtent[] cache;
        if(clockMetaExtents.TryGetValue(font,out cache))return cache;
        var fullDay=UiCulture.DateTimeFormat.DayNames.Select(day=>MeasureClockText(day,font)).ToArray();
        var fullDate=Enumerable.Range(1,12).SelectMany(m=>new[]{1,8,18,28}.Select(day=>new DateTime(2000,m,day)))
            .Select(day=>MeasureClockText(day.ToString("d MMMM",UiCulture),font)).ToArray();
        cache=new[]{new ClockTextExtent(fullDay.Max(x=>x.Width)*1.025,fullDay.Max(x=>x.Height)*1.035),
            new ClockTextExtent(fullDate.Max(x=>x.Width)*1.025,fullDate.Max(x=>x.Height)*1.035)};
        clockMetaExtents[font]=cache;return cache;
    }
    static double ClockScale(double scale){return Double.IsNaN(scale)||Double.IsInfinity(scale)||scale<=0?1:scale;}
    static Thickness ClockContentPadding(double width,double height,double scale){
        scale=ClockScale(scale);
        return new Thickness(Math.Min(20,width/scale*.19),Math.Min(12,height/scale*.18),
            Math.Min(20,width/scale*.19),Math.Min(14,height/scale*.20));
    }
    static ClockTextExtent FitClockFonts(double width,double height,double scale,Thickness padding,Thickness border,
        Typeface digits,Typeface secondary,bool showTime,bool showWeekday,bool showDate){
        return FitClockFonts(width,height,scale,padding,border,digits,secondary,secondary,showTime,showWeekday,showDate);
    }
    static ClockTextExtent FitClockFonts(double width,double height,double scale,Thickness padding,Thickness border,
        Typeface digits,Typeface weekdays,Typeface dates,bool showTime,bool showWeekday,bool showDate){
        width=Double.IsNaN(width)||Double.IsInfinity(width)||width<=0?218:width;
        height=Double.IsNaN(height)||Double.IsInfinity(height)||height<=0?105:height;
        scale=ClockScale(scale);
        double insideWidth=Math.Max(1,width/scale-padding.Left-padding.Right-border.Left-border.Right-2);
        double insideHeight=Math.Max(1,height/scale-padding.Top-padding.Bottom-border.Top-border.Bottom-2);
        bool metadata=showWeekday||showDate;
        var number=ClockNumberExtent(digits);
        var day=showWeekday?ClockMetaExtent(weekdays)[0]:new ClockTextExtent();
        var date=showDate?ClockMetaExtent(dates)[1]:new ClockTextExtent();
        double combinedWidth=metadata?day.Width+date.Width:1;
        double combinedHeight=metadata?Math.Max(day.Height,date.Height):0;
        double sideLimit=metadata?(insideWidth-(showWeekday&&showDate?9:0))/Math.Max(.1,combinedWidth):0;
        double preferred=Bound(46*Math.Min(width/218,height/(metadata?105:82)),1,250);
        Func<double,double> metaSize=digitsSize=>metadata?Math.Max(1,Math.Min(45,Math.Min(sideLimit,showTime?digitsSize*.32:preferred*.52))):1;
        if(!showTime)return new ClockTextExtent(1,Bound(Math.Min(metaSize(1),(insideHeight-2)/Math.Max(.1,combinedHeight)),1,45));
        double low=1,high=Math.Max(1,Math.Min(preferred,insideWidth/number.Width));
        for(int i=0;i<12;i++){
            double size=(low+high)*.5;
            double caption=metadata?metaSize(size)*combinedHeight+2:0;
            double needed=size*number.Height+caption+2;
            if(needed<=insideHeight)low=size;else high=size;
        }
        return new ClockTextExtent(Math.Floor(low*10)/10,Math.Floor(metaSize(low)*10)/10);
    }
    static double ClockType(double width,double height,double scale,bool hasMetadata){
        var font=new FontFamily("Segoe UI");
        return FitClockFonts(width,height,scale,ClockContentPadding(width>0?width:218,height>0?height:105,scale),new Thickness(0),
            new Typeface(font,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),new Typeface(font,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),
            true,hasMetadata,hasMetadata).Width;
    }
    void CheckClockFontFits(){
        var digits=new Typeface(new FontFamily("Arial Black"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        var secondary=new Typeface(new FontFamily("Georgia"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        var pad=ClockContentPadding(162,74,1.85);var border=new Thickness(2);
        var visible=FitClockFonts(162,74,1.85,pad,border,digits,secondary,true,true,true);
        var plain=FitClockFonts(162,74,1.85,pad,border,digits,secondary,true,false,false);
        double interior=162/1.85-pad.Left-pad.Right-border.Left-border.Right;
        CheckStudio(visible.Width>1&&plain.Width>=visible.Width&&visible.Height>1&&
            new[]{"02:48","08:58","23:59"}.All(run=>MeasureClockText(run,digits).Width*plain.Width<interior),
            "Clock fits the widest digits inside narrow scaled frames irrespective of the time");
        var draft=new Placement{Look=new WidgetLook{ClockLayout="date-hero"}};
        draft.Look.ElementFonts["weekday"]="Consolas";draft.Look.ElementFonts["time"]="Georgia";
        var root=new StackPanel();var row=new StackPanel{Orientation=Orientation.Horizontal};
        var time=new TextBlock();var day=new TextBlock();var date=new TextBlock();
        PaintClockCaptions(draft,new DateTime(2026,12,4),time,day,date,"18:48");
        ApplyClockTypography(root,row,draft,time,day,date,340,150,1,new Thickness(4),new Thickness(1),"Segoe UI");
        CheckStudio(root.Children[0]==date&&root.Children[1]==day&&root.Children[2]==time&&day.FontSize>time.FontSize&&
            day.Text.Contains("\u2009")&&date.Text.Contains("2026")&&day.FontFamily.Source=="Consolas"&&time.FontFamily.Source=="Georgia",
            "Hero clock renders larger localized weekday, custom fonts, and its selected layout");
        var copy=draft.Look.Copy();draft.Look.ClockLayout="classic";draft.Look.ElementFonts.Remove("weekday");
        PaintClockCaptions(draft,new DateTime(2026,12,4),time,day,date,"18:48");
        ApplyClockTypography(root,row,draft,time,day,date,340,150,1,new Thickness(4),new Thickness(1),"Segoe UI");
        CheckStudio(root.Children[0]==time&&row.Children[0]==day&&row.Children[1]==date&&!day.Text.Contains("\u2009")&&
            copy.ClockLayout=="date-hero"&&copy.ElementFonts["weekday"]=="Consolas","Classic clock restores its composition and presets copy fonts by value");
        draft.Look.ClockLayout="stencil";
        root.Measure(new Size(480,222));
        PaintClockCaptions(draft,new DateTime(2026,12,4),time,day,date,"00:55");
        ApplyClockTypography(root,row,draft,time,day,date,480,222,1,new Thickness(4),new Thickness(0),"Segoe UI Light");
        root.Measure(new Size(480,222));root.Arrange(new Rect(0,0,480,222));
        var stencilImage=((InlineUIContainer)day.Inlines.FirstInline).Child as Image;
        CheckStudio(root.Children[0]==date&&root.Children[1]==day&&root.Children[2]==time&&stencilImage!=null&&
            stencilImage.ActualWidth>200&&root.DesiredSize.Height<=222&&
            System.Windows.Automation.AutomationProperties.GetName(day)=="FRIDAY"&&
            date.Text.Replace("\u2009","")=="4 DEC 2026"&&time.Text.Replace("\u2009","")=="-00:55-",
            "The white stencil clock uses the scalable Friday artwork with English captions and fits its reference frame");
        for(int i=0;i<7;i++){
            var moment=new DateTime(2026,12,4,0,55,0).AddDays(i);
            PaintClockCaptions(draft,moment,time,day,date);
            string english=moment.ToString("dddd",ClockStencilCulture).ToUpperInvariant();
            CheckStudio(day.Inlines.FirstInline is InlineUIContainer&&System.Windows.Automation.AutomationProperties.GetName(day)==english
                &&StencilWord(english).Children.Count==english.Length,"Stencil clock renders every rolling weekday from original glyphs");
        }
        draft.Look.ElementFonts["weekday"]="Georgia";
        PaintClockCaptions(draft,new DateTime(2026,12,4),time,day,date);
        ApplyClockTypography(root,row,draft,time,day,date,480,222,1,new Thickness(4),new Thickness(0),"Segoe UI Light");
        CheckStudio(day.FontFamily.Source=="Georgia"&&day.Text.Replace("\u2009","")=="FRIDAY"&&!(day.Inlines.FirstInline is InlineUIContainer),
            "An explicit weekday font can override the stencil artwork");
    }
    static readonly Dictionary<Typeface,ClockTextExtent> clockHeroWeekdayExtents=new Dictionary<Typeface,ClockTextExtent>();
    static readonly Dictionary<Typeface,ClockTextExtent> clockHeroDateExtents=new Dictionary<Typeface,ClockTextExtent>();
    static string SpaceClockCaption(string caption){
        return String.Join("\u2009",caption.Select(c=>c.ToString()));
    }
    static string ClockWeekdayCaption(Placement pos,DateTime now){
        string value=now.ToString("dddd",widgetRussian);
        return ClockLayoutIndex(pos)==0?value:SpaceClockCaption(value.ToUpper(widgetRussian));
    }
    static string ClockDateCaption(Placement pos,DateTime now){
        return ClockLayoutIndex(pos)==0?now.ToString("d MMMM",widgetRussian):now.ToString("d MMM yyyy",widgetRussian).ToUpper(widgetRussian);
    }
    static readonly CultureInfo ClockStencilCulture=CultureInfo.GetCultureInfo("en-US");
    static bool IsClockStencil(Placement pos){return ClockLayoutIndex(pos)==4;}
    // Slot-original display glyphs, drawn on a 100-unit cap height. No font or external assets.
    static readonly Dictionary<char,Geometry> ClockStencilGlyphs=new Dictionary<char,Geometry>{
        {'A',StencilGlyph("M0,100 L49,0 81,65 63,65 49,34 16,100 Z M70,84 L89,84 98,100 79,100 Z")},
        {'D',StencilGlyph("M0,0 L31,0 A50,50 0 0 1 31,100 L0,100 16,84 31,84 A34,34 0 0 0 31,16 L16,16 Z")},
        {'E',StencilGlyph("M0,0 L67,0 67,16 16,16 Z M0,46 L59,46 59,61 16,61 16,85 67,85 67,100 0,100 Z")},
        {'F',StencilGlyph("M0,0 L67,0 67,16 16,16 Z M0,49 L67,49 67,65 16,65 16,100 0,100 Z")},
        {'H',StencilGlyph("M0,0 L16,16 16,43 63,43 63,0 79,0 79,100 63,100 63,59 16,59 16,100 0,100 Z")},
        {'I',StencilGlyph("M0,0 L16,16 16,84 0,100 Z")},
        {'M',StencilGlyph("M0,100 L0,0 46,51 92,0 92,100 76,100 76,39 46,73 16,39 16,100 Z")},
        {'N',StencilGlyph("M0,100 L0,0 70,66 70,0 86,0 86,100 16,34 16,100 Z")},
        {'O',StencilGlyph("F0 M46,0 A46,50 0 1 1 46,100 A46,50 0 1 1 46,0 Z M46,16 A30,34 0 1 0 46,84 A30,34 0 1 0 46,16 Z")},
        {'R',StencilGlyph("M0,0 L42,0 A34,34 0 0 1 57,64 L77,100 59,100 30,50 42,50 A17,17 0 0 0 42,16 L10,16 Z")},
        {'S',StencilGlyph("M74,0 L61,16 29,16 A13,13 0 0 0 29,42 L47,42 A29,29 0 0 1 47,100 L0,100 13,84 47,84 A13,13 0 0 0 47,58 L29,58 A29,29 0 0 1 29,0 Z")},
        {'T',StencilGlyph("M0,0 L85,0 85,16 15,16 Z M35,30 L51,30 51,100 35,100 Z")},
        {'U',StencilGlyph("M0,0 L16,16 16,55 A25,29 0 0 0 66,55 L66,0 82,0 82,55 A41,45 0 0 1 0,55 Z")},
        {'W',StencilGlyph("M0,0 L17,0 43,69 62,22 81,69 108,0 125,0 81,100 62,55 43,100 Z")},
        {'Y',StencilGlyph("M0,0 L20,0 49,37 78,0 98,0 20,100 0,100 39,50 Z")}
    };
    sealed class StencilLabelState{public string Word;public double Height;public Brush Ink;}
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock,StencilLabelState> stencilLabels=
        new System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock,StencilLabelState>();
    static Geometry StencilGlyph(string path){var g=Geometry.Parse(path);g.Freeze();return g;}
    static readonly Dictionary<string,DrawingGroup> stencilShapes=new Dictionary<string,DrawingGroup>();
    static DrawingGroup StencilWord(string word){
        DrawingGroup glyphs;if(stencilShapes.TryGetValue(word,out glyphs))return glyphs;
        glyphs=new DrawingGroup();double offset=0;
        foreach(char letter in word){
            Geometry glyph;if(!ClockStencilGlyphs.TryGetValue(letter,out glyph))return null;
            var mark=new DrawingGroup{Transform=new TranslateTransform(offset-glyph.Bounds.Left,0)};
            mark.Children.Add(new GeometryDrawing(Brushes.White,null,glyph));glyphs.Children.Add(mark);offset+=glyph.Bounds.Width+44;
        }
        glyphs.Freeze();stencilShapes[word]=glyphs;return glyphs;
    }
    static void DrawStencilLabel(TextBlock day,string word){
        var drawing=StencilWord(word);if(drawing==null){day.Text=word;return;}
        var prior=stencilLabels.GetValue(day,key=>new StencilLabelState());double height=day.FontSize;
        if(prior.Word==word&&Math.Abs(prior.Height-height)<.01&&prior.Ink==day.Foreground&&day.Inlines.FirstInline is InlineUIContainer)return;
        prior.Word=word;prior.Height=height;prior.Ink=day.Foreground;
        var shape=new DrawingGroup();
        foreach(var mark in drawing.Children.OfType<DrawingGroup>()){
            var colored=new DrawingGroup{Transform=mark.Transform};
            colored.Children.Add(new GeometryDrawing(day.Foreground,null,((GeometryDrawing)mark.Children[0]).Geometry));shape.Children.Add(colored);
        }
        var image=new Image{Source=new DrawingImage(shape),Width=height*drawing.Bounds.Width/100,Height=height,
            Stretch=Stretch.Fill,IsHitTestVisible=false};
        System.Windows.Automation.AutomationProperties.SetName(day,word);
        day.Inlines.Clear();day.Inlines.Add(new InlineUIContainer(image){BaselineAlignment=BaselineAlignment.Center});
    }
    static void PaintClockCaptions(Placement pos,DateTime now,TextBlock time,TextBlock day,TextBlock date,string sampleTime=null){
        string digits=sampleTime??now.ToString("HH:mm");
        if(IsClockStencil(pos)){
            time.Text=SpaceClockCaption("-"+digits+"-");
            date.Text=SpaceClockCaption(now.ToString("d MMM yyyy",ClockStencilCulture).ToUpperInvariant());
            string weekday=now.ToString("dddd",ClockStencilCulture).ToUpperInvariant();
            if(WidgetElementFontName(pos,"weekday")==null)DrawStencilLabel(day,weekday);
            else {day.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);day.Text=SpaceClockCaption(weekday);}
        }else{
            time.Text=digits;
            day.ClearValue(System.Windows.Automation.AutomationProperties.NameProperty);
            day.Text=ClockWeekdayCaption(pos,now);date.Text=ClockDateCaption(pos,now);
        }
    }
    static ClockTextExtent ClockHeroExtent(Typeface font,bool weekday){
        var cache=weekday?clockHeroWeekdayExtents:clockHeroDateExtents;ClockTextExtent value;
        if(cache.TryGetValue(font,out value))return value;
        var samples=weekday?UiCulture.DateTimeFormat.DayNames.Select(x=>SpaceClockCaption(x.ToUpper(widgetRussian))):
            Enumerable.Range(1,12).Select(m=>new DateTime(2088,m,28).ToString("d MMM yyyy",widgetRussian).ToUpper(widgetRussian));
        var runs=samples.Select(x=>MeasureClockText(x,font)).ToArray();
        value=new ClockTextExtent(runs.Max(x=>x.Width)*1.06,runs.Max(x=>x.Height)*1.08);cache[font]=value;return value;
    }
    static double ClockHeroSize(double width,double height,double scale,Thickness padding,Thickness border,
        Typeface digits,Typeface day,Typeface date,bool showTime,bool showDay,bool showDate){
        width=ValidDesktopDimension(width)?width:218;height=ValidDesktopDimension(height)?height:105;scale=ClockScale(scale);
        var number=showTime?ClockNumberExtent(digits):new ClockTextExtent();
        var word=showDay?ClockHeroExtent(day,true):new ClockTextExtent();
        var caption=showDate?ClockHeroExtent(date,false):new ClockTextExtent();
        double insideWidth=Math.Max(1,width/scale-padding.Left-padding.Right-border.Left-border.Right-2);
        double insideHeight=Math.Max(1,height/scale-padding.Top-padding.Bottom-border.Top-border.Bottom-8);
        double neededWidth=Math.Max(word.Width,Math.Max(number.Width*.48,caption.Width*.32));
        double neededHeight=word.Height+number.Height*.48+caption.Height*.32;
        return Bound(Math.Min(insideWidth/Math.Max(.1,neededWidth),insideHeight/Math.Max(.1,neededHeight)),1,250);
    }
    static Typeface ClockTypeface(TextBlock label){return new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch);}
    static void ArrangeClockParts(StackPanel root,StackPanel row,TextBlock time,TextBlock weekday,TextBlock date,int layout){
        UIElement[] target=layout==0?new UIElement[]{time,row}:(layout==2||layout==4)?new UIElement[]{date,weekday,time,row}:
            layout==3?new UIElement[]{time,weekday,date,row}:new UIElement[]{weekday,date,time,row};
        UIElement[] rowTarget=layout==0?new UIElement[]{weekday,date}:new UIElement[0];
        if(!root.Children.Cast<UIElement>().SequenceEqual(target)||!row.Children.Cast<UIElement>().SequenceEqual(rowTarget)){
            row.Children.Clear();root.Children.Clear();
            foreach(UIElement item in rowTarget)row.Children.Add(item);
            foreach(UIElement item in target)root.Children.Add(item);
        }
    }
    static void ApplyClockTypography(StackPanel root,StackPanel row,Placement pos,TextBlock time,TextBlock weekday,TextBlock date,
        double width,double height,double scale,Thickness padding,Thickness border,string fallback){
        int layout=ClockLayoutIndex(pos);
        bool showTime=WidgetPart(pos,"time"),showDay=WidgetPart(pos,"weekday"),showDate=WidgetPart(pos,"date");
        ArrangeClockParts(root,row,time,weekday,date,layout);
        foreach(var label in new[]{time,weekday,date}){
            label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.None;
            label.HorizontalAlignment=HorizontalAlignment.Center;label.TextAlignment=TextAlignment.Center;
        }
        time.FontFamily=WidgetElementFont(pos,"time",fallback);weekday.FontFamily=WidgetElementFont(pos,"weekday",fallback);date.FontFamily=WidgetElementFont(pos,"date",fallback);
        time.FontWeight=FontWeights.SemiBold;weekday.FontWeight=layout==0?FontWeights.Normal:FontWeights.Bold;date.FontWeight=FontWeights.Normal;
        time.Visibility=ShowIf(showTime);weekday.Visibility=ShowIf(showDay);date.Visibility=ShowIf(showDate);
        row.Visibility=ShowIf(layout==0&&(showDay||showDate));
        time.Margin=date.Margin=new Thickness(0,1,0,1);
        weekday.Margin=new Thickness(0,1,layout==0&&showDay&&showDate?9:0,1);
        if(layout==0){
            var sizes=FitClockFonts(width,height,scale,padding,border,ClockTypeface(time),ClockTypeface(weekday),ClockTypeface(date),showTime,showDay,showDate);
            time.FontSize=sizes.Width;weekday.FontSize=date.FontSize=sizes.Height;
        }else if(layout==4){
            time.FontWeight=FontWeights.SemiBold;
            var clockTypeface=ClockTypeface(time);var dateTypeface=ClockTypeface(date);var dayTypeface=ClockTypeface(weekday);
            var englishDays=ClockStencilCulture.DateTimeFormat.DayNames.Select(x=>x.ToUpperInvariant());
            var dayExtent=WidgetElementFontName(pos,"weekday")==null?
                new ClockTextExtent(englishDays.Max(x=>StencilWord(x).Bounds.Width/100),1.10):
                new ClockTextExtent(englishDays.Max(x=>MeasureClockText(SpaceClockCaption(x),dayTypeface).Width)*1.03,1.35);
            var digitExtent=MeasureClockText(SpaceClockCaption("-88:88-"),clockTypeface);
            var dateExtent=Enumerable.Range(1,12).Select(m=>MeasureClockText(SpaceClockCaption(new DateTime(2088,m,28).
                ToString("d MMM yyyy",ClockStencilCulture).ToUpperInvariant()),dateTypeface)).OrderByDescending(x=>x.Width).First();
            double insideW=Math.Max(1,width/scale-padding.Left-padding.Right-border.Left-border.Right-2);
            double insideH=Math.Max(1,height/scale-padding.Top-padding.Bottom-border.Top-border.Bottom-8);
            double neededW=Math.Max(showDay?dayExtent.Width:0,Math.Max(showTime?digitExtent.Width*.73:0,showDate?dateExtent.Width*.35:0));
            double neededH=(showDay?dayExtent.Height+.17:0)+(showTime?digitExtent.Height*.73+.05:0)+(showDate?dateExtent.Height*.35+.05:0);
            double hero=Bound(Math.Min(insideW/Math.Max(.1,neededW),insideH/Math.Max(.1,neededH)),1,250);
            weekday.FontSize=hero;time.FontSize=Math.Max(1,hero*.73);date.FontSize=Math.Max(1,hero*.35);
            weekday.Margin=new Thickness(0,hero*.08,0,hero*.08);
            string word=System.Windows.Automation.AutomationProperties.GetName(weekday);
            if(!String.IsNullOrEmpty(word)&&WidgetElementFontName(pos,"weekday")==null)DrawStencilLabel(weekday,word);
        }else{
            double hero=ClockHeroSize(width,height,scale,padding,border,ClockTypeface(time),ClockTypeface(weekday),ClockTypeface(date),showTime,showDay,showDate);
            time.FontSize=Math.Max(1,hero*.48);weekday.FontSize=hero;date.FontSize=Math.Max(1,hero*.32);
        }
    }
    void ClockLooks(Window w,Placement pos){ClockLooks(w,pos,clock,clockDay,date);}
    void ClockLooks(Window w,Placement pos,TextBlock clock,TextBlock clockDay,TextBlock date){
        if(clock==null||date==null||clockDay==null)return;
        var accent=ThemeWidgetAccent(pos);
        clock.Foreground=WidgetBrush(pos,"time",WidgetBrush(pos,"text",ThemeWidgetInk(pos)));
        clockDay.Foreground=WidgetBrush(pos,"weekday",accent);date.Foreground=WidgetBrush(pos,"date",accent);
        var frame=(Border)w.Content;var root=clock.Parent as StackPanel;
        if(root==null)return;var side=root.Children.OfType<StackPanel>().FirstOrDefault();if(side==null)return;
        double width=w.ActualWidth>0?w.ActualWidth:w.Width,height=w.ActualHeight>0?w.ActualHeight:w.Height;
        double scale=ClockScale(pos.Scale>0?pos.Scale:p.Scale);
        frame.Padding=ClockContentPadding(width>0?width:218,height>0?height:105,scale);
        root.VerticalAlignment=ClockLayoutIndex(pos)==0?VerticalAlignment.Stretch:VerticalAlignment.Center;
        PaintClockCaptions(pos,DateTime.Now,clock,clockDay,date);
        ApplyClockTypography(root,side,pos,clock,clockDay,date,width,height,scale,frame.Padding,frame.BorderThickness,
            WidgetTheme(pos)=="Pixel Arcade"?"Consolas":"Segoe UI");
        PositionWidgetParts(frame,pos,MarkDraftRole(clock,"time"),MarkDraftRole(clockDay,"weekday"),MarkDraftRole(date,"date"));
    }
    void ApplyWeatherLooks(Placement pos){
        if(weather==null)return;
        PaintWeatherGlyph(liveWeatherGlyph,pos);
        var additional=ThemeWidgetAccent(pos);
        var content=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
        weatherCity.Visibility=ShowIf(WidgetPart(pos,"city"));weatherCity.Foreground=WidgetBrush(pos,"city",content);
        weather.Visibility=ShowIf(WidgetPart(pos,"temperature"));weather.Foreground=WidgetBrush(pos,"temperature",content);
        weatherUpdated.Visibility=ShowIf(WidgetPart(pos,"updated")&&p.Updated!=DateTime.MinValue);weatherUpdated.Foreground=WidgetBrush(pos,"updated",additional);
        weatherZone.Visibility=ShowIf(WidgetPart(pos,"zone")&&!String.IsNullOrEmpty(p.Zone));weatherZone.Foreground=WidgetBrush(pos,"zone",additional);
        Window tile;
        if(tiles.TryGetValue("weather",out tile))PositionWeatherParts((Border)tile.Content,pos,weatherCity,liveWeatherGlyph,weather,weatherUpdated,weatherZone);
    }
    static void PositionMusicParts(Border frame,Placement pos,TextBlock title,TextBlock artist,TextBlock player,Image artwork,
        FrameworkElement timeline,FrameworkElement transport,FrameworkElement volume,FrameworkElement wave,FrameworkElement lyrics){
        PositionWidgetParts(frame,pos,MarkDraftRole(title,"title"),MarkDraftRole(artist,"artist"),MarkDraftRole(player,"player-name"),
            MarkDraftRole(artwork,"album-art"),MarkDraftRole(timeline,"timeline"),MarkDraftRole(transport,"player-controls"),
            MarkDraftRole(volume,"player-volume"),MarkDraftRole(wave,"waves"),MarkDraftRole(lyrics,"lyrics-block"));
    }
    static void PositionWeatherParts(Border frame,Placement pos,TextBlock city,Image glyph,TextBlock temperature,TextBlock updated,TextBlock zone){
        PositionWidgetParts(frame,pos,MarkDraftRole(city,"city"),MarkDraftRole(glyph,"weather-icon"),MarkDraftRole(temperature,"temperature"),
            MarkDraftRole(updated,"updated"),MarkDraftRole(zone,"zone"));
    }
    void UpdateWeatherFields(){
        if(weather==null||!p.Layout.ContainsKey("weather"))return;
        weatherCity.Text=String.IsNullOrEmpty(p.City)?L("Выберите город","Choose a city"):p.City;
        weather.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
        weatherUpdated.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString(L("dd.MM HH:mm","dd MMM HH:mm"),UiCulture);
        weatherZone.Text=p.Zone??"";ApplyWeatherLooks(p.Layout["weather"]);PaintReplicaReadouts("clock");PaintReplicaReadouts("calendar");PaintReplicaReadouts("weather");RefreshIdleMusicReadouts();
    }
    static bool FullyClearBackground(Placement pos){return pos.Material=="Прозрачный"||(!String.IsNullOrEmpty(pos.Material)&&pos.Material!="Тема"&&pos.MaterialOpacity<=.001);}
    static void ApplyCustomFrame(Border frame,Placement pos){
        string fill=WidgetColor(pos,"background"),outline=WidgetColor(pos,"border");
        if(fill!=null&&String.IsNullOrEmpty(pos.Material))frame.Background=ColorBrush(fill);
        if(outline!=null){frame.BorderBrush=ColorBrush(outline);frame.BorderThickness=new Thickness(1);}
    }
    void ApplySpecificLook(string id,Window window,Border frame,Placement pos,Brush ink,Brush accent){
        if(id=="clock")ClockLooks(window,pos);
        else if(id=="weather")ApplyWeatherLooks(pos);
        else if(id=="calendar"){calendar.Visibility=ShowIf(WidgetPart(pos,"heading"));calendar.Foreground=WidgetBrush(pos,"heading",ink);PositionWidgetParts(frame,pos,MarkDraftRole(calendar,"heading"));monthKey="";}
        else if(IsNote(id))notes[id].Personalize(pos,WidgetFont(pos,"Segoe UI"),WidgetBrush(pos,"note-text",ink));
        else if(IsBuilder(id)){var stack=frame.Child as StackPanel;if(stack!=null)stack.Visibility=ShowIf(WidgetPart(pos,"content"));}
        if(id=="music"){
            ApplyMusicCoverLook(pos);
            title.Foreground=WidgetBrush(pos,"title",ink);artist.Foreground=WidgetBrush(pos,"artist",accent);
            var timelineInk=WidgetBrush(pos,"timeline",accent);elapsed.Foreground=endTime.Foreground=track.Foreground=timelineInk;
            playerName.Foreground=WidgetBrush(pos,"player-name",accent);
            symbolInk=WidgetBrush(pos,"transport",ink);TransportIcons();ApplyVolumeAppearance(pos,symbolInk);
            if(studioLyricsPanel!=null){studioLyricsPanel.SetLook(pos,ink,accent);ApplyLyricArea(pos);}
            if(plainLyricText!=null)plainLyricText.Foreground=WidgetBrush(pos,"lyrics",ink);
            PositionMusicParts(frame,pos,title,artist,playerName,cover,timeline,transport,volume,liveWave,liveMusicLyrics);
        }
    }
}

public sealed class WidgetPartPosition {
    public double X,Y;
    public bool FullFrame;
    public double OutsideX,OutsideY;
}

public partial class Desk {
    static readonly HashSet<string> draggablePartRoles=new HashSet<string>(StringComparer.Ordinal){
        "time","weekday","date","weather-icon","city","temperature","updated","zone","heading",
        "title","artist","player-name","album-art","timeline","player-controls","player-volume","waves","lyrics-block",
        "month-nav","calendar-nav-back","calendar-nav-forward","calendar-agenda-heading","calendar-agenda-empty",
        "note-toolbar","note-modes","note-text","note-ink","media-content","builder-content","builder-legacy",
        "canvas-heading","canvas-caption","canvas-text",
        "widget-heading","widget-caption","widget-metric","widget-rows","widget-status","widget-graphic",
        "widget-controls","widget-meter","widget-list","widget-primary","widget-secondary","widget-action",
        "widget-navigation","widget-grid","widget-progress","widget-footer","widget-input","widget-label"
    };
    static readonly string[] indexedMoveRoles={
        "calendar-cell-","agenda-date-","agenda-title-","widget-row-","widget-label-","widget-value-","widget-action-","widget-detail-"
    };
    static bool IsSupportedMoveRole(string role){
        if(String.IsNullOrEmpty(role)||role.Length>32)return false;
        if(draggablePartRoles.Contains(role))return true;
        foreach(var prefix in indexedMoveRoles)if(role.StartsWith(prefix,StringComparison.Ordinal)){
            string suffix=role.Substring(prefix.Length);int index;
            return Int32.TryParse(suffix,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out index)&&
                index>=0&&index<64&&suffix==index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return false;
    }
    static string IndexedMoveRole(string prefix,int i){return prefix+i.ToString(System.Globalization.CultureInfo.InvariantCulture);}
    static readonly DependencyProperty WidgetMoveRoleProperty=DependencyProperty.RegisterAttached(
        "WidgetMoveRole",typeof(string),typeof(Desk),new PropertyMetadata(""));
    public static T MarkWidgetMoveRole<T>(T node,string role) where T:FrameworkElement {
        if(node!=null)node.SetValue(WidgetMoveRoleProperty,role);
        return node;
    }
    static string ReadWidgetMoveRole(FrameworkElement node){
        string marked=(string)node.GetValue(WidgetMoveRoleProperty);
        return marked.Length>0?marked:DraftRole(node).Split(' ')[0];
    }
    static bool WidgetPartCanMove(string kind,string role){
        if(!IsSupportedMoveRole(role))return false;
        string widget=WidgetKind(kind);
        if(Slot12ValidId(widget))return role.StartsWith("widget-",StringComparison.Ordinal)||role.StartsWith("canvas-",StringComparison.Ordinal);
        switch(widget){
            case "clock":return role=="time"||role=="weekday"||role=="date";
            case "weather":return role=="weather-icon"||role=="city"||role=="temperature"||role=="updated"||role=="zone";
            case "calendar":return role=="heading"||role=="month-nav"||role.StartsWith("calendar-",StringComparison.Ordinal)||role.StartsWith("agenda-",StringComparison.Ordinal);
            case "music":return role=="title"||role=="artist"||role=="player-name"||role=="album-art"||
                role=="timeline"||role=="player-controls"||role=="player-volume"||role=="waves"||role=="lyrics-block";
            case "markets":case "pulse":case "launcher":case "tasks":case "battery":case "network":
                return role.StartsWith("widget-",StringComparison.Ordinal);
            default:return IsNote(kind)?role.StartsWith("note-",StringComparison.Ordinal):
                IsMedia(kind)?role=="media-content":(widget=="custom"||widget.StartsWith("block-",StringComparison.Ordinal))&&(role=="builder-content"||role=="builder-legacy"||role.StartsWith("widget-row-",StringComparison.Ordinal));
        }
    }
    const double PanelCaptionReach=150;
    static bool CanMoveOutsidePanel(string role){return role=="canvas-heading"||role=="canvas-caption";}
    static double CleanCaptionOutside(double value){
        return Double.IsNaN(value)||Double.IsInfinity(value)?0:Bound(value,-PanelCaptionReach,PanelCaptionReach);
    }
    static bool HasOutsidePanelCaption(Placement pos){
        return pos.Look!=null&&pos.Look.ElementPositions!=null&&pos.Look.ElementPositions.Any(entry=>
            CanMoveOutsidePanel(entry.Key)&&ValidPartPosition(entry.Value)&&entry.Value.FullFrame&&
            (CleanCaptionOutside(entry.Value.OutsideX)!=0||CleanCaptionOutside(entry.Value.OutsideY)!=0));
    }
    static bool UsesFullFrameMove(string role){
        return role=="canvas-heading"||role=="canvas-caption"||role=="canvas-text";
    }
    static bool ValidPartPosition(WidgetPartPosition value){
        return value!=null&&value.X>=0&&value.X<=1&&value.Y>=0&&value.Y<=1;
    }
    internal static Dictionary<string,WidgetPartPosition> CopyWidgetPartPositions(Dictionary<string,WidgetPartPosition> settings){
        var copy=new Dictionary<string,WidgetPartPosition>(StringComparer.Ordinal);
        if(settings!=null)foreach(var entry in settings){
            if(IsSupportedMoveRole(entry.Key)&&ValidPartPosition(entry.Value))
                copy.Add(entry.Key,new WidgetPartPosition{X=entry.Value.X,Y=entry.Value.Y,FullFrame=entry.Value.FullFrame&&UsesFullFrameMove(entry.Key),
                    OutsideX=entry.Value.FullFrame&&CanMoveOutsidePanel(entry.Key)?CleanCaptionOutside(entry.Value.OutsideX):0,
                    OutsideY=entry.Value.FullFrame&&CanMoveOutsidePanel(entry.Key)?CleanCaptionOutside(entry.Value.OutsideY):0});
            if(copy.Count==128)break;
        }
        return copy;
    }
    static readonly DependencyProperty WidgetPartSurfaceProperty=DependencyProperty.RegisterAttached(
        "WidgetPartSurface",typeof(WidgetPartSurface),typeof(Desk),new PropertyMetadata(null));
    sealed class WidgetPartBinding {
        internal readonly FrameworkElement Node;
        internal readonly string Role;
        internal TranslateTransform Offset;
        string measuredText;
        FontFamily measuredFamily;
        FontStyle measuredStyle;
        FontWeight measuredWeight;
        FontStretch measuredStretch;
        FlowDirection measuredFlow;
        System.Globalization.CultureInfo measuredCulture;
        double measuredSize,measuredDpi,measuredWidth;
        internal WidgetPartBinding(FrameworkElement node,string role){Node=node;Role=role;}
        internal double SingleLineWidth(TextBlock text){
            double dpi=VisualTreeHelper.GetDpi(text).PixelsPerDip;
            var culture=UiCulture;
            if(measuredText!=text.Text||measuredSize!=text.FontSize||measuredDpi!=dpi||measuredFlow!=text.FlowDirection||
                !Equals(measuredFamily,text.FontFamily)||measuredStyle!=text.FontStyle||measuredWeight!=text.FontWeight||
                measuredStretch!=text.FontStretch||!Equals(measuredCulture,culture)){
                var font=new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch);
                var layout=new FormattedText(text.Text,culture,text.FlowDirection,font,text.FontSize,Brushes.Transparent,dpi);
                measuredWidth=layout.WidthIncludingTrailingWhitespace;
                measuredText=text.Text;measuredSize=text.FontSize;measuredDpi=dpi;measuredFlow=text.FlowDirection;
                measuredFamily=text.FontFamily;measuredStyle=text.FontStyle;measuredWeight=text.FontWeight;
                measuredStretch=text.FontStretch;measuredCulture=culture;
            }
            return measuredWidth+text.Padding.Left+text.Padding.Right;
        }
        internal bool Move(double x,double y){
            if(Offset==null){
                if(Math.Abs(x)<.01&&Math.Abs(y)<.01)return false;
                Offset=new TranslateTransform();
                var transforms=new TransformGroup();
                transforms.Children.Add(Node.RenderTransform??Transform.Identity);
                transforms.Children.Add(Offset);
                Node.RenderTransform=transforms;
            }
            bool changeX=Math.Abs(Offset.X-x)>.01,changeY=Math.Abs(Offset.Y-y)>.01;
            if(changeX)Offset.X=x;
            if(changeY)Offset.Y=y;
            return changeX||changeY;
        }
    }
    sealed class WidgetPartSurface {
        internal readonly FrameworkElement Surface;
        internal readonly List<WidgetPartBinding> Parts=new List<WidgetPartBinding>();
        internal Placement Placement;
        internal string LiveKind;
        internal Action LivePositionChanged;
        internal bool LiveNeedsRebind;
        Dictionary<string,WidgetPartPosition> liveLocations;
        int liveLocationCount,liveLastScan,liveMissing;
        internal WidgetPartBinding Dragged;
        internal WidgetPartPosition DragPosition;
        bool listening,applying;
        readonly HashSet<FrameworkElement> openedClips=new HashSet<FrameworkElement>();
        internal WidgetPartSurface(FrameworkElement surface,Placement placement){
            Surface=surface;Placement=placement;
            surface.Loaded+=(sender,args)=>Track();
            surface.Unloaded+=(sender,args)=>{if(listening){Surface.LayoutUpdated-=Update;listening=false;}};
        }
        internal void Track(){
            var saved=Placement.Look==null?null:Placement.Look.ElementPositions;
            bool active=Dragged!=null||saved!=null&&(LiveKind==null?Parts.Any(x=>saved.ContainsKey(x.Role)):
                saved.Keys.Any(role=>WidgetPartCanMove(LiveKind,role)));
            if(active!=listening){
                if(active)Surface.LayoutUpdated+=Update;
                else Surface.LayoutUpdated-=Update;
                listening=active;
            }
            Apply();
        }
        void Update(object sender,EventArgs args){Apply();}
        bool RefreshLiveBindings(Dictionary<string,WidgetPartPosition> saved){
            if(LiveKind==null)return false;
            int count=saved==null?0:saved.Count;
            int now=Environment.TickCount;
            bool contentsChanged=false;
            foreach(var part in Parts)if(part.Node.Visibility!=Visibility.Visible||!part.Node.IsDescendantOf(Surface)||
                saved==null||!saved.ContainsKey(part.Role)){contentsChanged=true;break;}
            if(!LiveNeedsRebind&&ReferenceEquals(liveLocations,saved)&&liveLocationCount==count&&!contentsChanged&&
               (liveMissing==0||unchecked(now-liveLastScan)<500))return false;
            LiveNeedsRebind=false;liveLocations=saved;liveLocationCount=count;liveLastScan=now;
            var previous=Parts.ToDictionary(x=>x.Role,StringComparer.Ordinal);
            Parts.Clear();
            if(saved!=null&&saved.Count>0)foreach(var node in DraftPreviewNodes(Surface)){
                var role=ReadWidgetMoveRole(node);
                WidgetPartPosition target;
                if(!WidgetPartCanMove(LiveKind,role)||!saved.TryGetValue(role,out target)||!ValidPartPosition(target)||
                    Parts.Any(part=>part.Role==role))continue;
                WidgetPartBinding old;
                if(previous.TryGetValue(role,out old)&&ReferenceEquals(old.Node,node)){
                    Parts.Add(old);previous.Remove(role);
                }else Parts.Add(new WidgetPartBinding(node,role));
            }
            liveMissing=saved==null?0:saved.Keys.Count(role=>WidgetPartCanMove(LiveKind,role))-Parts.Count;
            bool changed=false;foreach(var old in previous.Values)changed|=old.Move(0,0);
            return changed;
        }
        internal Rect Usable(string role=null,bool fullFrame=false){
            // Preserve the padded coordinate space of existing designs. Newly
            // moved canvas text uses the whole panel, including its padding.
            if(fullFrame&&UsesFullFrameMove(role))return new Rect(Surface.RenderSize);
            var border=Surface as Border;
            var margin=border==null?new Thickness(0):new Thickness(border.Padding.Left+border.BorderThickness.Left,border.Padding.Top+border.BorderThickness.Top,
                border.Padding.Right+border.BorderThickness.Right,border.Padding.Bottom+border.BorderThickness.Bottom);
            return new Rect(margin.Left,margin.Top,Math.Max(0,Surface.RenderSize.Width-margin.Left-margin.Right),
                Math.Max(0,Surface.RenderSize.Height-margin.Top-margin.Bottom));
        }
        internal bool Geometry(WidgetPartBinding part,out Rect bounds,out double sx,out double sy){
            bounds=Rect.Empty;sx=sy=1;
            var node=part.Node;
            if(node.Visibility!=Visibility.Visible||node.RenderSize.Width<=0||node.RenderSize.Height<=0)return false;
            var parent=VisualTreeHelper.GetParent(node) as Visual;
            if(parent==null)return false;
            try{
                var transform=parent.TransformToVisual(Surface);
                var origin=transform.Transform(new Point(0,0));
                var step=transform.Transform(new Point(1,1));
                sx=step.X-origin.X;sy=step.Y-origin.Y;
                if(sx<=.001||sy<=.001)return false;
                var box=new Rect(node.RenderSize);
                var text=node as TextBlock;
                if(text!=null&&text.Text.IndexOf('\n')<0&&!String.IsNullOrEmpty(text.Text)){
                    double width=Math.Min(box.Width,part.SingleLineWidth(text));
                    if(width>0){
                        box.X=text.TextAlignment==TextAlignment.Center?(box.Width-width)/2:text.TextAlignment==TextAlignment.Right?box.Width-width:0;
                        box.Width=width;
                    }
                }
                bounds=node.TransformToVisual(Surface).TransformBounds(box);
                if(part.Offset!=null)bounds.Offset(-part.Offset.X*sx,-part.Offset.Y*sy);
                return bounds.Width>0&&bounds.Height>0;
            }catch(InvalidOperationException){return false;}catch(ArgumentException){return false;}
        }
        void RefreshClips(Dictionary<string,WidgetPartPosition> saved){
            if(Dragged==null&&(saved==null||saved.Count==0)&&openedClips.Count==0)return;
            var required=new HashSet<FrameworkElement>();
            foreach(var part in Parts){
                WidgetPartPosition location=null;
                if(ReferenceEquals(Dragged,part))location=DragPosition;
                else if(saved!=null)saved.TryGetValue(part.Role,out location);
                if(!ValidPartPosition(location))continue;
                var ancestors=new List<FrameworkElement>();
                for(var ancestor=VisualTreeHelper.GetParent(part.Node) as FrameworkElement;ancestor!=null;
                    ancestor=VisualTreeHelper.GetParent(ancestor) as FrameworkElement){
                    if(ReferenceEquals(ancestor,Surface)){
                        foreach(var panel in ancestors)required.Add(panel);
                        break;
                    }
                    if(ancestor.ClipToBounds||openedClips.Contains(ancestor))ancestors.Add(ancestor);
                }
            }
            foreach(var previous in openedClips.Where(x=>!required.Contains(x)).ToArray()){
                previous.SetCurrentValue(UIElement.ClipToBoundsProperty,true);openedClips.Remove(previous);
            }
            foreach(var panel in required)if(openedClips.Add(panel))panel.SetCurrentValue(UIElement.ClipToBoundsProperty,false);
        }
        internal void Apply(){
            if(applying)return;
            applying=true;
            try{
                var saved=Placement.Look==null?null:Placement.Look.ElementPositions;
                bool changed=RefreshLiveBindings(saved);
                RefreshClips(saved);
                foreach(var part in Parts){
                    WidgetPartPosition target=null;
                    if(ReferenceEquals(Dragged,part))target=DragPosition;
                    else if(saved!=null)saved.TryGetValue(part.Role,out target);
                    if(!ValidPartPosition(target)){changed|=part.Move(0,0);continue;}
                    Rect natural;double sx,sy;
                    if(Geometry(part,out natural,out sx,out sy)){
                        var point=WidgetPartLeftTop(Usable(part.Role,target.FullFrame),natural.Size,target,CanMoveOutsidePanel(part.Role));
                        changed|=part.Move((point.X-natural.X)/sx,(point.Y-natural.Y)/sy);
                    }
                }
                if(changed&&LivePositionChanged!=null)LivePositionChanged();
            }finally{applying=false;}
        }
    }
    static Point WidgetPartLeftTop(Rect area,Size element,WidgetPartPosition point,bool outside=false){
        return new Point(area.Left+Math.Max(0,area.Width-element.Width)*point.X+(outside&&point.FullFrame?CleanCaptionOutside(point.OutsideX):0),
            area.Top+Math.Max(0,area.Height-element.Height)*point.Y+(outside&&point.FullFrame?CleanCaptionOutside(point.OutsideY):0));
    }
    static double WidgetPartSnap(double raw,double space,double threshold){
        if(space<=0)return 0;
        double chosen=0,distance=Math.Abs(raw),middle=space*.5,middleDistance=Math.Abs(raw-middle);
        if(middleDistance<distance){chosen=middle;distance=middleDistance;}
        double endDistance=Math.Abs(raw-space);
        if(endDistance<distance){chosen=space;distance=endDistance;}
        return distance<=threshold?chosen/space:Math.Max(0,Math.Min(1,raw/space));
    }
    static WidgetPartPosition WidgetPartDraggedTo(Rect area,Size element,Point desired,double threshold,bool fullFrame=false,bool outside=false){
        double x=desired.X-area.Left,y=desired.Y-area.Top;
        double w=Math.Max(0,area.Width-element.Width),h=Math.Max(0,area.Height-element.Height);
        return new WidgetPartPosition{FullFrame=fullFrame,X=WidgetPartSnap(x,w,threshold),Y=WidgetPartSnap(y,h,threshold),
            OutsideX=outside&&(x< -threshold||x>w+threshold)?CleanCaptionOutside(x-Bound(x,0,w)):0,
            OutsideY=outside&&(y< -threshold||y>h+threshold)?CleanCaptionOutside(y-Bound(y,0,h)):0};
    }
    static WidgetPartSurface PositionWidgetPart(FrameworkElement surface,Placement pos,FrameworkElement node,string role){
        var state=surface.GetValue(WidgetPartSurfaceProperty) as WidgetPartSurface;
        if(state==null){state=new WidgetPartSurface(surface,pos);surface.SetValue(WidgetPartSurfaceProperty,state);}
        state.Placement=pos;
        if(node!=null){
            var old=state.Parts.FirstOrDefault(x=>x.Role==role);
            if(old==null)state.Parts.Add(new WidgetPartBinding(node,role));
            else if(!ReferenceEquals(old.Node,node)){old.Move(0,0);state.Parts[state.Parts.IndexOf(old)]=new WidgetPartBinding(node,role);}
        }
        return state;
    }
    static void PositionWidgetParts(FrameworkElement surface,Placement pos,params FrameworkElement[] nodes){
        for(int i=0;i<nodes.Length;i++){
            var node=nodes[i];
            if(node!=null)PositionWidgetPart(surface,pos,node,ReadWidgetMoveRole(node));
        }
        var state=surface.GetValue(WidgetPartSurfaceProperty) as WidgetPartSurface;
        if(state!=null)state.Track();
    }
    static void BindDraftWidgetParts(string kind,FrameworkElement surface,Placement draft){
        var parts=DraftPreviewNodes(surface).Where(x=>WidgetPartCanMove(kind,ReadWidgetMoveRole(x)))
            .GroupBy(ReadWidgetMoveRole,StringComparer.Ordinal).Select(group=>group.First()).ToArray();
        if(parts.Length==0)return;
        surface.ClipToBounds=kind!=CanvasPanelId;
        PositionWidgetParts(surface,draft,parts);
    }
    static void BindLiveWidgetParts(string id,FrameworkElement surface,Placement placement,Action moved=null){
        var kind=WidgetKind(id);
        if(kind=="music"||kind=="weather"||kind=="clock"||!draggablePartRoles.Any(role=>WidgetPartCanMove(id,role)))return;
        if(placement.Look==null||placement.Look.ElementPositions==null||placement.Look.ElementPositions.Count==0){
            var previous=surface.GetValue(WidgetPartSurfaceProperty) as WidgetPartSurface;
            if(previous!=null&&previous.LiveKind!=null){previous.Placement=placement;previous.LiveNeedsRebind=true;previous.Track();}
            return;
        }
        var state=PositionWidgetPart(surface,placement,null,null);
        state.LiveKind=kind;
        state.LivePositionChanged=moved;state.LiveNeedsRebind=true;
        surface.ClipToBounds=true;
        state.Track();
    }
    static WidgetPartBinding WidgetPartAt(WidgetPartSurface state,Point at){
        if(state==null)return null;
        WidgetPartBinding best=null;double least=Double.PositiveInfinity;
        foreach(var entry in state.Parts){
            var t=entry.Node as TextBlock;
            if(t!=null&&String.IsNullOrWhiteSpace(t.Text))continue;
            Rect box;double sx,sy;
            if(!state.Geometry(entry,out box,out sx,out sy))continue;
            if(entry.Offset!=null)box.Offset(entry.Offset.X*sx,entry.Offset.Y*sy);
            if(!box.Contains(at)||box.Width*box.Height>least)continue;
            best=entry;least=box.Width*box.Height;
        }
        return best;
    }
    static WidgetPartSurface InspectorPartSurface(FrameworkElement view){
        return view==null?null:DraftPreviewNodes(view).Select(x=>x.GetValue(WidgetPartSurfaceProperty) as WidgetPartSurface).FirstOrDefault(x=>x!=null);
    }
    void BindInspectorPartDrag(ContentControl preview,Action<string> activate){
        WidgetPartSurface state=null;WidgetPartBinding part=null;
        Point press=new Point(),anchor=new Point();bool moving=false;string pickedRole=null;
        Action cancel=()=>{
            if(state!=null){state.Dragged=null;state.DragPosition=null;state.Track();}
            state=null;part=null;moving=false;pickedRole=null;preview.Cursor=Cursors.Hand;
            if(preview.IsMouseCaptured)preview.ReleaseMouseCapture();
        };
        preview.PreviewMouseLeftButtonDown+=(sender,args)=>{
            var view=preview.Content as FrameworkElement;
            var role=DraftPickRoleAt(view,args.GetPosition(preview),preview);
            state=InspectorPartSurface(view);
            part=state==null?null:WidgetPartAt(state,args.GetPosition(state.Surface));
            if(role==null&&part==null)return;
            args.Handled=true;pickedRole=role;
            if(part==null){state=null;activate(role);return;}
            press=args.GetPosition(preview);
            Rect natural;double sx,sy;
            if(!state.Geometry(part,out natural,out sx,out sy)||!preview.CaptureMouse()){state=null;part=null;if(role!=null)activate(role);return;}
            var at=args.GetPosition(state.Surface);
            anchor=new Point(at.X-natural.X-(part.Offset==null?0:part.Offset.X*sx),at.Y-natural.Y-(part.Offset==null?0:part.Offset.Y*sy));
        };
        preview.PreviewMouseMove+=(sender,args)=>{
            if(part==null||state==null||args.LeftButton!=MouseButtonState.Pressed)return;
            var point=args.GetPosition(preview);
            if(!moving&&Math.Abs(point.X-press.X)<SystemParameters.MinimumHorizontalDragDistance&&
                Math.Abs(point.Y-press.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            Rect natural;double sx,sy;
            if(!state.Geometry(part,out natural,out sx,out sy))return;
            if(!moving){
                moving=true;state.Dragged=part;preview.Cursor=Cursors.SizeAll;
            }
            var at=args.GetPosition(state.Surface);
            bool fullFrame=UsesFullFrameMove(part.Role);
            double snap=(Keyboard.Modifiers&ModifierKeys.Alt)!=0?0:7;
            state.DragPosition=WidgetPartDraggedTo(state.Usable(part.Role,fullFrame),natural.Size,
                new Point(at.X-anchor.X,at.Y-anchor.Y),snap,fullFrame,CanMoveOutsidePanel(part.Role));
            state.Track();
            args.Handled=true;
        };
        preview.PreviewMouseLeftButtonUp+=(sender,args)=>{
            if(part==null||state==null)return;
            args.Handled=true;
            var moveRole=part.Role;
            var role=pickedRole??(moveRole=="lyrics-block"?"lyrics":moveRole);
            if(moving&&ValidPartPosition(state.DragPosition)){
                var look=state.Placement.Look;
                if(look.ElementPositions==null)look.ElementPositions=new Dictionary<string,WidgetPartPosition>();
                look.ElementPositions[moveRole]=state.DragPosition;
                if(moveRole=="lyrics-block")look.ElementPositions.Remove("lyrics");
                if(role=="background"||role=="text"||role=="accent"||moveRole.StartsWith("calendar-cell-",StringComparison.Ordinal))role=moveRole;
            }
            cancel();
            activate(role);
        };
        preview.LostMouseCapture+=(sender,args)=>{if(part!=null)cancel();};
        preview.Unloaded+=(sender,args)=>{if(part!=null)cancel();};
    }
    void CheckWidgetPartPositions(){
        var label=new TextBlock{Text="Slot",FontSize=14};
        var measure=new WidgetPartBinding(label,"canvas-text");
        double initialWidth=measure.SingleLineWidth(label);
        CheckStudio(initialWidth>0&&measure.SingleLineWidth(label)==initialWidth,"Text drag reuses an unchanged width");
        label.Padding=new Thickness(9,0,9,0);
        CheckStudio(Math.Abs(measure.SingleLineWidth(label)-initialWidth-18)<.01,"Drag geometry always uses current padding");
        label.FontSize=28;
        var large=measure.SingleLineWidth(label);
        label.Text="A wider Slot text";
        CheckStudio(large>initialWidth+18&&measure.SingleLineWidth(label)>large,"Text and font changes invalidate cached drag geometry");
        var area=new Rect(10,12,200,100);var size=new Size(60,40);
        var snap=WidgetPartDraggedTo(area,size,new Point(146,43),7);
        CheckStudio(snap.X==1&&snap.Y==.5&&WidgetPartLeftTop(area,size,snap)==new Point(150,42),
            "Dragging snaps the element bounds to the edge and center");
        CheckStudio(WidgetPartLeftTop(new Rect(10,12,300,180),size,snap)==new Point(250,82),
            "Stored edge and center alignments survive resized widgets");
        var original=new Placement();var draft=original.Draft();
        draft.Look.ElementPositions["time"]=snap;draft.Look.ElementPositions["unknown"]=snap;
        draft.Look.ElementPositions["date"]=new WidgetPartPosition{X=-1,Y=double.NaN};
        var saved=draft.Look.Copy();
        CheckStudio(original.Look.ElementPositions.Count==0&&saved.ElementPositions.Count==1&&!ReferenceEquals(saved.ElementPositions["time"],snap),
            "Placement edits are draft-only and saved positions are validated and copied");
        var test=p.Layout["clock"].Draft();test.Look.ElementPositions["time"]=new WidgetPartPosition{X=1,Y=1};
        var view=DraftPreview("clock",test,true,true,true);
        view.Measure(new Size(400,200));view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
        var state=InspectorPartSurface(view);state.Apply();
        var time=state.Parts.Single(x=>x.Role=="time");
        Rect actual=time.Node.TransformToVisual(view).TransformBounds(new Rect(time.Node.RenderSize));
        CheckStudio(Math.Abs(actual.Bottom-state.Usable().Bottom)<1.1,"The actual clock editor preview applies the saved element position");
        var back=json.Deserialize<Placement>(json.Serialize(test));
        CheckStudio(back.Look.ElementPositions["time"].X==1&&back.Look.ElementPositions["time"].Y==1,
            "Widget element locations survive profile serialization");
        var liveDraft=new Placement();liveDraft.Look.ElementPositions["widget-heading"]=new WidgetPartPosition{X=1,Y=1};
        var contents=new StackPanel();var head=MarkWidgetMoveRole(Label("Disk free space",18,Brushes.White),"widget-heading");
        contents.Children.Add(head);
        var liveFixture=new Border{Child=contents,Width=310,Height=180,Padding=new Thickness(12)};
        liveFixture.Measure(new Size(310,180));liveFixture.Arrange(new Rect(0,0,310,180));liveFixture.UpdateLayout();
        BindLiveWidgetParts("s12-disks",liveFixture,liveDraft);
        var dynamicState=InspectorPartSurface(liveFixture);
        CheckStudio(dynamicState!=null&&dynamicState.Parts.Count==1&&head.RenderTransform is TransformGroup,
            "Live elements get saved coordinates using the same semantic key as their preview");
        var nextHead=MarkWidgetMoveRole(Label("New disk reading",18,Brushes.White),"widget-heading");
        contents.Children.Clear();contents.Children.Add(nextHead);liveFixture.UpdateLayout();dynamicState.Apply();
        CheckStudio(dynamicState.Parts.Count==1&&ReferenceEquals(dynamicState.Parts[0].Node,nextHead)&&nextHead.RenderTransform is TransformGroup,
            "A refreshed widget applies saved coordinates to new content rather than retaining stale controls");
        var calendarDraft=p.Layout["calendar"].Draft();
        calendarDraft.Look.CalendarView="month";calendarDraft.Look.Parts["weekdays"]=true;
        calendarDraft.Look.ElementPositions["calendar-cell-18"]=new WidgetPartPosition{X=1,Y=1};
        var calendarView=DraftPreview("calendar",calendarDraft,true,true,true);
        calendarView.Measure(new Size(430,470));calendarView.Arrange(new Rect(calendarView.DesiredSize));calendarView.UpdateLayout();
        var calendarState=InspectorPartSurface(calendarView);calendarState.Apply();
        CheckStudio(calendarState.Parts.Count(x=>x.Role.StartsWith("calendar-cell-",StringComparison.Ordinal))==49&&
            calendarState.Parts.Single(x=>x.Role=="calendar-cell-18").Offset!=null&&
            calendarState.Parts.Single(x=>x.Role=="calendar-cell-19").Offset==null&&
            CopyWidgetPartPositions(calendarDraft.Look.ElementPositions).ContainsKey("calendar-cell-18"),
            "A single calendar cell can move without moving another cell and survives saving");
        var music=p.Layout["music"].Draft();
        music.Title=music.Artist=music.Art=music.Player=music.Controls=music.TrackBar=music.Volume=true;
        music.Look.PlayerLayout="classic";music.Look.VolumeAlignment="right";music.StudioLyrics=true;
        var musicView=DraftPreview("music",music,true,true,true);
        var musicState=InspectorPartSurface(musicView);
        CheckStudio(musicState!=null&&new[]{"title","artist","player-name","album-art","timeline","player-controls","player-volume","lyrics-block"}
            .All(role=>musicState.Parts.Any(part=>part.Role==role)),"Live-editable music elements have corresponding genuine preview nodes");
    }
}

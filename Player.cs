using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;

public partial class Desk {
    TextBlock playerName,elapsed;
    StackPanel transport,volume;
    Button previous,toggle,next;
    readonly DispatcherTimer progress=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
    TimeSpan position,duration;
    DateTimeOffset sampled;
    double speed;
    bool playing;
    static IEnumerable<TextBlock> Texts(DependencyObject parent){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is TextBlock) yield return (TextBlock)child;
            if(!(child is Button))foreach(var t in Texts(child))yield return t;
        }
    }
    static CheckBox Option(Panel box,string caption,bool value){
        var check=new CheckBox {Content=caption,IsChecked=value,Margin=new Thickness(0,4,0,3)}; box.Children.Add(check);return check;
    }
    static string MaterialCaption(string id){
        switch(id){
            case "Тема":return L("Тема","Theme");
            case "Сплошной цвет":return L("Сплошной цвет","Solid color");
            case "Прозрачный":return L("Прозрачный","Transparent");
            case "Стекло":return L("Стекло","Glass");
            case "Под обои":return L("Под обои","Match wallpaper");
            case "Пиксель":return L("Пиксель","Pixel");
            default:return id;
        }
    }
    void EditWidget(string id){EditWidget(id,null,null);}
    void EditWidget(string id,SavedWidgetStyle preset,Action refreshPreset){
        string kind=WidgetKind(id);
        if(editor!=null)editor.Close();
        bool presetMode=preset!=null,personal=presetMode&&WidgetStylePresets().Contains(preset);
        var pos=presetMode?WidgetPresetAppearance(preset.Appearance):p.Layout[id];var draft=pos.Draft();
        var lyricEdit=new LyricsEditor{Key=kind=="music"&&!presetMode?CurrentLyricsTrack():""};
        if(kind=="music"&&!presetMode){
            lyricEdit.Folder=p.StudioLyricsFolder??"";lyricEdit.Karalyr=p.StudioKaralyr;lyricEdit.LiriQo=p.StudioLiriQo;
            if(!String.IsNullOrEmpty(lyricEdit.Key)){string file;if(p.StudioLyricsFiles.TryGetValue(lyricEdit.Key,out file))lyricEdit.Path=file;}
        }
        var preview=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center}; Action redraw=null;
        string selectedPreviewColor=null;
        Action<string> highlight=key=>{if(selectedPreviewColor!=key){selectedPreviewColor=key;if(redraw!=null)redraw();}};
        var visibility=new Dictionary<string,CheckBox>();
        var w=new Window {Title=DisplayName(id)};editor=w;
        w.Closed+=(sender,args)=>{if(ReferenceEquals(editor,w))editor=null;};
        var box=new StackPanel {Margin=new Thickness(20)};w.Content=box;
        if(!presetMode&&kind==CanvasPanelId)AddBakedPanelActions(box,id);
        box.Children.Add(StudioTitle(L("Тема виджета","Widget theme"),15));
        var theme=new ComboBox {ItemsSource=new[]{"Общее"}.Concat(palettes).Concat(IsNote(id)?new[]{Lemon,Mint,Rose}:new string[0]).ToArray(),SelectedItem=pos.Theme??"Общее"};box.Children.Add(theme);
        var materials=new ComboBox{ItemsSource=MaterialValues,SelectedItem=pos.Material??"Тема",Margin=new Thickness(0,3,0,8)};
        ThemeCards(box,theme);
        var themeMessage=GuideText("",11,StudioMuted);themeMessage.Name="WidgetThemeMaterialHint";
        themeMessage.TextWrapping=TextWrapping.Wrap;box.Children.Add(themeMessage);
        box.Children.Add(Label(L("Фон","Background"),14,StudioMuted));box.Children.Add(materials);materials.Visibility=Visibility.Collapsed;
        var modeRow=new WrapPanel{Margin=new Thickness(0,3,0,8)};box.Children.Add(modeRow);
        var opacity=new Slider{Name="WidgetMaterialOpacity",Minimum=0,Maximum=1,Value=pos.MaterialOpacity,TickFrequency=.05,IsSnapToTickEnabled=true};
        Action<string> selectSurface=mode=>{
            // A transparent starter can store zero opacity. Clicking a visible material must reveal it.
            if(!Equals(materials.SelectedItem,mode)&&mode!="Прозрачный"&&opacity.Value<=.001)opacity.Value=.8;
            materials.SelectedItem=mode;
        };
        bool settingInheritedMaterial=false;
        Action recolor=()=>{
            foreach(Button chip in modeRow.Children)chip.Background=(draft.FollowsLibrarySurface?Equals(chip.Tag,"library"):Equals(chip.Tag,materials.SelectedItem))?StudioSelected:StudioPanel;
            themeMessage.Text=Equals(materials.SelectedItem,"Тема")?
                L("Тема задаёт фон, текст и акценты. Ручные цвета имеют приоритет.","The theme sets background, text and accents. Custom colors take priority."):
                L("Тема меняет текст и акценты. Выбранный ниже фон сохраняется. Ручные цвета имеют приоритет.",
                    "The theme changes text and accents. The background selected below stays put. Custom colors take priority.");
        };
        if(HasLibrarySurfaceStyle(p)&&!IsNote(id)){
            var follow=StudioButton(L("Как в библиотеке","Use shared style"),()=>{
                settingInheritedMaterial=true;draft.FollowsLibrarySurface=true;
                try{selectSurface(DefaultSurfaceFor(p,id)??"Тема");}
                finally{settingInheritedMaterial=false;}
                recolor();if(redraw!=null)redraw();
            });
            follow.Name="WidgetFollowLibraryStyle";follow.Tag="library";modeRow.Children.Add(follow);
        }
        foreach(string value in MaterialValues){
            string mode=value;var chip=StudioButton(MaterialCaption(value),()=>{
                draft.FollowsLibrarySurface=false;selectSurface(mode);recolor();if(redraw!=null)redraw();
            });chip.Tag=mode;if(mode=="Стекло")chip.Name="WidgetMaterialGlass";modeRow.Children.Add(chip);
        }
        materials.SelectionChanged+=(s,e)=>{if(!settingInheritedMaterial)draft.FollowsLibrarySurface=false;recolor();};recolor();
        CheckBox cleanGlass=null,outlineOnly=null;Slider panelBlur=null;
        if(kind==CanvasPanelId){
            cleanGlass=Option(box,L("Чистое стекло: без бликов и рамки","Clean glass: no highlights or border"),CanvasFlag(draft,PanelCleanGlassFlag));
            cleanGlass.Name="DesktopPanelCleanGlass";
            var blurPanel=new StackPanel{Margin=new Thickness(0,3,0,5)};
            box.Children.Add(blurPanel);
            panelBlur=AddLyricRange(blurPanel,"DesktopPanelGlassBlur",L("Размытие","Blur"),0,100,10,PanelGlassBlurPercent(draft),
                x=>draft.Extra.Numbers[PanelGlassBlurKey]=x,x=>x.ToString("0")+"%",()=>{if(redraw!=null)redraw();});
            System.Windows.Automation.AutomationProperties.SetName(panelBlur,L("Размытие стекла","Glass blur"));
            Action refreshGlass=()=>cleanGlass.Visibility=blurPanel.Visibility=Equals(materials.SelectedItem,"Стекло")?Visibility.Visible:Visibility.Collapsed;
            materials.SelectionChanged+=(s,e)=>refreshGlass();refreshGlass();
            RoutedEventHandler changeGlass=(s,e)=>{
                draft.Extra.Flags[PanelCleanGlassFlag]=cleanGlass.IsChecked==true;
                if(redraw!=null)redraw();
            };
            cleanGlass.Checked+=changeGlass;cleanGlass.Unchecked+=changeGlass;
        }
        var paintPanel=new DockPanel{Margin=new Thickness(0,2,0,9)};
        var primaryColor=new TextBox{Name="WidgetBackgroundColorHex",Text=WidgetColor(draft,"background")??"",ToolTip=L("HEX или RGB. Выбор цвета включает сплошной фон.","HEX or RGB. Picking a color switches to a solid background.")};
        paintPanel.Children.Add(primaryColor);
        box.Children.Add(StudioTitle(L("Цвет фона","Background color"),13));
        box.Children.Add(paintPanel);
        var backgroundSwatch=AddStudioColorSwatch(paintPanel,primaryColor,"WidgetBackgroundColorSwatch");
        Action refreshBackgroundSwatch=()=>backgroundSwatch.Background=ColorBrush(WidgetColor(draft,"background")??"#222931");
        refreshBackgroundSwatch();
        bool syncingReadyStyle=false;
        primaryColor.TextChanged+=(s,e)=>{if(syncingReadyStyle)return; string value=primaryColor.Text.Trim();if(value.Length==0){draft.Look.Colors.Remove("background");refreshBackgroundSwatch();if(redraw!=null)redraw();return;}
            value=NormalizeColorInput(value);if(value==null)return;draft.Look.Colors["background"]=value;refreshBackgroundSwatch();draft.FollowsLibrarySurface=false;recolor();
            if(!Equals(materials.SelectedItem,"Сплошной цвет"))selectSurface("Сплошной цвет");else if(redraw!=null)redraw();
        };
        var opacityCaption=Label(L("Непрозрачность фона","Background opacity"),13,StudioMuted);box.Children.Add(opacityCaption);
        box.Children.Add(opacity);
        box.Children.Add(Label(L("Скругление","Corner radius"),13,StudioMuted));
        var radius=new Slider{Minimum=0,Maximum=kind==CanvasPanelId?PanelGlassRadiusLimit:32,Value=pos.MaterialRadius,TickFrequency=1,IsSnapToTickEnabled=true};box.Children.Add(radius);
        CheckBox fitMini=null;
        if(kind=="music"){
            var layoutPanel=new StackPanel{Tag="music-layout"};fitMini=AddMusicLayoutOptions(layoutPanel,draft,()=>redraw());if(!presetMode)AddMusicAppearanceCopy(layoutPanel,id,draft);AddMusicInactiveOptions(layoutPanel,draft);box.Children.Add(layoutPanel);
            var coverPanel=new StackPanel{Tag="music-cover"};AddMusicCoverOptions(coverPanel,draft,()=>redraw());box.Children.Add(coverPanel);
        }
        var sizing=new StackPanel{Tag="widget-size"};box.Children.Add(sizing);
        var inherit=Option(sizing,L("Масштаб по умолчанию","Use default scale"),pos.Scale<=0);
        var scale=new Slider {Minimum=.65,Maximum=1.65,Value=pos.Scale>0?pos.Scale:p.Scale,TickFrequency=.05,IsSnapToTickEnabled=true};sizing.Children.Add(scale);
        var locked=Option(sizing,L("Закрепить положение","Lock position"),pos.Locked);
        var pinAbove=Option(sizing,L("Поверх всех окон","Always on top"),pos.AlwaysOnTop);pinAbove.Name="WidgetAlwaysOnTop";
        var pinHint=GuideText(L("Обычные виджеты остаются под приложениями. Полноэкранная пауза действует и для закреплённых.",
            "Regular widgets stay behind apps. Full-screen pause also applies to pinned widgets."),11,StudioMuted);
        sizing.Children.Add(pinHint);if(presetMode)locked.Visibility=pinAbove.Visibility=pinHint.Visibility=Visibility.Collapsed;
        var elements=new StackPanel{Name="WidgetInspectorElements",Tag="widget-elements"};
        if(kind=="weather")AddWeatherGlyphOptions(elements,draft,()=>{if(redraw!=null)redraw();});
        var calendarOptions=kind=="calendar"?elements:new StackPanel();
        if(kind=="calendar")calendarOptions.Children.Add(StudioTitle(L("Календарная сетка","Calendar grid"),15));
        var grid=Option(calendarOptions,L("Сетка месяца","Month grid"),presetMode?pos.CopyCalendarGrid??p.MonthGrid:WidgetCalendarGrid(id,pos));var monday=Option(calendarOptions,L("Неделя с понедельника","Start week on Monday"),presetMode?pos.CopyCalendarMonday??p.Monday:WidgetCalendarMonday(id,pos));var weekends=Option(calendarOptions,L("Выделять выходные","Highlight weekends"),presetMode?pos.CopyCalendarWeekends??p.Weekends:WidgetCalendarWeekends(id,pos));
        if(kind=="calendar"){
            AddCalendarTodayMarkerOptions(elements,draft,()=>{if(redraw!=null)redraw();},()=>{
                var choose=preview.Tag as Action<string>;if(choose!=null)choose("calendar-today-marker");
            });
            if(!presetMode){AddCalendarHolidayOptions(elements,draft,()=>{if(redraw!=null)redraw();});AddCalendarAgendaOptions(elements,draft,()=>{if(redraw!=null)redraw();});}
        }
        if(!presetMode&&kind=="markets")AddMarketOptions(elements,draft,()=>redraw());
        if(kind=="pulse")AddPulseOptions(elements,draft,()=>redraw());
        if(!presetMode&&kind=="launcher")AddLauncherOptions(elements,draft,()=>redraw());
        if(!presetMode&&kind=="tasks")AddTodayTasksOptions(elements,draft,()=>redraw());
        if(!presetMode){if(kind=="battery")AddBatteryOptions(elements,draft,()=>redraw());AddSlot12Options(id,elements,draft,()=>redraw());if(kind=="network")AddNetworkHealthOptions(elements,draft,()=>redraw());}
        if(!presetMode&&kind==CanvasPanelId){
            outlineOnly=elements.Children.OfType<CheckBox>().FirstOrDefault(check=>check.Name=="DesktopPanelOutlineOnly");
            if(outlineOnly!=null&&cleanGlass!=null){
                cleanGlass.Checked+=(s,e)=>{if(outlineOnly.IsChecked==true)outlineOnly.IsChecked=false;};
                outlineOnly.Checked+=(s,e)=>{if(cleanGlass.IsChecked==true)cleanGlass.IsChecked=false;};
            }
        }
        if(!presetMode&&IsMedia(id))MediaOptions(elements,draft,()=>redraw());
        if(!presetMode&&IsBuilder(id))elements.Children.Add(StudioButton(L("Редактировать блоки","Edit layers"),delegate{w.Close();Builder(id);}));
        AddWidgetParts(elements,id,draft,()=>redraw());
        foreach(var option in elements.Children.OfType<CheckBox>().Where(x=>x.Tag is string))visibility[(string)option.Tag]=option;
        if(elements.Children.Count>0)box.Children.Add(elements);
        var typePanel=new StackPanel{Name="WidgetInspectorTypography",Tag="widget-typography"};
        FrameworkElement fontSection;Action refreshFromStyle;
        var chooseColor=AddWidgetLook(typePanel,id,draft,()=>redraw(),key=>{
            var inspector=preview.Tag as Action<string>;
            if(inspector!=null)inspector("color:"+key);else highlight(key);
        },out fontSection,out refreshFromStyle);box.Children.Add(typePanel);
        var options=new List<CheckBox>();
        var gapAtOpen=kind=="music"?MusicControlGap(pos):0;
        if(kind=="music"){
            var flags=new[]{pos.Art,pos.Title,pos.Artist,pos.Player,pos.Time,pos.Controls,pos.Volume,pos.TrackBar};
            string[] captions={L("Обложка","Album art"),L("Название трека","Track title"),L("Исполнитель","Artist"),L("Название плеера","Player name"),L("Время и длительность","Elapsed time and duration"),L("Управление треком","Playback controls"),L("Громкость плеера","Player volume"),L("Полоса трека и перемотка","Progress bar and seeking")};
            var effectPanel=new StackPanel{Tag="music-effects"};
            var lyricsPanel=new StackPanel{Tag="music-lyrics"};
            var wavePanel=new StackPanel{Tag="music-wave"};AddMusicVisualizerOptions(wavePanel,draft,()=>redraw());box.Children.Add(wavePanel);
            visibility["waves"]=wavePanel.Children.OfType<CheckBox>().First(x=>x.Name=="MusicWaveEnabled");
            StudioMusicOptions(effectPanel,draft,()=>redraw());AttachLyricsOptions(lyricsPanel,pos,draft,lyricEdit,()=>redraw(),presetMode);box.Children.Add(lyricsPanel);box.Children.Add(effectPanel);
            var detail=new StackPanel{Tag="music-controls"};
            AddTransportOptions(detail,draft,()=>redraw());
            AddLyricRange(detail,"MusicControlGap",L("Зазор между кнопками и шкалой","Gap between buttons and progress"),
                0,MaxMusicControlGap,1,MusicControlGap(draft),x=>draft.Look.MusicControlGap=x,x=>x.ToString("0"),()=>redraw());
            AddVolumeAlignmentOptions(detail,draft,()=>redraw());
            detail.Children.Add(StudioTitle(L("Элементы плеера","Player elements"),15));
            string[] keys={"album-art","title","artist","player-name","timestamps","player-controls","player-volume","timeline"};
            for(int i=0;i<flags.Length;i++){var option=Option(detail,captions[i],flags[i]);options.Add(option);visibility[keys[i]]=option;}
            box.Children.Add(detail);
        }
        redraw=delegate{
            draft.Material=(string)materials.SelectedItem??"Тема";draft.MaterialOpacity=opacity.Value;draft.MaterialRadius=radius.Value;draft.Theme=theme.SelectedIndex==0?null:(string)theme.SelectedItem;draft.Scale=inherit.IsChecked==true?0:scale.Value;draft.Locked=locked.IsChecked==true;draft.AlwaysOnTop=pinAbove.IsChecked==true;
            if(kind=="music"){draft.Art=options[0].IsChecked==true;draft.Title=options[1].IsChecked==true;draft.Artist=options[2].IsChecked==true;draft.Player=options[3].IsChecked==true;draft.Time=options[4].IsChecked==true;draft.Controls=options[5].IsChecked==true;draft.Volume=options[6].IsChecked==true;draft.TrackBar=options[7].IsChecked==true;}
            var example=DraftPreview(id,draft,grid.IsChecked==true,monday.IsChecked==true,weekends.IsChecked==true);
            preview.Content=HighlightDraftPreview(example,selectedPreviewColor=="background"?"border":selectedPreviewColor);
        };
        foreach(var check in options.Concat(new[]{inherit,locked,pinAbove,grid,monday,weekends})){check.Checked+=(s,e)=>redraw();check.Unchecked+=(s,e)=>redraw();}
        scale.ValueChanged+=(s,e)=>{if(inherit.IsChecked==true)inherit.IsChecked=false;else redraw();};theme.SelectionChanged+=(s,e)=>redraw();materials.SelectionChanged+=(s,e)=>redraw();opacity.ValueChanged+=(s,e)=>{opacityCaption.Text=L("Непрозрачность фона · ","Background opacity · ")+Math.Round(opacity.Value*100)+" %";redraw();};radius.ValueChanged+=(s,e)=>redraw();redraw();
        box.Children.Add(ReadyWidgetStyles(id,style=>{
            syncingReadyStyle=true;
            try{
                CopyReadyWidgetStyle(kind,style,draft);
                // Theme/material/slider events redraw, so keep the selected values separately.
                var readyTheme=draft.Theme;var readyMaterial=draft.Material;
                var readyOpacity=draft.MaterialOpacity;var readyRadius=draft.MaterialRadius;
                bool readyClean=CanvasFlag(draft,PanelCleanGlassFlag),readyOutline=CanvasFlag(draft,CanvasOutlineFlag);
                int readyBlur=PanelGlassBlurPercent(draft);
                theme.SelectedItem=readyTheme??"Общее";if(theme.SelectedIndex<0)theme.SelectedIndex=0;
                materials.SelectedItem=readyMaterial;opacity.Value=readyOpacity;radius.Value=readyRadius;
                primaryColor.Text=WidgetColor(draft,"background")??"";
                if(outlineOnly!=null)outlineOnly.IsChecked=readyOutline;
                if(cleanGlass!=null)cleanGlass.IsChecked=readyClean;
                if(panelBlur!=null)panelBlur.Value=readyBlur;
                refreshBackgroundSwatch();refreshFromStyle();recolor();
            }finally{syncingReadyStyle=false;}
            redraw();
        }));
        box.Children.Add(ActionButton(pos.Visible?L("Сохранить","Save"):L("На рабочий стол","Add to desktop"),delegate {
            if(kind=="music" && !options.Any(o=>o.IsChecked==true)){MessageBox.Show(this,L("Выберите хотя бы один элемент.","Select at least one player element."));return;}
            if(presetMode){
                redraw();
                if(kind=="calendar"){draft.CopyCalendarGrid=grid.IsChecked==true;draft.CopyCalendarMonday=monday.IsChecked==true;draft.CopyCalendarWeekends=weekends.IsChecked==true;}
                if(ApplyWidgetPresetEdit(preset,draft,personal)){
                    if(refreshPreset!=null)refreshPreset();
                    if(!personal)w.Close();else {var changed=w.Tag as Action;if(changed!=null)changed();}
                }
                return;
            }
            pos.Art=draft.Art;pos.Title=draft.Title;pos.Artist=draft.Artist;pos.Player=draft.Player;pos.Time=draft.Time;pos.Controls=draft.Controls;pos.Volume=draft.Volume;pos.TrackBar=draft.TrackBar;
            if(kind=="music"){
                pos.StudioMusicArt=draft.StudioMusicArt;pos.StudioMusicGlow=draft.StudioMusicGlow;pos.StudioMusicLight=draft.StudioMusicLight;pos.StudioLyrics=draft.StudioLyrics;pos.StudioAutoLyrics=draft.StudioAutoLyrics;
                if(p.StudioKaralyr!=lyricEdit.Karalyr||p.StudioLiriQo!=lyricEdit.LiriQo)lyricsRetry.Remove(CurrentOnlineLyricsKey());
                p.StudioLyricsFolder=lyricEdit.Folder??"";p.StudioKaralyr=lyricEdit.Karalyr;p.StudioLiriQo=lyricEdit.LiriQo;
                if(!String.IsNullOrEmpty(lyricEdit.Key)){
                    if(IsLocalLyricsFile(lyricEdit.Path))p.StudioLyricsFiles[lyricEdit.Key]=lyricEdit.Path;else p.StudioLyricsFiles.Remove(lyricEdit.Key);
                }
                InvalidateLyrics();
            }
            if(kind=="music"&&MusicControlGap(draft)==gapAtOpen)draft.Look.MusicControlGap=MusicControlGap(pos);
            if(kind=="markets")pos.Markets=(draft.Markets??new MarketOptions()).Copy();
            if(kind=="pulse")pos.Pulse=(draft.Pulse??new PulseOptions()).Copy();
            if(kind=="launcher")pos.Launcher=(draft.Launcher??new LauncherOptions()).Copy();
            if(kind=="battery"){pos.Battery=(draft.Battery??new BatteryOptions()).Copy();nextBatterySample=DateTime.MinValue;}if(kind=="network"){pos.NetworkHealth=(draft.NetworkHealth??new NetworkHealthOptions()).Copy();SyncNetworkHealthTimer();}
            if(kind=="tasks"){
                var activeTasks=(pos.Tasks??new TodayTasksOptions()).Copy();
                pos.Tasks=(draft.Tasks??new TodayTasksOptions()).Copy();pos.Tasks.Items=activeTasks.Items;
            }
            pos.Extra=(draft.Extra??new Slot12Options()).Copy();pos.Look=draft.Look.Copy();pos.Material=draft.Material;pos.FollowsLibrarySurface=draft.FollowsLibrarySurface;pos.MaterialOpacity=draft.MaterialOpacity;pos.MaterialRadius=draft.MaterialRadius;pos.MediaPath=draft.MediaPath;pos.Fit=draft.Fit;pos.Ratio=draft.Ratio;if(IsMedia(id) && MediaChanged!=null)MediaChanged(id);
            pos.Locked=locked.IsChecked==true;pos.AlwaysOnTop=draft.AlwaysOnTop;if(kind=="calendar"){SaveCalendarGridOptions(id,pos,grid.IsChecked==true,monday.IsChecked==true,weekends.IsChecked==true);}pos.Theme=theme.SelectedIndex==0?null:(string)theme.SelectedItem;pos.Scale=inherit.IsChecked==true?0:scale.Value;
            RefreshSlot12Widget(id);ApplyTheme();if(fitMini!=null&&fitMini.IsChecked==true){FitMusicMiniWindow(id,pos);fitMini.IsChecked=false;}if(IsMedia(id)&&MediaChanged!=null)MediaChanged(id);ShowTrack();if(!pos.Visible)Toggle(id);
            if(!IsDesignSelfTest)SyncDesktop();
            if(IsUtilityWidget(kind)){RefreshSystemWidgetDemand();RefreshCustomWidgetReadouts();}
            Save();var saved=w.Tag as Action;if(saved!=null)saved();
        }));StudioInspector(w,id,preview,highlight,chooseColor,fontSection,visibility,()=>{
            redraw();
            if(kind=="calendar"){
                draft.CopyCalendarGrid=grid.IsChecked==true;draft.CopyCalendarMonday=monday.IsChecked==true;draft.CopyCalendarWeekends=weekends.IsChecked==true;
            }
            return draft;
        },preset,personal,refreshPreset);
        if(!presetMode&&kind=="markets"){
            redrawMarketInspector=redraw;
            w.Closed+=(sender,args)=>{if(ReferenceEquals(redrawMarketInspector,redraw))redrawMarketInspector=null;};
            RequestMarketRefresh();
        }
    }
    void BuildPlayer(StackPanel stack){
        playerName=Metric(stack,11); BuildTimeline(stack);
        transport=new StackPanel {Orientation=Orientation.Horizontal};stack.Children.Add(transport);
        previous=ActionButton("◀◀",delegate {Command(0);});toggle=ActionButton("▶",delegate {Command(1);});
        next=ActionButton("▶▶",delegate {Command(3);});
        Glyph(previous,L("Предыдущий трек","Previous track"),"M2,2 L2,14 M14,2 L4,8 14,14 Z");Glyph(toggle,L("Воспроизвести","Play"),playShape);
        Glyph(next,L("Следующий трек","Next track"),"M14,2 L14,14 M2,2 L12,8 2,14 Z");
        toggle.Background=ColorBrush("#396C67");
        transport.HorizontalAlignment=HorizontalAlignment.Center;TransportIcons();foreach(var b in new[]{previous,toggle,next})transport.Children.Add(b);
        BuildSpotifyVolume(stack);
        BuildStudioLyrics(stack);progress.Tick+=delegate {PaintTime();};
    }
    async void Command(int action){
        var s=session;if(s==null)return;
        try{
            bool ok;
            if(action==0)ok=await s.TrySkipPreviousAsync();
            else if(action==3)ok=await s.TrySkipNextAsync();
            else if(playing)ok=await s.TryPauseAsync();
            else ok=await s.TryPlayAsync();
            if(!ok) UpdatePlayer();
        }catch(Exception){UpdatePlayer();}
    }
    void QueueMediaUpdate(GlobalSystemMediaTransportControlsSession source){
        Dispatcher.BeginInvoke(new Action(()=>{if(!readingTrack&&ReferenceEquals(source,session))UpdatePlayer();}));
    }
    void PlaybackChanged(GlobalSystemMediaTransportControlsSession s,PlaybackInfoChangedEventArgs e){
        if(System.Threading.Interlocked.Exchange(ref mediaPlaybackBindQueued,1)!=0)return;
        Dispatcher.BeginInvoke(new Action(()=>{
            System.Threading.Interlocked.Exchange(ref mediaPlaybackBindQueued,0);
            Bind();
        }));
    }
    void TimelineChanged(GlobalSystemMediaTransportControlsSession s,TimelinePropertiesChangedEventArgs e){QueueMediaUpdate(s);}
    static Visibility ShowIf(bool on){return on?Visibility.Visible:Visibility.Collapsed;}
    void UpdatePlayer(){
        if(fullscreenPaused||quitting)return;
        var pos=p.Layout["music"];
        title.Visibility=ShowIf(pos.Title);artist.Visibility=ShowIf(pos.Artist);playerName.Visibility=ShowIf(pos.Player);
        ApplyMusicTimelineMetrics(timeline,elapsed,track,endTime,pos.Time,pos.TrackBar);
        transport.Visibility=ShowIf(pos.Controls);volume.Visibility=ShowIf(pos.Volume);RefreshMiniPlayerState(transport);
        var sourceSession=session;
        UpdateVolumePolling(sourceSession!=null&&!WidgetsSuppressed&&(pos.Visible&&pos.Volume||ReplicaMusicUsesVolume()));
        if(sourceSession==null){
            previous.IsEnabled=toggle.IsEnabled=next.IsEnabled=track.IsEnabled=false;canSeek=playing=false;
            RefreshMusicVisualizer(pos,null);
            progress.Stop();duration=position=TimeSpan.Zero;sampled=default(DateTimeOffset);
            playerName.Text="";RefreshMusicInactivity();PaintTime();PaintVolume(null);RefreshMusicScenery();return;
        }
        try{
            var info=sourceSession.GetPlaybackInfo();
            playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var c=info.Controls;var t=sourceSession.GetTimelineProperties();
            string source=sourceSession.SourceAppUserModelId;
            string label=Path.GetFileNameWithoutExtension(source.Split('!')[0].Split('_')[0]);
            canSeek=c.IsPlaybackPositionEnabled;toggle.IsEnabled=playing?c.IsPauseEnabled:c.IsPlayEnabled;
            previous.IsEnabled=c.IsPreviousEnabled;next.IsEnabled=c.IsNextEnabled;
            label=String.IsNullOrEmpty(label)?source:label;if(playerName.Text!=label)playerName.Text=label;
            position=t.Position-t.StartTime;duration=t.EndTime-t.StartTime;sampled=t.LastUpdatedTime;speed=info.PlaybackRate??1;
            TransportIcons();
        }catch(Exception){ }
        RefreshMusicInactivity();PaintTime();
        var refresh=TimeSpan.FromMilliseconds(!pos.StudioLyrics&&!AnyReplicaLyrics(false)?1000:LyricStyle(pos)=="karaoke"||ReplicaFastLyrics()?90:160);
        if(progress.Interval!=refresh)progress.Interval=refresh;
        track.IsEnabled=canSeek;
        bool needsProgress=playing&&!WidgetsSuppressed&&(pos.Visible&&(pos.Time||pos.TrackBar||pos.StudioLyrics)||ReplicaMusicNeedsProgress());
        if(needsProgress&&!progress.IsEnabled)progress.Start();
        else if(!needsProgress&&progress.IsEnabled)progress.Stop();
        RefreshMusicVisualizer(pos,sourceSession.SourceAppUserModelId);ReadVolumeControl();RefreshMusicScenery();CheckAutoLyrics();QueueTrackCredits();
    }
    void PaintTime(){
        double seconds=CurrentMediaSeconds();
        if(!readingTrack)RenderStudioLyrics(seconds);
        PaintReplicaMusic(seconds);
        if(duration.TotalSeconds<=0){
            if(elapsed.Text!=""||endTime.Text!=""){elapsed.Text="";endTime.Text="";}
            if(!track.Scrubbing&&track.Value!=0)track.Value=0;
            return;
        }
        var cursor=TimeSpan.FromSeconds(Math.Max(0,Math.Min(duration.TotalSeconds,seconds)));
        string format=duration.TotalHours>=1?@"h\:mm\:ss":@"m\:ss";
        string current=cursor.ToString(format),total=duration.ToString(format);
        if(elapsed.Text!=current)elapsed.Text=current;if(endTime.Text!=total)endTime.Text=total;
        if(!track.Scrubbing)track.Value=cursor.TotalSeconds/duration.TotalSeconds;
    }
}


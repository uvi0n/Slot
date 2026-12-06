using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    static IEnumerable<DependencyObject> StudioTestChildren(DependencyObject root){
        yield return root;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var node in StudioTestChildren(child))yield return node;
    }
    static void CheckDesktopMapScaledVisual(){
        Func<FrameworkElement,int,int,Rect> findMarker=(element,width,height)=>{
            var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            target.Render(element);
            var pixels=new byte[width*height*4];target.CopyPixels(pixels,width*4,0);
            int left=width,top=height,right=-1,bottom=-1;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                int i=(y*width+x)*4;
                if(pixels[i+2]<220||pixels[i+1]>20||pixels[i]>20||pixels[i+3]<240)continue;
                left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x);bottom=Math.Max(bottom,y);
            }
            return right<left?Rect.Empty:new Rect(left,top,right-left+1,bottom-top+1);
        };
        foreach(double scale in new[]{.8,1.3}){
            var face=new Canvas{Width=100,Height=60};
            var marker=new Border{Width=21,Height=12,Background=Brushes.Red};
            Canvas.SetLeft(marker,61);Canvas.SetTop(marker,25);face.Children.Add(marker);
            var clock=new Border{Child=face,LayoutTransform=new ScaleTransform(scale,scale)};
            var desktop=new Grid();desktop.Children.Add(clock);
            int width=(int)Math.Round(100*scale),height=(int)Math.Round(60*scale);var fixture=new Size(width,height);
            desktop.Measure(fixture);desktop.Arrange(new Rect(new Point(),fixture));desktop.UpdateLayout();
            var viewbox=DesktopMapSourceViewbox(clock,fixture);
            var preview=new Border{Background=new VisualBrush(clock){AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=viewbox,Stretch=Stretch.Fill}};
            preview.Measure(fixture);preview.Arrange(new Rect(new Point(),fixture));preview.UpdateLayout();
            var expected=findMarker(desktop,width,height);var shown=findMarker(preview,width,height);
            CheckStudio(!expected.IsEmpty&&!shown.IsEmpty&&Math.Abs(expected.X-shown.X)<=1&&Math.Abs(expected.Y-shown.Y)<=1&&
                Math.Abs(expected.Width-shown.Width)<=1&&Math.Abs(expected.Height-shown.Height)<=1,
                "Desktop map matches scaled widget pixels at "+scale+": desktop="+expected+" map="+shown);
        }
    }
    static void CheckStudio(bool condition,string label){if(!condition)throw new InvalidOperationException(label);}
    static void StudioTestClick(DependencyObject root,string label){
        var b=StudioTestChildren(root).OfType<Button>().FirstOrDefault(candidate=>Equals(candidate.Content,label));
        CheckStudio(b!=null,"Missing button "+label);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void StudioTestOutside(Grid shade){
        shade.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
            RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent,Source=shade
        });
    }
    static TextBlock CheckSidebarVersion(Desk d,string caption){
        var label=StudioTestChildren(d.home).OfType<TextBlock>().Single(x=>x.Name=="SidebarVersionLabel");
        var line=(Border)label.Parent;var footer=(StackPanel)line.Parent;var rail=(DockPanel)footer.Parent;
        var update=(Button)footer.Children[0];
        CheckStudio(label.Text==caption+InstalledVersion&&label.Visibility==Visibility.Visible&&DockPanel.GetDock(footer)==Dock.Bottom&&
            d.studioNav.Parent==rail&&!StudioTestChildren(d.studioContent).Contains(label)&&update.Name=="SidebarUpdateButton",
            "The update control lives above the installed version, outside the page content");
        var old=d.availableSlotVersion;var requested=d.sidebarRequestedUpdate;var state=d.updatePanelState;var staged=d.pendingSlotUpdate;
        try{
            CheckStudio(update.Visibility==Visibility.Collapsed,"No sidebar button when no newer version is known");
            d.availableSlotVersion=new Version(1,99,3,0);
            d.ChangeUpdatePanel(UpdatePanelState.Available);
            CheckStudio(update.Visibility==Visibility.Visible&&System.Windows.Automation.AutomationProperties.GetName(update)==
                L("Обновить 1.99.3","Update 1.99.3"),"Known newer version shows an update action in the sidebar");
            d.pendingSlotUpdate=new PendingSlotUpdate{Version=d.availableSlotVersion,Manual=true};
            CheckStudio(!d.SidebarUpdateWillInstall,"A staged file does not create an explicit sidebar restart request");
            d.sidebarRequestedUpdate=d.availableSlotVersion;
            CheckStudio(d.SidebarUpdateWillInstall,"A click authorizes installing only the matching staged version");
            d.pendingSlotUpdate.Version=new Version(1,99,4,0);
            CheckStudio(!d.SidebarUpdateWillInstall,"A different cached version cannot use the sidebar install intent");
            d.pendingSlotUpdate.Version=d.availableSlotVersion;
            d.ChangeUpdatePanel(UpdatePanelState.Ready);
            CheckStudio(System.Windows.Automation.AutomationProperties.GetName(update)==L("Готово к установке","Ready to install"),
                "A requested sidebar update explains it is ready without starting an installer in a test profile");
            d.sidebarRequestedUpdate=null;d.availableSlotVersion=null;
            d.ChangeUpdatePanel(UpdatePanelState.Current);
            CheckStudio(update.Visibility==Visibility.Collapsed,"Sidebar button disappears on the latest release");
        }finally{d.availableSlotVersion=old;d.sidebarRequestedUpdate=requested;d.pendingSlotUpdate=staged;d.ChangeUpdatePanel(state);}
        return label;
    }
    static void RunEnglishSelfTest(string path){
        var log=new List<string>();
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desk(true);
            Action measure=()=>{d.stage.Measure(new Size(1100,740));d.stage.Arrange(new Rect(0,0,1100,740));d.stage.UpdateLayout();};
            Action<string> capture=name=>{
                measure();var image=new RenderTargetBitmap(1100,740,96,96,PixelFormats.Pbgra32);image.Render(d.stage);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                using(var stream=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),name+".png")))encoder.Save(stream);
            };
            CheckStudio(englishUi&&d.section.Text=="Library"&&d.DisplayName("weather")=="Weather"&&UiCulture.Name=="en-US","English shell and widget names");
            d.CheckWidgetPositionMenu();log.Add("PASS English widget menu locks and unlocks without moving the widget");
            measure();
            var footerVersion=CheckSidebarVersion(d,"Version ");
            var footerY=footerVersion.TranslatePoint(new Point(),d.stage).Y;
            CheckStudio(footerY>680&&footerY<740,"Version is physically near the bottom of the window");
            d.stage.Measure(new Size(780,450));d.stage.Arrange(new Rect(0,0,780,450));d.stage.UpdateLayout();
            CheckStudio(footerVersion.TranslatePoint(new Point(),d.stage).Y>395&&footerVersion.TranslatePoint(new Point(),d.stage).Y<450,"Version stays pinned when window shrinks");
            measure();
            d.search.Text="Clock";CheckStudio(d.covers["clock"].Visibility==Visibility.Visible&&d.covers["music"].Visibility==Visibility.Collapsed,"English search");
            d.search.Text="цпу gpu";CheckStudio(d.covers["pulse"].Visibility==Visibility.Visible&&d.covers["weather"].Visibility==Visibility.Collapsed,"English gallery supports mixed language and reordered aliases");
            d.search.Clear();capture("en-library");
            var userNote=d.CreateExtra(true,"Личная заметка");CheckStudio(d.DisplayName(userNote)=="Личная заметка","User note names are not translated");
            var clock=d.p.Layout["clock"];clock.Material="Тема";d.EditWidget("clock");var drawer=d.stage.Children[1];
            StudioTestClick(drawer,"Solid color");StudioTestClick(drawer,"Save");
            StudioTestClick(drawer,"Font and colors");
            CheckStudio(clock.Material=="Сплошной цвет"&&StudioTestChildren(drawer).OfType<TextBox>().Any(field=>field.Name=="WidgetColorHex"),"Localized controls preserve canonical data");
            var colorSwatch=StudioTestChildren(drawer).OfType<Button>().Single(x=>x.Name=="WidgetColorSwatch");
            var colorPopup=StudioTestChildren(drawer).OfType<Popup>().Single(x=>x.Name=="WidgetColorSwatchPopup");
            CheckStudio(ReferenceEquals(colorPopup.PlacementTarget,colorSwatch)&&!colorPopup.IsOpen&&!colorPopup.StaysOpen&&
                !StudioTestChildren(drawer).OfType<Expander>().Any(x=>Equals(x.Header,"Palette and eyedropper")),
                "Widget color palette is anchored to its swatch, not duplicated below");
            colorSwatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(StudioTestChildren(colorPopup).OfType<StackPanel>().Any(x=>x.Name=="WidgetColorSwatchPalette"&&x.Children.Count>0),
                "Clicking the swatch builds the actual color tools");
            colorPopup.IsOpen=false;
            capture("en-inspector");
            StudioTestClick(drawer,"Ready styles");
            CheckStudio(StudioTestChildren(drawer).OfType<Button>().Any(item=>item.Name=="WidgetReadyStyleGlass"),"English ready styles inspector tab");
            capture("en-ready-styles");StudioTestClick(drawer,"← Back");
            d.EditWidget("music");drawer=d.stage.Children[1];
            var musicSections=StudioTestChildren(drawer).OfType<WrapPanel>().Single(x=>x.Name=="WidgetInspectorMusicSections");
            var toggleSections=StudioTestChildren(drawer).OfType<Button>().Single(x=>x.Name=="WidgetInspectorMusicToggle");
            CheckStudio(musicSections.Visibility==Visibility.Collapsed,"Player settings start collapsed");
            toggleSections.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(musicSections.Visibility==Visibility.Visible&&musicSections.Children.Count==6,"All six player sections remain reachable");
            StudioTestClick(drawer,"Lyrics");
            CheckStudio(StudioTestChildren(drawer).OfType<Expander>().Any(e=>Equals(e.Header,"Lyrics")),"English music and lyrics");
            StudioTestClick(drawer,"← Back");
            d.ShowStudioPlacements();CheckStudio(StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Apply layout")),"English layouts");d.CheckDesktopArrangementEnglish();
            d.Builder(null);StudioTestClick(d.studioContent,"Time & Weather");
            CheckStudio(StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"＋ Time")),"English builder");
            d.ShowStudioLibrary();d.ShowWelcome(false);capture("en-welcome");
            StudioTestClick(d.stage.Children[1],"Got it");
            var sketch=d.tiles["sketchnote"].Content as Border;
            CheckStudio(StudioTestChildren(sketch).OfType<Button>().Any(b=>Equals(b.Content,"Pen")),"English note tools");
            d.Settings();var settings=d.stage.Children[1];capture("en-settings");
            CheckStudio(ReferenceEquals(footerVersion,CheckSidebarVersion(d,"Version ")),"Sidebar version survives navigation, including Settings");
            var language=StudioTestChildren(settings).OfType<ComboBox>().Single(b=>b.Name=="UiLanguageSelector");
            CheckStudio(language.SelectedIndex==1,"English language selected");
            language.SelectedIndex=0;StudioTestClick(settings,"Save");
            var roundTrip=json.Deserialize<Profile>(json.Serialize(d.p));
            CheckStudio(roundTrip.UiLanguage=="ru"&&d.p.Titles[userNote]=="Личная заметка"&&d.p.Layout["clock"].Material=="Сплошной цвет","Language change persists without changing content");
            CheckStudio(StudioTestChildren(settings).OfType<Button>().Any(b=>Equals(b.Content,"Restart Slot")&&b.Visibility==Visibility.Visible),"Explicit restart action available after saving");
            d.CheckCanvasTextFreePlacement();
            log.Add("PASS canvas text reaches every edge, preserves legacy positions and saves independent placements");
            var pulseGuide=new StackPanel();d.AddPulseOptions(pulseGuide,new Placement(),()=>{});
            d.CheckCompanionSetupGuide(pulseGuide,"PulseSetupGuide","Log Sensors");
            var batteryGuide=new StackPanel();var guideDraft=new Placement();
            d.AddBatteryOptions(batteryGuide,guideDraft,()=>{});
            d.CheckCompanionSetupGuide(batteryGuide,"BatterySetupGuide","BatteryHub-Setup");
            CheckStudio(!guideDraft.Battery.UseCompanion,"English guide does not change companion opt-in");
            log.Add("PASS English setup guide buttons and details");
            log.Add("PASS English library, search, widget inspector, lyrics, layouts, builder, note tools, welcome, and language persistence.");
        }catch(Exception e){log.Add(e.ToString());Environment.ExitCode=1;}
        File.WriteAllLines(path,log);
    }
    static void RunDesignSelfTest(string path){
        var log=new List<string>();
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desk(true);
            Action<string> capture=name=>{
                var image=new RenderTargetBitmap(1100,740,96,96,PixelFormats.Pbgra32);
                image.Render(d.stage);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                using(var stream=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),name+".png")))encoder.Save(stream);
            };
            Action measure=()=>{d.stage.Measure(new Size(1100,740));d.stage.Arrange(new Rect(0,0,1100,740));d.stage.UpdateLayout();};
            measure();
            CheckStudio(d.Title=="Slot"&&System.Diagnostics.FileVersionInfo.GetVersionInfo(OwnPath).ProductName=="Slot","Slot product name in the UI and executable metadata");
            d.CheckSlotOverview(measure,capture);log.Add("PASS approved Slot overview dark/light and routes");
            CheckBakedWallpaperPanel();log.Add("PASS baked glass panel compositor leaves surrounding wallpaper untouched");
            d.EditWidget(CanvasPanelId);measure();
            var glassSettings=StudioTestChildren(d.stage.Children[1]).OfType<Button>().ToList();
            CheckStudio(glassSettings.Any(x=>x.Name=="BakeDesktopGlassPanel"&&x.Visibility==Visibility.Visible),
                "Desktop panel appearance has a direct action for glass behind the icons");
            CheckStudio(glassSettings.Any(x=>x.Name=="RestoreDesktopGlassPanel"&&x.Visibility==Visibility.Collapsed),
                "Restoration is not offered before this panel is active");
            d.editor.Close();
            d.bakedPanelState=new WallpaperPanelLease.Record{Widget=CanvasPanelId};
            d.ShowStudioPlacements();measure();
            var mapReturn=StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapRemoveFromWallpaper");
            CheckStudio(Equals(mapReturn.Content,"Убрать из обоев")&&mapReturn.IsEnabled&&
                StudioTestChildren(d.studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopMapWallpaperPanelStatus").Visibility==Visibility.Visible,
                "Embedded panel can be restored directly from the desktop map without selecting a widget");
            d.EditWidget(CanvasPanelId);measure();
            var returnInEditor=StudioTestChildren(d.stage.Children[1]).OfType<Button>().Single(x=>x.Name=="RestoreDesktopGlassPanel");
            CheckStudio(Equals(returnInEditor.Content,"Убрать из обоев")&&returnInEditor.Visibility==Visibility.Visible&&returnInEditor.IsEnabled,
                "Embedded panel has an explicit restore action in its own settings");
            d.bakedPanelState=null;d.refreshPlacementPage();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<StackPanel>().Single(x=>x.Name=="DesktopMapWallpaperPanelStatus").Visibility==Visibility.Collapsed,
                "Normal desktop does not show the restore banner");
            d.ShowStudioLibrary();d.EditWidget(CanvasPanelId);measure();
            d.editor.Close();measure();
            CheckStudio(Sample("Mark").PixelWidth==128,"Updated embedded Slot mark");
            CheckStudio(d.tiles["music"].Width==344&&d.tiles["clock"].Width==218&&d.tiles["textnote"].Height==215,"Per-widget starting sizes");
            d.p.Layout["note-fixture"]=new Placement{Width=401,Height=291};
            d.p.Titles["note-fixture"]="User size fixture";d.CreateTile("note-fixture",d.p.Layout["note-fixture"]);
            CheckStudio(d.tiles["note-fixture"].Width==401&&d.tiles["note-fixture"].Height==291,"Saved size untouched");
            CheckStudio(d.RememberAccent("#eeff11")&&d.RememberAccent("#334455")&&d.RememberAccent("#EEFF11")&&!d.RememberAccent("bad"),"Recent validation and duplicate guard");
            CheckStudio(d.p.RecentAccents.SequenceEqual(new[]{"#EEFF11","#334455"}),"Recent order");
            CheckStudio(d.studioSection=="Библиотека"&&d.cards.Children.Count+d.desktopAddedCards.Children.Count==ids.Length+d.slot12Cards.Count&&d.covers.ContainsKey("network"),"Initial gallery");
            CheckStudio((string)((Border)d.cards.Children[d.cards.Children.Count-1]).Tag=="textnote","Plain note is last");
            int mediaIndex=d.cards.Children.IndexOf(d.covers["media"]);
            CheckStudio(mediaIndex==d.cards.Children.Count-2,"Media is placed below the other templates but above the plain note");
            var grouped=d.cards.Parent as StackPanel;
            CheckStudio(grouped!=null&&grouped.Children.IndexOf(d.desktopAddedCards)<grouped.Children.IndexOf(d.cards),
                "Added widgets are a separate section before available templates");
            var previouslyActive=d.p.Layout["weather"].Visible;
            try{
                d.p.Layout["weather"].Visible=true;d.Filter();
                CheckStudio(ReferenceEquals(d.covers["weather"].Parent,d.desktopAddedCards)&&d.libraryAddedHeader.Visibility==Visibility.Visible,
                    "An added card moves to the top group immediately");
                d.p.Layout["weather"].Visible=false;d.Filter();
                CheckStudio(ReferenceEquals(d.covers["weather"].Parent,d.cards),"Removing a widget returns its card to the available group");
            }finally{d.p.Layout["weather"].Visible=previouslyActive;d.Filter();}
            var retiredCards=new[]{"s12-album-day","s12-snippets","s12-habits","s12-ambient"};
            CheckStudio(retiredCards.All(key=>d.covers[key].Visibility==Visibility.Collapsed&&d.tiles.ContainsKey(key)&&!d.CanAddWidgetCopy(key)),
                "Retired templates are absent in the main gallery and cannot be duplicated, but still render");
            var existingHabit=d.p.Layout["s12-habits"];var hadHabit=existingHabit.Visible;existingHabit.Visible=true;
            d.SetLibraryFilter(DesktopFilter);
            CheckStudio(d.covers["s12-habits"].Visibility==Visibility.Visible&&Object.ReferenceEquals(existingHabit,d.p.Layout["s12-habits"]),
                "A previously placed retired widget remains manageable without changing its saved data");
            existingHabit.Visible=hadHabit;d.SetLibraryFilter("Все");
            CheckStudio(LayoutWallpaper(false) is SolidColorBrush,"Neutral background without wallpaper");
            CheckStudio(StudioTestChildren(d.covers["media"]).OfType<TextBlock>().Any(x=>x.Text=="Нет медиа"),"Media empty state");
            var preset=Path.Combine(fakeNotes,"welcome-profile.json");
            CheckStudio(ReadProfile(preset).StudioWelcomePending,"Clean install opens onboarding");
            Directory.CreateDirectory(fakeNotes);CheckFirstRunDefaults(preset);
            CheckUpdateTransfer().GetAwaiter().GetResult();CheckLyricsTrafficCaps();d.CheckFullscreenSettings();d.CheckDesktopWidgetZOrder();d.CheckLiveDesktopDrag();d.CheckWidgetPositionMenu();
            log.Add("PASS Russian widget menu locks and unlocks, preserves position and click-through");CheckProfileRecovery(Path.Combine(fakeNotes,"recovery-profile.json"));d.CheckLibrarySurfaceDefaults();d.CheckCalendarTodayMarker();d.CheckDuplicateWidgets();d.CheckSlotChangeHistory();d.CheckCalendarAgenda();d.CheckNetworkHealthWidget();d.CheckSlot12Registry();d.CheckSlot12Daily();d.CheckSlot12Media();d.CheckSlot12System();d.CheckSlot12LiveData();d.CheckSlot12WallpaperCatalog();d.CheckSlot12LiveWallpaper();
            Directory.CreateDirectory(fakeNotes);File.WriteAllText(preset+".bak","{}");
            CheckStudio(!ReadProfile(preset).StudioWelcomePending,"Upgrade or recovered profile skips onboarding");
            File.WriteAllText(preset,json.Serialize(new Profile{StudioWelcomePending=true}));
            CheckStudio(ReadProfile(preset).StudioWelcomePending,"Pending onboarding survives background startup");
            var beforeGuide=d.p.Layout.ToDictionary(pair=>pair.Key,pair=>pair.Value.Visible);
            d.p.StudioWelcomePending=true;d.MaybeShowWelcome();measure();
            CheckStudio(d.stage.Children.Count==2&&((Grid)d.stage.Children[1]).Name=="WelcomeOverlay"&&!d.home.IsEnabled,"Welcome opens once as a modal");
            capture("13-welcome");
            StudioTestClick(d.stage.Children[1],"В библиотеку");d.MaybeShowWelcome();
            CheckStudio(d.stage.Children.Count==1&&!d.p.StudioWelcomePending&&beforeGuide.All(pair=>d.p.Layout[pair.Key].Visible==pair.Value),"Skip leaves desktop unchanged; welcome stays dismissed");
            d.p.StudioWelcomePending=true;d.p.Layout["clock"].Visible=false;d.p.Layout["textnote"].Visible=false;
            d.MaybeShowWelcome();StudioTestClick(d.stage.Children[1],"Добавить часы и заметку");
            CheckStudio(d.p.Layout["clock"].Visible&&d.p.Layout["textnote"].Visible&&d.stage.Children.Count==1&&!d.p.StudioWelcomePending,"Starter adds only clock and note");
            foreach(var pair in beforeGuide){d.p.Layout[pair.Key].Visible=pair.Value;d.Sync(pair.Key);}
            var quick=StudioTestChildren(d.stage).OfType<Button>().Single(b=>b.Name=="StudioQuickStart");
            quick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!StudioTestChildren(d.stage.Children[1]).OfType<Button>().Any(b=>Equals(b.Content,"Добавить часы и заметку")),"Guide reopens without starter action");
            StudioTestClick(d.stage.Children[1],"Понятно");CheckStudio(d.home.IsEnabled,"Closing guide restores library");
            var noteCard=d.covers["textnote"];var notePos=d.p.Layout["textnote"];var originalMaterial=notePos.Material;
            notePos.Material="Прозрачный";
            var direct=StudioTestChildren(noteCard).OfType<Button>().Single(b=>b.Name=="WidgetDesktopToggle");
            var badge=(Border)StudioTestChildren(noteCard).OfType<TextBlock>().Single(b=>b.Name=="WidgetDesktopStatus").Parent;
            CheckStudio(!notePos.Visible&&badge.Visibility==Visibility.Collapsed&&Equals(direct.Content,"＋ Добавить"),"Unadded card action and badge");
            direct.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(notePos.Visible&&badge.Visibility==Visibility.Visible&&Equals(direct.Content,"− Убрать")&&d.stage.Children.Count==1,"Library adds a widget without opening settings");
            direct.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!notePos.Visible&&notePos.Material=="Прозрачный"&&badge.Visibility==Visibility.Collapsed&&Equals(direct.Content,"＋ Добавить"),"Library hides a widget without resetting appearance");
            notePos.Material=originalMaterial;
            var configure=StudioTestChildren(noteCard).OfType<Button>().Single(b=>b.Name=="WidgetCardSettings");
            configure.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CheckStudio(d.stage.Children.Count==2,"Separate card settings opens the inspector");
            measure();
            var fullEditor=(Grid)d.stage.Children[1];
            CheckStudio(d.home.Visibility==Visibility.Collapsed&&fullEditor.ActualWidth==d.stage.ActualWidth&&fullEditor.ActualHeight==d.stage.ActualHeight,
                "Customize replaces the entire window at its current size");
            StudioTestOutside(fullEditor);CheckStudio(d.stage.Children.Count==2,"Blank area cannot dismiss the full editor");
            StudioTestClick(fullEditor,"← Назад");
            CheckStudio(d.stage.Children.Count==1&&d.home.Visibility==Visibility.Visible&&d.editor==null&&!notePos.Visible,
                "Back restores the previous screen without adding a widget");
            var clockContext=((Border)d.tiles["clock"].Content).ContextMenu;
            var desktopCustomize=clockContext.Items.OfType<MenuItem>().Single(x=>x.Name=="DesktopWidgetSettings");
            desktopCustomize.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            CheckStudio(d.stage.Children.Count==2&&d.home.Visibility==Visibility.Collapsed,"Desktop context menu opens the same full-window editor");
            StudioTestClick(d.stage.Children[1],"← Назад");
            log.Add("PASS first-run onboarding, upgrade gating, skip, starter and library add/remove/reopen");
            var addedFilter=d.libraryFilters[DesktopFilter];
            addedFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.filter==DesktopFilter&&d.covers["clock"].Visibility==Visibility.Visible&&noteCard.Visibility==Visibility.Collapsed,"Added-only filter");
            var clockButton=d.desktopCardActions["clock"];
            clockButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!d.p.Layout["clock"].Visible&&d.covers["clock"].Visibility==Visibility.Collapsed&&d.libraryUndo.Visibility==Visibility.Visible,"Hide with undo in filtered library");
            measure();capture("14-library-undo");
            d.libraryUndo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.p.Layout["clock"].Visible&&d.covers["clock"].Visibility==Visibility.Visible&&d.libraryNotice.Visibility==Visibility.Collapsed,"Undo restores original widget and inclusion in filter");
            d.search.Text="  xyzzy no matches  ";
            CheckStudio(d.libraryEmpty.Visibility==Visibility.Visible&&Equals(d.libraryEmptyAction.Content,"Сбросить поиск"),"Empty search state");
            d.libraryEmptyAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.search.Text==""&&d.filter==DesktopFilter&&d.libraryEmpty.Visibility==Visibility.Collapsed,"Clear search without losing filter");
            d.libraryFilters["Все"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            d.SetStudioFocus(true);CheckStudio(d.libraryNotice.Visibility==Visibility.Visible&&d.libraryLeaveFocus.Visibility==Visibility.Visible,"Focus explained while browsing");
            d.libraryLeaveFocus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CheckStudio(!d.studioFocus&&d.libraryNotice.Visibility==Visibility.Collapsed,"Exit focus from library");
            var activeLook=d.p.Layout["music"];d.hasAmbientColor=true;d.musicCombined=Brushes.Red;d.RefreshMusicScenery();
            CheckStudio(!d.hasAmbientColor&&d.musicCombined==null&&ReferenceEquals(d.musicLight.Background,d.musicBase),"Hidden player releases its glow and keeps only base");
            d.PaintVolume(57);var speaker=(System.Windows.Shapes.Path)d.volumeToggle.Content;
            var unchanged=speaker.Data;var tooltip=d.volumeSlider.ToolTip;
            for(int i=0;i<20;i++)d.PaintVolume(57);
            CheckStudio(ReferenceEquals(speaker,d.volumeToggle.Content)&&ReferenceEquals(unchanged,speaker.Data)&&ReferenceEquals(tooltip,d.volumeSlider.ToolTip),"20 stable volume polls keep the same icon, geometry and tooltip");
            d.PaintVolume(0);CheckStudio(d.volumeToggle.IsEnabled&&!ReferenceEquals(unchanged,speaker.Data),"Mute redraws its state using the same icon");
            d.PaintVolume(null);CheckStudio(!d.volumeToggle.IsEnabled&&!d.volumeSlider.IsEnabled,"No native audio session disables controls");
            d.PaintVolume(42);CheckStudio(d.volumeSlider.Value==42&&ReferenceEquals(speaker,d.volumeToggle.Content)&&ReferenceEquals(unchanged,speaker.Data),"External volume updates keep the icon");
            log.Add("PASS added-only, undo, empty search, focus affordance and idle glow release");
            capture("01-library");d.search.Text="Часы";CheckStudio(d.covers["clock"].Visibility==Visibility.Visible&&d.covers["music"].Visibility==Visibility.Collapsed,"Gallery search");d.search.Clear();
            d.search.Text="paint  рисовалка";CheckStudio(d.covers["s12-drawing"].Visibility==Visibility.Visible&&d.covers["weather"].Visibility==Visibility.Collapsed,"Russian gallery matches natural aliases with repeated whitespace");
            var clearLibrarySearch=StudioTestChildren(d.galleryContent).OfType<Button>().Single(x=>x.Name=="LibrarySearchClear");
            clearLibrarySearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.search.Text==""&&clearLibrarySearch.Visibility==Visibility.Collapsed&&d.filter=="Все","Inline clear leaves library filters intact");
            CheckStudio(ClockType(436,210,1,true)>ClockType(218,105,1,true),"Clock digits grow with window");d.CheckClockFontFits();
            foreach(string tileId in ids.Where(id=>id!="clock").Concat(new[]{"custom-fixture"})){
                var baseline=StudioStartingSize(tileId);var draftTile=new Placement();
                CheckStudio(Math.Abs(ResponsiveTileZoom(tileId,draftTile,baseline.Width,baseline.Height,false)-1)<.01&&
                    ResponsiveTileZoom(tileId,draftTile,baseline.Width*1.6,baseline.Height*1.6,false)>1.5&&
                    ResponsiveTileZoom(tileId,draftTile,baseline.Width*.75,baseline.Height*.75,false)<.85,"Responsive inner content scale for "+tileId);
            }
            var weatherWindow=d.tiles["weather"];var weatherFrame=(Border)weatherWindow.Content;
            var weatherContent=(StackPanel)weatherFrame.Child;var weatherPlacement=d.p.Layout["weather"];
            double oldWidth=weatherWindow.Width,oldHeight=weatherWindow.Height;
            weatherWindow.Width=455;weatherWindow.Height=195;
            d.SizeTileContent("weather",weatherWindow,weatherFrame,weatherContent,weatherPlacement);
            CheckStudio(ContentZoom(weatherContent)>1.5&&d.weather.IsDescendantOf(weatherContent)&&d.weatherCity.IsDescendantOf(weatherContent),"Weather text and temperature inherit live resize scale");
            weatherWindow.Width=oldWidth;weatherWindow.Height=oldHeight;
            d.SizeTileContent("weather",weatherWindow,weatherFrame,weatherContent,weatherPlacement);
            var untouched=d.p.Layout["clock"];var draftLook=untouched.Draft();draftLook.Look.Parts["weekday"]=false;
            CheckStudio(WidgetPart(untouched,"weekday"),"Appearance edits do not mutate saved record");
            d.EditWidget("clock");measure();var appearance=d.stage.Children[1];
            d.CheckStudioSelect();
            var stagePanes=StudioTestChildren(appearance).OfType<Grid>().Single(x=>x.Name=="WidgetInspectorPanes");
            var editorLeft=StudioTestChildren(appearance).OfType<Border>().Single(x=>x.Name=="WidgetInspectorNavigation");
            var editorRight=StudioTestChildren(appearance).OfType<Border>().Single(x=>x.Name=="WidgetInspectorProperties");
            var previewRoot=(ContentControl)((Viewbox)StudioTestChildren(appearance).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview").Child).Child;
            var draftView=(FrameworkElement)previewRoot.Content;
            var chosenDigits=DraftPreviewNodes(draftView).Single(x=>DraftRole(x).StartsWith("time "));
            CheckStudio(((TextBlock)chosenDigits).Text==ClockPreviewSampleTime&&((TextBlock)chosenDigits).TextTrimming==TextTrimming.None,
                "Clock editor displays a stable complete sample independent of the live clock");
            var clockPreviewDraft=d.p.Layout["clock"].Draft();clockPreviewDraft.Width=670;clockPreviewDraft.Height=280;
            var largeClockPreview=(Border)d.DraftPreview("clock",clockPreviewDraft,true,true,true);
            largeClockPreview.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            largeClockPreview.Arrange(new Rect(largeClockPreview.DesiredSize));largeClockPreview.UpdateLayout();
            var largeClockDigits=(TextBlock)DraftPreviewNodes(largeClockPreview).Single(x=>DraftRole(x).StartsWith("time "));
            var fontMetrics=new FormattedText(ClockPreviewSampleTime,UiCulture,FlowDirection.LeftToRight,
                new Typeface(largeClockDigits.FontFamily,largeClockDigits.FontStyle,largeClockDigits.FontWeight,largeClockDigits.FontStretch),
                largeClockDigits.FontSize,Brushes.Black,1);
            CheckStudio(largeClockPreview.DesiredSize.Width>600&&largeClockDigits.ActualWidth+.5>=fontMetrics.Width,
                "A custom wide clock preview keeps all digits without squeezing them into a fixed-width sample");
            var digitPoint=chosenDigits.TranslatePoint(new Point(5,chosenDigits.ActualHeight*.5),previewRoot);
            string picked=DraftPickRoleAt(draftView,digitPoint,previewRoot);
            CheckStudio(picked=="time"&&Grid.GetColumn(editorLeft)==0&&Grid.GetColumn(editorRight)==2&&stagePanes.ActualHeight>500,
                "The full widget workspace renders sections, main preview and settings side by side; clicking digits identifies Time");
            ((Action<string>)previewRoot.Tag)(picked);measure();
            var pickedRole=StudioTestChildren(editorRight).OfType<ComboBox>().Single(x=>x.Name=="WidgetColorRole");
            CheckStudio(pickedRole.SelectedItem.Equals(VisualColors("clock").Single(x=>x[0]=="time")[1])&&
                StudioTestChildren(editorRight).OfType<CheckBox>().Any(x=>x.Name=="InspectorPreviewElementVisibility")&&
                StudioTestChildren(previewRoot).OfType<Grid>().Any(x=>x.Name=="HighlightedPinnedPreview"),
                "Selecting a preview element highlights it and loads its color and visibility in the right pane");
            capture("18-clock-full-inspector");
            d.stage.Measure(new Size(710,450));d.stage.Arrange(new Rect(0,0,710,450));d.stage.UpdateLayout();
            CheckStudio(Grid.GetColumn(editorLeft)==1&&Grid.GetRow(editorRight)==1,"Compact viewport moves sections on top, keeping preview beside settings");
            measure();

            StudioTestClick(appearance,"Элементы");
            var part=StudioTestChildren(appearance).OfType<CheckBox>().Single(item=>Equals(item.Content,"День недели"));part.IsChecked=false;
            StudioTestClick(appearance,"Шрифт и цвета");
            var fontSearch=StudioTestChildren(appearance).OfType<TextBox>().Single(input=>input.Name=="WidgetFontSearch");
            var fonts=StudioTestChildren(appearance).OfType<ComboBox>().Single(combo=>combo.Name=="WidgetFontChoice");
            fontSearch.Text="consol";CheckStudio(fonts.Items.Contains("Consolas")&&fonts.Items.Cast<string>().All(name=>name.IndexOf("consol",StringComparison.OrdinalIgnoreCase)>=0),"Search filters system fonts");
            fonts.SelectedItem="Consolas";fontSearch.Text="no-font-matches-this";
            CheckStudio(fonts.Items.Count==0&&d.clock.FontFamily.Source!="Consolas","No font result doesn't change the saved widget");
            var hex=StudioTestChildren(appearance).OfType<TextBox>().Single(input=>input.Name=="WidgetColorHex");
            var colorRole=StudioTestChildren(appearance).OfType<ComboBox>().Single(combo=>combo.Name=="WidgetColorRole");
            colorRole.SelectedIndex=0;hex.Text="#FAB014";
            foreach(var pair in new[]{new[]{"time","#2A5CEF"},new[]{"weekday","#A184FE"},new[]{"date","#FF872A"}}){
                var button=StudioTestChildren(appearance).OfType<Button>().Single(item=>Equals(item.Tag,pair[0]));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));hex.Text=pair[1];
            }
            measure();capture("11-clock-personal");
            var save=StudioTestChildren(appearance).OfType<Button>().First(item=>Equals(item.Content,"Сохранить")||Equals(item.Content,"Добавить на рабочий стол"));save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!WidgetPart(untouched,"weekday")&&d.clockDay.Visibility==Visibility.Collapsed&&WidgetPart(untouched,"date")&&WidgetColor(untouched,"text")=="#FAB014"&&untouched.Look.Font=="Consolas","Clock toggles and palette persisted");
            CheckStudio(((SolidColorBrush)d.clock.Foreground).Color==ColorBrush("#2A5CEF").Color&&
                ((SolidColorBrush)d.date.Foreground).Color==ColorBrush("#FF872A").Color&&WidgetColor(untouched,"weekday")=="#A184FE","Clock quick color choices update separate date and digit colors");
            StudioTestClick(appearance,"Размер и положение");
            var pinnedAbove=StudioTestChildren(appearance).OfType<CheckBox>().Single(x=>x.Name=="WidgetAlwaysOnTop");
            CheckStudio(pinnedAbove.IsChecked==false&&!untouched.AlwaysOnTop,"Widgets are not topmost by default");
            pinnedAbove.IsChecked=true;CheckStudio(!untouched.AlwaysOnTop,"The topmost choice stays in the draft until saving");
            StudioTestClick(appearance,"Сохранить");
            CheckStudio(untouched.AlwaysOnTop&&!untouched.Locked,"Topmost can be enabled separately from position lock");
            pinnedAbove.IsChecked=false;StudioTestClick(appearance,"Сохранить");
            StudioTestClick(appearance,"← Назад");
            var calColor=d.p.Layout["calendar"];var oldCalColors=calColor.Look.Copy();var calendarWasVisible=calColor.Visible;
            calColor.Look.Colors["unified-ink"]="#22AA55";calColor.Look.Colors["days"]="#CC2299";calColor.Look.Colors["border"]="#2255AA";
            var readyCalendar=calColor.Draft();
            ApplyCalendarColorScheme(readyCalendar,false);
            CheckStudio(WidgetColor(readyCalendar,"calendar-weekend")=="#FF6B72"&&WidgetColor(readyCalendar,"calendar-holiday")=="#F7BE75"&&
                WidgetColor(readyCalendar,"unified-ink")==null&&WidgetColor(readyCalendar,"border")=="#2255AA"&&WidgetColor(calColor,"unified-ink")=="#22AA55",
                "Ready calendar palettes set separate colors and respect the background and unsaved draft");
            d.EditWidget("calendar");var calDrawer=(Grid)d.stage.Children[1];StudioTestClick(calDrawer,"Шрифт и цвета");
            var calRoles=StudioTestChildren(calDrawer).OfType<ComboBox>().Single(x=>x.Name=="WidgetColorRole");
            calRoles.SelectedItem="Рамка";measure();capture("17-calendar-color-highlight");
            var sharedReset=StudioTestChildren(calDrawer).OfType<Button>().Single(x=>x.Name=="ResetSharedWidgetColor");
            CheckStudio(sharedReset.Visibility==Visibility.Visible&&WidgetColor(calColor,"unified-ink")=="#22AA55","Shared reset is discoverable when a different element is selected");
            sharedReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(sharedReset.Visibility==Visibility.Collapsed&&WidgetColor(calColor,"unified-ink")=="#22AA55","Reset updates the draft and preview without immediately altering saved colors");
            measure();
            var calPreview=(ContentControl)((Viewbox)StudioTestChildren(calDrawer).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview").Child).Child;
            var calendarView=(FrameworkElement)calPreview.Content;
            var saturday=DraftPreviewNodes(calendarView).First(x=>DraftRole(x).StartsWith("calendar-weekend"));
            var weekendPoint=saturday.TranslatePoint(new Point(saturday.ActualWidth*.5,saturday.ActualHeight*.5),calPreview);
            var weekendRole=DraftPickRoleAt(calendarView,weekendPoint,calPreview);
            CheckStudio(weekendRole=="calendar-weekend","Clicking a weekend date selects its specific calendar color");
            ((Action<string>)calPreview.Tag)(weekendRole);
            var dateColor=StudioTestChildren(calDrawer).OfType<TextBox>().Single(x=>x.Name=="WidgetColorHex");
            dateColor.Text="#FD615E";
            ((Action<string>)calPreview.Tag)("calendar-neighbor");dateColor.Text="#8794A5";
            measure();capture("22-calendar-date-colors");
            var calSave=StudioTestChildren(calDrawer).OfType<Button>().First(item=>Equals(item.Content,"Сохранить")||Equals(item.Content,"Добавить на рабочий стол"));calSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(WidgetColor(calColor,"calendar-weekend")=="#FD615E"&&WidgetColor(calColor,"calendar-neighbor")=="#8794A5",
                "Custom weekend and neighboring date colors save independently");
            CheckStudio(WidgetColor(calColor,"unified-ink")==null&&WidgetColor(calColor,"days")=="#CC2299"&&WidgetColor(calColor,"border")=="#2255AA","Saving a reset removes only the shared color");
            StudioTestClick(calDrawer,"← Назад");if(calColor.Visible!=calendarWasVisible)d.Toggle("calendar");calColor.Look=oldCalColors;d.ApplyTheme();
            d.CheckDraftColorHighlights();log.Add("PASS reset shared color and highlight selected preview parts");
            foreach(string widgetKey in ids.Where(widgetKey=>widgetKey!="music")){
                d.EditWidget(widgetKey);var panel=(Grid)d.stage.Children[1];
                var previewPane=StudioTestChildren(panel).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview");
                StudioTestClick(panel,"Шрифт и цвета");
                CheckStudio(StudioTestChildren(panel).OfType<TextBox>().Any(field=>field.Name=="WidgetColorHex")&&
                    !StudioTestChildren(panel).OfType<ScrollViewer>().Any(scroll=>StudioTestChildren(scroll).Contains(previewPane)),widgetKey+" has accessible colors and a pinned preview");
                StudioTestClick(panel,IsMedia(widgetKey)||d.IsBuilder(widgetKey)?"Содержимое":"Элементы");
                CheckStudio(IsUtilityWidget(widgetKey)||StudioTestChildren(panel).OfType<CheckBox>().Any(),widgetKey+" has an independent element panel");
                StudioTestClick(panel,"← Назад");
            }
            CheckStudio(ClassifyWeather(0,true)==WeatherGlyphKind.Sun&&ClassifyWeather(0,false)==WeatherGlyphKind.Moon&&
                ClassifyWeather(2,true)==WeatherGlyphKind.PartlyDay&&ClassifyWeather(3,true)==WeatherGlyphKind.Cloud&&
                ClassifyWeather(63,true)==WeatherGlyphKind.Rain&&ClassifyWeather(85,false)==WeatherGlyphKind.Snow&&
                ClassifyWeather(48,false)==WeatherGlyphKind.Fog&&ClassifyWeather(95,true)==WeatherGlyphKind.Storm,"Documented weather icons map to condition and daylight");
            var liveReport=json.DeserializeObject("{\"current\":{\"temperature_2m\":-2.5,\"weather_code\":63,\"is_day\":1}}") as Dictionary<string,object>;
            double weatherTemperature;int? conditionCode;bool? conditionDay;
            CheckStudio(TryCurrentWeather(liveReport,out weatherTemperature,out conditionCode,out conditionDay)&&weatherTemperature==-2.5&&
                conditionCode==63&&conditionDay==true,"Weather API fixture includes real condition fields");
            var oldWeather=new Profile{Forecast="5 °C",Updated=DateTime.UtcNow};
            CheckStudio(DisplayWeather(oldWeather,DateTime.UtcNow)==WeatherGlyphKind.Unknown&&WeatherArt(WeatherGlyphKind.Rain,null,false).IsFrozen,"Legacy profile uses neutral icon and artwork is vector");
            d.CheckWeatherArtworkStyles();
            Profile restoredWeather=json.Deserialize<Profile>(json.Serialize(new Profile{WeatherCode=63,WeatherIsDay=true,Updated=DateTime.UtcNow}));
            CheckStudio(DisplayWeather(restoredWeather,DateTime.UtcNow)==WeatherGlyphKind.Rain&&DisplayWeather(restoredWeather,DateTime.UtcNow.AddHours(3))==WeatherGlyphKind.Unknown,"Weather condition persists and expires");
            CheckStudio(d.liveWeatherGlyph!=null&&StudioTestChildren(d.DraftPreview("weather",d.p.Layout["weather"].Draft(),true,true,true))
                .OfType<Image>().Any(image=>image.Name=="WeatherConditionGlyph"),"Weather icons exist in live widget and preview");
            log.Add("PASS adaptive widget contents and weather condition icons");
            var desktop=new Rect(-1920,-300,3840,1380);var widgetSize=new Size(220,100);
            var upper=LimitTilePosition(desktop,widgetSize,new Point(20,-350));
            var beyond=LimitTilePosition(desktop,widgetSize,new Point(-5000,-5000));
            CheckStudio(upper.Y==-350&&beyond.Y==-364&&beyond.X==-2104&&LimitTilePosition(desktop,widgetSize,new Point(5000,5000))==new Point(1884,1044),
                "Partially hidden top/left/right/bottom placements keep a visible grip");
            const string tucked="note-tucked-fixture";var tuckedSize=new Placement{X=120,Y=SystemParameters.VirtualScreenTop-40,Width=306,Height=215};
            d.p.Layout[tucked]=tuckedSize;d.p.Titles[tucked]="Tucked test note";d.CreateTile(tucked,tuckedSize);
            CheckStudio(d.tiles[tucked].Top==SystemParameters.VirtualScreenTop-40,"Window restores a partially hidden top position after restart");
            CheckStudio(VisualParts("weather").Length==5&&VisualParts("calendar").Length==3&&VisualParts("sketchnote").Length==4&&VisualParts("media").Length==3,"Widget-specific elements exist");
            foreach(var key in ids){
                var test=d.p.Layout[key].Draft();test.Material="Прозрачный";test.Look.Colors["text"]="#AB2414";test.Look.Font="Consolas";
                var preview=d.DraftPreview(key,test,true,true,true) as Border;
                CheckStudio(preview!=null&&((SolidColorBrush)preview.Background).Color.A==0,"Transparent preview: "+key);
                CheckStudio(System.Windows.Documents.TextElement.GetFontFamily(preview.Child).Source=="Consolas","Preview font: "+key);
                var solidDraft=test.Draft();solidDraft.Material="Сплошной цвет";solidDraft.MaterialOpacity=1;solidDraft.Look.Colors["background"]="#AABBCC";
                var solidPreview=(Border)d.DraftPreview(key,solidDraft,true,true,true);
                CheckStudio(solidPreview.Background is SolidColorBrush&&((SolidColorBrush)solidPreview.Background).Color==ColorBrush("#AABBCC").Color,"Solid preview: "+key);
            }
            var mediaLook=d.p.Layout["media"].Draft();mediaLook.Look.Parts["media-content"]=false;
            var narrow=d.MediaSurface("media",300,mediaLook);
            narrow.Measure(new Size(142,140));narrow.Arrange(new Rect(0,0,142,140));
            CheckStudio(narrow.ActualWidth<=142&&StudioTestChildren(narrow).OfType<TextBlock>().Any(x=>x.Text=="Нет медиа"&&x.Visibility==Visibility.Visible),"Narrow media and independent empty state");
            var volumePreview=(DockPanel)SpotifyVolumePreview(Brushes.White);var compact=StudioTestChildren(volumePreview).OfType<Slider>().Single();
            CheckStudio(compact.Width==CompactVolumeWidth&&compact.Width<100&&volumePreview.HorizontalAlignment==HorizontalAlignment.Right,"Compact (Spotify-style) volume");
            var noteHost=new StackPanel();Directory.CreateDirectory(fakeNotes);File.WriteAllText(Path.Combine(fakeNotes,"sketchnote.txt"),"Старая заметка");
            var note=new NoteSurface(fakeNotes,"sketchnote",noteHost);
            var rich=StudioTestChildren(noteHost).OfType<RichTextBox>().Single();
            var inkCanvas=StudioTestChildren(noteHost).OfType<InkCanvas>().Single();
            CheckStudio(new System.Windows.Documents.TextRange(rich.Document.ContentStart,rich.Document.ContentEnd).Text.Contains("Старая заметка"),"Legacy sketch text loaded");
            rich.Selection.Select(rich.Document.ContentStart,rich.Document.ContentEnd);
            rich.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.FontWeightProperty,FontWeights.Bold);
            note.Flush();
            var reopenedHost=new StackPanel();var reopened=new NoteSurface(fakeNotes,"sketchnote",reopenedHost);
            var reopenedText=StudioTestChildren(reopenedHost).OfType<RichTextBox>().Single();
            var persistedRun=StudioTestChildren(reopenedText.Document).OfType<System.Windows.Documents.Run>().Single(r=>r.Text.Contains("Старая заметка"));
            CheckStudio(persistedRun.FontWeight==FontWeights.Bold&&File.Exists(Path.Combine(fakeNotes,"sketchnote.txt")),"Formatted sketch persists without deleting legacy source");
            StudioTestClick(noteHost,"Перо");CheckStudio(inkCanvas.EditingMode==InkCanvasEditingMode.Ink&&rich.IsReadOnly,"Pen mode");
            StudioTestClick(noteHost,"Ластик");CheckStudio(inkCanvas.EditingMode==InkCanvasEditingMode.EraseByStroke,"Eraser mode");
            StudioTestClick(noteHost,"Текст");CheckStudio(!rich.IsReadOnly&&!inkCanvas.IsHitTestVisible,"Back to text mode");
            CheckStudio(d.ResizeMode==ResizeMode.CanResize,"No visible shell resize grip");
            CheckStudio(System.Windows.Shell.WindowChrome.GetWindowChrome(d).ResizeBorderThickness==new Thickness(10),"Accessible 10-DIP window resize border");
            log.Add("PASS all widget preview materials and fonts, responsive media, compact volume, and legacy sketch formatting");
            var parsed=json.Deserialize<Placement>(json.Serialize(untouched));CheckStudio(!WidgetPart(parsed,"weekday")&&parsed.Look.Font=="Consolas","Widget styling round-trip");
            CheckStudio(Math.Abs(VolumeDelta(40,70)-.3)<.001&&VolumeDelta(50,150)==.5&&d.volumeSlider.Maximum==100,"Spotify volume control and delta");
            CheckStudio(VolumeWriteDelta(0,0)==-1&&VolumeWriteDelta(100,100)==1,"Exact mute and maximum despite native rounding");
            CheckStudio(SameVolumeSource("Spotify.exe","spotify.exe")&&!SameVolumeSource("Spotify.exe","chrome.exe")&&!SameVolumeSource(null,null),"Volume writes stay with the same media source");
            CheckStudio(PlayerAudio.DesktopAudioAlias("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify")=="Spotify.exe"&&
                PlayerAudio.DesktopAudioAlias("ru.yandex.desktop.music")=="Яндекс Музыка.exe"&&
                PlayerAudio.DesktopAudioAlias("Edge")==null&&PlayerAudio.DesktopAudioAlias("ru.yandex.desktop.music.preview")==null,
                "Volume aliases match verified desktop players, not browsers or similarly named apps");
            var volumeThumb=new Thumb();d.volumeSlider.ApplyTemplate();
            CheckStudio(InteractiveResizeTarget(d.volumeSlider)&&InteractiveResizeTarget(d.volumeToggle),"Volume controls bypass window resizing");
            d.volumeSlider.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent,Source=volumeThumb});
            CheckStudio(d.draggingVolume,"Thumb drag start");
            d.volumeSlider.RaiseEvent(new DragCompletedEventArgs(0,0,true){RoutedEvent=Thumb.DragCompletedEvent,Source=volumeThumb});
            CheckStudio(!d.draggingVolume&&d.volumeDragSource==null,"Canceled thumb drag drops pending state");
            var solid=d.p.Layout["clock"].Draft();solid.Material="Сплошной цвет";solid.MaterialOpacity=1;solid.Look.Colors["background"]="#C01234";
            var swatch=new Border();StudioMaterial(swatch,solid);
            CheckStudio(swatch.Background is SolidColorBrush&&((SolidColorBrush)swatch.Background).Color==ColorBrush("#C01234").Color,"Flat custom background");
            solid.Material="Прозрачный";StudioMaterial(swatch,solid);ApplyCustomFrame(swatch,solid);
            CheckStudio(((SolidColorBrush)swatch.Background).Color.A==0,"Transparent has alpha zero even with saved color");
            var good=new LyricsRecord{trackName=" Sound & Light ",artistName="A B",duration=62,syncedLyrics="[00:02]Example"};
            CheckStudio(ExactLyricsHit(good,"sound & light","A B",61)&&!ExactLyricsHit(good,"sound & light","A B",66)&&!ExactLyricsHit(good,"sound & light","C D",62),"Auto-LRC strict matching");
            CheckStudio(new Placement().StudioLyrics&&!new Placement().StudioAutoLyrics,"Lyrics enabled by default; online lookup remains opt-in");
            var lyricPrefs=new Placement{StudioLyrics=true,StudioAutoLyrics=true,Visible=false};
            CheckStudio(!ShouldLookupLyrics(lyricPrefs,false,false)&&ShouldLookupLyrics(lyricPrefs,true,false),"Open lyrics settings can search for hidden widget with consent");
            lyricPrefs.Visible=true;CheckStudio(ShouldLookupLyrics(lyricPrefs,false,false)&&!ShouldLookupLyrics(lyricPrefs,false,true),"Auto lookup follows desktop visibility and focus");
            var albumHit=new LyricsRecord{trackName="Track",artistName="Band",albumName="Album",duration=180,syncedLyrics="[00:02]Example"};
            var ambiguous=new LyricsRecord{trackName="Track",artistName="Band",albumName="Album",duration=220,syncedLyrics="[00:03]Example"};
            CheckStudio(BestLyricsHit(new[]{albumHit},"Track","Band","Album",0)==albumHit&&BestLyricsHit(new[]{albumHit},"Track","Band","Other",0)==null&&
                BestLyricsHit(new[]{albumHit,ambiguous},"Track","Band","Album",0)==null,"Incomplete Windows metadata requires unambiguous exact album");
            log.Add("PASS widget font, per-element colors and clock resize");
            d.CheckCompactWidgetCard();
            d.CheckLibraryFavorites();
            log.Add("PASS gallery and search");
            d.p.Layout["weather"].Visible=false;d.EditWidget("weather");measure();
            CheckStudio(d.stage.Children.Count==2&&!d.home.IsEnabled,"Inspector opened");
            foreach(var surface in new UIElement[]{d.home,(UIElement)d.stage.Children[1]}){
                var headerControls=StudioTestChildren(surface).OfType<Button>().Where(b=>b.Name.StartsWith("SlotHeader",StringComparison.Ordinal)||
                    b.Name=="SlotUndoChange"||b.Name=="SlotRedoChange").ToArray();
                CheckStudio(headerControls.Length==5&&headerControls.All(b=>b.Width==36&&b.Height==34&&b.Content is System.Windows.Shapes.Path&&
                    ((System.Windows.Shapes.Path)b.Content).Width==18&&b.ToolTip!=null),
                    "Main and inspector headers share five equal vector controls with tooltip labels");
            }
            var drawer=d.stage.Children[1];
            var pinned=StudioTestChildren(drawer).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview");
            CheckStudio(!StudioTestChildren(drawer).OfType<ScrollViewer>().Any(scroll=>StudioTestChildren(scroll).Contains(pinned)),"Widget preview is outside settings scroll");
            var saveFooter=StudioTestChildren(drawer).OfType<StackPanel>().Single(x=>x.Name=="WidgetInspectorSaveFooter");
            var editorSave=saveFooter.Children.OfType<Button>().Single(x=>x.Name=="WidgetInspectorSave");
            CheckStudio(DockPanel.GetDock(saveFooter)==Dock.Bottom&&!StudioTestChildren(drawer).OfType<ScrollViewer>()
                .Any(v=>StudioTestChildren(v).Contains(editorSave)),"Widget editor save is pinned below the settings, outside the settings scroll");
            var options=StudioTestChildren(drawer).OfType<ComboBox>().First(box=>Object.ReferenceEquals(box.ItemsSource,MaterialValues));
            options.SelectedItem="Стекло";measure();capture("02-widget");
            StudioTestClick(drawer,"Добавить на рабочий стол");
            CheckStudio(d.p.Layout["weather"].Visible&&d.p.Layout["weather"].Material=="Стекло"&&d.stage.Children.Count==2,"Inspector saves without closing");
            StudioTestClick(drawer,"Сохранить");StudioTestClick(drawer,"← Назад");CheckStudio(d.stage.Children.Count==1,"Back closes the widget editor");
            var crop=GlassCrop(new Rect(-1600,-100,3200,1200),new Rect(-900,20,370,180),new Size(112,62));
            CheckStudio(crop.X>=0&&crop.Y>=0&&crop.Right<=1&&crop.Bottom<=1&&crop.Width>0,"Glass crop bounded");
            var bitmap=SoftWallpaper(false);CheckStudio(bitmap.IsFrozen&&bitmap.PixelWidth<=112&&bitmap.PixelHeight<=112,"Glass caches tiny blurred bitmap");
            CheckStudio(FrostedWallpaper(d.p.Layout["weather"],d.tiles["weather"]) is DrawingBrush,"Glass layout brush");
            CheckStudio(WallpaperAdaptive(d.p.Layout["weather"],d.tiles["weather"]) is LinearGradientBrush,"Adaptive wallpaper tint");
            var baselineColor=VisualTone(null,new Rect(0,0,1,1),Colors.Teal);CheckStudio(baselineColor==Colors.Teal,"No-cover fallback");
            var music=d.p.Layout["music"];music.StudioMusicArt=true;music.StudioMusicGlow=true;
            d.EditWidget("music");measure();StudioTestClick(d.stage.Children[1],"Подсветка");measure();
            CheckStudio(StudioTestChildren(d.stage.Children[1]).OfType<TextBlock>().Any(x=>x.Text=="Яркость подсветки"),"Music light tab and brightness");
            capture("08-music");
            var musicDrawer=d.stage.Children[1];StudioTestClick(musicDrawer,"Кнопки");
            var controls=StudioTestChildren(musicDrawer).OfType<Button>().Where(b=>b.Tag is string&&transportStyles.Contains((string)b.Tag)).ToArray();
            CheckStudio(controls.Length==4,"Four music button styles in the inspector");
            controls.Single(b=>Equals(b.Tag,"square")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(music.Visible)StudioTestClick(musicDrawer,"Сохранить");else StudioTestClick(musicDrawer,"Добавить на рабочий стол");
            CheckStudio(TransportStyle(music)=="square"&&TransportStyle(json.Deserialize<Placement>(json.Serialize(music)))=="square","Transport style survives save and serialization");
            CheckStudio(ReferenceEquals(d.toggle.Template,transportSkins[1])&&StudioTestChildren(musicDrawer).OfType<Button>().Count(b=>ReferenceEquals(b.Template,transportSkins[1]))>=3,"Widget and preview share the selected button template");
            CheckStudio(!StudioTestChildren(musicDrawer).OfType<ComboBox>().Any(b=>b.Name=="TransportColorRole"),"One shared transport color instead of per-button selectors");
            var buttonColorHex=StudioTestChildren(musicDrawer).OfType<TextBox>().Single(b=>b.Name=="TransportColorHex");
            buttonColorHex.Text="rgb(9, 91, 201)";
            StudioTestClick(musicDrawer,"Сохранить");
            Func<Button,Color> transportInk=b=>((SolidColorBrush)((System.Windows.Shapes.Path)b.Content).Fill).Color;
            CheckStudio(new[]{d.previous,d.toggle,d.next}.All(b=>transportInk(b)==ColorBrush("#095BC9").Color)&&
                WidgetColor(music,"transport-glyph")=="#095BC9","One RGB field colors all three playback glyphs");
            var volumePlacement=StudioTestChildren(musicDrawer).OfType<ComboBox>().Single(b=>b.Name=="VolumeAlignmentSelector");
            CheckStudio(Equals(volumePlacement.SelectedValue,"right"),"Volume defaults to right");
            volumePlacement.SelectedValue="left";measure();
            var previewVolume=StudioTestChildren(StudioTestChildren(musicDrawer).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview"))
                .OfType<DockPanel>().Single(dp=>dp.Children.OfType<Slider>().Any());
            CheckStudio(previewVolume.HorizontalAlignment==HorizontalAlignment.Left&&d.volumeRow.HorizontalAlignment==HorizontalAlignment.Right,"Volume preview changes without moving saved widget");
            volumePlacement.SelectedValue="center";StudioTestClick(musicDrawer,"Сохранить");
            CheckStudio(d.volumeRow.HorizontalAlignment==HorizontalAlignment.Center&&VolumeAlignmentKey(json.Deserialize<Placement>(json.Serialize(music)))=="center","Volume placement is saved and restored");
            measure();capture("16-transport");
            StudioTestClick(musicDrawer,"Текст");StudioTestClick(musicDrawer,"Общий цвет");
            var sharedHex=StudioTestChildren(musicDrawer).OfType<TextBox>().Single(b=>b.Name=="WidgetColorHex");
            sharedHex.Text="29, 185, 84";StudioTestClick(musicDrawer,"Сохранить");
            CheckStudio(WidgetColor(music,"unified-ink")=="#1DB954"&&WidgetColor(music,"transport-glyph")=="#095BC9"&&
                new[]{d.previous,d.toggle,d.next}.All(b=>transportInk(b)==ColorBrush("#1DB954").Color)&&
                ((SolidColorBrush)d.title.Foreground).Color==ColorBrush("#1DB954").Color,"Shared RGB changes text and button icons without discarding the other colors");
            sharedHex.Clear();StudioTestClick(musicDrawer,"Сохранить");
            CheckStudio(WidgetColor(music,"unified-ink")==null&&transportInk(d.toggle)==ColorBrush("#095BC9").Color,"Clearing shared color restores the earlier icon color");
            CheckStudio(NormalizeColorInput("#1b5")=="#11BB55"&&NormalizeColorInput("1db954")=="#1DB954"&&NormalizeColorInput("29 185 84")=="#1DB954"&&
                NormalizeColorInput("rgb(256, 1, 2)")==null&&NormalizeColorInput("rgb(1,2,3")==null,"HEX and RGB formats validate and normalize");
            measure();capture("17-typography");
            StudioTestClick(musicDrawer,"Текст песни");
            CheckStudio(StudioTestChildren(musicDrawer).OfType<Expander>().Any(e=>Equals(e.Header,"Текст песни")),"Lyrics opens in its own tab");
            var lyricSliders=StudioTestChildren(musicDrawer).OfType<Slider>().ToDictionary(slider=>slider.Name);
            var keepAll=StudioTestChildren(musicDrawer).OfType<CheckBox>().Single(option=>option.Name=="LyricKeepAll");
            CheckStudio(keepAll.IsChecked==true,"Fit all selected lyric rows is the default");keepAll.IsChecked=false;
            lyricSliders["LyricLineCount"].Value=6;lyricSliders["LyricFontSize"].Value=21;
            lyricSliders["LyricBlockHeight"].Value=160;lyricSliders["LyricFadeDuration"].Value=450;
            StudioTestClick(musicDrawer,"Сохранить");
            var savedLyrics=json.Deserialize<Placement>(json.Serialize(music));
            CheckStudio(VisibleLyricLines(savedLyrics)==6&&LyricTextSize(savedLyrics)==21&&LyricMotionLength(savedLyrics)==450&&LyricRegionHeight(savedLyrics)==160&&!savedLyrics.Look.LyricKeepAll,
                "Lyrics sliders save line count, font, height and animation independently");
            var lyricAppearance=(LyricView)d.LyricPreview(savedLyrics,Brushes.White,Brushes.Gray);
            CheckStudio(lyricAppearance.Height==160&&lyricAppearance.Children.OfType<Grid>().Single().Children.OfType<TextBlock>().First().FontSize==21&&
                lyricAppearance.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().Count(row=>row.Visibility==Visibility.Visible)==5,
                "Pinned lyric preview uses 6 configured lines and their size");
            var headerGrip=d.musicHeaderSizer;double lyricHeightBefore=d.lyricViewport.Height;
            CheckStudio(InteractiveResizeTarget(headerGrip)&&ReferenceEquals(d.liveMusicLyrics.Children[0],headerGrip),"Spacing handle is separate from the lyric viewport");
            var oldGap=MusicControlGap(music);var oldLayout=music.Look.PlayerLayout;
            var oldTrack=music.TrackBar;var oldControls=music.Controls;
            music.Look.PlayerLayout="classic";music.TrackBar=music.Controls=true;d.ApplyMusicLayout(music);d.ApplyMusicControlGap(music);
            d.RefreshMusicResizeGrips(music);
            double coverWidthBefore=d.cover.Width,buttonWidthBefore=d.toggle.Width;
            Action<double,bool> resizeHeader=(delta,canceled)=>{
                headerGrip.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent,Source=headerGrip});
                headerGrip.RaiseEvent(new DragDeltaEventArgs(0,delta){RoutedEvent=Thumb.DragDeltaEvent,Source=headerGrip});
                headerGrip.RaiseEvent(new DragCompletedEventArgs(0,delta,canceled){RoutedEvent=Thumb.DragCompletedEvent,Source=headerGrip});
            };
            resizeHeader(-1000,false);
            CheckStudio(MusicControlGap(music)==0&&d.transport.Margin.Top==0&&d.lyricViewport.Height==lyricHeightBefore&&
                d.cover.Width==coverWidthBefore&&d.toggle.Width==buttonWidthBefore&&ContentZoom(d.liveMusicHeader)==1,
                "Upward drag closes only the space between buttons and progress");
            resizeHeader(1000,true);
            CheckStudio(MusicControlGap(music)==0&&d.transport.Margin.Top==0,"Cancelled spacing drag restores the gap");
            resizeHeader(24,false);
            CheckStudio(MusicControlGap(music)==24&&d.transport.Margin.Top==24,"Downward drag adds 24 DIPs to spacing");
            music.Locked=true;d.RefreshMusicResizeGrips(music);resizeHeader(1000,false);
            CheckStudio(!headerGrip.IsEnabled&&MusicControlGap(music)==24&&MusicControlGap(json.Deserialize<Placement>(json.Serialize(music.Draft())))==24,
                "Locked gap cannot move and chosen distance survives serialization");
            music.Locked=false;d.RefreshMusicResizeGrips(music);
            music.Look.PlayerLayout="cover";d.ApplyMusicLayout(music);
            CheckStudio(d.timeline.Margin.Top==0&&d.transport.Margin.Bottom==24,"Cover layout adds space on the side toward progress");
            music.Look.PlayerLayout="compact";d.ApplyMusicLayout(music);
            CheckStudio(d.timeline.Margin.Top==24&&d.transport.Margin.Bottom==0,"Compact layout applies the same gap without resizing");
            music.Look.PlayerLayout=oldLayout;music.Look.MusicControlGap=oldGap;music.TrackBar=oldTrack;music.Controls=oldControls;
            d.ApplyMusicLayout(music);d.ApplyMusicControlGap(music);d.RefreshMusicResizeGrips(music);
            var grip=d.lyricSizer;double coverSize=d.cover.Width;
            CheckStudio(InteractiveResizeTarget(grip),"Lyrics grip does not trigger resizing the music window");
            grip.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent,Source=grip});
            grip.RaiseEvent(new DragDeltaEventArgs(0,55){RoutedEvent=Thumb.DragDeltaEvent,Source=grip});
            grip.RaiseEvent(new DragCompletedEventArgs(0,55,false){RoutedEvent=Thumb.DragCompletedEvent,Source=grip});
            CheckStudio(LyricRegionHeight(music)!=160&&d.lyricViewport.Height==LyricRegionHeight(music)&&d.cover.Width==coverSize,"Drag resizes only lyrics, not playback controls or artwork");
            StudioTestChildren(musicDrawer).OfType<Button>().Single(b=>b.Name=="SlotHeaderClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            log.Add("PASS searchable fonts, separate settings tabs, and four music button styles");
            var synced=ReadTimedLyrics("[offset:+100]\n[00:02.30][00:05.1]Alpha\n[00:04]Beta\n[00:08.010]");
            CheckStudio(synced.Length==4&&TimedIndex(synced,1)==-1&&synced[TimedIndex(synced,4.1)].Text=="Beta"&&synced[TimedIndex(synced,5.1)].Text=="Alpha","LRC offset, repeated timestamps and seeking");
            CheckStudio(ReadTimedLyrics("[00:99]invalid").Length==0&&TimedIndex(synced,20)==3&&synced[3].Text=="","Invalid timestamp and blank line");
            CheckStudio(LyricsServiceUrl("Sound & Light","A B","Demo",62).Contains("Sound%20%26%20Light"),"Lyrics query encoding");
            d.CheckLyricPresentation();
            d.CheckBufferedTrackHandoff();d.CheckMusicInactivity();CheckTrackCreditMatching();
            d.CheckCanvasTextFreePlacement();
            log.Add("PASS canvas text reaches every edge, preserves legacy positions and saves independent placements");
            var catalogueWithoutMoveParts=new List<string>();
            foreach(string catalogueId in ids.Concat(d.slot12Cards.Keys).Distinct(StringComparer.Ordinal)){
                var draft=d.p.Layout[catalogueId].Draft();
                if(catalogueId==CanvasPanelId){draft.Extra.Values["canvas-heading"]="Workspace";draft.Extra.Values["canvas-caption"]="Shortcuts";}
                var candidateView=d.DraftPreview(catalogueId,draft,true,true,true);
                var partSurface=InspectorPartSurface(candidateView);
                if(partSurface==null||partSurface.Parts.Count==0)catalogueWithoutMoveParts.Add(catalogueId);
            }
            CheckStudio(catalogueWithoutMoveParts.Count==0,"Every catalogue widget exposes movable preview parts; missing: "+String.Join(", ",catalogueWithoutMoveParts));
            d.CheckMusicCoverRadius();
            d.CheckMusicLayoutPresets();
            d.CheckMusicWaves(Path.GetDirectoryName(Path.GetFullPath(path)));
            var playerLook=d.p.Layout["music"];var originalPlayerLook=playerLook.Look.Copy();playerLook.Look.WaveOn=true;
            d.EditWidget("music");measure();var playerEditor=(Grid)d.stage.Children[1];
            var playerPreview=(ContentControl)((Viewbox)StudioTestChildren(playerEditor).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview").Child).Child;
            var demo=DraftPreviewNodes((FrameworkElement)playerPreview.Content).Single(x=>DraftRole(x)=="waves");
            var point=demo.TranslatePoint(new Point(demo.ActualWidth*.5,demo.ActualHeight*.5),playerPreview);
            string playerRole=DraftPickRoleAt((FrameworkElement)playerPreview.Content,point,playerPreview);
            CheckStudio(playerRole=="waves","Clicking the wave visual selects its custom settings");
            ((Action<string>)playerPreview.Tag)(playerRole);measure();capture("19-music-full-inspector");
            var waveStyle=StudioTestChildren(playerEditor).OfType<ComboBox>().Single(x=>x.Name=="MusicWaveStyle");
            var wavePlacement=StudioTestChildren(playerEditor).OfType<ComboBox>().Single(x=>x.Name=="MusicWaveSlot");
            foreach(var menu in new[]{waveStyle,wavePlacement}){
                menu.ApplyTemplate();
                CheckStudio(menu.Template.FindName("SelectSurface",menu) is Border&&menu.Template.FindName("PART_Popup",menu) is Popup,
                    "The source Wave selectors use Slot styling and keep native dropdown behavior");
            }
            StudioTestClick(playerEditor,"← Назад");playerLook.Look=originalPlayerLook;
            log.Add("PASS full-size editor, responsive panes, selectable preview elements and themed wave selectors");
            log.Add("PASS audio visualizer editor, eight rendered styles, six slots, stationary columns, reset and persistence");
            CheckStudio(IsSlotUpdateFile("slot.exe")&&IsSlotUpdateFile("DeskLayers.exe")&&IsSlotUpdateFile("Slot (2).exe")&&!IsSlotUpdateFile("unrelated.exe")&&!IsSlotUpdateFile("Slot (2).exe.lnk")&&
                CanReplaceSlotAssembly(new AssemblyName("DeskLayers, Version=0.10.22.0"),new AssemblyName("Slot, Version=0.10.23.0"))&&
                CanReplaceSlotAssembly(new AssemblyName("Slot, Version=0.10.23.0"),new AssemblyName("Slot, Version=0.10.24.0"))&&
                !CanReplaceSlotAssembly(new AssemblyName("Unrelated, Version=0.10.22.0"),new AssemblyName("Slot, Version=0.10.23.0"))&&
                !CanReplaceSlotAssembly(new AssemblyName("Slot, Version=0.10.23.0"),new AssemblyName("Slot, Version=0.10.23.0")),
                "Legacy and new Slot binaries can update in-place without replacing unrelated or newer files");
            log.Add("PASS lyric parser, seeking, styles, two colors and karaoke preview");
            log.Add("PASS adaptive wallpaper, album light and brightness controls");
            log.Add(CheckWallpaperBlurPerformance());
            log.Add("PASS inspector, blurred wallpaper glass and add widget");
            d.ShowStudioPlacements();measure();
            CheckStudio(d.studioSection=="Мои виджеты"&&StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Погода")),"Placement page showing weather");
            var weatherPos=d.p.Layout["weather"];var homePosition=new Point(weatherPos.X,weatherPos.Y);
            var testArea=new Rect(-1500,-120,3400,1300);
            var clamp=LimitTilePosition(testArea,new Size(200,150),new Point(-1800,1500));
            CheckStudio(clamp.X==-1664&&clamp.Y==1144,"Layout map uses the same partially offscreen bounds as desktop");
            var map=StudioTestChildren(d.studioContent).OfType<Canvas>().Single(x=>x.Name=="DesktopWidgetMap");
            var mapWeather=map.Children.OfType<Button>().Single(x=>Equals(x.Tag,"layout:weather"));
            var live=(VisualBrush)((Border)mapWeather.Content).Background;
            CheckStudio(ReferenceEquals(live.Visual,d.tiles["weather"].Content)&&live.ViewboxUnits==BrushMappingMode.Absolute&&live.Viewbox.Width>0,
                "The map paints the actual widget, not gallery sample artwork");
            var real=RealLayoutBounds();double mapScale=map.Width/real.Width;
            CheckStudio(Math.Abs(map.Height/real.Height-mapScale)<.00001&&Math.Abs(mapWeather.Width-d.LayoutTileSize("weather").Width*mapScale)<.01&&
                Math.Abs(Canvas.GetLeft(mapWeather)-(d.tiles["weather"].Left-real.Left)*mapScale)<.01,"Map preserves aspect, size and desktop position");
            var targetSize=DesktopMapSize(testArea);
            CheckStudio(Math.Abs(targetSize.Width/testArea.Width-targetSize.Height/testArea.Height)<.00001,"Map geometry supports negative and multi-monitor origins");
            CheckStudio(d.SetLayoutDraft("weather",new Point(250,160))&&d.p.Layout["weather"].X==homePosition.X,"No immediate desktop move");
            weatherPos.Locked=true;CheckStudio(!d.SetLayoutDraft("weather",new Point(400,200)),"Locked widgets cannot move");weatherPos.Locked=false;
            d.refreshPlacementPage();measure();CheckStudio(d.RememberLayout("Фокус")==null&&d.RememberLayout("фокус")!=null,"Named preset and duplicate guard");
            capture("03-my-widgets");
            var discardMapDraft=StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapDiscard");CheckStudio(discardMapDraft.Visibility==Visibility.Visible&&discardMapDraft.IsEnabled,"Discard is accessible for a draft");discardMapDraft.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CheckStudio(d.layoutDraft.Count==0&&weatherPos.X==homePosition.X,"Discard keeps the layout");
            d.SetLayoutDraft("weather",new Point(250,160));d.refreshPlacementPage();StudioTestClick(d.studioContent,"Применить раскладку");
            CheckStudio(d.layoutDraft.Count==0&&weatherPos.X==250&&weatherPos.Y==160&&d.tiles["weather"].Left==250,"Apply moves only saved layout");
            weatherPos.X=300;weatherPos.Y=210;d.tiles["weather"].Left=300;d.tiles["weather"].Top=210;
            CheckStudio(d.PreviewLayout("Фокус",new Rect(0,0,1200,900))&&d.layoutDraft["weather"].X==250&&weatherPos.X==300,"Preset restoration remains a draft");
            d.ClearDesktopDraft();
            var sidebarBeforeBackup=d.layoutSidebarSection;d.layoutSidebarSection=1;d.ShowStudioPlacements();measure();
            var oneClickBackup=StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="BackupDesktopLayout");
            var beforeBackup=d.p.LayoutPresets.Keys.ToArray();
            oneClickBackup.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var newBackup=d.p.LayoutPresets.Keys.Except(beforeBackup).Single();
            CheckStudio(d.p.LayoutPresets[newBackup]["weather"].X==weatherPos.X&&!d.WallpaperPresetKeys.ContainsKey(newBackup),
                "One-click layout backup uses committed positions without touching wallpaper");
            capture("41-layout-backup");
            d.RemoveWallpaperLayoutEntry(newBackup);d.layoutSidebarSection=sidebarBeforeBackup;d.ShowStudioPlacements();measure();
            log.Add("PASS one-click desktop layout backup and disconnected monitor home recovery");
            log.Add("PASS layout staging, discard, apply, lock and negative monitor coordinates");
            log.Add("PASS named presets, duplicate name guard and safe restore");
            d.CheckDesktopGrid(()=>{measure();capture("39-desktop-arrangement");});CheckDesktopMapScaledVisual();
            log.Add("PASS desktop arrangement: first reference, exact size, alignment, draft and locked widgets");
            log.Add("PASS clock pixels match desktop at custom scales below and above 100%");
            d.CheckWallpaperLayoutStorage(fakeNotes);d.CheckWallpaperLayoutRoute();d.CheckNewWallpaperPresetForm();
            d.CheckStaticWallpaperMonitors(fakeNotes);d.CheckSlotWallpaperRoutines(fakeNotes);d.CheckWallpaperFitTools();d.CheckPortableSetup();d.CheckAmbientHalo();d.CheckCoverPaletteMode();d.SaveAlbumPaletteProof(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"music-cover-colors.png"));d.CheckIndependentThemeAndMaterial();d.CheckAdaptiveWallpaperGeometry();d.SaveAdaptiveWallpaperFixture(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"38-adaptive-wallpaper.png"));
            d.SaveDesktopPanelGlassProof(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"desktop-panel-glass.png"));
            var savedMapDraft=d.layoutWallpaperDraft;
            d.layoutWallpaperDraft="";
            d.ShowStudioPlacements();measure();
            var myWallpapersMode=StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapFollowWallpaper");
            var neutralWallpapersMode=StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapNeutralWallpaper");
            const string unusedSelection="";
            CheckStudio(ReferenceEquals(myWallpapersMode.Background,StudioSelected)&&
                System.Windows.Automation.AutomationProperties.GetItemStatus(myWallpapersMode)!=unusedSelection&&
                System.Windows.Automation.AutomationProperties.GetItemStatus(neutralWallpapersMode)==unusedSelection,
                "The map marks My wallpaper as selected for the default desktop source");
            d.layoutWallpaperDraft=NeutralLayoutKey;d.refreshPlacementPage();
            CheckStudio(ReferenceEquals(neutralWallpapersMode.Background,StudioSelected)&&
                System.Windows.Automation.AutomationProperties.GetItemStatus(myWallpapersMode)==unusedSelection,
                "A custom map background stays selected rather than changing Windows wallpaper");
            d.layoutWallpaperDraft=savedMapDraft;
            d.ShowStudioPlacements();measure();capture("21-wallpaper-map");
            d.CheckWallpaperLibrary();
            var wallpaperStill=DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(FindWallpaperCard("moon")),320,180);
            CheckStudio(wallpaperStill.IsFrozen&&wallpaperStill.PixelWidth==320&&wallpaperStill.PixelHeight==180,"Built-in wallpaper exports to a frozen 16:9 bitmap without applying it");
            d.ShowLegacyWallpaperLibrary();measure();capture("20-wallpaper-library");
            var wallpaperSearch=StudioTestChildren(d.studioContent).OfType<TextBox>().Single(x=>x.Name=="WallpaperCollectionSearch");
            wallpaperSearch.Text="Cobalt light";
            StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="WallpaperCardPreview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            measure();capture("26-cobalt-wallpaper");d.ShowStudioPlacements();
            log.Add("PASS desktop grid, safe wallpaper snapshots, ready layouts and gallery");
            var beforeFocus=d.p.Layout.ToDictionary(v=>v.Key,v=>v.Value.Visible);
            StudioTestClick(d.studioContent,"Фокус: скрыть виджеты");
            CheckStudio(d.studioFocus&&beforeFocus.All(v=>d.p.Layout[v.Key].Visible==v.Value),"Focus hides without modifying persisted visibility");
            measure();capture("06-focus");
            StudioTestClick(d.studioContent,"Вернуть виджеты");CheckStudio(!d.studioFocus&&beforeFocus.All(v=>d.p.Layout[v.Key].Visible==v.Value),"Focus exit retains original visibility");
            log.Add("PASS focus is reversible and does not change saved visibility");
            d.Builder(null);measure();StudioTestClick(d.studioContent,"Время и погода");measure();capture("07-template");
            StudioTestClick(d.studioContent,"↶");CheckStudio(StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Время и погода")&&b.Visibility==Visibility.Visible),"Template undo restores blank state");
            log.Add("PASS empty-state template and undo");
            d.Builder(null);measure();
            StudioTestClick(d.studioContent,"＋ Время");StudioTestClick(d.studioContent,"＋ Погода");StudioTestClick(d.studioContent,"Дублировать слой");
            StudioTestClick(d.studioContent,"В центр холста");measure();capture("04-constructor");
            StudioTestClick(d.studioContent,"↶");StudioTestClick(d.studioContent,"↶");
            StudioTestClick(d.studioContent,"↶");StudioTestClick(d.studioContent,"↷");StudioTestClick(d.studioContent,"Сохранить");
            var widget=d.p.StudioBlocks.Keys.Single();
            CheckStudio(d.p.StudioBlocks[widget].Length==2&&d.tiles.ContainsKey(widget)&&d.blockPanels[widget].Children[0] is Canvas,"Builder save");
            var record=json.Deserialize<Profile>(json.Serialize(d.p));CheckStudio(record.StudioBlocks[widget][0].Content=="Время"&&record.LayoutPresets["Фокус"]["weather"].X==250,"Profile roundtrip");
            log.Add("PASS builder, undo/redo, layout serialization");
            d.CheckBuilderBlockLibrary();
            d.CheckPulseWidget();d.CheckLauncherWidget();d.CheckTodayTasksWidget();d.CheckBatteryWidget();
            log.Add("PASS Russian setup guide buttons and details");
            log.Add("PASS Pulse bulk colors, adjustable gauge length and automatic value alignment");
            log.Add("PASS Pulse quick fit menu, text-only compact frame and manual size restore");
            if(Environment.GetEnvironmentVariable("SLOT_PULSE_LIVE_TEST")=="1"){
                var actual=ReadPulseLocalLog();
                CheckStudio(actual.Item1.HasValue&&actual.Item2.HasValue,"Current PC provides both real temperature readings");
                log.Add("LIVE CPU="+actual.Item1.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                    " C; BOARD="+actual.Item2.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)+" C");
            }
            if(Environment.GetEnvironmentVariable("SLOT_PULSE_WALLPAPER_COMPAT_TEST")=="1"){
                var actualProfile=ReadProfile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskLayers","profile.json"));
                var active=BakedPanelLease().Load();
                var members=WallpaperPanelMembers(active);
                CheckStudio(members.Count==3&&members.All(member=>actualProfile.Layout.ContainsKey(member.Key)&&
                    BakedPanelStampMatches(actualProfile.Layout[member.Key],member.Value)),
                    "Existing embedded desktop panels survive the Pulse schema upgrade");
                log.Add("LIVE WALLPAPER PANELS="+members.Count);
            }
            log.Add("PASS system metrics, PC Pulse percentage gauges and missing states, launcher target safety, checklist and battery widget");
            var pulseCard=StudioCard(d.PulseWidgetPreview(new Placement(),new double?[]{64,42,38,61}),14);
            var pulseExtended=new Placement{Pulse=new PulseOptions{ShowCpuTemperature=true,ShowBoardTemperature=true,ShowVram=true,ShowSystemDisk=true,ShowUptime=true}};
            var sensorCard=StudioCard(d.PulseWidgetPreview(pulseExtended,new double?[]{64,42,38,61,55,42,37,240,78}),14);
            var sensorSize=new Size(310,288);sensorCard.Measure(sensorSize);sensorCard.Arrange(new Rect(sensorSize));sensorCard.UpdateLayout();
            var sensorBitmap=new RenderTargetBitmap(310,288,96,96,PixelFormats.Pbgra32);sensorBitmap.Render(sensorCard);
            var sensorPng=new PngBitmapEncoder();sensorPng.Frames.Add(BitmapFrame.Create(sensorBitmap));
            using(var output=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"29-pc-pulse-sensors.png")))sensorPng.Save(output);
            var pulseSize=new Size(310,174);pulseCard.Measure(pulseSize);pulseCard.Arrange(new Rect(pulseSize));pulseCard.UpdateLayout();
            var finalPulseRow=StudioTestChildren(pulseCard).OfType<DockPanel>().Single(x=>x.Name=="PulseMetric3");
            CheckStudio(finalPulseRow.TranslatePoint(new Point(0,finalPulseRow.ActualHeight),pulseCard).Y<=pulseSize.Height-14,
                "The full GPU temperature fits inside the compact Pulse card");
            var pulseBitmap=new RenderTargetBitmap(310,174,96,96,PixelFormats.Pbgra32);pulseBitmap.Render(pulseCard);
            var pulsePng=new PngBitmapEncoder();pulsePng.Frames.Add(BitmapFrame.Create(pulseBitmap));
            using(var output=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"28-pc-pulse.png")))pulsePng.Save(output);
            MarketBook.SelfTest();MarketHistory.SelfTest();
            d.CheckMarketWidget();
            var marketFrame=(Border)d.tiles["markets"].Content;
            var marketSize=new Size(342,284);marketFrame.Measure(marketSize);marketFrame.Arrange(new Rect(marketSize));marketFrame.UpdateLayout();
            var marketImage=new RenderTargetBitmap((int)marketSize.Width,(int)marketSize.Height,96,96,PixelFormats.Pbgra32);
            marketImage.Render(marketFrame);
            var marketPng=new PngBitmapEncoder();marketPng.Frames.Add(BitmapFrame.Create(marketImage));
            using(var output=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"16-currency-widget.png")))marketPng.Save(output);
            log.Add("PASS market currency normalization, cross-conversion, missing quotes and widget settings");
            log.Add("PASS visual block library, search, drop, layer customization and persistence");
            d.Settings();measure();var settings=d.stage.Children[1];capture("05-settings");
            CheckSidebarVersion(d,"Версия ");
            var version=StudioTestChildren(settings).OfType<TextBlock>().Single(x=>x.Name=="InstalledVersionLabel");
            CheckStudio(version.Text=="Версия "+InstalledVersion,"Installed version in settings");
            var themeCards=StudioTestChildren(settings).OfType<Button>().Where(b=>b.Tag is string&&appPalettes.Any(v=>v.Id==(string)b.Tag)).ToArray();
            CheckStudio(themeCards.Length==7&&themeCards.All(b=>((StackPanel)b.Content).Children[0] is Border),"All 7 settings themes have a preview");
            var explicitStyle=d.p.Layout["weather"];explicitStyle.Theme="Glacier";var previousClockText=WidgetColor(d.p.Layout["clock"],"text");
            foreach(var v in appPalettes){
                var selected=themeCards.Single(b=>Equals(b.Tag,v.Id));selected.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                StudioTestClick(settings,"Сохранить");measure();
                CheckStudio(d.p.Theme==v.Id&&StudioBase.Color==ColorBrush(d.EffectiveSlotInterface().Base).Color&&d.WidgetTheme(d.p.Layout["clock"])==v.Id&&d.WidgetTheme(explicitStyle)=="Glacier","Shell theme and inheritance: "+v.Id);
                CheckStudio(WidgetColor(d.p.Layout["clock"],"text")==previousClockText,"Theme switch preserves explicit color");
                if(v.Id=="Paper"||v.Id=="Orchid")capture("12-theme-"+v.Id);
            }
            themeCards.Single(b=>Equals(b.Tag,"Midnight")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));StudioTestClick(settings,"Сохранить");
            explicitStyle.Theme=null;d.ApplyTheme();
            log.Add("PASS settings version, all seven app themes and inherited/independent widget appearance");
            var expanded=StudioTestChildren(settings).OfType<Expander>().Single(x=>Equals(x.Header,"Свой цвет"));expanded.IsExpanded=true;measure();
            expanded.ApplyTemplate();
            var expanderHeader=(ToggleButton)expanded.Template.FindName("StudioExpanderHeader",expanded);
            CheckStudio(expanderHeader!=null&&expanderHeader.IsChecked==true,"Settings expanders use the themed keyboard-accessible header");
            var colorSample=StudioTestChildren(settings).OfType<Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Увеличить образец цвета");
            CheckStudio(colorSample.MinHeight==70,"Default color sample size");colorSample.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(colorSample.MinHeight==108,"Color sample expands");capture("10-colors");
            CheckStudio(StudioTestChildren(settings).OfType<WrapPanel>().Single(x=>x.Name=="SlotSettingsNavigation").Children.Count==3,"Main settings use only three groups");StudioTestClick(settings,"Рабочий стол");
            var motion=StudioTestChildren(settings).OfType<CheckBox>().Single(b=>Equals(b.Content,"Анимировать переходы"));
            motion.IsChecked=false;StudioTestClick(settings,"Сохранить");CheckStudio(!d.p.StudioMotion&&d.stage.Children.Count==2,"Settings saves without closing");
            StudioTestClick(settings,"Запуск и обновления");
            CheckStudio(StudioTestChildren(settings).OfType<Button>().Any(b=>Equals(b.Content,"Репозиторий Slot на GitHub"))&&StudioTestChildren(settings).OfType<Button>().Any(b=>Equals(b.Content,"Скачать Slot вручную"))&&StudioTestChildren(settings).OfType<Button>().Any(b=>b.Name=="DownloadSlotUpdate"&&!b.IsEnabled),"GitHub links plus safe in-app manual update control");
            measure();capture("09-updates");StudioTestOutside((Grid)settings);CheckStudio(d.stage.Children.Count==1&&d.editor==null,"Outside click dismisses settings");
            d.Settings();CheckStudio(d.stage.Children.Count==2,"Settings can reopen");
            log.Add("PASS settings tabs, animation toggle and navigation");
            d.editor.Close();d.ShowWallpaperLibrary();measure();
            var catalogRoot=StudioTestChildren(d.studioContent).OfType<DockPanel>().Single(x=>x.Name=="SlotOnlineWallpaperCatalog");
            var wallFilter=StudioTestChildren(catalogRoot).OfType<Button>().Single(x=>x.Name=="WallpaperCatalogFilters");
            var quality=StudioTestChildren(catalogRoot).OfType<ComboBox>().Single(x=>x.Name=="WallpaperCatalogQuality");
            var catalogSearch=StudioTestChildren(catalogRoot).OfType<TextBox>().Single(x=>x.Name=="WallpaperCatalogSearch");
            var wallNav=StudioTestChildren(d.studioContent).OfType<WrapPanel>().Single(x=>x.Name=="WallpaperWorkspaceNav");
            CheckStudio(wallNav.Children.Count==5&&catalogSearch.ActualWidth>300&&
                ((StackPanel)((WrapPanel)quality.Parent).Parent).Visibility==Visibility.Collapsed&&
                StudioTestChildren(catalogRoot).OfType<WrapPanel>().Single(x=>x.Name=="WallpaperResultCards").Children.Count==0,
                "Wallpaper navigation starts with a clean search instead of sample collections");
            var searchAspect=StudioTestChildren(catalogRoot).OfType<ComboBox>().Single(x=>x.Name=="WallpaperCatalogAspect");
            var moreWallpapers=StudioTestChildren(catalogRoot).OfType<Button>().Single(x=>x.Name=="WallpaperMoreAtEnd");
            var searchFlow=(StackPanel)moreWallpapers.Parent;
            CheckStudio(searchAspect.SelectedIndex==1&&searchFlow.Name=="WallpaperResultsFlow"&&searchFlow.Children[1]==moreWallpapers&&
                moreWallpapers.Visibility==Visibility.Collapsed,"Search defaults to 16:9 and pagination is below the result cards");
            var externalMenu=StudioTestChildren(catalogRoot).OfType<Button>().Single(x=>x.Name=="WallpaperWebSources");
            CheckStudio(!externalMenu.IsEnabled&&externalMenu.ContextMenu.Items.Count==4,"Website searches do not open without a real query");
            catalogSearch.Text="ночь в Токио";measure();
            CheckStudio(externalMenu.IsEnabled&&externalMenu.ContextMenu.Items.OfType<MenuItem>().Any(b=>b.Name=="WallpaperSearchPinterest"),
                "Free text immediately enables matching site shortcuts");
            StudioTestClick(catalogRoot,"Найти");
            CheckStudio(StudioTestChildren(catalogRoot).OfType<TextBlock>().Any(x=>x.Text.Contains("Поиск по сети не запускается")),
                "Free-text submit uses the native internet catalog, without requests in self tests");
            catalogSearch.Clear();measure();
            capture("23-online-wallpapers");
            wallFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));measure();
            CheckStudio(quality.ActualWidth>0,"Wallpaper filters can be opened");
            capture("30-wallpaper-filters");
            wallFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));measure();
            CheckStudio(((StackPanel)((WrapPanel)quality.Parent).Parent).Visibility==Visibility.Collapsed,"Wallpaper filters can be collapsed again");
            StudioTestClick(d.studioContent,"Коллекция Slot");measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<TextBlock>().Any(x=>x.Name=="SlotEmptyWallpaperCollection")&&
                !StudioTestChildren(d.studioContent).OfType<Border>().Any(x=>x.Name=="WallpaperLibraryCard"),"Slot collection remains intentionally empty");
            StudioTestClick(d.studioContent,"Избранное");measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<TextBlock>().Any(x=>x.Name=="WallpaperHeroTitle"&&x.Text=="Избранные обои"),
                "Favorites are reachable from the clean catalog navigation");
            StudioTestClick(d.studioContent,"Скачанные");measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<TextBlock>().Any(x=>x.Name=="WallpaperHeroTitle"&&x.Text=="Скачанные обои"),
                "Downloaded wallpapers have a persistent library entry");
            d.OpenWallpaper12Tab(2);measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<FrameworkElement>().Any(x=>x.Name=="Slot12LiveWallpaper"),"1.2 live wallpaper section opens without starting engines");
            capture("24-live-wallpapers");
            d.CheckSlotWallpaperRoutines(fakeNotes);d.CheckSlotPersonalWallpapers(fakeNotes);d.OpenWallpaper12Tab(3);measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<FrameworkElement>().Any(x=>x.Name=="SlotPersonalWallpaperLibrary"),
                "Personal wallpaper library opens from the wallpaper navigation without touching real user files");
            capture("27-personal-wallpapers");
            d.ShowStudioLibrary();
            StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="OpenSavedWidgetStyles").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            measure();
            CheckStudio(StudioTestChildren(d.studioContent).OfType<Button>().Count(x=>x.Name=="StarterWidgetAdd")>=4,
                "The widget library route exposes ready-made style presets");
            capture("31-widget-styles");
            var originalClockColor=WidgetColor(d.p.Layout["clock"],"background");
            var priorWidgets=new HashSet<string>(d.p.Layout.Keys);
            var presetButtons=StudioTestChildren(d.studioContent).OfType<Button>().Where(x=>x.Name=="StarterWidgetEdit").ToArray();
            CheckStudio(presetButtons.Length==8,"Every starter preset has a direct editor");
            foreach(var presetButton in presetButtons){
                presetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));measure();
                CheckStudio(d.editor!=null&&StudioTestChildren(d.stage).OfType<Button>().Any(x=>x.Name=="WidgetInspectorSave")&&
                    priorWidgets.SetEquals(d.p.Layout.Keys),"Opening a starter editor leaves the desktop untouched");
                d.editor.Close();
            }
            presetButtons.First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));measure();
            var presetBackground=StudioTestChildren(d.stage).OfType<TextBox>().Single(x=>x.Name=="WidgetBackgroundColorHex");
            presetBackground.Text="#123457";measure();
            capture("35-preset-editor");
            StudioTestChildren(d.stage).OfType<Button>().Single(x=>x.Name=="WidgetInspectorSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var addedPresetWidget=d.p.Layout.Keys.Single(key=>!priorWidgets.Contains(key));
            CheckStudio(d.editor==null&&WidgetColor(d.p.Layout[addedPresetWidget],"background")=="#123457"&&
                WidgetColor(d.p.Layout["clock"],"background")==originalClockColor,"Editing a starter adds a customized copy without changing the existing clock");
            const string editFixture="Direct edit fixture";
            CheckStudio(d.RememberWidgetStyle("clock",editFixture,d.p.Layout[addedPresetWidget]),"Create a personal preset for direct editing");
            var personal=d.WidgetStylePresets().Single(x=>x.Name==editFixture);
            d.ShowSavedWidgetStyles();measure();
            StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="WidgetPresetEdit"&&Equals(x.Tag,personal.Id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            measure();
            StudioTestChildren(d.stage).OfType<TextBox>().Single(x=>x.Name=="WidgetBackgroundColorHex").Text="#234568";
            StudioTestChildren(d.stage).OfType<Button>().Single(x=>x.Name=="WidgetInspectorSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.editor!=null&&WidgetColor(personal.Appearance,"background")=="#234568"&&
                WidgetColor(d.p.Layout[addedPresetWidget],"background")=="#123457","Updating a personal preset keeps the already placed widget intact");
            d.editor.Close();d.ForgetWidgetStyle(personal);d.RemoveWidgetCopy(addedPresetWidget);
            d.ShowSavedWidgetStyles();measure();
            const string glassStarter="starter-stencil-friday";
            StudioTestChildren(d.studioContent).OfType<Button>().Single(x=>x.Name=="StarterWidgetEdit"&&Equals(x.Tag,glassStarter)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            measure();
            var glassSwitch=StudioTestChildren(d.stage).OfType<Button>().Single(x=>x.Name=="WidgetMaterialGlass");
            var glassOpacity=StudioTestChildren(d.stage).OfType<Slider>().Single(x=>x.Name=="WidgetMaterialOpacity");
            CheckStudio(glassOpacity.Value==0,"Transparent stencil starts at zero background opacity");
            glassSwitch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));measure();
            var previewHost=StudioTestChildren(d.stage).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview");
            var materialPreview=(ContentControl)((Viewbox)previewHost.Child).Child;
            var glassFrame=(Border)materialPreview.Content;
            CheckStudio(glassOpacity.Value>.5&&glassFrame.Background!=Brushes.Transparent&&glassFrame.BorderThickness.Left==1,
                "Selecting glass gives the transparent stencil an immediately visible background and outline");
            capture("36-glass-starter");
            StudioTestChildren(d.stage).OfType<Button>().Single(x=>x.Name=="SaveStarterInGallery").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(d.BuiltInWidgetStyles().Single(x=>x.Id==glassStarter).Appearance.Material=="Стекло"&&
                json.Deserialize<Profile>(json.Serialize(d.p)).StarterStyleOverrides[glassStarter].Material=="Стекло"&&
                priorWidgets.SetEquals(d.p.Layout.Keys)&&WidgetColor(d.p.Layout["clock"],"background")==originalClockColor,
                "Saving in the gallery updates the persisted starter without creating or changing desktop widgets");
            d.editor.Close();d.p.StarterStyleOverrides.Remove(glassStarter);
            d.CheckReadyWidgetStyles(name=>{measure();capture(name);});
            d.EditWidget("weather");measure();StudioTestClick(d.stage,"Элементы");measure();capture("37-weather-icons");d.editor.Close();
            d.ShowStudioLibrary();d.EditWidget("s12-mixer");measure();
            CheckStudio(d.editor!=null&&StudioTestChildren(d.stage).OfType<FrameworkElement>().Any(x=>x.Name=="PinnedWidgetPreview"),"1.2 mixer opens from the library in the standard editable inspector");
            capture("25-new-mixer");d.editor.Close();
            foreach(var newWidgetFixture in new[]{new[]{"s12-desktop-panel","32-desktop-panel"},new[]{"s12-drawing","33-drawing-board"},new[]{"s12-desktop-text","34-desktop-text"}}){
                d.ShowStudioLibrary();d.EditWidget(newWidgetFixture[0]);measure();
                CheckStudio(d.editor!=null&&StudioTestChildren(d.stage).OfType<FrameworkElement>().Any(x=>x.Name=="PinnedWidgetPreview"),
                    "New desktop widget opens with editable preview: "+newWidgetFixture[0]);
                capture(newWidgetFixture[1]);d.editor.Close();
            }
            log.Add("PASS wallpaper sections, mixer editor, desktop panel, drawing board, standalone text and offline previews");
            log.Add("PASS");
        }catch(Exception e){log.Add(e.ToString());Environment.ExitCode=1;}
        File.WriteAllLines(path,log);
    }
}
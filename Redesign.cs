using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public class StudioCoordinate {public double X,Y,Width,Height;}
public partial class Desk {
    static bool IsDesignPreview, IsDesignSelfTest;
    StackPanel studioNav;
    readonly ContentControl studioContent=new ContentControl();
    UIElement galleryContent;
    Action refreshPlacementPage;
    string studioSection="Библиотека";
    static Border StudioCard(UIElement child,int pad){return new Border{Child=child,Background=StudioPanel,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(pad)};}
    static TextBlock StudioTitle(string value,int size){var t=Label(value,size,StudioText);t.FontWeight=FontWeights.SemiBold;return t;}
    static Button StudioButton(string title,Action click,bool primary=false){
        var b=ActionButton(title,click);b.Background=primary?StudioMint:StudioPanel;b.Foreground=primary?StudioOnAccent:StudioText;b.MinHeight=34;b.Padding=new Thickness(13,6,13,6);
        if(primary)b.FontWeight=FontWeights.SemiBold;return b;
    }
    void AddCompanionSetupGuide(StackPanel host,Panel actions,string id,string title,string[][] steps){
        var content=new StackPanel();
        content.Children.Add(GuideText(title,14,StudioText));
        for(int i=0;i<steps.Length;i++){
            var heading=GuideText((i+1).ToString(CultureInfo.InvariantCulture)+". "+steps[i][0],12,StudioText);
            heading.FontWeight=FontWeights.SemiBold;heading.Margin=new Thickness(0,9,0,2);
            content.Children.Add(heading);
            content.Children.Add(GuideText(steps[i][1],11,StudioMuted));
        }
        var card=StudioCard(content,12);
        card.Name=id+"Panel";card.Margin=new Thickness(0,7,0,3);card.Visibility=Visibility.Collapsed;
        Button button=null;
        button=StudioButton(L("Гайд по установке","Setup guide"),()=>{
            bool opening=card.Visibility!=Visibility.Visible;
            card.Visibility=ShowIf(opening);
            button.Content=opening?L("Свернуть гайд","Hide guide"):L("Гайд по установке","Setup guide");
        });
        button.Name=id+"Button";button.ToolTip=L("Показать пошаговую настройку без установки","Show setup steps without installing anything");
        actions.Children.Add(button);host.Children.Add(card);
    }
    void CheckCompanionSetupGuide(StackPanel options,string id,string mustContain){
        var nodes=StudioTestChildren(options).ToArray();
        var button=nodes.OfType<Button>().Single(x=>x.Name==id+"Button");
        var card=nodes.OfType<Border>().Single(x=>x.Name==id+"Panel");
        CheckStudio(card.Visibility==Visibility.Collapsed&&Equals(button.Content,L("Гайд по установке","Setup guide")),
            "Companion guide starts closed with a localized button");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(card.Visibility==Visibility.Visible&&StudioTestChildren(card).OfType<TextBlock>().Any(x=>x.Text.Contains(mustContain)),
            "Companion setup details open inline");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(card.Visibility==Visibility.Collapsed,"Companion guide closes without applying settings");
    }
    void AnimateStudio(FrameworkElement element,double offset){
        if(fullscreenPaused||!p.StudioMotion||!SystemParameters.ClientAreaAnimation)return;
        var motion=new TranslateTransform(offset,0);element.RenderTransform=motion;
        var fade=new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(165)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
        element.BeginAnimation(UIElement.OpacityProperty,fade);
        motion.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(offset,0,TimeSpan.FromMilliseconds(200)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
    }
    void SetStudioSection(string name,UIElement view,bool animate=true){
        studioSection=name;studioContent.Content=view;
        SetDesktopMapRail(name=="Мои виджеты"&&layoutExpanded);
        if(studioNav!=null)foreach(var b in studioNav.Children.OfType<Button>()){
            bool selected=Equals(b.Tag,name)||name=="Конструктор"&&Equals(b.Tag,"Библиотека");
            if(name==SlotHomeSection&&Equals(b.Tag,"Мои виджеты"))selected=true;
            b.Background=selected?StudioSelected:Brushes.Transparent;b.Foreground=selected?StudioMint:StudioText;
        }
        if(animate && view is FrameworkElement)AnimateStudio((FrameworkElement)view,8);
    }
    FrameworkElement StudioNavigation(){
        studioNav=new StackPanel{Margin=new Thickness(10,8,10,8)};
        var brand=new DockPanel{Margin=new Thickness(8,10,0,14),Visibility=Visibility.Collapsed};var logo=new Image{Source=Sample("Mark"),Width=32,Height=32,Margin=new Thickness(0,0,8,0)};
        brand.Children.Add(logo);brand.Children.Add(StudioTitle(BrandName,20));studioNav.Children.Add(brand);
        string[] labels={"Мои виджеты","Библиотека","Обои","Настройки"},glyphs={ "\uE7F4","\uE80A","\uEB9F","\uE713" };
        for(int i=0;i<labels.Length;i++){
            int index=i;string label=labels[i];
            var b=Flat("",SectionName(label),()=>{if(index==0)ShowSlotHome();else if(index==1)ShowStudioLibrary();else if(index==2)ShowWallpaperLibrary();else Settings();});
            var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(new TextBlock{Text=glyphs[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=17,Width=27,VerticalAlignment=VerticalAlignment.Center,Foreground=StudioMuted});row.Children.Add(new TextBlock{Text=SectionName(label),VerticalAlignment=VerticalAlignment.Center});
            b.Content=row;b.Tag=label;b.FontSize=13;b.Height=35;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,0,5);studioNav.Children.Add(b);
        }
        var railContent=new DockPanel{Name="SlotNavigationRail"};
        var version=Label(L("Версия ","Version ")+InstalledVersion,12,StudioMuted);
        version.Name="SidebarVersionLabel";
        var versionLine=new Border{Padding=new Thickness(0,9,0,0),BorderBrush=StudioEdge,BorderThickness=new Thickness(0,1,0,0),Child=version};
        var footer=new StackPanel{Name="SidebarVersionFooter",Margin=new Thickness(18,0,18,12)};
        footer.Children.Add(BuildSidebarUpdate());footer.Children.Add(versionLine);
        DockPanel.SetDock(footer,Dock.Bottom);railContent.Children.Add(footer);railContent.Children.Add(studioNav);
        return new Border{Name="SlotNavigationStrip",Width=174,Background=StudioRail,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,1,0),Child=railContent};
    }
    static readonly Brush StudioNeutral=ColorBrush("#1C242C");
    static BitmapSource neutralPixels;
    static BitmapSource NeutralWallpaperImage(){
        if(neutralPixels==null){
            const int w=16,h=16;var pixels=new byte[w*h*4];
            for(int i=0;i<pixels.Length;i+=4){pixels[i]=46;pixels[i+1]=39;pixels[i+2]=31;pixels[i+3]=255;}
            neutralPixels=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);neutralPixels.Freeze();
        }
        return neutralPixels;
    }
    static string LocalWallpaperFile(){
        string path=null;
        try{using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            Uri uri;if(!String.IsNullOrEmpty(path)&&Uri.TryCreate(path,UriKind.Absolute,out uri)&&uri.IsFile&&!uri.IsUnc&&File.Exists(path))return path;
            var cached=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Microsoft","Windows","Themes","TranscodedWallpaper");
            if(File.Exists(cached))return cached;
        }catch(Exception){}
        return null;
    }
    FrameworkElement EmptyMedia(double height,Placement look=null){
        var empty=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var icon=new TextBlock{Text="\uE91B",FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=look==null?StudioMuted:ThemeWidgetAccent(look),FontSize=25,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,7)};
        empty.Children.Add(icon);var title=StudioTitle(L("Нет медиа","No media"),14);if(look!=null)title.Foreground=WidgetBrush(look,"text",ThemeWidgetInk(look));title.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(title);
        var hint=Label(L("Фото, GIF или видео","Photo, GIF, or video"),11,look==null?StudioMuted:ThemeWidgetAccent(look));hint.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(hint);
        return new Border{Child=empty,Height=height,Background=look==null?StudioRail:Brushes.Transparent,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};
    }
    static void AddBlankDismiss(Grid shade,Window token){shade.PreviewMouseLeftButtonDown+=(s,e)=>{if(Object.ReferenceEquals(e.OriginalSource,shade)){e.Handled=true;token.Close();}};}
    void ShowStudioLibrary(){if(editor!=null)editor.Close();refreshPlacementPage=null;SetStudioSection("Библиотека",galleryContent);Filter();}
    UIElement StudioLibrary(){
        var view=new DockPanel{Margin=new Thickness(25,1,14,12)};
        var header=new DockPanel();DockPanel.SetDock(header,Dock.Top);view.Children.Add(header);
        var quick=StudioButton(L("Быстрый старт","Quick Start"),()=>ShowWelcome(false));quick.Name="StudioQuickStart";
        quick.ToolTip=L("Открыть короткий гид по Slot","Open the Slot quick guide");quick.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(quick,Dock.Right);header.Children.Add(quick);
        var sharedStyle=StudioButton(L("Общий стиль виджетов","Shared widget style"),ShowLibraryWidgetStyles);
        sharedStyle.Name="OpenLibraryWidgetStyle";sharedStyle.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(sharedStyle,Dock.Right);header.Children.Add(sharedStyle);
        var myPresets=StudioButton(L("Пресеты виджетов","Widget presets"),ShowSavedWidgetStyles);
        myPresets.Name="OpenSavedWidgetStyles";myPresets.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(myPresets,Dock.Right);header.Children.Add(myPresets);
        section=StudioTitle(SectionName("Библиотека"),31);header.Children.Add(section);
        var createRow=new DockPanel{Margin=new Thickness(0,5,8,12)};
        DockPanel.SetDock(createRow,Dock.Top);view.Children.Add(createRow);
        var create=StudioButton(L("Создать свой виджет","Create a widget"),()=>Builder(null),true);
        create.Name="LibraryCreateWidget";create.ToolTip=L("Открыть холст и собрать виджет из блоков","Open the canvas and build a widget from blocks");
        DockPanel.SetDock(create,Dock.Right);createRow.Children.Add(create);
        var tagline=Label(L("Виджеты для рабочего стола","Desktop widgets"),14,StudioMuted);
        tagline.VerticalAlignment=VerticalAlignment.Center;createRow.Children.Add(tagline);
        var line=new DockPanel{Margin=new Thickness(0,0,8,15)};DockPanel.SetDock(line,Dock.Top);view.Children.Add(line);
        var filters=new WrapPanel{Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(filters,Dock.Bottom);line.Children.Add(filters);
        foreach(var mode in new[]{"Все",FavoritesFilter,"Системные","Мои",DesktopFilter}){
            string current=mode;var b=StudioButton(FilterName(current),()=>SetLibraryFilter(current));
            b.Tag=current;b.Padding=new Thickness(9,6,9,6);
            if(mode==FavoritesFilter)b.Name="LibraryLikedFilter";
            if(mode=="Все")b.Background=StudioSelected;filters.Children.Add(b);libraryFilters[current]=b;
        }
        search=new TextBox{Name="LibraryWidgetSearch",MinWidth=95,MinHeight=36,MaxLength=160,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=L("Поиск виджетов (Ctrl+F), очистить (Esc)","Search widgets (Ctrl+F), clear (Esc)")};
        System.Windows.Automation.AutomationProperties.SetName(search,L("Поиск виджетов","Search widgets"));
        var searchShell=new Grid();var placeholder=Label(L("Поиск виджетов…","Search widgets…"),14,StudioMuted);placeholder.Margin=new Thickness(13,0,5,0);placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.IsHitTestVisible=false;
        searchShell.Children.Add(search);searchShell.Children.Add(placeholder);line.Children.Add(searchShell);
        var clearSearch=StudioButton("×",()=>{search.Clear();search.Focus();});clearSearch.Name="LibrarySearchClear";
        clearSearch.ToolTip=L("Очистить поиск (Esc)","Clear search (Esc)");
        System.Windows.Automation.AutomationProperties.SetName(clearSearch,L("Очистить поиск","Clear search"));
        clearSearch.Width=30;clearSearch.MinHeight=25;clearSearch.Padding=new Thickness(0);
        clearSearch.Margin=new Thickness(0,0,4,0);clearSearch.HorizontalAlignment=HorizontalAlignment.Right;
        clearSearch.VerticalAlignment=VerticalAlignment.Center;clearSearch.Visibility=Visibility.Collapsed;
        searchShell.Children.Add(clearSearch);
        var searchPadding=search.Padding;
        search.TextChanged+=(s,e)=>{
            var present=search.Text.Length>0;
            placeholder.Visibility=ShowIf(!present);clearSearch.Visibility=ShowIf(present);
            search.Padding=present?new Thickness(searchPadding.Left,searchPadding.Top,Math.Max(searchPadding.Right,37),searchPadding.Bottom):searchPadding;
            Filter();
        };
        PreviewKeyDown+=(s,e)=>{
            if(editor!=null||!ReferenceEquals(studioContent.Content,view))return;
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Escape&&search.IsKeyboardFocusWithin&&search.Text.Length>0){search.Clear();e.Handled=true;}
        };
        view.Children.Add(BuildLibraryNotice());
        var grouped=new StackPanel();
        libraryAddedHeader=StudioTitle(L("Добавленные","Added"),18);libraryAddedHeader.Name="LibraryAddedHeading";
        libraryAvailableHeader=StudioTitle(L("Остальные виджеты","More widgets"),18);libraryAvailableHeader.Name="LibraryAvailableHeading";
        libraryAddedHeader.Margin=new Thickness(0,0,10,9);libraryAvailableHeader.Margin=new Thickness(0,12,10,9);
        cards.Name="LibraryAvailableCards";desktopAddedCards.Name="LibraryAddedCards";
        grouped.Children.Add(libraryAddedHeader);grouped.Children.Add(desktopAddedCards);
        grouped.Children.Add(libraryAvailableHeader);grouped.Children.Add(cards);
        libraryAddedHeader.Visibility=libraryAvailableHeader.Visibility=Visibility.Collapsed;
        var scroll=new ScrollViewer{Content=grouped,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var results=new Grid();results.Children.Add(scroll);results.Children.Add(BuildLibraryEmpty());view.Children.Add(results);scroll.SizeChanged+=(s,e)=>SizeCards(scroll.ActualWidth);
        return view;
    }
    const string DesktopFilter="На столе",FavoritesFilter="Понравившиеся";
    static bool RetiredLibraryWidget(string id){
        switch(WidgetKind(id)){
            case "s12-album-day":case "s12-snippets":case "s12-habits":case "s12-ambient":return true;
            default:return false;
        }
    }
    static int LibraryCardOrder(string id){return id=="textnote"?2:IsMedia(id)?1:0;}
    readonly Dictionary<string,Button> libraryFilters=new Dictionary<string,Button>();
    Border libraryNotice,libraryEmpty;
    readonly WrapPanel desktopAddedCards=new WrapPanel();
    TextBlock libraryAddedHeader,libraryAvailableHeader;
    void InsertLibraryCard(Border card,string id,bool added){
        var target=added?desktopAddedCards:cards;
        if(ReferenceEquals(card.Parent,target))return;
        var previous=card.Parent as Panel;if(previous!=null)previous.Children.Remove(card);
        int order=LibraryCardOrder(id),index=0;
        while(index<target.Children.Count&&LibraryCardOrder((string)((Border)target.Children[index]).Tag)<=order)index++;
        target.Children.Insert(index,card);
    }
    void ShowLibraryGroupHeaders(int addedMatches,int availableMatches){
        if(libraryAddedHeader==null||libraryAvailableHeader==null)return;
        libraryAddedHeader.Visibility=ShowIf(addedMatches>0);
        libraryAvailableHeader.Visibility=ShowIf(availableMatches>0);
        libraryAvailableHeader.Margin=new Thickness(0,addedMatches>0?12:0,10,9);
    }
    TextBlock libraryNoticeText,libraryEmptyTitle,libraryEmptyDetail;
    Button libraryUndo,libraryEmptyAction,libraryLeaveFocus,libraryDismiss;
    string libraryUndoId;
    void SetLibraryFilter(string mode){filter=mode;Filter();}
    Border BuildLibraryNotice(){
        var row=new DockPanel{LastChildFill=true};
        libraryDismiss=StudioButton("×",()=>{libraryUndoId=null;RefreshLibraryNotice();});
        libraryDismiss.ToolTip=L("Закрыть сообщение","Dismiss message");System.Windows.Automation.AutomationProperties.SetName(libraryDismiss,L("Закрыть сообщение","Dismiss message"));
        libraryUndo=StudioButton(L("Вернуть","Undo"),UndoLibraryRemoval);libraryUndo.Name="LibraryUndoRemoval";
        libraryLeaveFocus=StudioButton(L("Выключить фокус","Turn off Focus"),()=>SetStudioFocus(false));
        foreach(var button in new[]{libraryDismiss,libraryUndo,libraryLeaveFocus}){DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);}
        libraryNoticeText=GuideText("",13,StudioText);libraryNoticeText.VerticalAlignment=VerticalAlignment.Center;libraryNoticeText.Margin=new Thickness(8,0,8,0);row.Children.Add(libraryNoticeText);
        var notice=StudioCard(row,4);notice.Name="LibraryNotice";notice.Margin=new Thickness(0,0,8,10);notice.Visibility=Visibility.Collapsed;DockPanel.SetDock(notice,Dock.Top);
        libraryNotice=notice;return notice;
    }
    Border BuildLibraryEmpty(){
        var content=new StackPanel{Margin=new Thickness(19),MaxWidth=340};
        libraryEmptyTitle=GuideText("",20,StudioText);libraryEmptyTitle.FontWeight=FontWeights.SemiBold;content.Children.Add(libraryEmptyTitle);
        libraryEmptyDetail=GuideText("",13,StudioMuted);libraryEmptyDetail.Margin=new Thickness(0,6,0,12);content.Children.Add(libraryEmptyDetail);
        libraryEmptyAction=StudioButton(L("Показать все","Show all"),()=>{
            if(search.Text.Trim().Length>0)search.Clear();else SetLibraryFilter("Все");
        },true);libraryEmptyAction.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(libraryEmptyAction);
        libraryEmpty=StudioCard(content,0);libraryEmpty.Name="LibraryEmptyState";libraryEmpty.HorizontalAlignment=HorizontalAlignment.Center;libraryEmpty.VerticalAlignment=VerticalAlignment.Center;
        libraryEmpty.Visibility=Visibility.Collapsed;return libraryEmpty;
    }
    void RefreshLibraryResults(int placed,int matched,bool query){
        if(libraryEmpty==null)return;
        libraryFilters[DesktopFilter].Content=FilterName(DesktopFilter)+" · "+placed;
        System.Windows.Automation.AutomationProperties.SetName(libraryFilters[DesktopFilter],L("Добавленные на рабочий стол: ","Widgets on the desktop: ")+placed);
        foreach(var pair in libraryFilters)pair.Value.Background=pair.Key==filter?StudioSelected:StudioPanel;
        libraryEmpty.Visibility=ShowIf(matched==0);
        if(matched==0){
            libraryEmptyTitle.Text=query?L("Ничего не нашлось","No widgets found"):filter==FavoritesFilter?L("Пока нет понравившихся виджетов","No liked widgets yet"):filter==DesktopFilter?L("На столе пока пусто","Nothing on your desktop yet"):L("Здесь пока нет виджетов","No widgets here yet");
            libraryEmptyDetail.Text=query?L("Попробуй другой запрос или сбрось поиск.","Try a different search or clear it."):filter==FavoritesFilter?L("Нажми сердечко на карточке в библиотеке, чтобы сохранить виджет здесь.","Select the heart on a widget card to keep it here."):filter==DesktopFilter?L("Добавь часы, музыку или заметку из общей библиотеки.","Add a clock, music player, or note from the Library."):L("Перейди ко всем виджетам, чтобы выбрать что-нибудь.","Browse all widgets to find something you like.");
            libraryEmptyAction.Content=query?L("Сбросить поиск","Clear search"):L("Показать все","Show all");
        }
    }
    void RefreshLibraryNotice(){
        if(libraryNotice==null)return;
        bool undo=libraryUndoId!=null;
        libraryNotice.Visibility=ShowIf(undo||studioFocus);
        libraryUndo.Visibility=libraryDismiss.Visibility=ShowIf(undo);
        libraryLeaveFocus.Visibility=ShowIf(!undo&&studioFocus);
        libraryNoticeText.Text=undo?L("Виджет «","Widget “")+DisplayName(libraryUndoId)+L("» скрыт.","” was hidden."):L("Включён фокус: добавленные виджеты временно скрыты.","Focus is on. Your widgets are temporarily hidden.");
    }
    void ToggleFromLibrary(string id){
        bool wasVisible=p.Layout[id].Visible;
        libraryUndoId=null;
        Toggle(id);
        if(wasVisible&&!p.Layout[id].Visible)libraryUndoId=id;
        RefreshLibraryNotice();
        if(wasVisible&&filter==DesktopFilter&&!IsDesignSelfTest&&libraryUndo.IsVisible)libraryUndo.Focus();
    }
    void UndoLibraryRemoval(){
        string id=libraryUndoId;libraryUndoId=null;
        Placement pos;if(id!=null&&p.Layout.TryGetValue(id,out pos)&&!pos.Visible)Toggle(id);
        RefreshLibraryNotice();
    }
    readonly Dictionary<string,Button> desktopCardActions=new Dictionary<string,Button>();
    readonly Dictionary<string,Border> desktopCardBadges=new Dictionary<string,Border>();
    void SyncStudioCard(string id){
        Button toggle;Border badge;Placement placement;
        if(!desktopCardActions.TryGetValue(id,out toggle)||!desktopCardBadges.TryGetValue(id,out badge)||!p.Layout.TryGetValue(id,out placement))return;
        bool active=placement.Visible;
        toggle.Content=active?L("− Убрать","− Remove"):L("＋ Добавить","＋ Add");
        toggle.Background=active?StudioSelected:StudioMint;
        toggle.Foreground=active?StudioText:StudioOnAccent;
        toggle.ToolTip=active?L("Убрать с рабочего стола. Настройки и содержимое сохранятся.","Remove from the desktop without deleting settings or content."):L("Добавить на рабочий стол","Add to desktop");
        System.Windows.Automation.AutomationProperties.SetName(toggle,(active?L("Убрать с рабочего стола: ","Remove from desktop: "):L("Добавить на рабочий стол: ","Add to desktop: "))+DisplayName(id));
        badge.Visibility=ShowIf(active);
        if(active&&libraryUndoId==id){libraryUndoId=null;RefreshLibraryNotice();}
    }
    Button StudioCardTool(string key,string caption,string tooltip,string name,double width,Action action){
        var button=StudioButton(caption,action);
        button.Name=key;button.Width=width;button.MinHeight=34;button.FontSize=11;
        button.Padding=new Thickness(4,4,4,4);button.Margin=new Thickness(4,0,0,0);
        button.ToolTip=tooltip;
        System.Windows.Automation.AutomationProperties.SetName(button,tooltip+": "+name);
        return button;
    }
    readonly Dictionary<string,Button> widgetFavoriteButtons=new Dictionary<string,Button>();
    static readonly Geometry FavoriteHeart=Geometry.Parse("M 10,17 L 2.8,10 C -2,5.2 4.8,-1 10,4.6 C 15.2,-1 22,5.2 17.2,10 Z");
    bool IsWidgetLiked(string id){return p.FavoriteWidgetIds!=null&&p.FavoriteWidgetIds.Contains(id);}
    void ToggleWidgetLike(string id){
        if(!p.Layout.ContainsKey(id))return;
        var previous=p.FavoriteWidgetIds;
        p.FavoriteWidgetIds=previous==null?new List<string>():new List<string>(previous);
        if(IsWidgetLiked(id))p.FavoriteWidgetIds.RemoveAll(x=>x==id);
        else p.FavoriteWidgetIds.Add(id);
        if(!SaveProfile()&&!IsDesignSelfTest)p.FavoriteWidgetIds=previous;
        Filter();
    }
    Button LibraryFavoriteButton(string id){
        var icon=new System.Windows.Shapes.Path{Data=FavoriteHeart,Width=15,Height=15,Stretch=Stretch.Uniform,StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,IsHitTestVisible=false};
        var button=StudioButton("",()=>ToggleWidgetLike(id));
        button.Name="WidgetCardLike";button.Content=icon;button.Width=34;button.MinHeight=30;
        button.Padding=new Thickness(0);button.Margin=new Thickness(6,0,0,0);button.VerticalAlignment=VerticalAlignment.Center;
        widgetFavoriteButtons[id]=button;
        return button;
    }
    void SyncLibraryFavorite(string id,bool liked){
        Button button;if(!widgetFavoriteButtons.TryGetValue(id,out button))return;
        var description=liked?L("Убрать из понравившихся","Remove from liked"):L("В понравившиеся","Add to liked");
        var icon=(System.Windows.Shapes.Path)button.Content;icon.Stroke=liked?StudioMint:StudioMuted;icon.Fill=liked?StudioMint:Brushes.Transparent;
        button.ToolTip=description;
        System.Windows.Automation.AutomationProperties.SetName(button,description+": "+DisplayName(id));
    }
    void AddStudioCard(string id,string name){
        var body=new DockPanel();
        var header=new DockPanel{Margin=new Thickness(10,6,10,5)};
        DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
        var status=Label(L("Добавлен","Added"),11,StudioGood);status.Name="WidgetDesktopStatus";status.Margin=new Thickness(0);
        var badge=new Border{Child=status,Padding=new Thickness(6,3,6,3),Margin=new Thickness(6,0,0,0),CornerRadius=new CornerRadius(7),Background=StudioSelected,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(badge,Dock.Right);header.Children.Add(badge);
        var favorite=LibraryFavoriteButton(id);DockPanel.SetDock(favorite,Dock.Right);header.Children.Add(favorite);
        var text=StudioTitle(IconFor(id)+"   "+name,14);text.VerticalAlignment=VerticalAlignment.Center;text.ToolTip=name;
        text.TextTrimming=TextTrimming.CharacterEllipsis;header.Children.Add(text);
        var actions=new DockPanel{Name="WidgetCardActions",LastChildFill=false,Margin=new Thickness(10,6,10,9)};
        DockPanel.SetDock(actions,Dock.Bottom);body.Children.Add(actions);
        var toggle=StudioButton("",()=>ToggleFromLibrary(id),true);
        toggle.Name="WidgetDesktopToggle";toggle.MinHeight=34;toggle.MinWidth=72;toggle.FontSize=11;toggle.Padding=new Thickness(6,4,6,4);toggle.Margin=new Thickness(0);
        actions.Children.Add(toggle);
        var configure=StudioCardTool("WidgetCardSettings",L("Настроить","Edit"),L("Настроить виджет","Customize widget"),name,64,()=>EditWidget(id));
        if(replicableWidgets.Contains(id)||!IsWidgetCopy(id)&&Slot12Descriptor(id)!=null){
            var more=StudioCardTool("WidgetAddAnother",L("+ Копия","+ Copy"),L("Добавить ещё один","Add another"),name,56,()=>CopyWidget(id));
            more.IsEnabled=CanAddWidgetCopy(id);DockPanel.SetDock(more,Dock.Right);
            widgetCopyButtons[id]=more;actions.Children.Add(more);
        }
        else if(IsWidgetCopy(id)){
            var remove=StudioCardTool("WidgetRemoveCopy",L("Удалить","Delete"),L("Удалить копию","Remove copy"),name,51,()=>RemoveWidgetCopy(id));
            DockPanel.SetDock(remove,Dock.Right);actions.Children.Add(remove);
        }
        DockPanel.SetDock(configure,Dock.Right);actions.Children.Add(configure);
        var thumb=new Grid{Name="WidgetCardPreview",ClipToBounds=true,Background=StudioBase};
        var art=StudioGalleryArt(id);
        var image=art as Viewbox??new Viewbox{Stretch=Stretch.Uniform,Child=art};
        image.Margin=new Thickness(13,6,13,6);image.IsHitTestVisible=false;
        thumb.Children.Add(image);body.Children.Add(thumb);
        thumb.Cursor=Cursors.Hand;thumb.ToolTip=L("Открыть настройки","Open widget settings");
        thumb.MouseLeftButtonUp+=(s,e)=>EditWidget(id);
        var card=StudioCard(body,0);card.Tag=id;card.Margin=new Thickness(0,0,12,12);card.Width=280;card.Height=222;card.ClipToBounds=true;card.SizeChanged+=(s,e)=>card.Clip=new RectangleGeometry(new Rect(0,0,card.ActualWidth,card.ActualHeight),14,14);
        InsertLibraryCard(card,id,p.Layout[id].Visible);
        covers[id]=card;desktopCardActions[id]=toggle;desktopCardBadges[id]=badge;SyncStudioCard(id);Filter();
    }
    void CheckLibraryFavorites(){
        const string id="clock";
        var oldFavorites=p.FavoriteWidgetIds;var oldFilter=filter;var oldQuery=search.Text;bool oldVisibility=p.Layout[id].Visible;
        try{
            p.FavoriteWidgetIds=null;search.Clear();p.Layout[id].Visible=false;
            SetLibraryFilter(FavoritesFilter);
            CheckStudio(libraryEmpty.Visibility==Visibility.Visible&&covers[id].Visibility==Visibility.Collapsed&&
                Equals(libraryFilters[FavoritesFilter].Content,L("Понравившиеся","Liked")),"Localized empty Liked filter");
            SetLibraryFilter("Все");
            var button=widgetFavoriteButtons[id];
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(IsWidgetLiked(id)&&!p.Layout[id].Visible&&button.ToolTip!=null&&
                ((System.Windows.Shapes.Path)button.Content).Fill==StudioMint,"Liking uses a visible heart without adding the widget to the desktop");
            libraryFilters[FavoritesFilter].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(filter==FavoritesFilter&&covers[id].Visibility==Visibility.Visible&&covers["weather"].Visibility==Visibility.Collapsed,
                "Liked filter shows only liked widgets, including an unplaced widget");
            search.Text="unmatched-favorites-test";
            CheckStudio(covers[id].Visibility==Visibility.Collapsed,"Search filters liked widgets");
            search.Clear();
            var restored=json.Deserialize<Profile>(json.Serialize(p));
            CheckStudio(restored.FavoriteWidgetIds.SequenceEqual(new[]{id})&&!restored.Layout[id].Visible&&
                json.Deserialize<Profile>("{}").FavoriteWidgetIds.Count==0,"Likes roundtrip through saved profiles independently of placement; old profiles default to none");
            p.Layout[id].Visible=true;Filter();
            CheckStudio(covers[id].Visibility==Visibility.Visible&&IsWidgetLiked(id),"Adding a widget leaves its like intact");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!IsWidgetLiked(id)&&p.Layout[id].Visible&&covers[id].Visibility==Visibility.Collapsed&&
                libraryEmpty.Visibility==Visibility.Visible,"Unliking removes the card from Liked without hiding the desktop widget");
        }finally{
            p.FavoriteWidgetIds=oldFavorites;p.Layout[id].Visible=oldVisibility;
            search.Text=oldQuery;SetLibraryFilter(oldFilter);
        }
    }
    void CheckCompactWidgetCard(){
        var card=covers["music"];
        var visibility=card.Visibility;double originalWidth=card.Width;card.Width=224;
        card.Visibility=Visibility.Visible; // Earlier gallery filter fixtures can collapse this card.
        card.Measure(new Size(card.Width,card.Height));
        card.Arrange(new Rect(0,0,card.Width,card.Height));
        var contents=StudioTestChildren(card).ToArray();
        var preview=contents.OfType<Grid>().Single(x=>x.Name=="WidgetCardPreview");
        var actions=contents.OfType<DockPanel>().Single(x=>x.Name=="WidgetCardActions");
        var buttons=actions.Children.OfType<Button>().ToArray();
        CheckStudio(preview.ActualHeight>=126&&preview.ActualHeight>card.ActualHeight*.55&&preview.Children[0] is Viewbox,
            "Widget artwork gets most of the card and scales to fill its preview; measured "+preview.ActualHeight+" / "+card.ActualHeight);
        CheckStudio(buttons.Any(x=>x.Name=="WidgetDesktopToggle")&&buttons.Any(x=>x.Name=="WidgetCardSettings")&&
            buttons.Length<=3&&buttons.Sum(x=>x.ActualWidth+x.Margin.Left+x.Margin.Right)<=actions.ActualWidth+.5&&
            buttons.All(x=>x.ActualHeight>=32&&x.ActualWidth>=32&&Math.Abs(x.ActualHeight-actions.ActualHeight)<.1&&
                !String.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(x))),
            "Library actions fit one reachable row with accessible names");
        card.Visibility=visibility;card.Width=originalWidth;
        var replicable=covers.First(x=>widgetCopyButtons.ContainsKey(x.Key)).Value;
        var copy=StudioTestChildren(replicable).OfType<Button>().Single(x=>x.Name=="WidgetAddAnother");
        CheckStudio(copy.Parent is DockPanel&&copy.ToolTip!=null&&Equals(copy.Content,L("+ Копия","+ Copy"))&&
            Equals(buttons.Single(x=>x.Name=="WidgetCardSettings").Content,L("Настроить","Edit")),
            "The widget card shows clear action labels without a second full-width row");
    }
    FrameworkElement StudioGalleryArt(string id){
        string kind=WidgetKind(id);
        if(IsCanvasDecoration(id))return new Viewbox{Stretch=Stretch.Uniform,Child=CanvasGalleryArtwork(kind)};
        var slot12Art=Slot12Preview(id,new Placement());if(slot12Art!=null)return new Viewbox{Stretch=Stretch.Uniform,Child=slot12Art};if(kind=="music")return new Viewbox{Stretch=Stretch.Uniform,Child=MusicExample()};
        if(kind=="pulse")return new Viewbox{Stretch=Stretch.Uniform,Child=PulseWidgetPreview(new Placement(),new double?[]{64,42,38,61})};if(WidgetKind(id)=="network")return new Viewbox{Stretch=Stretch.Uniform,Child=NetworkHealthWidgetPreview(new Placement())};if(IsUtilityWidget(id)){
            var box=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            string example=id=="pulse"?"CPU   GPU   RAM":id=="launcher"?"↗  "+L("Открыть","Open"):id=="tasks"?L("☑   Сделано 2 из 4","☑   2 of 4 done"):"▱   85%";
            box.Children.Add(StudioTitle(example,18));
            return new Border{Child=box,CornerRadius=new CornerRadius(10),Background=StudioRail,Padding=new Thickness(10,4,10,4)};
        }
        if(id=="markets"){
            var box=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            box.Children.Add(StudioTitle("USD  ⇄  EUR",22));
            var rates=Label("RUB   ·   BTC   ·   ETH",11,StudioMuted);rates.TextAlignment=TextAlignment.Center;box.Children.Add(rates);
            return new Border{Child=box,CornerRadius=new CornerRadius(10),Background=StudioRail,Padding=new Thickness(10,4,10,4)};
        }
        if(IsMedia(id))return Preview(id,94);
        if(englishUi&&IsNote(id)){
            var note=new StackPanel{Margin=new Thickness(10,4,10,5)};
            note.Children.Add(Label("Today",18,ColorBrush("#493A2C")));note.Children.Add(Label("□  Finish the draft",12,ColorBrush("#493A2C")));
            return new Border{Child=note,Background=ColorBrush("#FFE994"),CornerRadius=new CornerRadius(8)};
        }
        if(IsNote(id))return new Image{Source=Sample("Memo"),Stretch=Stretch.Uniform,Margin=new Thickness(5)};
        var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        string value=kind=="clock"?DateTime.Now.ToString("HH:mm"):kind=="weather"?(String.IsNullOrEmpty(p.Forecast)?"☁  — °C":p.Forecast):kind=="calendar"?DateTime.Now.ToString("dd MMM",UiCulture):"⊞";
        stack.Children.Add(StudioTitle(value,kind=="clock"?37:28));
        if(id=="calendar")stack.Children.Add(Label(L("Пн   Вт   Ср   Чт   Пт   Сб   Вс","Mon  Tue  Wed  Thu  Fri  Sat  Sun"),11,StudioMuted));
        return new Border{Child=stack,Background=StudioRail,CornerRadius=new CornerRadius(12),Padding=new Thickness(16,8,16,8)};
    }
    bool studioFocus;
    System.Windows.Forms.ToolStripMenuItem studioFocusMenu;
    void SetStudioFocus(bool value){
        if(studioFocus==value)return;
        studioFocus=value;
        if(studioFocusMenu!=null)studioFocusMenu.Text=value?L("Вернуть виджеты","Show widgets again"):L("Фокус: скрыть виджеты","Focus: hide widgets");
        UpdateSuppressedWindows();SyncCurrentWaves();
        RefreshLibraryNotice();Tick();UpdatePlayer();SyncDesktop();
        if(refreshPlacementPage!=null)refreshPlacementPage();
    }
    readonly Dictionary<string,Point> layoutDraft=new Dictionary<string,Point>();
    static double LayoutDimension(double actual,double requested,double saved,double fallback){
        foreach(var value in new[]{actual,requested,saved,fallback})if(!Double.IsNaN(value)&&!Double.IsInfinity(value)&&value>0)return value;
        return 1;
    }
    Size LayoutTileSize(string id){
        Size staged;if(layoutSizeDraft.TryGetValue(id,out staged))return staged;
        return LayoutLiveTileSize(id);
    }
    Size LayoutLiveTileSize(string id){
        var pos=p.Layout[id];var tile=tiles[id];var start=StudioStartingSize(id);
        return new Size(Math.Max(tile.MinWidth,LayoutDimension(tile.ActualWidth,tile.Width,pos.Width,start.Width)),
                        Math.Max(tile.MinHeight,LayoutDimension(tile.ActualHeight,tile.Height,pos.Height,start.Height)));
    }
    Point LayoutTilePoint(string id){
        Point at;if(layoutDraft.TryGetValue(id,out at))return layoutPresetHomes.Contains(id)?LiveDisplayWidgetPosition(LayoutTileSize(id),at):at;
        var tile=tiles[id];var pos=p.Layout[id];
        return new Point(Double.IsNaN(tile.Left)?pos.X:tile.Left,Double.IsNaN(tile.Top)?pos.Y:tile.Top);
    }
    Point LayoutPosition(string id,Rect area,double dx,double dy){
        var at=LayoutTilePoint(id);
        return LimitTilePosition(area,LayoutTileSize(id),new Point(at.X+dx,at.Y+dy));
    }
    static Size DesktopMapSize(Rect area){
        double scale=720/Math.Max(area.Width,area.Height);
        return new Size(area.Width*scale,area.Height*scale);
    }
    static readonly Lazy<ControlTemplate> DesktopMapButton=new Lazy<ControlTemplate>(()=>(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid Background='Transparent' ClipToBounds='True'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Stretch'/><Border Name='edge' IsHitTestVisible='False' BorderThickness='1.5' BorderBrush='{TemplateBinding BorderBrush}' Opacity='0'/></Grid><ControlTemplate.Triggers><Trigger Property='Selector.IsSelected' Value='True'><Setter TargetName='edge' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.8'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>"));
    static Rect DesktopMapSourceViewbox(FrameworkElement source,Size fallback){
        var rendered=source.RenderSize;
        if(rendered.Width<=0||rendered.Height<=0)return new Rect(new Point(),fallback);
        // VisualBrush renders the source's layout transform, but RenderSize is in local coordinates.
        // Match the transformed frame so a custom widget scale isn't applied a second time on the map.
        return source.LayoutTransform.TransformBounds(new Rect(new Point(),rendered));
    }
    void PaintDesktopMapWidget(Button button,string id,Canvas map,Rect area){
        var size=LayoutTileSize(id);var tile=tiles[id];var source=(Border)tile.Content;
        if(!tile.IsVisible&&(source.RenderSize.Width<=0||source.RenderSize.Height<=0)){
            // Lay out a widget hidden by Focus or the test harness without opening its Window.
            source.Measure(size);source.Arrange(new Rect(new Point(),size));
        }
        var preview=(Border)button.Content;var live=preview.Background as VisualBrush;
        if(live==null){live=new VisualBrush(source){AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};preview.Background=live;}
        var viewport=DesktopMapSourceViewbox(source,size);
        if(live.Viewbox!=viewport)live.Viewbox=viewport;
        var bounds=DesktopMapWidgetBounds(area,new Size(map.Width,map.Height),LayoutTilePoint(id),size);
        button.Width=bounds.Width;button.Height=bounds.Height;
        Canvas.SetLeft(button,bounds.Left);Canvas.SetTop(button,bounds.Top);
        bool selected=layoutSelection.Contains(id);
        button.BorderBrush=selected?StudioMint:DesktopAnyPending(id)?ColorBrush("#FFD290"):StudioEdge;
        button.SetValue(Selector.IsSelectedProperty,selected||DesktopAnyPending(id));
        System.Windows.Automation.AutomationProperties.SetItemStatus(button,selected?L("Выбран","Selected"):"");
    }
    bool SetLayoutDraft(string id,Point position){
        if(!DesktopWidgetCanArrange(id))return false;
        layoutPresetHomes.Remove(id);
        var pos=p.Layout[id];
        var tile=tiles[id];double x=Double.IsNaN(tile.Left)?pos.X:tile.Left,y=Double.IsNaN(tile.Top)?pos.Y:tile.Top;
        if(Math.Abs(x-position.X)<.0001&&Math.Abs(y-position.Y)<.0001)return layoutDraft.Remove(id);
        layoutDraft[id]=position;return true;
    }
    void CommitLayoutDraft(){
        try{
            var additions=layoutAddedDraft.ToArray();
            bool restoreHomes=layoutPresetHomes.Count>0;
            var pending=layoutDraft.Keys.Union(layoutSizeDraft.Keys).Union(additions).ToArray();
            foreach(string id in pending){
                if(!DesktopWidgetCanArrange(id))continue;
                var pos=p.Layout[id];var tile=tiles[id];
                Point point;if(layoutDraft.TryGetValue(id,out point)){pos.X=point.X;pos.Y=point.Y;if(!layoutPresetHomes.Contains(id)){tile.Left=pos.X;tile.Top=pos.Y;}}
                Size size;if(layoutSizeDraft.TryGetValue(id,out size)){
                    if(WidgetKind(id)=="pulse"&&PulseUsesAnyFit(pos)){
                        MakePulseSizeManual(pos);
                        var shell=tile.Content as Border;if(shell!=null)shell.Padding=new Thickness(20,12,20,14);
                    }
                    tile.SizeToContent=SizeToContent.Manual;pos.Width=tile.Width=Math.Max(tile.MinWidth,size.Width);
                    pos.Height=tile.Height=Math.Max(tile.MinHeight,size.Height);
                }
            }
            bool changedBackdrop=layoutWallpaperDraft!=null;
            var oldBackdrop=p.StudioSelectedWallpaper;
            if(changedBackdrop)SetMapBackdrop(layoutWallpaperDraft);
            if(restoreHomes)RefreshDisplayWidgetPositions(false);
            RevealReadyLayoutWidgets(additions);
            if((pending.Length>0||changedBackdrop)&&SaveProfile()&&changedBackdrop)RemoveUnreferencedWallpaper(oldBackdrop);
        }finally{ClearDesktopDraft();}
    }
    string RememberLayout(string name,bool withWallpaper=false,string replace=null,PresetArtworkCapture preparedSnapshot=null,bool committedOnly=false){
        name=(name??"").Trim();
        var error=ValidateWallpaperLayoutName(name,replace,replace==null);
        if(error!=null)return error;
        if(replace!=null&&!String.Equals(replace,name,StringComparison.Ordinal))
            return L("Сначала выберите раскладку для обновления.","Select the layout to update first.");
        var snapshot=p.Layout.Where(entry=>(committedOnly?entry.Value.Visible:DesktopMapVisible(entry.Key))&&tiles.ContainsKey(entry.Key)).ToDictionary(entry=>entry.Key,entry=>{
            var home=new Point(entry.Value.X,entry.Value.Y);
            Point d; if(committedOnly||!layoutDraft.TryGetValue(entry.Key,out d))d=home;
            Size size=default(Size);bool staged=!committedOnly&&layoutSizeDraft.TryGetValue(entry.Key,out size);
            return new StudioCoordinate{X=d.X,Y=d.Y,Width=staged?size.Width:entry.Value.Width,Height=staged?size.Height:entry.Value.Height};
        });
        if(snapshot.Count==0&&!withWallpaper)return L("Нет виджетов для сохранения.","There are no widgets to save.");
        var engineProject=withWallpaper&&preparedSnapshot!=null?preparedSnapshot.EngineProject:null;
        var wallpaper=withWallpaper?(preparedSnapshot==null?CaptureMapBackdrop():preparedSnapshot.Key):null;
        if(withWallpaper&&(wallpaper==null||snapshot.Count==0&&wallpaper==NeutralLayoutKey))
            return L("Фон не готов. Обновите обои или выберите фон из библиотеки.","The backdrop isn't ready. Refresh the wallpaper or pick one from the library.");
        return WriteWallpaperLayout(replace,name,snapshot,wallpaper,engineProject);
    }
    bool PreviewLayout(string name,Rect area){
        Dictionary<string,StudioCoordinate> saved;
        if(!p.LayoutPresets.TryGetValue(name,out saved)||saved==null)return false;
        ClearDesktopDraft();
        string key;if(WallpaperPresetKeys.TryGetValue(name,out key)&&(key==NeutralLayoutKey||FindWallpaperCard(key)!=null||ReadSavedBackdrop(folder,key)!=null))layoutWallpaperDraft=key;
        foreach(var item in saved){
            Placement pos;Window tile;
            if(item.Value==null||!p.Layout.TryGetValue(item.Key,out pos)||!tiles.TryGetValue(item.Key,out tile)||pos.Locked)continue;if(!pos.Visible&&!StageWidgetOnMap(item.Key))continue;
            double x=item.Value.X,y=item.Value.Y;
            if(!(Math.Abs(x)<=1000000&&Math.Abs(y)<=1000000))continue;
            if(ValidDesktopDimension(item.Value.Width)&&ValidDesktopDimension(item.Value.Height))SetDesktopSizeDraft(item.Key,new Size(item.Value.Width,item.Value.Height));
            if(Math.Abs(pos.X-x)>.0001||Math.Abs(pos.Y-y)>.0001){
                // Project the preview onto a connected screen without overwriting the saved home.
                layoutDraft[item.Key]=new Point(x,y);layoutPresetHomes.Add(item.Key);
            }
        }
        return true;
    }
    static Rect RealLayoutBounds(){return new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,Math.Max(1,SystemParameters.VirtualScreenWidth),Math.Max(1,SystemParameters.VirtualScreenHeight));}
    static Brush LayoutWallpaper(bool actual){
        if(actual)try{var path=LocalWallpaperFile();if(path!=null)return new ImageBrush(Still(path,1200)){Stretch=Stretch.UniformToFill};}catch(Exception){}
        return StudioNeutral;
    }
    void SetDesktopMapRail(bool expanded){
        var rail=home.Children.OfType<Border>().FirstOrDefault(b=>b.Name=="SlotNavigationStrip");
        if(rail!=null)rail.Visibility=ShowIf(!expanded);
    }
    StackPanel NewWallpaperPresetForm(TextBox nameBox,Action<bool> save){
        var form=new StackPanel{Name="NewWallpaperPresetForm",Margin=new Thickness(0,7,0,3)};
        var caption=L("Имя нового пресета","New preset name");
        form.Children.Add(Label(caption,11,StudioMuted));
        nameBox.Name="NewWallpaperPresetName";
        nameBox.Margin=new Thickness(0,3,0,3);
        nameBox.MaxLength=32;
        System.Windows.Automation.AutomationProperties.SetName(nameBox,caption);
        form.Children.Add(nameBox);
        var attach=Option(form,L("С обоями","Include wallpaper"),false);
        attach.Name="NewWallpaperPresetIncludesWallpaper";
        attach.ToolTip=L("Пресет запомнит текущий фон схемы или обои рабочего стола.","Keep the current map backdrop or desktop wallpaper in this preset.");
        Action submit=()=>{if(form.IsEnabled&&!String.IsNullOrWhiteSpace(nameBox.Text))save(attach.IsChecked==true);};
        var button=StudioButton(L("Сохранить пресет","Save preset"),submit,true);
        button.Name="SaveWallpaperPreset";
        button.HorizontalAlignment=HorizontalAlignment.Stretch;
        button.IsEnabled=!String.IsNullOrWhiteSpace(nameBox.Text);
        nameBox.TextChanged+=(sender,args)=>button.IsEnabled=!String.IsNullOrWhiteSpace(nameBox.Text);
        nameBox.KeyDown+=(sender,args)=>{
            if(args.Key!=Key.Enter||Keyboard.Modifiers!=ModifierKeys.None)return;
            args.Handled=true;submit();
        };
        form.Children.Add(button);
        return form;
    }
    void CheckNewWallpaperPresetForm(){
        var nameBox=new TextBox();
        var submissions=new List<bool>();
        var form=NewWallpaperPresetForm(nameBox,submissions.Add);
        var button=form.Children.OfType<Button>().Single();
        var attach=form.Children.OfType<CheckBox>().Single();
        CheckStudio(!button.IsEnabled&&button.Name=="SaveWallpaperPreset"&&
            !String.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(nameBox)),
            "New preset exposes one labelled save action and requires a name");
        nameBox.Text="Fixture";
        bool enabled=button.IsEnabled;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        attach.IsChecked=true;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(enabled&&submissions.SequenceEqual(new[]{false,true}),"Preset save uses the explicit wallpaper checkbox");
    }
    void ShowStudioPlacements(){
        if(editor!=null)editor.Close();
        var page=new DockPanel{Margin=new Thickness(24,0,14,13)};var title=StudioTitle(SectionName("Мои виджеты"),31);
        var layoutTitle=new DockPanel();var overview=StudioButton(L("К обзору","Overview"),ShowSlotHome);overview.Name="SlotMapOverview";
        DockPanel.SetDock(overview,Dock.Right);layoutTitle.Children.Add(overview);layoutTitle.Children.Add(title);
        DockPanel.SetDock(layoutTitle,Dock.Top);page.Children.Add(layoutTitle);
        var desc=Label(L("Перетаскивайте виджеты на схеме.","Drag widgets on the map."),13,StudioMuted);desc.Margin=new Thickness(0,3,0,9);DockPanel.SetDock(desc,Dock.Top);page.Children.Add(desc);
        Action refreshWallpaperReturn;
        var wallpaperReturn=BuildDesktopMapWallpaperReturn(out refreshWallpaperReturn);
        DockPanel.SetDock(wallpaperReturn,Dock.Top);page.Children.Add(wallpaperReturn);
        var toolbar=new WrapPanel{Name="DesktopGridToolbar",Margin=new Thickness(0,0,0,6)};
        DockPanel.SetDock(toolbar,Dock.Top);page.Children.Add(toolbar);
        var toolsPanel=new StackPanel{Name="DesktopMapAdvancedTools"};
        var feedback=Label("",12,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;feedback.Margin=new Thickness(0,0,0,6);
        DockPanel.SetDock(toolsPanel,Dock.Top);page.Children.Add(toolsPanel);
        var mapOptions=new WrapPanel{Margin=new Thickness(0,0,0,2)};
        var arrangementTools=new WrapPanel{Name="DesktopArrangementCommands",Margin=new Thickness(0,0,0,2)};
        toolsPanel.Children.Add(mapOptions);
        var arrangeBar=new StackPanel{Name="DesktopArrangementBar"};
        var reference=Label("",12,StudioText);reference.TextWrapping=TextWrapping.Wrap;reference.Margin=new Thickness(1,2,0,3);
        arrangeBar.Children.Add(reference);arrangeBar.Children.Add(arrangementTools);
        DockPanel.SetDock(arrangeBar,Dock.Top);page.Children.Add(arrangeBar);
        DockPanel.SetDock(feedback,Dock.Top);page.Children.Add(feedback);
        var sideBody=new DockPanel();var side=StudioCard(sideBody,12);side.Name="DesktopMapSidebar";side.Width=244;side.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(side,Dock.Right);page.Children.Add(side);
        var tabs=new UniformGrid{Name="DesktopMapSidebarTabs",Columns=3,Margin=new Thickness(0,0,0,9)};
        DockPanel.SetDock(tabs,Dock.Top);sideBody.Children.Add(tabs);
        var paneGrid=new Grid();sideBody.Children.Add(paneGrid);
        var controls=new StackPanel();
        var right=new StackPanel();
        var widgetScroll=new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var backdropScroll=new ScrollViewer{Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var presetBox=new StackPanel();
        var layoutScroll=new ScrollViewer{Content=presetBox,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var panes=new[]{widgetScroll,layoutScroll,backdropScroll};
        foreach(var pane in panes)paneGrid.Children.Add(pane);
        Action<int> selectPane=index=>{
            layoutSidebarSection=index;
            for(int i=0;i<panes.Length;i++){
                panes[i].Visibility=ShowIf(i==index);
                if(i<tabs.Children.Count){var tab=(Button)tabs.Children[i];tab.Background=i==index?StudioSelected:StudioPanel;
                    System.Windows.Automation.AutomationProperties.SetItemStatus(tab,i==index?L("Открыто","Selected"):"");}
            }
        };
        var sideLabels=new[]{L("Виджеты","Widgets"),L("Раскладки","Layouts"),L("Фон","Backdrop")};
        for(int i=0;i<sideLabels.Length;i++){
            int index=i;
            var tab=StudioButton(sideLabels[i],()=>selectPane(index));tab.Padding=new Thickness(3,5,3,5);tab.Margin=new Thickness(0,0,3,0);
            tabs.Children.Add(tab);
        }
        selectPane(layoutSidebarSection);
        Action draw=null;Action updateSelection=null;Action updateIconLayerOrder=null;
        var area=RealLayoutBounds();var mapSize=DesktopMapSize(area);
        var map=new Canvas{Name="DesktopWidgetMap",Width=mapSize.Width,Height=mapSize.Height,Background=StudioNeutral,ClipToBounds=true};
        var backdropLayer=new Border{Name="DesktopMapBackdrop",Width=mapSize.Width,Height=mapSize.Height,IsHitTestVisible=false};
        var desktopIconsLayer=new Canvas{Name="DesktopMapIconsLayer",Width=mapSize.Width,Height=mapSize.Height,
            IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        var backdropSource=Label("",11,StudioMuted);backdropSource.Name="DesktopWallpaperSourceLabel";
        Button myDesktopWallpaper=null,neutralDesktopWallpaper=null;
        Action paintBackdrop=()=>{
            PaintWallpaperMap(backdropLayer,backdropSource);
            string key=CurrentLayoutBackdrop;
            if(myDesktopWallpaper!=null){
                bool selected=String.IsNullOrEmpty(key);
                myDesktopWallpaper.Background=selected?StudioSelected:StudioPanel;
                System.Windows.Automation.AutomationProperties.SetItemStatus(myDesktopWallpaper,selected?L("Выбрано","Selected"):"");
            }
            if(neutralDesktopWallpaper!=null){
                bool selected=key==NeutralLayoutKey;
                neutralDesktopWallpaper.Background=selected?StudioSelected:StudioPanel;
                System.Windows.Automation.AutomationProperties.SetItemStatus(neutralDesktopWallpaper,selected?L("Выбрано","Selected"):"");
            }
        };
        double mapVisualScale=1;
        var grid=new Border{Name="DesktopMapGrid",Width=mapSize.Width,Height=mapSize.Height,IsHitTestVisible=false};
        Action paintGrid=()=>{grid.Visibility=ShowIf(layoutShowGrid);if(layoutShowGrid)grid.Background=DesktopGridInk(mapSize,area,layoutGridStep,mapVisualScale);};
        var guideLayer=new Canvas{Name="DesktopSnapGuides",Width=mapSize.Width,Height=mapSize.Height,IsHitTestVisible=false};
        var guideX=new System.Windows.Shapes.Line{Stroke=ColorBrush("#FFD290"),IsHitTestVisible=false};
        var guideY=new System.Windows.Shapes.Line{Stroke=ColorBrush("#FFD290"),IsHitTestVisible=false};
        guideLayer.Children.Add(guideX);guideLayer.Children.Add(guideY);
        Action<Point?> showGuides=at=>{
            bool vertical=at.HasValue&&!Double.IsNaN(at.Value.X),horizontal=at.HasValue&&!Double.IsNaN(at.Value.Y);
            guideX.Visibility=ShowIf(vertical);guideY.Visibility=ShowIf(horizontal);
            var coordinateScale=mapSize.Width/area.Width;double line=1.5/Math.Max(.07,mapVisualScale);
            guideX.StrokeThickness=guideY.StrokeThickness=line;
            if(vertical){guideX.X1=guideX.X2=(at.Value.X-area.Left)*coordinateScale;guideX.Y1=0;guideX.Y2=mapSize.Height;}
            if(horizontal){guideY.Y1=guideY.Y2=(at.Value.Y-area.Top)*coordinateScale;guideY.X1=0;guideY.X2=mapSize.Width;}
        };
        showGuides(null);
        var expand=StudioButton("",()=>{});
        expand.Name="DesktopMapExpand";toolbar.Children.Add(expand);
        Action expanded=()=>{
            side.Visibility=ShowIf(!layoutExpanded);if(studioSection=="Мои виджеты")SetDesktopMapRail(layoutExpanded);
            expand.Content=layoutExpanded?L("Свернуть схему","Collapse map"):L("Развернуть схему","Expand map");
            System.Windows.Automation.AutomationProperties.SetName(expand,expand.Content.ToString());
        };
        expand.Click+=(sender,args)=>{layoutExpanded=!layoutExpanded;expanded();};expanded();
        Action<double> setZoom=null;
        var minus=StudioButton("−",()=>setZoom(layoutMapZoom/1.24));minus.Name="DesktopMapZoomOut";
        var fitMap=StudioButton(L("Вписать","Fit"),()=>setZoom(1));fitMap.Name="DesktopMapZoomFit";
        var plus=StudioButton("+",()=>setZoom(layoutMapZoom*1.24));plus.Name="DesktopMapZoomIn";
        System.Windows.Automation.AutomationProperties.SetName(minus,L("Уменьшить схему","Zoom out"));
        System.Windows.Automation.AutomationProperties.SetName(plus,L("Увеличить схему","Zoom in"));
        foreach(var zoomButton in new[]{minus,fitMap,plus}){zoomButton.MinHeight=29;zoomButton.Padding=new Thickness(7,3,7,3);toolbar.Children.Add(zoomButton);}
        var zoomText=Label("",11,StudioMuted);zoomText.Name="DesktopMapZoomLevel";zoomText.VerticalAlignment=VerticalAlignment.Center;
        zoomText.Margin=new Thickness(1,0,9,0);toolbar.Children.Add(zoomText);
        Action zoomControls=()=>{
            zoomText.Text=Math.Round(layoutMapZoom*100).ToString("0")+"%";
            minus.IsEnabled=layoutMapZoom>.68;plus.IsEnabled=layoutMapZoom<5.99;fitMap.IsEnabled=Math.Abs(layoutMapZoom-1)>.001;
        };zoomControls();
        var tools=StudioButton("",()=>{});tools.Name="DesktopMapToolsToggle";
        toolbar.Children.Add(tools);
        Action<bool> showTools=visible=>{
            toolsPanel.Visibility=ShowIf(visible);
            tools.Content=visible?L("Скрыть инструменты","Hide tools"):L("Инструменты","Tools");
            tools.Background=visible?StudioSelected:StudioPanel;
            System.Windows.Automation.AutomationProperties.SetName(tools,tools.Content.ToString());
        };
        tools.Click+=(sender,args)=>showTools(toolsPanel.Visibility!=Visibility.Visible);
        showTools(false);
        var icons=StudioButton("",()=>{});icons.Name="DesktopMapIconsToggle";toolbar.Children.Add(icons);
        string iconHint=L("\u0422\u043e\u043b\u044c\u043a\u043e \u0432 \u043f\u0440\u0435\u0434\u043f\u0440\u043e\u0441\u043c\u043e\u0442\u0440\u0435. \u0417\u043d\u0430\u0447\u043a\u0438 Windows \u043d\u0435 \u043f\u0435\u0440\u0435\u043c\u0435\u0449\u0430\u044e\u0442\u0441\u044f.", "Preview only; does not move Windows desktop icons.");
        Action<bool> showIcons=enabled=>{
            desktopMapShowIcons=enabled;
            icons.Content=enabled?L("\u0421\u043a\u0440\u044b\u0442\u044c \u0438\u043a\u043e\u043d\u043a\u0438","Hide icons"):L("\u041f\u043e\u043a\u0430\u0437\u0430\u0442\u044c \u0438\u043a\u043e\u043d\u043a\u0438","Show icons");
            icons.Background=enabled?StudioSelected:StudioPanel;
            System.Windows.Automation.AutomationProperties.SetName(icons,icons.Content.ToString());
            desktopIconsLayer.Visibility=ShowIf(enabled);icons.ToolTip=iconHint;if(updateIconLayerOrder!=null)updateIconLayerOrder();
            if(enabled&&(page.IsLoaded||IsDesignSelfTest))LoadDesktopPreviewIcons(desktopIconsLayer,snapshot=>{
                PaintDesktopPreviewIcons(desktopIconsLayer,snapshot);
                if(snapshot==null)icons.ToolTip=L("\u041d\u0435 \u0443\u0434\u0430\u043b\u043e\u0441\u044c \u043f\u0440\u043e\u0447\u0438\u0442\u0430\u0442\u044c \u0437\u043d\u0430\u0447\u043a\u0438 Windows. \u0412\u044b\u043a\u043b\u044e\u0447\u0438\u0442\u0435 \u0438 \u0432\u043a\u043b\u044e\u0447\u0438\u0442\u0435 \u0438\u0445 \u0441\u043d\u043e\u0432\u0430.","Could not read Windows desktop icons. Toggle off and back on to retry.");
            });
            else if(!enabled){System.Threading.Interlocked.Increment(ref desktopMapIconRequest);desktopIconsLayer.Children.Clear();}
        };
        icons.Click+=(sender,args)=>showIcons(!desktopMapShowIcons);
        page.Loaded+=(sender,args)=>{if(desktopMapShowIcons&&!IsDesignSelfTest)showIcons(true);};
        page.Unloaded+=(sender,args)=>{System.Threading.Interlocked.Increment(ref desktopMapIconRequest);desktopIconsLayer.Children.Clear();};
        showIcons(desktopMapShowIcons);
        var toggles=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(1,2,4,0)};mapOptions.Children.Add(toggles);
        var visibleGrid=Option(toggles,L("Сетка","Grid"),layoutShowGrid);visibleGrid.Name="DesktopGridVisible";visibleGrid.Margin=new Thickness(0,2,8,2);
        var snap=Option(toggles,L("К сетке","Grid snap"),layoutSnapGrid);snap.Name="DesktopGridMagnet";snap.Margin=new Thickness(0,2,8,2);
        snap.ToolTip=L("Привязывает к сетке при перетаскивании, даже если линии скрыты","Snap to the grid when dragging, even if lines are hidden");
        var edges=Option(toggles,L("К краям","Edge snap"),layoutSnapEdges);edges.Name="DesktopEdgeMagnet";edges.Margin=new Thickness(0,2,8,2);
        edges.ToolTip=L("Привязывает к краям виджетов и мониторов; линии показывают точное совпадение",
            "Snap to widget and monitor edges; guide lines show exact alignment");
        edges.Checked+=(s,e)=>{layoutSnapEdges=p.DesktopSnapEdges=true;Save();};edges.Unchecked+=(s,e)=>{layoutSnapEdges=p.DesktopSnapEdges=false;Save();showGuides(null);};
        visibleGrid.Checked+=(s,e)=>{layoutShowGrid=true;paintGrid();};visibleGrid.Unchecked+=(s,e)=>{layoutShowGrid=false;paintGrid();};
        snap.Checked+=(s,e)=>{layoutSnapGrid=p.DesktopSnapGrid=true;Save();};snap.Unchecked+=(s,e)=>{layoutSnapGrid=p.DesktopSnapGrid=false;Save();};
        var steps=new[]{8,16,24,32,64};
        var stepChoice=new ComboBox{Name="DesktopGridStep",ItemsSource=steps,SelectedItem=layoutGridStep,Width=76,MinHeight=27,Margin=new Thickness(0,4,7,3),ToolTip=L("Шаг сетки","Grid spacing")};
        System.Windows.Automation.AutomationProperties.SetName(stepChoice,L("Шаг сетки в пикселях","Grid spacing in pixels"));
        stepChoice.SelectionChanged+=(sender,args)=>{if(stepChoice.SelectedItem is int){layoutGridStep=(int)stepChoice.SelectedItem;paintGrid();}};
        mapOptions.Children.Add(stepChoice);paintGrid();
        var buttons=new Dictionary<string,Button>();
        string arrangementError="";
        foreach(var item in new[]{
            new[]{"snap",L("К сетке","Snap now"),L("Привязать каждый выбранный виджет к сетке","Snap every selected widget to the grid")},
            new[]{"left",L("По левому краю","Align left"),L("Выровнять по левому краю первого выбранного","Align to the first selected widget’s left edge")},
            new[]{"top",L("По верхнему краю","Align top"),L("Выровнять по верхнему краю первого выбранного","Align to the first selected widget’s top edge")},
            new[]{"size",L("Размер как у первого","Match first size"),L("Скопировать ширину и высоту первого выбранного виджета","Copy the first selected widget’s width and height")},
            new[]{"width",L("Равная ширина","Equal widths"),L("Сделать ширину одинаковой","Make selected widgets equally wide")},
            new[]{"height",L("Равная высота","Equal heights"),L("Сделать высоту одинаковой","Make selected widgets equally tall")},
            new[]{"space-x",L("Равные интервалы ↔","Equal gaps ↔"),L("Распределить по горизонтали","Distribute horizontally")},
            new[]{"space-y",L("Равные интервалы ↕","Equal gaps ↕"),L("Распределить по вертикали","Distribute vertically")}
        }){
            string command=item[0];
            var tool=StudioButton(item[1],()=>{
                arrangementError=ApplyDesktopGridCommand(command,area)==0?
                    L("Не удалось: проверьте допустимые размеры или положение виджетов.","Cannot arrange: check the widgets’ size or position limits."):"";
                updateSelection();
            });
            tool.Name="DesktopGridCommand_"+command.Replace('-','_');tool.ToolTip=item[2];
            tool.Padding=new Thickness(8,3,8,3);tool.MinHeight=30;
            if(command=="snap"||command=="width"||command=="height")mapOptions.Children.Add(tool);else arrangementTools.Children.Add(tool);
            buttons[command]=tool;
        }
        var pickAll=StudioButton(L("Выбрать все","Select all"),()=>{foreach(var key in tiles.Keys)SetDesktopSelection(key,true);updateSelection();});
        pickAll.Name="DesktopGridSelectAll";toolbar.Children.Add(pickAll);
        var unselect=StudioButton(L("Снять выбор","Clear selection"),()=>{layoutSelection.Clear();arrangementError="";updateSelection();});
        unselect.Name="DesktopGridClearSelection";arrangementTools.Children.Add(unselect);
        var exactSize=new WrapPanel{Name="DesktopExactSize",Margin=new Thickness(0,0,0,3)};
        var widthName=L("Ширина","Width");var heightName=L("Высота","Height");
        var exactWidth=new TextBox{Name="DesktopExactWidth",Width=62,MinHeight=27,MaxLength=10,Margin=new Thickness(0,0,8,0),
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip=widthName};
        var exactHeight=new TextBox{Name="DesktopExactHeight",Width=62,MinHeight=27,MaxLength=10,Margin=new Thickness(0,0,8,0),
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip=heightName};
        System.Windows.Automation.AutomationProperties.SetName(exactWidth,widthName);
        System.Windows.Automation.AutomationProperties.SetName(exactHeight,heightName);
        var dimLabel=Label(widthName,12,StudioMuted);dimLabel.VerticalAlignment=VerticalAlignment.Center;dimLabel.Margin=new Thickness(1,0,5,0);
        exactSize.Children.Add(dimLabel);exactSize.Children.Add(exactWidth);
        dimLabel=Label(heightName,12,StudioMuted);dimLabel.VerticalAlignment=VerticalAlignment.Center;dimLabel.Margin=new Thickness(0,0,5,0);
        exactSize.Children.Add(dimLabel);exactSize.Children.Add(exactHeight);
        Action stageSize=()=>{
            double width,height;
            if(!TryDesktopDimension(exactWidth.Text,out width)||!TryDesktopDimension(exactHeight.Text,out height)){
                feedback.Text=L("Введите положительные числа в обоих полях.","Enter positive numbers in both fields.");return;
            }
            if(ApplyDesktopGroupSize(layoutSelection.Where(DesktopWidgetCanArrange).ToArray(),area,width,height)==0){
                feedback.Text=L("Не все выбранные виджеты поддерживают этот размер.","Not all selected widgets support this size.");return;
            }
            arrangementError="";updateSelection();
        };
        var exact=StudioButton(L("Задать размер","Set size"),stageSize);exact.Name="DesktopExactSizeStage";
        exact.Padding=new Thickness(8,3,8,3);exact.MinHeight=29;exactSize.Children.Add(exact);
        foreach(var field in new[]{exactWidth,exactHeight})
            field.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter){args.Handled=true;stageSize();}};
        arrangeBar.Children.Add(exactSize);
        var apply=StudioButton(L("Применить раскладку","Apply layout"),()=>{CommitLayoutDraft();arrangementError="";draw();},true);
        apply.Name="DesktopMapApply";
        var cancel=StudioButton(L("Сбросить","Discard"),()=>{ClearDesktopDraft();arrangementError="";draw();});cancel.Name="DesktopMapDiscard";
        toolbar.Children.Add(apply);toolbar.Children.Add(cancel);
        controls.Children.Add(StudioTitle(L("Фон схемы","Map backdrop"),14));controls.Children.Add(backdropSource);
        backdropSource.TextWrapping=TextWrapping.Wrap;
        var sourceActions=new WrapPanel{Margin=new Thickness(0,3,0,3)};
        var follow=StudioButton(L("Мои обои","My wallpaper"),async ()=>{
            layoutWallpaperDraft=String.IsNullOrEmpty(p.StudioSelectedWallpaper)&&!p.StudioNeutralLayout?null:"";draw();
            await LoadMapDesktopArtwork(true,()=>{if(studioSection=="Мои виджеты")paintBackdrop();});
        });
        follow.Name="DesktopMapFollowWallpaper";follow.ToolTip=L("Загрузить превью из Wallpaper Engine или фон Windows","Load the Wallpaper Engine preview or Windows wallpaper");
        myDesktopWallpaper=follow;sourceActions.Children.Add(follow);
        neutralDesktopWallpaper=StudioButton(L("Без фона","Neutral"),()=>{layoutWallpaperDraft=p.StudioNeutralLayout?null:NeutralLayoutKey;draw();});
        neutralDesktopWallpaper.Name="DesktopMapNeutralWallpaper";sourceActions.Children.Add(neutralDesktopWallpaper);
        controls.Children.Add(sourceActions);
        controls.Children.Add(StudioButton(L("Библиотека обоев","Wallpaper library"),ShowWallpaperLibrary));
        controls.Children.Add(BuildWallpaperFitPanel(()=>{if(draw!=null)draw();}));
        presetBox.Children.Add(StudioTitle(L("Мои пресеты","My presets"),17));
        var presetHelp=Label(L("Сохраняются текущие размеры и позиции, включая изменения на схеме.","Saves the current sizes and positions, including changes on the map."),11,StudioMuted);
        presetHelp.TextWrapping=TextWrapping.Wrap;presetBox.Children.Add(presetHelp);
        var presetMessage=Label("",12,StudioMuted);presetMessage.TextWrapping=TextWrapping.Wrap;
        var presetSelector=new ComboBox{Margin=new Thickness(0,5,0,2),MinHeight=27,ToolTip=L("Сохранённые варианты","Saved layouts")};presetBox.Children.Add(presetSelector);
        Action fillPresets=()=>{var selected=presetSelector.SelectedItem;presetSelector.ItemsSource=p.LayoutPresets.Keys.OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
            if(selected!=null)presetSelector.SelectedItem=selected;};
        var attachmentLabel=Label("",11,StudioMuted);attachmentLabel.TextWrapping=TextWrapping.Wrap;presetBox.Children.Add(attachmentLabel);
        Action describePreset=()=>{
            var name=presetSelector.SelectedItem as string;
            Dictionary<string,StudioCoordinate> entries;
            if(name==null||!p.LayoutPresets.TryGetValue(name,out entries)){attachmentLabel.Text="";return;}
            string backdrop;WallpaperPresetKeys.TryGetValue(name,out backdrop);
            var description=String.IsNullOrEmpty(backdrop)?L("без обоев","without wallpaper"):
                backdrop==NeutralLayoutKey?L("нейтральный фон схемы","neutral map backdrop"):
                Slot12PresetUsesEngine(name)?L("живые обои","live wallpaper"):L("с обоями","with wallpaper");
            attachmentLabel.Text=String.Format(L("Виджетов: {0} · {1}","Widgets: {0} · {1}"),entries==null?0:entries.Count,description);
        };
        presetSelector.SelectionChanged+=(sender,args)=>describePreset();
        fillPresets();var restore=StudioButton(L("Предпросмотр раскладки","Preview layout"),()=>{
            if(presetSelector.SelectedItem==null){presetMessage.Text=L("Выберите раскладку.","Select a layout.");return;}
            if(PreviewLayout((string)presetSelector.SelectedItem,RealLayoutBounds())){draw();presetMessage.Text=L("Проверьте позиции и нажмите «Применить».","Review the positions, then click Apply layout.");}
        });presetBox.Children.Add(restore);
        var applyPresetActions=new WrapPanel();
        Action<bool> useWallpaper=async withLayout=>{
            var name=presetSelector.SelectedItem as string;
            if(!CanApplySlot12PresetWallpaper(name)){
                presetMessage.Text=L("Выбери раскладку, сохранённую с обоями.","Select a layout saved with wallpaper.");return;
            }
            if(IsDesignPreview){presetMessage.Text=L("Проверка без смены обоев.","Test without changing wallpaper.");return;}
            applyPresetActions.IsEnabled=false;
            try{
                var result=await ApplySlot12PresetWallpaper(name);
                presetMessage.Text=WallpaperInstallMessage(result,Slot12PresetUsesEngine(name));
                if(result.Success&&withLayout&&PreviewLayout(name,RealLayoutBounds())){CommitLayoutDraft();draw();}
                RememberSlotWallpaperResult(result,null,name);
            }catch(Exception){presetMessage.Text=L("Не удалось применить сохранённые обои.","Couldn't apply the saved wallpaper.");}
            finally{applyPresetActions.IsEnabled=true;}
        };
        var wallpaperOnly=StudioButton(L("Только обои","Wallpaper only"),()=>useWallpaper(false));
        var wallpaperAndLayout=StudioButton(L("Обои и раскладку","Wallpaper and layout"),()=>useWallpaper(true));
        wallpaperOnly.Name="Slot12ApplyWallpaperOnly";wallpaperAndLayout.Name="Slot12ApplyPairedPreset";
        applyPresetActions.Children.Add(wallpaperOnly);applyPresetActions.Children.Add(wallpaperAndLayout);
        presetBox.Children.Add(applyPresetActions);
        var nameBox=new TextBox();
        StackPanel presetSave=null;
        bool savingPreset=false;
        Action<bool,bool> persistPreset=async (attach,replace)=>{
            if(savingPreset)return;
            var name=replace?presetSelector.SelectedItem as string:nameBox.Text.Trim();
            if(name==null)return;
            var error=ValidateWallpaperLayoutName(name,replace?name:null,!replace);
            if(error!=null){presetMessage.Text=error;return;}
            savingPreset=true;presetSave.IsEnabled=false;PresetArtworkCapture prepared=null;
            try{
                if(attach&&String.IsNullOrEmpty(CurrentLayoutBackdrop)&&!IsDesignPreview&&!IsDesignSelfTest){
                    if(fullscreenPaused){presetMessage.Text=L("Выйди из полноэкранного режима, чтобы сохранить обои.","Leave full screen to capture the wallpaper.");return;}
                    presetMessage.Text=L("Считываю текущие обои…","Reading the current wallpaper…");
                    prepared=await CaptureFreshPresetArtwork(folder,()=>ReadMapDesktopArtwork(true));
                    if(!String.IsNullOrEmpty(CurrentLayoutBackdrop)){
                        presetMessage.Text=L("Фон схемы изменился. Повтори сохранение.","The map backdrop changed. Save again.");return;
                    }
                }
                error=RememberLayout(name,attach,replace?name:null,prepared);
                presetMessage.Text=error??(replace?L("Пресет обновлён.","Preset updated."):L("Пресет сохранён.","Preset saved."));
                if(error==null){
                    if(replace)describePreset();
                    else{fillPresets();presetSelector.SelectedItem=name;nameBox.Clear();}
                }
            }catch(IOException){presetMessage.Text=L("Не удалось сохранить обои.","Couldn't save the wallpaper.");}
            catch(UnauthorizedAccessException){presetMessage.Text=L("Не удалось сохранить обои.","Couldn't save the wallpaper.");}
            finally{if(prepared!=null)RemoveUnreferencedWallpaper(prepared.Key);savingPreset=false;presetSave.IsEnabled=true;}
        };
        presetSave=NewWallpaperPresetForm(nameBox,attach=>persistPreset(attach,false));presetBox.Children.Add(presetSave);
        var backup=StudioButton(L("Сделать резервную копию","Back up layout"),()=>{
            if(savingPreset)return;
            var stamp=DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss",CultureInfo.InvariantCulture);
            var prefix=L("Копия ","Backup ")+stamp;
            var name=prefix;
            for(int i=2;i<=64&&p.LayoutPresets.Keys.Any(x=>String.Equals(x,name,StringComparison.OrdinalIgnoreCase));i++)
                name=prefix+" "+i.ToString(CultureInfo.InvariantCulture);
            var error=RememberLayout(name,committedOnly:true);
            presetMessage.Text=error??L("Копия сохранена. Её можно выбрать и восстановить здесь.","Backup saved. Select it here to restore.");
            if(error==null){fillPresets();presetSelector.SelectedItem=name;}
        });
        backup.Name="BackupDesktopLayout";
        backup.ToolTip=L("Сохраняет применённые позиции и размеры. Без обоев и черновика.","Saves applied positions and sizes, without wallpaper or pending changes.");
        presetBox.Children.Insert(presetBox.Children.IndexOf(presetSave),backup);
        presetBox.Children.Insert(presetBox.Children.IndexOf(presetSave),presetMessage);
        var manage=new StackPanel();
        var manageName=new TextBox{MaxLength=32,Margin=new Thickness(0,4,0,4),ToolTip=L("Новое имя для переименования или копии","New name for rename or copy")};
        System.Windows.Automation.AutomationProperties.SetName(manageName,L("Новое имя для переименования или копии","New name for rename or copy"));
        manage.Children.Add(manageName);
        var nameActions=new WrapPanel();manage.Children.Add(nameActions);
        Action<bool> renameOrCopy=copy=>{
            if(savingPreset)return;
            var selected=presetSelector.SelectedItem as string;var name=manageName.Text.Trim();
            var error=RenameOrCopyWallpaperLayout(selected,name,copy);
            presetMessage.Text=error??(copy?L("Копия сохранена.","Copy saved."):L("Пресет переименован.","Preset renamed."));
            if(error==null){fillPresets();presetSelector.SelectedItem=name;manageName.Clear();}
        };
        var renamePreset=StudioButton(L("Переименовать","Rename"),()=>renameOrCopy(false));renamePreset.Name="RenameWallpaperPreset";nameActions.Children.Add(renamePreset);
        var copyPreset=StudioButton(L("Создать копию","Duplicate"),()=>renameOrCopy(true));copyPreset.Name="DuplicateWallpaperPreset";nameActions.Children.Add(copyPreset);
        var updateHint=Label(L("Обновить выбранный пресет текущей схемой:","Replace selected preset with the current layout:"),11,StudioMuted);
        updateHint.TextWrapping=TextWrapping.Wrap;manage.Children.Add(updateHint);
        var updateActions=new WrapPanel();manage.Children.Add(updateActions);
        var replaceWith=StudioButton(L("С обоями","With wallpaper"),()=>persistPreset(true,true));replaceWith.Name="UpdateWallpaperPresetWithBackdrop";updateActions.Children.Add(replaceWith);
        var replaceWithout=StudioButton(L("Без обоев","Without wallpaper"),()=>persistPreset(false,true));replaceWithout.Name="UpdateWallpaperPresetWithoutBackdrop";updateActions.Children.Add(replaceWithout);
        var remove=StudioButton(L("Удалить раскладку","Delete layout"),()=>{
            if(savingPreset)return;
            var name=presetSelector.SelectedItem as string;if(name==null)return;
            var error=WriteWallpaperLayout(name,null,null,null,null);
            presetMessage.Text=error??L("Пресет удалён.","Preset deleted.");
            if(error==null){presetSelector.SelectedIndex=-1;fillPresets();}
        });remove.Name="DeleteWallpaperLayout";manage.Children.Add(remove);
        var management=new Expander{Header=L("Управление пресетом","Manage preset"),Content=manage,Margin=new Thickness(0,6,0,4)};
        Action enablePresetActions=()=>{
            var name=presetSelector.SelectedItem as string;
            management.IsEnabled=restore.IsEnabled=name!=null;
            wallpaperOnly.IsEnabled=wallpaperAndLayout.IsEnabled=CanApplySlot12PresetWallpaper(name);
        };
        presetSelector.SelectionChanged+=(sender,args)=>enablePresetActions();
        enablePresetActions();presetBox.Children.Add(management);
        presetBox.Children.Add(BuildPortableSetupPanel(()=>{if(draw!=null)draw();}));
        var viewport=CreateDesktopMapViewport(map,mapSize,scale=>{mapVisualScale=scale;paintGrid();zoomControls();},out setZoom);
        var frame=StudioCard(viewport,8);frame.ClipToBounds=true;page.Children.Add(frame);
        var monitorRects=DesktopMonitorRects(area);
        Func<string[]> selectedCopies=()=>layoutSelection.Where(id=>IsWidgetCopy(id)&&DesktopWidgetCanArrange(id)).ToArray();
        var removeCopies=StudioButton("",()=>{
            var copies=selectedCopies();
            if(copies.Length==0||IsDesignSelfTest||IsDesignPreview)return;
            var question=String.Format(L("Удалить выбранные копии ({0}) с рабочего стола, из библиотеки и сохранённых раскладок? Оригиналы останутся.",
                "Remove the selected copies ({0}) from the desktop, library and saved layouts? Originals will stay."),copies.Length);
            if(MessageBox.Show(this,question,L("Удалить копии?","Remove copies?"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                RemoveWidgetCopies(copies);
        });
        removeCopies.Name="DesktopMapRemoveSelectedCopies";
        removeCopies.HorizontalAlignment=HorizontalAlignment.Stretch;
        var selectors=new Dictionary<string,CheckBox>();var mapButtons=new Dictionary<string,Button>();bool syncingSelection=false;
        Action status=()=>{
            int changes=DesktopDraftCount(),selected=layoutSelection.Count;
            int copies=selectedCopies().Length;
            removeCopies.Content=String.Format(L("Удалить копии ({0})","Remove copies ({0})"),copies);
            removeCopies.Visibility=ShowIf(copies>0);
            apply.Visibility=cancel.Visibility=ShowIf(changes>0);
            apply.IsEnabled=cancel.IsEnabled=changes>0;pickAll.IsEnabled=tiles.Keys.Any(DesktopWidgetCanArrange);unselect.IsEnabled=selected>0;
            foreach(var pair in buttons)pair.Value.IsEnabled=selected>=DesktopGridCommandMinimum(pair.Key);
            string mapHint=L("Ctrl + колесо: масштаб · тяните за пустой фон: панорама",
                "Ctrl + wheel: zoom · drag empty background to pan");
            arrangeBar.Visibility=ShowIf(selected>0);
            if(selected>0){
                var first=layoutSelection[0];var size=LayoutTileSize(first);
                reference.Text=L("Выбрано: ","Selected: ")+selected+L(" · Образец: "," · Reference: ")+DisplayName(first);
                exactWidth.Text=size.Width.ToString("0.###");exactHeight.Text=size.Height.ToString("0.###");
            }
            string hint=selected>0?L("Изменения попадут на рабочий стол после кнопки «Применить раскладку».","Choose Apply layout to update the desktop."):
                L("Ctrl + клик или флажки для выбора нескольких. ","Use Ctrl + click or the checkboxes to select multiple. ")+mapHint;
            feedback.Text=String.IsNullOrEmpty(arrangementError)?hint:arrangementError;
        };
        updateSelection=()=>{
            syncingSelection=true;
            try{
                foreach(var pair in selectors)pair.Value.IsChecked=layoutSelection.Contains(pair.Key);
                foreach(var pair in mapButtons)PaintDesktopMapWidget(pair.Value,pair.Key,map,area);
            }finally{syncingSelection=false;}status();
        };
        draw=delegate{
            if(studioSection!="Мои виджеты")return;
            refreshWallpaperReturn();showGuides(null);right.Children.Clear();map.Children.Clear();map.Children.Add(backdropLayer);map.Children.Add(grid);map.Children.Add(desktopIconsLayer);paintBackdrop();selectors.Clear();mapButtons.Clear();
            var active=tiles.Keys.Where(DesktopMapVisible).ToArray();
            foreach(var missing in layoutDraft.Keys.Union(layoutSizeDraft.Keys).Concat(layoutSelection).Distinct().Where(id=>!DesktopWidgetCanArrange(id)).ToArray())ForgetDesktopWidgetDraft(missing);
            right.Children.Add(StudioTitle(L("Размещено · ","On desktop · ")+active.Length,17));
            var focus=StudioButton(studioFocus?L("Вернуть виджеты","Show widgets again"):L("Фокус: скрыть виджеты","Focus: hide widgets"),()=>SetStudioFocus(!studioFocus));
            focus.ToolTip=L("Временно скрывает виджеты, не меняя сохранённую раскладку.","Temporarily hides widgets without changing the saved layout.");right.Children.Add(focus);
            if(studioFocus){var msg=Label(L("Фокус активен. Позиции сохранены.","Focus is on. Positions are saved."),12,StudioMint);msg.TextWrapping=TextWrapping.Wrap;right.Children.Add(msg);}
            right.Children.Add(StudioButton(L("＋ Добавить виджет","＋ Add a widget"),ShowStudioLibrary));
            right.Children.Add(removeCopies);
            if(active.Length==0)right.Children.Add(Label(L("На столе пока пусто.","Nothing on your desktop yet."),13,StudioMuted));
            foreach(string k in active){
                string key=k;var pos=p.Layout[key];var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
                var lockButton=StudioButton(pos.Locked?"🔒":"◇",()=>{pos.Locked=!pos.Locked;if(pos.Locked)ForgetDesktopWidgetDraft(key);if(key=="music")RefreshMusicResizeGrips(pos);Window live;if(tiles.TryGetValue(key,out live))RefreshWidgetPointerSurface(key,live,pos);Save();draw();});lockButton.ToolTip=pos.Locked?L("Разблокировать положение","Unlock position"):L("Закрепить положение","Lock position");DockPanel.SetDock(lockButton,Dock.Right);row.Children.Add(lockButton);
                var hide=StudioButton("◉",()=>{if(layoutAddedDraft.Contains(key)){ForgetDesktopWidgetDraft(key);draw();}else Toggle(key);});hide.ToolTip=L("Скрыть с рабочего стола","Hide from desktop");DockPanel.SetDock(hide,Dock.Right);row.Children.Add(hide);
                var select=new CheckBox{IsChecked=layoutSelection.Contains(key),IsEnabled=!pos.Locked,VerticalAlignment=VerticalAlignment.Center,ToolTip=L("Выбрать для выравнивания","Select for alignment")};
                System.Windows.Automation.AutomationProperties.SetName(select,L("Выбрать ","Select ")+DisplayName(key));DockPanel.SetDock(select,Dock.Left);row.Children.Insert(0,select);
                selectors[key]=select;
                Action selection=()=>{if(syncingSelection)return;SetDesktopSelection(key,select.IsChecked==true);updateSelection();};
                select.Checked+=(sender,args)=>selection();select.Unchecked+=(sender,args)=>selection();
                row.Children.Add(StudioButton(DisplayName(key),()=>EditWidget(key)));right.Children.Add(row);
                var positionButton=new Button{Tag="layout:"+key,Padding=new Thickness(0),MinWidth=0,MinHeight=0,Margin=new Thickness(0),
                    Template=DesktopMapButton.Value,ToolTip=DisplayName(key),Cursor=pos.Locked?Cursors.Arrow:Cursors.SizeAll,
                    Content=new Border{Name="LayoutWidgetVisual",IsHitTestVisible=false}};
                System.Windows.Automation.AutomationProperties.SetName(positionButton,DisplayName(key));
                Point orig=new Point();bool moved=false;Dictionary<string,Point> original=null;
                Action position=()=>PaintDesktopMapWidget(positionButton,key,map,area);position();
                var tile=tiles[key];EventHandler onLocation=(sender,args)=>position();SizeChangedEventHandler onSize=(sender,args)=>position();
                positionButton.Loaded+=(sender,args)=>{tile.LocationChanged+=onLocation;tile.SizeChanged+=onSize;position();};
                positionButton.Unloaded+=(sender,args)=>{tile.LocationChanged-=onLocation;tile.SizeChanged-=onSize;};
                positionButton.PreviewMouseLeftButtonDown+=(sender,e)=>{
                    if(e.ClickCount==2){EditWidget(key);e.Handled=true;return;}if(pos.Locked)return;
                    positionButton.Focus();
                    if((Keyboard.Modifiers&ModifierKeys.Control)!=0){SetDesktopSelection(key,!layoutSelection.Contains(key));updateSelection();e.Handled=true;return;}
                    if(!layoutSelection.Contains(key)){layoutSelection.Clear();SetDesktopSelection(key,true);updateSelection();}
                    orig=e.GetPosition(map);moved=false;
                    original=layoutSelection.Where(DesktopWidgetCanArrange).ToDictionary(id=>id,LayoutTilePoint);
                    positionButton.CaptureMouse();e.Handled=true;
                };
                positionButton.PreviewMouseMove+=(sender,e)=>{
                    if(!positionButton.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed||original==null)return;
                    var delta=e.GetPosition(map)-orig;if(!moved&&delta.Length<3)return;moved=true;
                    double scale=area.Width/map.Width;var dpi=VisualTreeHelper.GetDpi(map);
                    var guides=MoveDesktopSelection(key,original,area,new Vector(delta.X*scale,delta.Y*scale),monitorRects,
                        mapVisualScale*dpi.DpiScaleX/scale,mapVisualScale*dpi.DpiScaleY/scale);
                    updateSelection();showGuides(guides);
                };
                positionButton.PreviewMouseLeftButtonUp+=(sender,e)=>{
                    if(!positionButton.IsMouseCaptured)return;positionButton.ReleaseMouseCapture();showGuides(null);e.Handled=true;
                };
                positionButton.LostMouseCapture+=(sender,e)=>{if(ReferenceEquals(e.OriginalSource,positionButton))showGuides(null);};
                positionButton.PreviewKeyDown+=(sender,e)=>{
                    if(e.Key==Key.Enter){EditWidget(key);e.Handled=true;return;}
                    if(pos.Locked)return;
                    if(e.Key==Key.Space){
                        if((Keyboard.Modifiers&ModifierKeys.Control)!=0){SetDesktopSelection(key,!layoutSelection.Contains(key));updateSelection();}
                        e.Handled=true;return;
                    }
                    var step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?layoutGridStep:1;
                    int x=e.Key==Key.Left?-step:e.Key==Key.Right?step:0,y=e.Key==Key.Up?-step:e.Key==Key.Down?step:0;
                    if(x==0&&y==0)return;
                    SetLayoutDraft(key,LayoutPosition(key,area,x,y));position();status();e.Handled=true;
                };
                mapButtons[key]=positionButton;map.Children.Add(positionButton);
            }
            var depth=DesktopMapBackToFront(active);
            updateIconLayerOrder=()=>{if(desktopMapShowIcons)
                SetDesktopPreviewLayerOrder(desktopIconsLayer,depth.Select(id=>mapButtons[id]),button=>{
                    var id=((string)button.Tag).Substring("layout:".Length);
                    return WidgetKind(id)==CanvasPanelId&&PanelBelowIcons(p.Layout[id]);
                });
            else for(int i=0;i<depth.Length;i++)Panel.SetZIndex(mapButtons[depth[i]],i+1);};
            updateIconLayerOrder();Panel.SetZIndex(guideLayer,2001);map.Children.Add(guideLayer);updateSelection();
        };
        refreshPlacementPage=draw;SetStudioSection("Мои виджеты",page);draw();
        if(String.IsNullOrEmpty(CurrentLayoutBackdrop)&&!IsDesignSelfTest){
            var reload=LoadMapDesktopArtwork(false,()=>{if(studioSection=="Мои виджеты"&&ReferenceEquals(studioContent.Content,page))paintBackdrop();});
            GC.KeepAlive(reload);
        }
    }
    void MountStudioModal(Grid shade,Window token,FrameworkElement panel,double shift,bool fullPage=false){
        if(!fullPage)AddBlankDismiss(shade,token);
        var previousVisibility=home.Visibility;bool previouslyEnabled=home.IsEnabled;
        var previousFocus=fullPage?Keyboard.FocusedElement as FrameworkElement:null;
        KeyEventHandler escape=(s,e)=>{
            if(e.Key!=Key.Escape)return;
            var at=Keyboard.FocusedElement as DependencyObject;
            while(at!=null){
                var combo=at as ComboBox;
                if(combo==null&&at is ComboBoxItem)combo=ItemsControl.ItemsControlFromItemContainer(at) as ComboBox;
                if(combo!=null&&combo.IsDropDownOpen){combo.IsDropDownOpen=false;e.Handled=true;return;}
                at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at);
            }
            e.Handled=true;token.Close();
        };
        PreviewKeyDown+=escape;stage.Children.Add(shade);home.IsEnabled=false;
        if(fullPage)home.Visibility=Visibility.Collapsed;
        AnimateStudio(panel,shift);
        token.Closed+=(s,e)=>{
            PreviewKeyDown-=escape;stage.Children.Remove(shade);home.Visibility=previousVisibility;home.IsEnabled=previouslyEnabled;
            if(previousFocus!=null&&previousFocus.IsDescendantOf(home)&&!IsDesignSelfTest)
                Dispatcher.BeginInvoke(new Action(()=>{if(editor==null&&previousFocus.IsVisible)previousFocus.Focus();}));
        };
    }
    static string[] MaterialValues={"Тема","Сплошной цвет","Прозрачный","Стекло","Под обои","Пиксель"};
    static Brush WallpaperTint(){
        try{
            string path;using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            if(!String.IsNullOrEmpty(path)&&File.Exists(path)){var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=12;img.UriSource=new Uri(path);img.EndInit();
                var pixel=new byte[4];var source=new FormatConvertedBitmap(img,PixelFormats.Bgra32,null,0);source.CopyPixels(new Int32Rect(source.PixelWidth/2,source.PixelHeight/2,1,1),pixel,4,0);
                return new SolidColorBrush(Color.FromArgb(224,(byte)(20+pixel[2]*.23),(byte)(25+pixel[1]*.23),(byte)(30+pixel[0]*.23)));}
        }catch(Exception){}
        return ColorBrush("#DD253039");
    }
    static void StudioMaterial(Border frame,Placement draft,Window tile=null){
        string material=draft.Material??"Тема";
        if(material=="Тема")return;
        if(FullyClearBackground(draft)){frame.Background=Brushes.Transparent;frame.BorderThickness=new Thickness(0);}
        else if(material=="Сплошной цвет"){var fill=(SolidColorBrush)WidgetBrush(draft,"background",ColorBrush("#222931"));fill=fill.Clone();fill.Opacity=Bound(draft.MaterialOpacity,0,1);frame.Background=fill;frame.BorderThickness=new Thickness(0);}
        else if(material=="Пиксель"){frame.Background=PixelPaper();frame.BorderBrush=ColorBrush("#8FAC81");frame.BorderThickness=new Thickness(2);}
        else{
            Brush b=material=="Под обои"?AdaptiveWallpaperFill(draft,tile):FrostedWallpaper(draft,tile);
            frame.Background=b;frame.BorderBrush=material=="Под обои"?AdaptiveWallpaperOutline(draft):ColorBrush("#5ABECFDC");frame.BorderThickness=new Thickness(1);
        }
        frame.CornerRadius=new CornerRadius(material=="Пиксель"?1:Math.Max(0,Math.Min(32,draft.MaterialRadius)));
    }
    void StudioSettings(Window token,StackPanel appearance,StackPanel motion,StackPanel desktop,StackPanel weatherPanel,StackPanel advanced,Button apply,TextBlock warning){
        var page=new DockPanel{Margin=new Thickness(24,0,14,14)};
        var head=new DockPanel();DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        var done=StudioButton(L("Закрыть","Close"),token.Close);DockPanel.SetDock(done,Dock.Right);head.Children.Add(done);var history=SlotHistoryControls(()=>{token.Close();Settings();},true);DockPanel.SetDock(history,Dock.Right);head.Children.Add(history);
        var version=Label(L("Версия ","Version ")+InstalledVersion,13,StudioMuted);version.Name="InstalledVersionLabel";version.VerticalAlignment=VerticalAlignment.Center;version.Margin=new Thickness(0,0,14,0);DockPanel.SetDock(version,Dock.Right);head.Children.Add(version);
        head.Children.Add(StudioTitle(SectionName("Настройки"),31));
        var bar=new WrapPanel{Margin=new Thickness(0,10,0,13)};DockPanel.SetDock(bar,Dock.Top);page.Children.Add(bar);
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);page.Children.Add(footer);
        warning.Foreground=StudioError;apply.Background=StudioMint;apply.Foreground=StudioOnAccent;apply.MinHeight=38;DockPanel.SetDock(apply,Dock.Right);footer.Children.Add(apply);footer.Children.Add(warning);
        var body=new ContentControl{Name="SlotSettingsSection",HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        page.Children.Add(body);
        bar.Name="SlotSettingsNavigation";
        var deskAndWeather=new StackPanel();
        deskAndWeather.Children.Add(desktop);
        motion.Margin=new Thickness(0,16,0,0);
        deskAndWeather.Children.Add(motion);
        weatherPanel.Margin=new Thickness(0,16,0,0);
        deskAndWeather.Children.Add(weatherPanel);
        var sections=new[]{appearance,deskAndWeather,advanced};
        var labels=new[]{L("Внешний вид","Appearance"),L("Рабочий стол","Desktop"),L("Запуск и обновления","Startup & updates")};
        var names=new[]{"SlotSettingsAppearance","SlotSettingsDesktop","SlotSettingsUpdates"};
        for(int i=0;i<labels.Length;i++){
            int index=i;var group=StudioCard(sections[i],17);group.Margin=new Thickness(0,0,6,0);
            var view=new ScrollViewer{Content=group,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var tab=StudioButton(labels[i],()=>{
                body.Content=view;
                foreach(Button choice in bar.Children){
                    bool selected=Equals(choice.Tag,index);
                    choice.Background=selected?StudioSelected:StudioPanel;choice.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
                    System.Windows.Automation.AutomationProperties.SetItemStatus(choice,selected?L("Выбрано","Selected"):"");
                }
                AnimateStudio(view,6);
            });
            tab.Name=names[i];tab.Tag=i;
            if(i==0){
                body.Content=view;tab.Background=StudioSelected;tab.FontWeight=FontWeights.SemiBold;
                System.Windows.Automation.AutomationProperties.SetItemStatus(tab,L("Выбрано","Selected"));
            }
            bar.Children.Add(tab);
        }
        var shade=new Grid{Background=ColorBrush("#8910151C")};
        var surface=StudioCard(page,0);surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;
        Action resize=()=>{surface.Width=Math.Max(390,Math.Min(900,stage.ActualWidth-94));surface.Height=Math.Max(340,Math.Min(660,stage.ActualHeight-76));};
        SizeChangedEventHandler change=(s,e)=>resize();stage.SizeChanged+=change;resize();
        shade.Children.Add(surface);MountStudioModal(shade,token,surface,12);token.Closed+=(s,e)=>stage.SizeChanged-=change;
    }
}

using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public partial class Desk {
    static readonly DependencyProperty DraftColorRoleProperty=DependencyProperty.RegisterAttached(
        "DraftColorRole",typeof(string),typeof(Desk),new PropertyMetadata(""));
    static T MarkDraftRole<T>(T node,string roles) where T:FrameworkElement{
        if(node!=null)node.SetValue(DraftColorRoleProperty,roles);
        return node;
    }
    static string DraftRole(FrameworkElement node){return (string)node.GetValue(DraftColorRoleProperty);}
    static IEnumerable<FrameworkElement> DraftPreviewNodes(FrameworkElement element){
        if(element.Visibility!=Visibility.Visible||element.Opacity<=0)yield break;
        yield return element;
        foreach(var child in LogicalTreeHelper.GetChildren(element).OfType<FrameworkElement>())
            foreach(var next in DraftPreviewNodes(child))yield return next;
    }
    static bool DraftMatchesRole(FrameworkElement node,string key){
        var roles=DraftRole(node).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        if(key=="unified-ink")return roles.Length>0&&!roles.Contains("border")&&!roles.Contains("note-ink");
        if(key=="pulse-labels")return PulseMetrics.Any(metric=>roles.Contains(metric+"-label"));
        if(key=="pulse-values")return PulseMetrics.Any(metric=>roles.Contains(metric));
        if(key=="pulse-gauges")return PulseMetrics.Any(metric=>roles.Contains(metric+"-graph"));
        return roles.Contains(key)||ReadWidgetMoveRole(node)==key;
    }
    sealed class DraftColorOverlay : FrameworkElement {
        readonly FrameworkElement preview;
        readonly string selectedRole;
        static readonly Pen shadow=FrozenPen("#C8101720",3.4);
        static readonly Pen focus=FrozenPen("#FFF1B0",1.35);
        static Pen FrozenPen(string color,double weight){var pen=new Pen(ColorBrush(color),weight);pen.Freeze();return pen;}
        public DraftColorOverlay(FrameworkElement view,string key){
            preview=view;selectedRole=key;Name="PinnedPreviewColorHighlight";
            IsHitTestVisible=false;Focusable=false;ClipToBounds=true;
        }
        protected override void OnRender(DrawingContext dc){
            if(RenderSize.Width<1||RenderSize.Height<1)return;
            var viewport=new Rect(1,1,Math.Max(0,RenderSize.Width-2),Math.Max(0,RenderSize.Height-2));
            var groups=DraftPreviewNodes(preview).Where(x=>DraftMatchesRole(x,selectedRole)).ToArray();
            var rectangles=new List<Rect>();
            bool combine=selectedRole=="weekdays"||selectedRole=="days"||selectedRole=="market-code"||selectedRole=="market-value";
            foreach(var node in groups){
                if(node.RenderSize.Width<1||node.RenderSize.Height<1)continue;
                var text=node as TextBlock;
                if(text!=null&&String.IsNullOrWhiteSpace(text.Text))continue;
                Rect box;
                try{
                    box=node.TransformToVisual(this).TransformBounds(new Rect(node.RenderSize));
                    if(text!=null&&text.TextAlignment==TextAlignment.Left&&text.TextWrapping==TextWrapping.NoWrap&&text.Text.IndexOf('\n')<0){
                        var metrics=new FormattedText(text.Text,System.Globalization.CultureInfo.CurrentCulture,text.FlowDirection,
                            new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),text.FontSize,Brushes.Transparent);
                        if(node.RenderSize.Width>0&&metrics.Width>0)
                            box.Width=Math.Min(box.Width,metrics.Width*box.Width/node.RenderSize.Width);
                    }
                }catch(InvalidOperationException){continue;}catch(ArgumentException){continue;}
                box.Inflate(selectedRole=="border"?-2:2,selectedRole=="border"?-2:1);
                box.Intersect(viewport);
                if(box.IsEmpty||box.Width<3||box.Height<3)continue;
                if(combine&&rectangles.Count>0){var merged=rectangles[0];merged.Union(box);rectangles[0]=merged;}
                else rectangles.Add(box);
            }
            foreach(var box in rectangles){
                double round=selectedRole=="border"?8:3;
                dc.DrawRoundedRectangle(null,shadow,box,round,round);
                dc.DrawRoundedRectangle(null,focus,box,round,round);
            }
        }
    }
    FrameworkElement HighlightDraftPreview(FrameworkElement view,string key){
        if(view==null)return view;
        var state=InspectorPartSurface(view);
        bool hasCanvas=state!=null&&state.Parts.Any(x=>CanMoveOutsidePanel(x.Role));
        bool highlight=!String.IsNullOrEmpty(key)&&DraftPreviewNodes(view).Any(x=>DraftMatchesRole(x,key));
        if(!hasCanvas&&!highlight)return view;
        var root=new Grid{Background=hasCanvas?Brushes.Transparent:null,ClipToBounds=true,Name="HighlightedPinnedPreview"};
        if(hasCanvas){
            // The outside area remains a real part of the editor hit surface, so a
            // label that's already above its panel can be picked up again there.
            root.Children.Add(new Border{Padding=new Thickness(PanelCaptionReach+10,PanelCaptionReach+10,PanelCaptionReach+10,PanelCaptionReach+10),
                Child=view});
        }else root.Children.Add(view);
        if(highlight)root.Children.Add(new DraftColorOverlay(view,key));
        return root;
    }
    void CheckDraftColorHighlights(){
        CheckWidgetPartPositions();
        var calendarDraft=p.Layout["calendar"].Draft();
        var preview=DraftPreview("calendar",calendarDraft,true,true,true);
        Func<string,int> count=key=>DraftPreviewNodes(preview).Count(x=>DraftMatchesRole(x,key));
        CheckStudio(preview is Border&&count("border")==1&&count("heading")==1&&count("month-nav")==1&&count("weekdays")==7&&count("days")==42,
            "Calendar preview marks the frame, date, month, seven week headings and 42 date cells separately");
        CheckStudio(count("unified-ink")>42&&!DraftMatchesRole(preview,"unified-ink"),"Shared ink never marks the widget frame");
        var wrapped=HighlightDraftPreview(preview,"weekdays") as Grid;
        CheckStudio(wrapped!=null&&ReferenceEquals(wrapped.Children[0],preview)&&!wrapped.Children[1].IsHitTestVisible,
            "Pinned color highlight is an overlay, not a widget style or mouse target");
        calendarDraft.Look.Parts["weekdays"]=false;
        var hidden=DraftPreview("calendar",calendarDraft,true,true,true);
        CheckStudio(ReferenceEquals(HighlightDraftPreview(hidden,"weekdays"),hidden),"Disabled widget parts are not highlighted");
        var fixture=new Placement();var dec=new DateTime(2026,12,8);
        var colors=fixture.Look.Colors;
        colors["days"]="#9FB6CF";colors["calendar-weekend"]="#FF595E";colors["calendar-neighbor"]="#899AAA";colors["calendar-today"]="#9CE7C1";
        var grid=CalendarMonth(fixture,dec,0,true,false,null);
        var cells=DraftPreviewNodes(grid).OfType<Border>().Where(x=>DraftMatchesRole(x,"days")).ToArray();
        Func<string,TextBlock[]> texts=key=>cells.Where(x=>DraftRole(x).StartsWith(key+" ",StringComparison.Ordinal)).Select(x=>(TextBlock)x.Child).ToArray();
        Func<string,Brush,bool> matches=(hex,value)=>((SolidColorBrush)value).Color==ColorBrush(hex).Color;
        CheckStudio(cells.Length==42&&texts("calendar-weekday").Length==22&&texts("calendar-weekend").Length==8&&
            texts("calendar-neighbor").Length==11&&texts("calendar-today").Length==1,"Calendar preview clicks choose the first, semantic date color role");
        CheckStudio(texts("calendar-weekday").All(t=>matches("#9FB6CF",t.Foreground))&&texts("calendar-weekend").All(t=>matches("#FF595E",t.Foreground))&&
            texts("calendar-neighbor").All(t=>matches("#899AAA",t.Foreground)&&t.Opacity==1)&&texts("calendar-today").All(t=>matches("#9CE7C1",t.Foreground)),
            "Calendar date inks remain independent even when automatic weekend tint is off, and inherit the older dates color if unset");
        colors["unified-ink"]="#AABBCC";
        CheckStudio(matches("#AABBCC",CalendarDateInk(fixture,"calendar-weekend",true,true))&&colors["calendar-weekend"]=="#FF595E",
            "Shared color overrides separate weekend color without deleting it");
        colors.Remove("unified-ink");colors.Remove("days");colors.Remove("calendar-weekend");
        var dark=new Placement{Theme="Graphite"};
        CheckStudio(matches("#FFAEAA",CalendarDateInk(dark,"calendar-weekend",true,true))&&
            ((SolidColorBrush)CalendarDateInk(dark,"calendar-weekend",true,false)).Color==((SolidColorBrush)ThemeWidgetInk(dark)).Color,
            "The existing weekend toggle still controls automatic tint");
        var holidayDraft=new Placement{Theme="Graphite"};
        holidayDraft.Look.Colors["calendar-weekend"]="#FF595E";
        holidayDraft.Look.Colors["calendar-holiday"]="#34B9A5";
        holidayDraft.Look.CalendarHolidays.AddRange(new[]{"2026-12-05","2026-12-08","2026-12-08","not-a-date","2026-11-30"});
        CheckStudio(CalendarHolidayDates(holidayDraft.Look).Length==3&&
            CalendarDateRole(dec,dec,dec,true)=="calendar-holiday"&&
            CalendarDateRole(new DateTime(2026,11,30),dec,dec,true)=="calendar-neighbor",
            "Holiday dates are validated, unique, and override weekend or today color only in their own month");
        var holidayGrid=CalendarMonth(holidayDraft,dec,0,true,true,null);
        var holidayCells=DraftPreviewNodes(holidayGrid).OfType<Border>().Where(x=>DraftMatchesRole(x,"calendar-holiday")).ToArray();
        CheckStudio(holidayCells.Length==2&&holidayCells.All(x=>DraftRole(x).StartsWith("calendar-holiday ",StringComparison.Ordinal)
            &&matches("#34B9A5",((TextBlock)x.Child).Foreground))&&holidayCells.Any(x=>x.Background!=null),
            "Holiday cells select the holiday color and preserve today's separate background marker");
        CheckStudio(matches("#FF595E",CalendarDateInk(holidayDraft,"calendar-weekend",true,true)),
            "A distinct holiday color never changes ordinary weekend dates");
        var panel=new StackPanel();int redrawCount=0;
        var copy=new Placement{Look=holidayDraft.Look.Copy()};AddCalendarHolidayOptions(panel,copy,()=>redrawCount++);
        var picker=DraftPreviewNodes(panel).OfType<DatePicker>().Single();picker.SelectedDate=new DateTime(2027,1,1);
        var add=DraftPreviewNodes(panel).OfType<Button>().Single(x=>x.Name=="CalendarHolidayAdd");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(CalendarHolidayDates(copy.Look).Length==4&&CalendarHolidayDates(holidayDraft.Look).Length==3
            &&CalendarPreviewMonthOffset(copy,dec,0)==1&&redrawCount==2,"Holiday editor stages unique dates and locates their month in the preview");
        var remove=DraftPreviewNodes(panel).OfType<Button>().Single(x=>x.Name=="CalendarHolidayRemove");
        remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(!CalendarHolidayDates(copy.Look).Contains(new DateTime(2027,1,1))&&redrawCount==3,"The selected holiday can be removed from the draft");
        var current=DraftPreviewNodes(panel).OfType<Button>().Single(x=>x.Name=="CalendarHolidayCurrentMonth");
        current.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(CalendarPreviewMonthOffset(copy,dec,0)==0&&redrawCount==4,"Holiday editor returns to the original preview month");
    }
    const string ClockPreviewSampleTime="18:48";
    FrameworkElement DraftPreview(string id,Placement draft,bool month,bool monday,bool weekends){
        string kind=WidgetKind(id);string theme=WidgetTheme(draft);
        var ink=WidgetBrush(draft,"text",ThemeWidgetInk(draft));var accent=ThemeWidgetAccent(draft);
        double clockPreviewWidth=Double.NaN,clockPreviewHeight=Double.NaN;
        Thickness previewPadding=new Thickness(16);
        var body=new StackPanel{Width=IsMedia(id)?300:255};
        if(kind==DrawingKind){
            var starting=StudioStartingSize(id);
            double width=draft.Width>0?draft.Width:starting.Width;
            double height=draft.Height>0?draft.Height:starting.Height;
            body.Width=Bound((width-40)/ResponsiveTileZoom(id,draft,width,height,false),180,880);
        }
        if(kind=="music"){
            string playLayout=MusicLayoutKey(draft);
            if(playLayout=="triptych")body.Width=Bound(draft.Width>0?draft.Width-32:608,280,760);
            var details=new StackPanel();
            var titlePreview=Caption(art==null?L("Название трека","Track title"):status,20,WidgetBrush(draft,"title",ink),true);titlePreview.Visibility=ShowIf(draft.Title);details.Children.Add(MarkDraftRole(titlePreview,"title text"));
            var artistPreview=MarkDraftRole(Label(art==null?L("Исполнитель","Artist"):DisplayedTrackArtist(),13,WidgetBrush(draft,"artist",accent)),"artist accent");
            if(playLayout=="triptych"&&art==null){titlePreview.Text=L("СЕВЕР","NORTH");artistPreview.Text="SLOT FM";}
            artistPreview.Visibility=ShowIf(draft.Artist);details.Children.Add(artistPreview);
            var timelineInk=WidgetBrush(draft,"timeline",accent);var transportInk=WidgetBrush(draft,"transport",ink);
            var coverPreview=draft.Art?MarkDraftRole(DraftCover(draft,MusicCoverSize(playLayout),0),"album-art"):null;
            var barPreview=MarkDraftRole(MusicTimelinePreview(draft,timelineInk),"timeline accent");
            var buttonPreview=draft.Controls?MarkDraftRole(TransportPreview(TransportStyle(draft),transportInk,draft),"player-controls transport text"):null;
            var lyrics=draft.StudioLyrics?MarkDraftRole(LyricPreview(draft,ink,accent,true),"lyrics-block"):null;
            if(lyrics!=null)foreach(var part in DraftPreviewNodes(lyrics).ToArray()){
                if(part.Name=="CurrentLyricRow")MarkDraftRole(part,"lyrics text");
                if(part.Name=="UpcomingLyricLines")foreach(var row in LogicalTreeHelper.GetChildren(part).OfType<FrameworkElement>())MarkDraftRole(row,"lyrics-next accent");
            }
            PlaceMusicParts(body,playLayout,coverPreview,details,
                draft.Player?MarkDraftRole(Label("Spotify",11,WidgetBrush(draft,"player-name",accent)),"player-name accent"):null,
                barPreview,buttonPreview,
                draft.Volume?MarkDraftRole(SpotifyVolumePreview(transportInk,draft),"player-volume transport text"):null,
                lyrics,MarkDraftRole(WavePreview(draft),"waves"),MusicWaveSlot(draft),IsInlineMusicVolume(draft)?VolumeAlignmentKey(draft):null,
                EffectiveMusicSourcePosition(draft,MusicWaveSlot(draft)),this,draft,true);
            SetMusicControlMargins(draft,barPreview,buttonPreview);
        }else if(kind=="pulse"){
            if(PulseUsesAnyFit(draft)){body.Width=Double.NaN;body.MinWidth=0;}
            body.Children.Add(PulseWidgetPreview(draft));
        }
        else if(kind=="launcher")body.Children.Add(LauncherWidgetPreview(draft));
        else if(kind=="tasks")body.Children.Add(TodayTasksWidgetPreview(draft));
        else if(kind=="battery")body.Children.Add(BatteryWidgetPreview(draft));else if(kind=="network")body.Children.Add(NetworkHealthWidgetPreview(draft));else if(Slot12Descriptor(id)!=null)body.Children.Add(Slot12Preview(id,draft));
        else if(kind=="markets"){
            var marketPreview=(StackPanel)MarketsWidgetPreview(draft);body.Children.Add(marketPreview);
            foreach(var node in DraftPreviewNodes(marketPreview).ToArray()){
                if(node.Name=="MarketCurrencyCode")MarkDraftRole(node,"market-code accent");
                else if(node.Name=="MarketCellAmount")MarkDraftRole(node,"market-value text");
            }
        }
        else if(IsMedia(id)){
            var media=MediaSurface(id,300,draft);body.Children.Add(MarkDraftRole(media,"media-content"));
            var placeholder=((Panel)media).Children.OfType<Border>().FirstOrDefault();
            if(placeholder!=null&&placeholder.Child is Panel){
                MarkDraftRole(placeholder,"media-placeholder");
                var labels=((Panel)placeholder.Child).Children.OfType<TextBlock>().ToArray();
                for(int i=0;i<labels.Length;i++)MarkDraftRole(labels[i],i==1?"media-placeholder text":"media-placeholder accent");
            }
            foreach(var message in ((Panel)media).Children.OfType<TextBlock>())MarkDraftRole(message,"media-error text");
        }
        else if(kind=="calendar"){
            if(WidgetPart(draft,"heading"))body.Children.Add(MarkDraftRole(Label(calendar.Text,24,WidgetBrush(draft,"heading",ink)),"heading text"));
            if(CalendarShowsAgenda(draft))body.Children.Add(BuildCalendarAgenda(draft,DateTime.Today,true));else if(month){var today=DateTime.Today;body.Children.Add(CalendarMonth(draft,today,CalendarPreviewMonthOffset(draft,today,monthOffset),monday,weekends,null));}
        }
        else if(kind=="clock"){
            double width=ValidDesktopDimension(draft.Width)?Bound(draft.Width,48,4096):218;
            double height=ValidDesktopDimension(draft.Height)?Bound(draft.Height,48,2160):105;
            double clockScale=ClockScale(draft.Scale>0?draft.Scale:p.Scale);
            clockPreviewWidth=width/clockScale;clockPreviewHeight=height/clockScale;
            previewPadding=ClockContentPadding(width,height,clockScale);
            body.Width=Double.NaN;body.VerticalAlignment=VerticalAlignment.Center;
            var digits=Label("",13,WidgetBrush(draft,"time",ink));
            var weekday=Label("",13,WidgetBrush(draft,"weekday",accent));
            var calendarDate=Label("",13,WidgetBrush(draft,"date",accent));
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,ClipToBounds=true};
            body.Children.Add(MarkDraftRole(digits,"time text"));body.Children.Add(row);
            row.Children.Add(MarkDraftRole(weekday,"weekday accent"));row.Children.Add(MarkDraftRole(calendarDate,"date accent"));
            PaintClockCaptions(draft,IsClockStencil(draft)?new DateTime(2026,12,4):DateTime.Today,digits,weekday,calendarDate,IsClockStencil(draft)?"00:55":ClockPreviewSampleTime);
            ApplyClockTypography(body,row,draft,digits,weekday,calendarDate,width,height,clockScale,previewPadding,
                new Thickness(WidgetColor(draft,"border")==null?(theme=="Pixel Arcade"?2:0):1),theme=="Pixel Arcade"?"Consolas":"Segoe UI");
        }
        else if(kind=="weather"){
            if(WidgetPart(draft,"city"))body.Children.Add(MarkDraftRole(Label(weatherCity.Text,14,WidgetBrush(draft,"city",ink)),"city text"));
            var conditions=new DockPanel();body.Children.Add(conditions);
            var glyph=NewWeatherGlyph();PaintWeatherGlyph(glyph,draft);DockPanel.SetDock(glyph,Dock.Left);conditions.Children.Add(MarkDraftRole(glyph,"weather-icon accent"));
            if(WidgetPart(draft,"temperature")){
                var degrees=Label(weather.Text,27,WidgetBrush(draft,"temperature",ink));degrees.VerticalAlignment=VerticalAlignment.Center;degrees.FontWeight=FontWeights.SemiBold;
                conditions.Children.Add(MarkDraftRole(degrees,"temperature text"));
            }else conditions.LastChildFill=false;
            if(WidgetPart(draft,"updated")&&weatherUpdated.Text.Length>0)body.Children.Add(MarkDraftRole(Label(weatherUpdated.Text,11,WidgetBrush(draft,"updated",accent)),"updated accent"));
            if(WidgetPart(draft,"zone")&&weatherZone.Text.Length>0)body.Children.Add(MarkDraftRole(Label(weatherZone.Text,11,WidgetBrush(draft,"zone",accent)),"zone accent"));
        }
        else if(IsNote(id)){
            var noteInk=WidgetBrush(draft,"note-text",ink);
            if(WidgetPart(draft,"note-toolbar")){var row=new WrapPanel();foreach(string mark in new[]{"↶","↷","B","I","U","☷","⋯"}){
                var button=NoteTool(mark,mark,null);button.Foreground=noteInk;button.Background=Brushes.Transparent;button.IsHitTestVisible=false;row.Children.Add(button);}
                body.Children.Add(MarkDraftRole(row,"note-toolbar"));}
            if(kind=="sketchnote"){
                var modes=new WrapPanel();
                foreach(var name in new[]{L("Текст","Text"),L("Перо","Pen"),L("Ластик","Eraser")})
                    modes.Children.Add(NoteTool(name,name,null));
                body.Children.Add(MarkWidgetMoveRole(modes,"note-modes"));
            }
            if(WidgetPart(draft,"note-text"))body.Children.Add(MarkDraftRole(Label(L("На сегодня\n\n□  Завершить макет","Today\n\n□  Finish the mockup"),18,noteInk),"note-text text"));
            if(kind=="sketchnote"&&WidgetPart(draft,"note-ink"))body.Children.Add(MarkDraftRole(new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M2,18 Q15,1 30,12 T66,10 T112,12"),Stroke=WidgetBrush(draft,"note-ink",ColorBrush("#6280D9")),StrokeThickness=2,Margin=new Thickness(2,3,0,0)},"note-ink"));
        }
        else if(p.StudioBlocks.ContainsKey(id)){
            body.Width=420;var layout=StudioLayoutView(p.StudioBlocks[id],draft);body.Children.Add(MarkDraftRole(layout,"content"));
            foreach(var cell in layout.Children.OfType<Border>())if(cell.Child is TextBlock||cell.Child is System.Windows.Shapes.Ellipse||cell.Child is Border)MarkDraftRole((FrameworkElement)cell.Child,"content text");
        }
        else if(blockPanels.ContainsKey(id)){
            int slot=0;
            foreach(var t in blockPanels[id].Children.OfType<TextBlock>())body.Children.Add(
                MarkWidgetMoveRole(MarkDraftRole(Label(t.Text,t.FontSize,ink),"text"),IndexedMoveRole("widget-row-",slot++)));
        }
        double scale=draft.Scale>0?draft.Scale:p.Scale;
        if(draft.Width>0&&draft.Height>0){
            double zoom=ResponsiveTileZoom(id,draft,draft.Width,draft.Height,false);
            if(Math.Abs(zoom-1)>.004)body.LayoutTransform=new ScaleTransform(zoom,zoom);
        }
        if(IsBuilder(id)&&!WidgetPart(draft,"content"))body.Visibility=Visibility.Collapsed;
        System.Windows.Documents.TextElement.SetFontFamily(body,WidgetFont(draft,theme=="Pixel Arcade"?"Consolas":"Segoe UI"));
        var frame=new Border{Child=body,Padding=previewPadding,CornerRadius=new CornerRadius(theme=="Pixel Arcade"?1:16),Background=ThemeWidgetFill(theme),LayoutTransform=new ScaleTransform(scale,scale)};
        if(IsCanvasDecoration(id)){var start=StudioStartingSize(id);frame.Width=Bound(draft.Width>0?draft.Width:start.Width,160,650);frame.Height=Bound(draft.Height>0?draft.Height:start.Height,48,420);body.Width=Double.NaN;body.VerticalAlignment=CanvasVerticalAlignment(draft,kind==CanvasPanelId);frame.ClipToBounds=true;}if(kind=="clock"){frame.Width=clockPreviewWidth;frame.Height=clockPreviewHeight;frame.LayoutTransform=new ScaleTransform(ClockScale(scale),ClockScale(scale));}
        frame.ToolTip=draft.Locked?L("Положение закреплено","Position locked"):L("Положение свободно","Position unlocked");if(kind=="music"&&(String.IsNullOrEmpty(draft.Material)||draft.Material=="Тема")&&theme!="Pixel Arcade")frame.Background=ColorBrush(Palette(theme).WidgetTop);StudioMaterial(frame,draft);ApplyCustomFrame(frame,draft);ApplyCanvasDecorationFrame(kind,frame,draft);if(kind=="music")MusicSceneryPreview(frame,body,draft,art);BindDraftWidgetParts(kind,frame,draft);return MarkDraftRole(frame,"border");
    }
}

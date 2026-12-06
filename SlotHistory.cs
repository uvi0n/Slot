using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

public partial class Desk {
    sealed class SlotHistoryPage {
        public readonly string Profile;
        public readonly bool Startup;
        public SlotHistoryPage(string profile,bool startup){Profile=profile;Startup=startup;}
        public bool Same(SlotHistoryPage other){return other!=null&&Profile==other.Profile&&Startup==other.Startup;}
    }
    sealed class SlotHistory {
        const int Capacity=24;
        const int SerializedSizeLimit=700*1024;
        readonly List<SlotHistoryPage> pages=new List<SlotHistoryPage>();
        int cursor=-1;
        public SlotHistoryPage Peek(int step){
            int index=cursor+step;
            return index>=0&&index<pages.Count?pages[index]:null;
        }
        public void Step(int step){if(Peek(step)!=null)cursor+=step;} public bool HasBackdrop(string key){var encoded=json.Serialize(key);return pages.Any(p=>p.Profile.Contains(encoded));}
        public void Record(SlotHistoryPage state){
            if(state.Profile.Length>SerializedSizeLimit){pages.Clear();cursor=-1;return;}
            if(state.Same(Peek(0)))return;
            if(cursor+1<pages.Count)pages.RemoveRange(cursor+1,pages.Count-cursor-1);
            pages.Add(state);
            if(pages.Count>Capacity)pages.RemoveAt(0);
            cursor=pages.Count-1;
        }
    }
    static readonly HashSet<string> SlotTransientProfileFields=new HashSet<string>{
        "Forecast","WeatherCode","WeatherIsDay","WeatherConditionChecked","Updated","FreshInstall"
    };
    static readonly FieldInfo[] SlotReversibleFields=typeof(Profile).GetFields(BindingFlags.Instance|BindingFlags.Public)
        .Where(f=>!SlotTransientProfileFields.Contains(f.Name)).ToArray();
    static readonly FieldInfo[] SlotPlacementFields=typeof(Placement).GetFields(BindingFlags.Instance|BindingFlags.Public);
    readonly SlotHistory slotHistory=new SlotHistory();
    readonly List<WeakReference> slotUndoButtons=new List<WeakReference>(),slotRedoButtons=new List<WeakReference>();
    bool slotHistoryInitialized,restoringSlotHistory;

    static string SerializeSlotHistory(Profile profile){
        var view=new Profile();
        foreach(var field in SlotReversibleFields)field.SetValue(view,field.GetValue(profile));
        return json.Serialize(view);
    }
    void InitializeSlotHistory(){
        slotHistoryInitialized=true;
        RecordSlotHistory();
        KeyDown+=(sender,args)=>{
            if(args.Handled||args.OriginalSource is TextBoxBase||Keyboard.FocusedElement is TextBoxBase||
                editor!=null||(studioSection=="Конструктор"))return;
            if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            int step=args.Key==Key.Y||args.Key==Key.Z&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0?1:args.Key==Key.Z?-1:0;
            if(step!=0&&RestoreSlotHistory(step))args.Handled=true;
        };
    }
    void RecordSlotHistory(){
        if(!slotHistoryInitialized||restoringSlotHistory)return;
        try{slotHistory.Record(new SlotHistoryPage(SerializeSlotHistory(p),!IsDesignPreview&&StartupEnabled()));}
        catch(InvalidOperationException){}catch(ArgumentException){}
        RefreshSlotHistoryControls();
    }
    void RefreshSlotHistoryControls(){
        foreach(var pair in new[]{Tuple.Create(slotUndoButtons,-1),Tuple.Create(slotRedoButtons,1)}){
            bool enabled=slotHistory.Peek(pair.Item2)!=null;
            for(int i=pair.Item1.Count-1;i>=0;i--){
                var button=pair.Item1[i].Target as Button;
                if(button==null)pair.Item1.RemoveAt(i);else button.IsEnabled=enabled;
            }
        }
    }
    FrameworkElement SlotHistoryControls(Action rebuild=null,bool compact=false){
        var panel=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(int delta in new[]{-1,1}){
            int step=delta;
            string label=step<0?L("Отменить последнее сохранённое изменение","Undo the last saved change"):L("Повторить изменение","Redo the change");
            string shortcut=step<0?"Ctrl+Z":"Ctrl+Y";
            var button=compact?HeaderIcon(step<0?"Undo":"Redo",label+" ("+shortcut+")",()=>{if(RestoreSlotHistory(step)&&rebuild!=null)rebuild();}):
                StudioButton(step<0?L("↶ Отменить","↶ Undo"):L("↷ Повторить","↷ Redo"),()=>{if(RestoreSlotHistory(step)&&rebuild!=null)rebuild();});
            button.Name=step<0?"SlotUndoChange":"SlotRedoChange";button.ToolTip=label+" ("+shortcut+")";
            AutomationProperties.SetName(button,label);button.IsEnabled=slotHistory.Peek(step)!=null;
            (step<0?slotUndoButtons:slotRedoButtons).Add(new WeakReference(button));panel.Children.Add(button);
        }
        return panel;
    }
    void CopySlotHistoryProfile(Profile target){
        bool weatherLocationChanged=p.City!=target.City||p.Latitude!=target.Latitude||p.Longitude!=target.Longitude;
        // Tile event handlers hold live Placement references; copy values, not those references.
        foreach(var pair in target.Layout.ToArray()){
            Placement live;
            if(!p.Layout.TryGetValue(pair.Key,out live)||live==null||pair.Value==null)continue;
            foreach(var field in SlotPlacementFields)field.SetValue(live,field.GetValue(pair.Value));
            target.Layout[pair.Key]=live;
        }
        foreach(var field in SlotReversibleFields)field.SetValue(p,field.GetValue(target));
        layoutSnapGrid=p.DesktopSnapGrid;layoutSnapEdges=p.DesktopSnapEdges;
        if(weatherLocationChanged){
            locationRequest++;p.Forecast="";p.WeatherCode=null;p.WeatherIsDay=null;p.WeatherConditionChecked=false;
            p.Updated=DateTime.MinValue;retry=DateTime.MinValue;
        }
    }
    bool RestoreSlotHistory(int step){
        var state=slotHistory.Peek(step);
        if(state==null||restoringSlotHistory)return false;
        restoringSlotHistory=true;
        try{
            string previous=SerializeSlotHistory(p);
            CopySlotHistoryProfile(json.Deserialize<Profile>(state.Profile));
            if(!IsDesignSelfTest&&!SaveProfile()){
                CopySlotHistoryProfile(json.Deserialize<Profile>(previous));return false;
            }
            if(!IsDesignPreview&&state.Startup!=StartupEnabled())SetStartup(state.Startup);
            slotHistory.Step(step);
            ReconcileWidgetInstances();
            foreach(var entry in tiles.ToArray()){
                Placement pos;
                if(!p.Layout.TryGetValue(entry.Key,out pos))continue;
                var w=entry.Value;
                var size=StudioStartingSize(entry.Key);
                var location=LiveDisplayWidgetPosition(new Size(pos.Width>0?pos.Width:size.Width,pos.Height>0?pos.Height:size.Height),new Point(pos.X,pos.Y));
                w.Left=location.X;w.Top=location.Y;
                if(pos.Width>0&&pos.Height>0){w.SizeToContent=SizeToContent.Manual;w.Width=Math.Max(w.MinWidth,pos.Width);w.Height=Math.Max(w.MinHeight,pos.Height);}
                else {w.Width=size.Width;var kind=WidgetKind(entry.Key);if(IsMedia(entry.Key)||kind=="calendar"){w.Height=Double.NaN;w.SizeToContent=SizeToContent.Height;}else{w.Height=size.Height;w.SizeToContent=SizeToContent.Manual;}}
                SwitchStyle(w);Sync(entry.Key);RefreshSlot12Widget(entry.Key);
            }
            RefreshDisplayWidgetPositions(false);
            InvalidateLyrics();ConfigureUpdates();CheckFullscreenState(true);UpdateSuppressedWindows();SyncNetworkHealthTimer();ClearDesktopDraft();
            ApplyTheme();UpdateWeatherFields();UpdateExtras();Tick();SyncDesktop();Filter();
            if(refreshPlacementPage!=null)refreshPlacementPage();
            return true;
        }finally{restoringSlotHistory=false;RefreshSlotHistoryControls();}
    }
    void AddSlotHistoryMenu(ContextMenu menu){
        var undo=new MenuItem{Header=L("Отменить последнее изменение","Undo last change")};
        var redo=new MenuItem{Header=L("Повторить изменение","Redo change")};
        menu.Items.Add(new Separator());menu.Items.Add(undo);menu.Items.Add(redo);
        menu.Opened+=(sender,args)=>{undo.IsEnabled=slotHistory.Peek(-1)!=null;redo.IsEnabled=slotHistory.Peek(1)!=null;};
        undo.Click+=(sender,args)=>RestoreSlotHistory(-1);
        redo.Click+=(sender,args)=>RestoreSlotHistory(1);
    }
    void CheckSlotChangeHistory(){
        var track=new SlotHistory();var fixture=new Profile();
        fixture.Layout["clock"]=new Placement{X=50,Visible=true};
        var baseline=SerializeSlotHistory(fixture);
        track.Record(new SlotHistoryPage(baseline,false));
        fixture.Forecast="22 °C";fixture.Updated=DateTime.UtcNow;
        track.Record(new SlotHistoryPage(SerializeSlotHistory(fixture),false));
        CheckStudio(track.Peek(-1)==null,"Background weather does not create an undo step");
        fixture.Layout["clock"].X=100;
        track.Record(new SlotHistoryPage(SerializeSlotHistory(fixture),false));
        fixture.Layout["clock"].Visible=false;
        track.Record(new SlotHistoryPage(SerializeSlotHistory(fixture),false));
        CheckStudio(track.Peek(-1)!=null&&json.Deserialize<Profile>(track.Peek(-1).Profile).Layout["clock"].Visible,
            "Undo records visibility independently of geometry");
        track.Step(-1);
        CheckStudio(json.Deserialize<Profile>(track.Peek(-1).Profile).Layout["clock"].X==50&&track.Peek(1)!=null,
            "Undo restores prior geometry and preserves a redo step");
        fixture.Layout["clock"].X=230;track.Record(new SlotHistoryPage(SerializeSlotHistory(fixture),false));
        CheckStudio(track.Peek(1)==null,"A new edit clears the redo branch");
        var runtime=p.Layout["clock"];bool wasVisible=runtime.Visible;
        RecordSlotHistory();runtime.Visible=!wasVisible;Save();
        CheckStudio(RestoreSlotHistory(-1)&&runtime.Visible==wasVisible&&ReferenceEquals(runtime,p.Layout["clock"]),
            "Undo in the live library restores the existing widget without replacing its controller state");
    }
}

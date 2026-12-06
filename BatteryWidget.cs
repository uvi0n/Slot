using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public sealed class BatteryOptions {
    public bool UseCompanion=false, ShowNames=false, ShowIcons=true, ShowSource=true;
    public string Filter="all";
    public bool LowWarnings;
    public int LowThreshold=20;
    public int Slots=4;
    public BatteryOptions Copy(){return (BatteryOptions)MemberwiseClone();}
}

sealed class BatteryReading {
    public string Key,Name,Kind,Source;
    public int Percent;
    public bool Charging,Asleep;
}

static class BatteryReadings {
    static readonly Regex legacy=new Regex(@"^\s*(?<name>.+?)\s+\[[^\r\n\]]*\]\s+(?<percent>\d{1,3})%(?<state>.*?)\s+\((?<key>[^()]+)\)\s*$",RegexOptions.CultureInvariant);
    static string Clean(string name,string fallback){
        var v=(name??"").Trim();
        if(v.Length>120)v=v.Substring(0,120);
        v=new string(v.Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).ToArray());
        return String.IsNullOrWhiteSpace(v)?fallback:v;
    }
    static string Text(Dictionary<string,object> d,string key){
        object v;
        return d.TryGetValue(key,out v)?v as string:null;
    }
    static bool Flag(Dictionary<string,object> d,string key,bool fallback){
        object v;
        return d.TryGetValue(key,out v)&&v is bool?(bool)v:fallback;
    }
    public static string Kind(string kind,string name){
        var k=(kind??"").ToLowerInvariant();
        if(k=="headphone"||k=="headphones"||k=="earbuds"||k=="audio")return "headset";
        if(k=="gamepad")return "controller";
        if(new[]{"headset","mouse","keyboard","controller","phone","computer"}.Contains(k))return k;
        var n=(name??"").ToLowerInvariant();
        if(Regex.IsMatch(n,@"mouse|мышь|aerox|superlight|basilisk|deathadder|viper|logitech mx master|kysona|zaopin|finalmouse|pulsar xlite|vgn dragonfly|атк|atk n[0-9]"))return "mouse";
        if(Regex.IsMatch(n,@"heads?et|headphone|hands.?free|earbud|airpods|arctis|blackshark|barracuda|kraken|cloud (alpha|core|stinger|ii|iii)|наушники|wh-1000|wf-1000"))return "headset";
        if(Regex.IsMatch(n,@"key(board|chron)|клавиатура|g915|g913|nus phy|nuphy"))return "keyboard";
        if(Regex.IsMatch(n,@"controller|gamepad|dualsense|dualshock|xbox|геймпад"))return "controller";
        if(Regex.IsMatch(n,@"iphone|pixel [0-9]|galaxy [as][0-9]"))return "phone";
        return "other";
    }
    public static List<BatteryReading> Parse(string output,bool jsonMode){
        var results=new List<BatteryReading>();
        if(String.IsNullOrWhiteSpace(output)||output.Length>128*1024)return results;
        if(jsonMode){
            try{
                var root=new JavaScriptSerializer{MaxJsonLength=128*1024,RecursionLimit=10}.DeserializeObject(output.TrimStart('\ufeff')) as object[];
                if(root==null)return results;
                foreach(var item in root.Take(256)){
                    var d=item as Dictionary<string,object>;object raw;int percent;
                    if(d==null||!Flag(d,"connected",true)||!d.TryGetValue("percent",out raw)||!(raw is int))continue;
                    percent=(int)raw;if(percent<0||percent>100)continue;
                    string name=Clean(Text(d,"name"),"Wireless device"),key=Clean(Text(d,"key"),name);
                    results.Add(new BatteryReading{Key=key,Name=name,Percent=percent,Kind=Kind(Text(d,"kind"),name),Charging=Flag(d,"charging",false),Asleep=Flag(d,"asleep",false),Source="BatteryHub"});
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
        }else foreach(string line in output.Split('\n').Take(256)){
            var match=legacy.Match(line.TrimEnd('\r'));int percent;
            if(!match.Success||!Int32.TryParse(match.Groups["percent"].Value,out percent)||percent>100)continue;
            var state=match.Groups["state"].Value.ToLowerInvariant();
            if(state.Contains("disconnected")||state.Contains("offline"))continue;
            var key=Clean(match.Groups["key"].Value,"");
            var name=Clean(match.Groups["name"].Value,"Wireless device");
            results.Add(new BatteryReading{Key=key,Name=name,Kind=Kind(null,name+" "+key),Percent=percent,Charging=state.Contains("charging")&&!state.Contains("discharging")&&!state.Contains("not charging"),Asleep=state.Contains("asleep")||state.Contains("sleeping"),Source="BatteryHub"});
        }
        return results.GroupBy(r=>r.Key,StringComparer.OrdinalIgnoreCase).Select(g=>g.OrderBy(x=>x.Asleep).First()).ToList();
    }

    static IEnumerable<string> Installations(){
        var programFiles=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")};
        foreach(var app in new[]{"BatteryHub","Wireless Battery"})
            foreach(var root in programFiles.Where(x=>!String.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase)){
                var file=Path.Combine(root,app,app=="BatteryHub"?"BatteryHub.exe":"WirelessBattery.exe");
                if(File.Exists(file))yield return file;
            }
    }
    // Older executables interpret unknown switches as normal tray startup. Check for the CLI literal before launch.
    static bool HasFlag(string file,string flag){
        var info=new FileInfo(file);
        if(info.Length>32*1024*1024)return false;
        byte[] raw=File.ReadAllBytes(file);
        return Encoding.ASCII.GetString(raw).Contains(flag+"\0")
            ||Encoding.Unicode.GetString(raw).Contains(flag+"\0")
            ||(raw.Length>2&&Encoding.Unicode.GetString(raw,1,(raw.Length-1)&~1).Contains(flag+"\0"));
    }
    static string Decode(byte[] raw){
        if(raw.Length>=2&&(raw[0]==255&&raw[1]==254||raw[1]==0||Enumerable.Range(0,Math.Min(64,raw.Length/2)).Count(i=>raw[i*2+1]==0)>Math.Min(64,raw.Length/2)/3))return Encoding.Unicode.GetString(raw).TrimStart('\ufeff');
        try{return new UTF8Encoding(false,true).GetString(raw).TrimStart('\ufeff');}
        catch(DecoderFallbackException){return CultureInfo.CurrentCulture.TextInfo.OEMCodePage>0?Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(raw):Encoding.ASCII.GetString(raw);}
    }
    static void CopyOutput(Stream input,MemoryStream output){
        var buffer=new byte[4096];int read;
        while((read=input.Read(buffer,0,buffer.Length))>0)
            if(output.Length+read<=128*1024)output.Write(buffer,0,read);
    }
    static string Invoke(string file,string flag){
        using(var proc=new Process{StartInfo=new ProcessStartInfo(file,flag){WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true}})
        using(var output=new MemoryStream()){
            if(!proc.Start())return null;
            var pipe=Task.Factory.StartNew(()=>CopyOutput(proc.StandardOutput.BaseStream,output),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            if(!proc.WaitForExit(7000)){
                try{proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                return null;
            }
            return proc.ExitCode==0&&pipe.Wait(500)?Decode(output.ToArray()):null;
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct DevInfo {public int Size;public Guid Class;public uint Instance;public IntPtr Reserved;}
    [StructLayout(LayoutKind.Sequential)] struct PropKey {public Guid Format;public uint Id;}
    [DllImport("setupapi.dll",EntryPoint="SetupDiGetClassDevsW")] static extern IntPtr GetClassDevs(IntPtr guid,string enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",EntryPoint="SetupDiEnumDeviceInfo")] static extern bool EnumDevice(IntPtr set,uint index,ref DevInfo info);
    [DllImport("setupapi.dll",EntryPoint="SetupDiGetDevicePropertyW")] static extern bool GetProperty(IntPtr set,ref DevInfo info,ref PropKey key,out uint type,byte[] buffer,uint size,out uint required,uint flags);
    [DllImport("setupapi.dll",EntryPoint="SetupDiDestroyDeviceInfoList")] static extern bool FreeSet(IntPtr set);
    static byte[] Property(IntPtr set,ref DevInfo info,Guid guid,uint id,uint expectedType,uint extraType){
        var args=new PropKey{Format=guid,Id=id};uint type,size;var bytes=new byte[512];
        return GetProperty(set,ref info,ref args,out type,bytes,(uint)bytes.Length,out size,0)&&(type==expectedType||type==extraType)&&size>0&&size<=bytes.Length?bytes.Take((int)size).ToArray():null;
    }
    static readonly Guid BluetoothBattery=new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),DeviceNames=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
    static IEnumerable<BatteryReading> Bluetooth(){
        var set=GetClassDevs(IntPtr.Zero,null,IntPtr.Zero,6); // present devices; read properties only
        if(set==new IntPtr(-1))yield break;
        try{
            var node=new DevInfo{Size=Marshal.SizeOf(typeof(DevInfo))};
            for(uint index=0;index<8192&&EnumDevice(set,index,ref node);index++){
                var level=Property(set,ref node,BluetoothBattery,2,3,7);
                if(level==null||level[0]>100||(level.Length!=1&&(level.Length!=4||BitConverter.ToUInt32(level,0)>100)))continue;
                var text=Property(set,ref node,DeviceNames,14,18,18)??Property(set,ref node,DeviceNames,2,18,18);
                if(text==null)continue;
                var name=Clean(Encoding.Unicode.GetString(text).TrimEnd('\0'),"Bluetooth");
                name=Regex.Replace(name,@"\s+(Hands[- ]?Free(?:\s+(?:AG|HF))?|Avrcp Transport|Stereo)$","",RegexOptions.IgnoreCase);
                yield return new BatteryReading{Key="windows-bt:"+name,Name=name,Kind=Kind(null,name),Percent=level[0],Source="Windows"};
            }
        }finally{FreeSet(set);}
    }
    public static BatteryReading[] Read(bool companion){
        var devices=new List<BatteryReading>();
        if(companion)foreach(var file in Installations()){
            try{
                bool modern=HasFlag(file,"--json");
                if(!modern&&!HasFlag(file,"--list"))continue;
                devices.AddRange(Parse(Invoke(file,modern?"--json":"--list"),modern));
                break;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}catch(AggregateException){}
        }
        // Avoid conflicting/double readings: the companion already includes Bluetooth devices.
        if(devices.Count==0){
            try{devices.AddRange(Bluetooth().GroupBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()));}
            catch(ExternalException){}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        var state=System.Windows.Forms.SystemInformation.PowerStatus;
        float charge=state.BatteryLifePercent;
        var status=state.BatteryChargeStatus;
        if(status!=System.Windows.Forms.BatteryChargeStatus.Unknown&&(status&System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)==0&&charge>=0&&charge<=1)
            devices.Add(new BatteryReading{Key="windows:pc",Name="PC",Kind="computer",Percent=(int)Math.Round(charge*100),Source="Windows",Charging=(status&System.Windows.Forms.BatteryChargeStatus.Charging)!=0});
        return devices.ToArray();
    }
}

public partial class Desk {
    StackPanel liveBatteryPanel;
    BatteryReading[] batteryReadings=new BatteryReading[0];
    DateTime batteryWindowsNext,batteryCompanionNext;
    bool batteryReadPending;
    BatteryReading[] replicaBatteryWindows=new BatteryReading[0],replicaBatteryCompanion=new BatteryReading[0];

    sealed class BatteryLowNotice {
        readonly Dictionary<string,DateTime> announced=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
        DateTime nextNotice;
        public BatteryReading[] Consider(IEnumerable<BatteryReading> current,int threshold,DateTime now){
            if(threshold<5||threshold>40)return new BatteryReading[0];
            foreach(string stale in announced.Where(x=>now-x.Value>TimeSpan.FromDays(7)).Select(x=>x.Key).ToArray())announced.Remove(stale);
            var usable=current.Where(x=>x!=null&&!String.IsNullOrEmpty(x.Key)&&!x.Asleep&&x.Percent>=0&&x.Percent<=100).ToArray();
            foreach(var reading in usable){
                if(reading.Charging||reading.Percent>=threshold+5)announced.Remove(reading.Key);
            }
            if(now<nextNotice)return new BatteryReading[0];
            var devices=usable.Where(x=>!x.Charging&&x.Percent<=threshold&&!announced.ContainsKey(x.Key))
                .GroupBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>x.OrderBy(d=>d.Percent).First())
                .OrderBy(x=>x.Percent).Take(4).ToArray();
            if(devices.Length==0)return devices;
            nextNotice=now.AddMinutes(30);
            foreach(var device in devices)announced[device.Key]=now;
            return devices;
        }
    }
    readonly BatteryLowNotice batteryLowNotice=new BatteryLowNotice();
    static int BatteryLowThreshold(BatteryOptions options){return Math.Max(5,Math.Min(40,options.LowThreshold));}
    void CheckLowBatteryNotice(BatteryReading[] data,Placement current,DateTime now){
        if(!current.Visible||studioFocus||fullscreenPaused||IsDesignPreview||IsDesignSelfTest)return;
        var options=BatterySettings(current);
        if(!options.LowWarnings)return;
        var low=batteryLowNotice.Consider(BatterySelection(data,options.Filter),BatteryLowThreshold(options),now);
        if(low.Length==0||!tray.Visible)return;
        var message=String.Join(" · ",low.Select(x=>x.Name+" "+x.Percent.ToString(UiCulture)+"%"));
        if(message.Length>220)message=message.Substring(0,217)+"...";
        tray.ShowBalloonTip(5000,L("Низкий заряд устройства","Device battery is low"),message,System.Windows.Forms.ToolTipIcon.Warning);
    }
    static readonly string[] batteryFilters={"all","headset","mouse","keyboard","controller","phone","computer","other"};
    static BatteryOptions BatterySettings(Placement pos){return pos.Battery??(pos.Battery=new BatteryOptions());}
    static string BatteryFilter(string value){return batteryFilters.Contains(value)?value:"all";}
    static string BatteryName(string kind){
        switch(kind){
            case "headset": return L("Наушники","Headset");
            case "mouse": return L("Мышь","Mouse");
            case "keyboard": return L("Клавиатура","Keyboard");
            case "controller": return L("Геймпад","Controller");
            case "phone": return L("Телефон","Phone");
            case "computer": return L("Компьютер","Computer");
            case "other": return L("Другие устройства","Other devices");
            default:return L("Все устройства","All devices");
        }
    }
    static string BatteryGlyph(string kind){
        switch(kind){
            case "headset":return "\uE7F6";
            case "mouse":return "\uE962";
            case "keyboard":return "\uE765";
            case "controller":return "\uE7FC";
            case "phone":return "\uE8EA";
            case "computer":return "\uE7F4";
            default:return "\uE850";
        }
    }
    static IEnumerable<BatteryReading> BatterySelection(IEnumerable<BatteryReading> readings,string filter){
        return readings.Where(d=>BatteryFilter(filter)=="all"||d.Kind==filter).OrderBy(d=>d.Asleep).ThenBy(d=>Array.IndexOf(batteryFilters,d.Kind)).ThenBy(d=>d.Name,StringComparer.CurrentCultureIgnoreCase);
    }
    string BatteryBlockValue(string filter){
        var reading=BatterySelection(batteryReadings,filter).FirstOrDefault();
        return reading==null?"—":reading.Percent.ToString(UiCulture)+"%";
    }
    void BuildBatteryWidget(StackPanel host,Placement pos){
        liveBatteryPanel=new StackPanel{Name="BatteryLivePanel"};host.Children.Add(liveBatteryPanel);
        PaintBatteryWidget(pos);
        RefreshBatteryReadings();
    }
    FrameworkElement BatteryWidgetPreview(Placement draft){
        var shown=new StackPanel{Name="BatteryPreview"};
        var examples=new[]{
            new BatteryReading{Key="sample-h",Name=BatteryName("headset"),Kind="headset",Percent=22,Source="BatteryHub"},
            new BatteryReading{Key="sample-m",Name=BatteryName("mouse"),Kind="mouse",Percent=85,Source="BatteryHub"},
            new BatteryReading{Key="sample-k",Name=BatteryName("keyboard"),Kind="keyboard",Percent=70,Source="BatteryHub"},
            new BatteryReading{Key="sample-g",Name=BatteryName("controller"),Kind="controller",Percent=61,Source="BatteryHub"},
            new BatteryReading{Key="sample-p",Name=BatteryName("phone"),Kind="phone",Percent=52,Source="BatteryHub"},
            new BatteryReading{Key="sample-c",Name="PC",Kind="computer",Percent=48,Source="Windows"},
            new BatteryReading{Key="sample-o",Name=BatteryName("other"),Kind="other",Percent=38,Source="BatteryHub"}};
        PaintBatteryPanel(shown,draft,examples,true);
        return shown;
    }
    void PaintBatteryWidget(Placement pos){
        if(liveBatteryPanel!=null)PaintBatteryPanel(liveBatteryPanel,pos,batteryReadings,false);
    }
    void PaintBatteryPanel(StackPanel host,Placement pos,BatteryReading[] data,bool isPreview){
        var opts=BatterySettings(pos);host.Children.Clear();
        var rows=BatterySelection(data,opts.Filter).Take(Math.Max(1,Math.Min(8,opts.Slots))).ToArray();
        var foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
        var accent=WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
        if(rows.Length==0){
            var empty=Label(L("Нет данных о заряде","No battery readings"),12,foreground);
            empty.TextWrapping=TextWrapping.Wrap;host.Children.Add(MarkWidgetMoveRole(isPreview?MarkDraftRole(empty,"text"):empty,"widget-status"));
        }else{
            var wrap=new WrapPanel();
            int slot=0;
            foreach(var d in rows){
                var item=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,13,1),Opacity=d.Asleep?.55:1};
                string value=d.Percent.ToString(UiCulture)+"%";
                item.ToolTip=d.Name+" · "+d.Source+(d.Asleep?" · "+L("Устройство спит","Device asleep"):"");
                System.Windows.Automation.AutomationProperties.SetName(item,d.Name+" "+value);
                if(opts.ShowIcons){
                    var glyph=Label(BatteryGlyph(d.Kind),14,accent);
                    glyph.FontFamily=new FontFamily("Segoe MDL2 Assets");glyph.VerticalAlignment=VerticalAlignment.Center;glyph.Margin=new Thickness(0,0,5,0);item.Children.Add(MarkWidgetMoveRole(isPreview?MarkDraftRole(glyph,"accent"):glyph,IndexedMoveRole("widget-detail-",slot)));
                }
                if(opts.ShowNames){
                    var label=Label(d.Name,11,foreground);label.TextTrimming=TextTrimming.CharacterEllipsis;label.MaxWidth=95;label.VerticalAlignment=VerticalAlignment.Center;
                    label.Margin=new Thickness(0,0,5,0);item.Children.Add(MarkWidgetMoveRole(isPreview?MarkDraftRole(label,"text"):label,IndexedMoveRole("widget-label-",slot)));
                }
                var pc=Label(value+(d.Charging?" \u26A1":""),16,foreground);pc.FontWeight=FontWeights.SemiBold;pc.VerticalAlignment=VerticalAlignment.Center;
                item.Children.Add(MarkWidgetMoveRole(isPreview?MarkDraftRole(pc,"text"):pc,IndexedMoveRole("widget-value-",slot++)));wrap.Children.Add(item);
            }
            host.Children.Add(wrap);
        }
        if(opts.ShowSource){
            var status=isPreview?L("Пример","Preview"):rows.Length==0
                ?(opts.UseCompanion?L("BatteryHub / Windows · нет подходящих устройств","BatteryHub / Windows · no matching devices"):L("Windows · BatteryHub выключен","Windows · BatteryHub disabled"))
                :String.Join(" + ",rows.Select(x=>x.Source).Distinct());
            var cap=Label(status,9,foreground);cap.Opacity=.65;cap.Margin=new Thickness(0,4,0,0);cap.TextWrapping=TextWrapping.Wrap;host.Children.Add(MarkWidgetMoveRole(isPreview?MarkDraftRole(cap,"text"):cap,"widget-footer"));
        }
    }
    void AddBatteryOptions(StackPanel box,Placement draft,Action redraw){
        var opts=BatterySettings(draft);
        var chooser=new ComboBox{Name="BatteryFilterOptions",ItemsSource=batteryFilters.Select(BatteryName).ToArray(),SelectedIndex=Array.IndexOf(batteryFilters,BatteryFilter(opts.Filter)),MinHeight=28};
        chooser.SelectionChanged+=(s,e)=>{if(chooser.SelectedIndex>=0){opts.Filter=batteryFilters[chooser.SelectedIndex];redraw();}};
        box.Children.Add(Label(L("Устройства","Devices"),12,StudioText));box.Children.Add(chooser);
        var count=new ComboBox{Name="BatterySlotCount",ItemsSource=Enumerable.Range(1,8).ToArray(),SelectedItem=Math.Min(8,Math.Max(1,opts.Slots)),MinHeight=28};
        count.SelectionChanged+=(s,e)=>{if(count.SelectedItem is int){opts.Slots=(int)count.SelectedItem;redraw();}};
        box.Children.Add(Label(L("Максимум устройств","Maximum devices"),12,StudioText));box.Children.Add(count);
        AddBatteryOption(box,L("Значки","Device icons"),opts.ShowIcons,v=>opts.ShowIcons=v,redraw);
        AddBatteryOption(box,L("Названия устройств","Device names"),opts.ShowNames,v=>opts.ShowNames=v,redraw);
        AddBatteryOption(box,L("Подпись источника","Source caption"),opts.ShowSource,v=>opts.ShowSource=v,redraw);
        AddBatteryOption(box,L("Читать заряд через установленный BatteryHub","Use installed BatteryHub for battery readings"),opts.UseCompanion,v=>opts.UseCompanion=v,redraw);
        var hint=Label(L("BatteryHub необязателен: без него Slot использует данные Windows. Если BatteryHub установлен и поддерживает экспорт, Slot может читать заряд из него.",
            "BatteryHub is optional: Slot can use Windows readings or read batteries from an installed BatteryHub with export support."),11,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);

        AddBatteryOption(box,L("Предупреждать о низком заряде","Warn when battery is low"),opts.LowWarnings,v=>opts.LowWarnings=v,redraw);
        var threshold=new ComboBox{Name="BatteryLowWarningThreshold",ItemsSource=Enumerable.Range(1,8).Select(x=>x*5).ToArray(),
            SelectedItem=5*(int)Math.Round(BatteryLowThreshold(opts)/5.0),MinHeight=28};
        threshold.SelectionChanged+=(s,e)=>{if(threshold.SelectedItem is int){opts.LowThreshold=(int)threshold.SelectedItem;redraw();}};
        System.Windows.Automation.AutomationProperties.SetName(threshold,L("Порог предупреждения в процентах","Battery warning threshold in percent"));
        box.Children.Add(Label(L("Предупреждать при заряде ниже или равном (%)","Warn when charge is at or below (%)"),11,StudioMuted));
        box.Children.Add(threshold);
        const string github="https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/releases/latest";
        const string upstream="https://git.krisgfx.com/krisgfx/Wireless-Device-Battery-Monitor/releases";
        var access=new WrapPanel{Margin=new Thickness(0,7,0,0)};
        var download=StudioButton(L("BatteryHub на GitHub","BatteryHub on GitHub"),()=>OpenDeskLink(github));
        download.Name="BatteryHubOfficialGitHub";download.Tag=github;download.ToolTip=L("Открыть страницу выпусков и установщиков","Open the release and installer page");access.Children.Add(download);
        var releases=StudioButton(L("Свежие выпуски автора","Maintainer’s newer releases"),()=>OpenDeskLink(upstream));
        releases.Name="BatteryHubMaintainerReleases";releases.Tag=upstream;access.Children.Add(releases);box.Children.Add(access);
        AddCompanionSetupGuide(box,access,"BatterySetupGuide","BatteryHub / Wireless Battery",new[]{
            new[]{L("Скачай установщик для Windows","Download the Windows installer"),L("На странице релизов автора скачай BatteryHub-Setup-…exe, например BatteryHub-Setup-1.1.2.exe. Для автоматического поиска в Slot выбирай установщик, а не portable ZIP.","On the maintainer's releases page, download the BatteryHub-Setup installer for Windows, for example BatteryHub-Setup-1.1.2.exe. Use the installer rather than the portable ZIP so Slot can find it automatically.")},
            new[]{L("Установи и подключи устройство","Install and connect your device"),L("Запусти установщик и оставь стандартную папку. Подключи наушники, мышь или другое устройство через Bluetooth либо его USB-приёмник, включи его и открой BatteryHub из меню «Пуск». Проверь, что устройство и процент заряда видны в BatteryHub.","Run the installer and keep the default folder. Pair your headset, mouse or other device over Bluetooth or connect its USB receiver. Turn the device on, launch BatteryHub from Start, and check that it shows a battery percentage.")},
            new[]{L("Подключи к виджету","Connect the widget"),L("В настройках виджета заряда включи «Читать заряд через установленный BatteryHub» и сохрани. Для проверки выбери все устройства и включи подпись источника: рядом с показаниями появится BatteryHub, если данные пришли от него.","In the battery widget settings, turn on Use installed BatteryHub for battery readings and save. To check it, show all devices and enable Source caption. BatteryHub appears as the source if its readings are being used.")},
            new[]{L("Если заряда нет","If a battery is missing"),L("Выведи устройство из сна и проверь его в BatteryHub. Если там процент есть, проверь стандартную папку установки и настройки виджета. Без BatteryHub Slot может всё равно показать совместимые данные Windows; неподдерживаемые устройства могут не появиться.","Wake the device and check it in BatteryHub. If BatteryHub shows a percentage, check the default install folder and widget settings. Slot can still show compatible Windows readings without BatteryHub; unsupported devices may not appear.")}
        });
    }
    static void AddBatteryOption(StackPanel box,string label,bool value,Action<bool> apply,Action redraw){
        var check=new CheckBox{Content=label,IsChecked=value,Foreground=StudioText,Margin=new Thickness(0,5,0,0)};
        check.Checked+=(s,e)=>{apply(true);redraw();};check.Unchecked+=(s,e)=>{apply(false);redraw();};box.Children.Add(check);
    }
    static string BatteryFingerprint(IEnumerable<BatteryReading> data){
        return String.Join("|",data.Select(x=>x.Key+"/"+x.Name+"/"+x.Kind+"/"+x.Source+"/"+x.Percent+"/"+x.Charging+"/"+x.Asleep));
    }
    BatteryReading[] BatteryReplicaData(Placement pos){
        return BatterySettings(pos).UseCompanion?replicaBatteryCompanion:replicaBatteryWindows;
    }
    void RefreshBatteryReadings(){
        if(IsDesignSelfTest||IsDesignPreview||fullscreenPaused||batteryReadPending||p==null)return;
        Placement original;bool hasOriginal=p.Layout.TryGetValue("battery",out original)&&original!=null;
        var configs=WidgetInstances("battery").Where(id=>id!="battery"&&p.Layout[id].Visible).Select(id=>p.Layout[id]).ToList();
        if(hasOriginal)configs.Add(original);
        var now=DateTime.UtcNow;
        bool windows=configs.Any(x=>!BatterySettings(x).UseCompanion)&&now>=batteryWindowsNext;
        bool companion=configs.Any(x=>BatterySettings(x).UseCompanion)&&now>=batteryCompanionNext;
        if(!windows&&!companion)return;
        batteryReadPending=true;
        if(windows)batteryWindowsNext=now.AddMinutes(2);
        if(companion)batteryCompanionNext=now.AddMinutes(2);
        Task.Factory.StartNew(()=>{
            BatteryReading[] local=null,external=null;
            if(windows)try{local=BatteryReadings.Read(false);}catch(Exception){local=new BatteryReading[0];}
            if(companion)try{external=BatteryReadings.Read(true);}catch(Exception){external=new BatteryReading[0];}
            Dispatcher.BeginInvoke(new Action(()=>{
                batteryReadPending=false;if(fullscreenPaused||quitting)return;
                bool changed=false;
                if(local!=null){changed=BatteryFingerprint(local)!=BatteryFingerprint(replicaBatteryWindows);replicaBatteryWindows=local;}
                if(external!=null){changed|=BatteryFingerprint(external)!=BatteryFingerprint(replicaBatteryCompanion);replicaBatteryCompanion=external;}
                var at=DateTime.UtcNow;
                foreach(string id in WidgetInstances("battery").ToArray()){
                    Placement current=p.Layout[id];if(current.Visible)CheckLowBatteryNotice(BatteryReplicaData(current),current,at);
                }
                Placement selected;if(p.Layout.TryGetValue("battery",out selected)&&selected!=null){
                    var data=BatteryReplicaData(selected);changed|=BatteryFingerprint(data)!=BatteryFingerprint(batteryReadings);batteryReadings=data;
                    if(changed)PaintBatteryWidget(selected);
                }
                if(changed){PaintReplicaReadouts("battery");RefreshCustomWidgetReadouts();}
            }));
        },CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
    }
    void CheckBatteryWidget(){
        var modern=BatteryReadings.Parse("[{\"key\":\"h\",\"name\":\"Headset\",\"kind\":\"headset\",\"percent\":22,\"connected\":true},{\"key\":\"m\",\"name\":\"Mouse\",\"kind\":\"mouse\",\"percent\":85,\"charging\":true},{\"key\":\"bad\",\"name\":\"Off\",\"percent\":95,\"connected\":false},{\"key\":\"missing\",\"name\":\"Missing\",\"percent\":null},{\"key\":\"empty\",\"name\":\"Empty\",\"percent\":0}]",true);
        var legacy=BatteryReadings.Parse("Arctis Nova 7 [2.4 GHz receiver] 22% (ss:1)\r\nDeathAdder [2.4 GHz receiver] 85% charging (rz:1)\r\nRandom text without a reading",false);
        CheckStudio(modern.Count==3&&modern.Any(x=>x.Percent==0)&&modern.Any(x=>x.Kind=="mouse"&&x.Charging)&&legacy.Count==2&&legacy[0].Kind=="headset"&&legacy[1].Charging,"BatteryHub JSON and Wireless Battery legacy text preserve real percent values and exclude invalid/disconnected devices");
        CheckStudio(BatteryReadings.Parse("{bad",true).Count==0&&BatteryReadings.Parse("Unknown [USB] 255% (x)",false).Count==0,"Invalid battery samples do not become 0%");
        var draft=new Placement();draft.Battery.Filter="headset";draft.Battery.ShowNames=true;
        var model=json.Deserialize<BatteryOptions>(json.Serialize(draft.Battery.Copy()));
        var preview=BatteryWidgetPreview(draft);
        var optionsUI=new StackPanel();AddBatteryOptions(optionsUI,draft,()=>{});
        CheckStudio(StudioTestChildren(optionsUI).OfType<Button>().Any(x=>x.Name=="BatteryHubOfficialGitHub"&&Equals(x.Tag,"https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/releases/latest"))&&
            StudioTestChildren(optionsUI).OfType<Button>().Any(x=>x.Name=="BatteryHubMaintainerReleases")&&!model.UseCompanion,
            "Official BatteryHub links do not opt the user into companion access");
        CheckCompanionSetupGuide(optionsUI,"BatterySetupGuide","BatteryHub-Setup");
        CheckStudio(!draft.Battery.UseCompanion,"Viewing the setup guide does not enable companion reads");

        var notices=new BatteryLowNotice();var at=new DateTime(2026,1,1);
        var reading=new BatteryReading{Key="m",Name="Mouse",Kind="mouse",Percent=18};
        CheckStudio(notices.Consider(new[]{reading},20,at).Length==1&&notices.Consider(new[]{reading},20,at.AddMinutes(40)).Length==0,
            "Low battery notice only fires once per depletion even after the global reminder window");
        var second=new BatteryReading{Key="s",Name="Second",Percent=13};
        CheckStudio(notices.Consider(new[]{second},20,at.AddMinutes(1)).Length==0,
            "Low battery warnings are rate limited across devices");
        reading.Percent=25;notices.Consider(new[]{reading},20,at.AddMinutes(45));
        reading.Percent=17;reading.Asleep=true;
        CheckStudio(notices.Consider(new[]{reading},20,at.AddMinutes(46)).Length==0,"Sleeping devices do not generate alerts");
        reading.Asleep=false;
        CheckStudio(notices.Consider(new[]{reading},20,at.AddMinutes(47)).Length==1,"Recovered device can warn again upon a new depletion");
        var opt=draft.Battery.Copy();opt.LowWarnings=true;opt.LowThreshold=25;
        var restoredAlerts=json.Deserialize<BatteryOptions>(json.Serialize(opt));
        CheckStudio(!draft.Battery.LowWarnings&&restoredAlerts.LowWarnings&&BatteryLowThreshold(restoredAlerts)==25,
            "Low battery warnings are opt-in and retain their threshold");
        var parts=StudioTestChildren(preview).OfType<TextBlock>().ToArray();
        CheckStudio(parts.Any(x=>x.Text=="22%"&&DraftRole(x)=="text")&&parts.Any(x=>x.Text==BatteryGlyph("headset")&&DraftRole(x)=="accent"),"Battery preview percentage and icon select the actual text and accent colors");
        CheckStudio(!model.UseCompanion&&model.ShowNames&&model.Filter=="headset"&&StudioTestChildren(preview).OfType<TextBlock>().Any(x=>x.Text=="22%")&&!StudioTestChildren(preview).OfType<TextBlock>().Any(x=>x.Text=="85%"),"Battery filter applies to preview and companion access stays opt-in");
    }
}

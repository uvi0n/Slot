using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Desk {
    sealed class AppPalette {
        public readonly string Id,Name,Base,Rail,Panel,Edge,Text,Muted,Accent,Selected,WidgetTop,WidgetBottom;
        public AppPalette(string id,string name,string basis,string rail,string panel,string edge,string text,string muted,string accent,string selected,string top,string bottom){
            Id=id;Name=name;Base=basis;Rail=rail;Panel=panel;Edge=edge;Text=text;Muted=muted;Accent=accent;Selected=selected;WidgetTop=top;WidgetBottom=bottom;
        }
    }
    static readonly AppPalette[] appPalettes={
        new AppPalette("Midnight","Графит","#151A21","#191F28","#222A34","#3E4A58","#F2F6FB","#B8C5D3","#A4E8CA","#304A43","#29333D","#1A232D"),
        new AppPalette("Paper","Светлая","#F2F0EA","#EAE7DF","#FCFBF8","#C9C4B8","#252622","#595B53","#286854","#D4E5DC","#F3E9D7","#EBE6DA"),
        new AppPalette("Vinyl","Контраст","#121213","#19191A","#212123","#525254","#FBFBFC","#C5C6C9","#E4E6EA","#393A3D","#252528","#141416"),
        new AppPalette("Orchid","Орхидея","#211A2B","#292135","#332941","#554660","#FAF1FF","#D1BEDD","#E7BBF5","#513D57","#523C58","#32283D"),
        new AppPalette("Pixel Arcade","Аркада","#14211B","#192B22","#23382C","#405C4B","#E6F7E9","#B2C9B8","#A6EA8B","#344D38","#192B23","#192B23"),
        new AppPalette("Sorbet","Сорбет","#FFF1EE","#F5E4E6","#FFFAF8","#D7B5BC","#3B242D","#6D4B56","#9D3A54","#F5D6DE","#F8DAD0","#F1CDD9"),
        new AppPalette("Glacier","Ледник","#141F2C","#1B2939","#243548","#425872","#EFF7FF","#B5C9DF","#9BDBFF","#324E68","#254761","#1E324B")
    };
    static AppPalette Palette(string id){return appPalettes.FirstOrDefault(x=>x.Id==id)??appPalettes[0];}
    static SolidColorBrush LiveBrush(string hex){
        var b=ColorBrush(hex);
        b.BeginAnimation(Brush.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(1,1,new Duration(TimeSpan.Zero)));
        return b;
    }
    static readonly SolidColorBrush StudioBase=LiveBrush("#151A21"),StudioRail=LiveBrush("#191F28"),StudioPanel=LiveBrush("#222A34"),StudioEdge=LiveBrush("#3E4A58"),
        StudioText=LiveBrush("#F2F6FB"),StudioMuted=LiveBrush("#B8C5D3"),StudioMint=LiveBrush("#A4E8CA"),StudioSelected=LiveBrush("#304A43"),
        StudioOnAccent=LiveBrush("#172B23"),StudioError=LiveBrush("#FFAF9F"),StudioGood=LiveBrush("#A4E8CA");
    static void PaintBrush(SolidColorBrush b,string hex){PaintBrush(b,ColorBrush(hex).Color);}
    static void PaintBrush(SolidColorBrush b,Color color){b.Color=color;}
    void ApplyAppPalette(){
        var v=EffectiveSlotInterface();PaintBrush(StudioBase,v.Base);PaintBrush(StudioRail,v.Rail);PaintBrush(StudioPanel,v.Panel);PaintBrush(StudioEdge,v.Edge);
        PaintBrush(StudioText,v.Text);PaintBrush(StudioMuted,v.Muted);PaintBrush(StudioSelected,v.Selected);
        var accent=ColorBrush(ValidAccent(p.Accent)?p.Accent:v.Accent);
        if(lightInterfaceAccentNeedsContrast(v,accent.Color))accent=new SolidColorBrush(ReadableWidgetTone(accent.Color,StudioBase.Color));
        PaintBrush(StudioMint,accent.Color);
        PaintBrush(StudioOnAccent,((SolidColorBrush)SwatchInk(accent.Color)).Color);
        bool light=v==slotLight||v.Id=="Paper"||v.Id=="Sorbet";
        PaintBrush(StudioError,light?"#9B2736":"#FFAF9F");PaintBrush(StudioGood,light?"#245B46":"#BEECD3");
        RegisterStudioColors(Application.Current.Resources);
    }
    static void RegisterStudioColors(ResourceDictionary r){
        foreach(var item in new[]{new object[]{"StudioPanel",StudioPanel},new object[]{"StudioEdge",StudioEdge},new object[]{"StudioText",StudioText},new object[]{"StudioSelected",StudioSelected},new object[]{"StudioAccent",StudioMint},new object[]{"StudioOnAccent",StudioOnAccent}})
            r[item[0]]=new SolidColorBrush(((SolidColorBrush)item[1]).Color);
    }
    static Border ThemeSample(AppPalette v){
        var layout=new DockPanel{Height=65,Background=ColorBrush(v.Base),ClipToBounds=true};
        var rail=new StackPanel{Width=25,Background=ColorBrush(v.Rail),Margin=new Thickness(0,0,4,0)};
        DockPanel.SetDock(rail,Dock.Left);layout.Children.Add(rail);
        foreach(var hex in new[]{v.Accent,v.Edge,v.Edge})rail.Children.Add(new Border{Background=ColorBrush(hex),CornerRadius=new CornerRadius(2),Height=4,Width=11,Margin=new Thickness(0,8,0,0)});
        var clock=Label("21:55",19,ColorBrush(v.Text));clock.HorizontalAlignment=HorizontalAlignment.Center;clock.VerticalAlignment=VerticalAlignment.Center;
        if(v.Id=="Pixel Arcade")clock.FontFamily=new FontFamily("Consolas");
        layout.Children.Add(new Border{Margin=new Thickness(3,10,8,10),Child=clock,Background=ThemeWidgetFill(v.Id),CornerRadius=new CornerRadius(v.Id=="Pixel Arcade"?2:7)});
        return new Border{Child=layout,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=ColorBrush(v.Edge)};
    }
    static Brush ThemeWidgetFill(string id){
        if(id=="Pixel Arcade")return PixelPaper();
        if(id==Lemon||id==Mint||id==Rose)return ColorBrush(id==Lemon?"#FFE994":id==Mint?"#B5E6C7":"#F5C4CF");
        var v=Palette(id);return new LinearGradientBrush(ColorBrush(v.WidgetTop).Color,ColorBrush(v.WidgetBottom).Color,25);
    }
    string WidgetTheme(Placement pos){return String.IsNullOrEmpty(pos.Theme)?p.Theme:pos.Theme;}
    static readonly double[] widgetLinearChannels=BuildWidgetLinearChannels();
    static double[] BuildWidgetLinearChannels(){
        var values=new double[256];
        for(int i=0;i<values.Length;i++){
            double x=i/255.0;
            values[i]=x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);
        }
        return values;
    }
    static double WidgetColorLuma(Color color){
        return .2126*widgetLinearChannels[color.R]+.7152*widgetLinearChannels[color.G]+.0722*widgetLinearChannels[color.B];
    }
    static double WidgetColorContrast(Color a,Color b){
        double x=WidgetColorLuma(a),y=WidgetColorLuma(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
    }
    static Color ReadableWidgetTone(Color ink,Color background){
        if(WidgetColorContrast(ink,background)>=4.5)return ink;
        var safe=WidgetColorContrast(Colors.White,background)>WidgetColorContrast(Colors.Black,background)?Colors.White:Colors.Black;
        for(int i=1;i<=16;i++){
            var mixed=WallpaperMix(ink,safe,i/16.0);
            if(WidgetColorContrast(mixed,background)>=4.5)return mixed;
        }
        return safe;
    }
    static bool WidgetThemeBackgroundActive(Placement pos){
        return String.IsNullOrEmpty(pos.Material)||pos.Material=="Тема";
    }
    static Brush OverriddenWidgetTone(Placement pos,SolidColorBrush chosen){
        string solid=WidgetColor(pos,"background");
        if(pos.Material=="Прозрачный"||pos.MaterialOpacity<=.01&&pos.Material!="Пиксель")return chosen;
        if(pos.Material=="Сплошной цвет")return new SolidColorBrush(ReadableWidgetTone(chosen.Color,ColorBrush(solid??"#222931").Color));
        if(pos.Material=="Стекло"||pos.Material=="Под обои"||pos.Material=="Пиксель")
            return new SolidColorBrush(ReadableWidgetTone(chosen.Color,ColorBrush("#253345").Color));
        return chosen;
    }
    Brush ThemeWidgetInk(Placement pos){
        if(UsesAdaptiveWallpaper(pos))return AdaptiveWallpaperPalette(pos).Ink;
        string theme=WidgetTheme(pos);
        var chosen=ColorBrush(IsSticky(theme)?"#322F33":theme=="Pixel Arcade"?"#DDF6CD":Palette(theme).Text);
        return ResolveCoverInk(pos,theme,WidgetThemeBackgroundActive(pos)?chosen:OverriddenWidgetTone(pos,chosen),false);
    }
    Brush ThemeWidgetAccent(Placement pos){
        if(UsesAdaptiveWallpaper(pos))return WidgetBrush(pos,"accent",AdaptiveWallpaperPalette(pos).Accent);
        string id=WidgetTheme(pos);
        var chosen=String.IsNullOrEmpty(pos.Theme)&&ValidAccent(p.Accent)?ColorBrush(p.Accent):
            ColorBrush(IsSticky(id)?"#3F4632":Palette(id).Accent);
        return WidgetBrush(pos,"accent",ResolveCoverInk(pos,id,WidgetThemeBackgroundActive(pos)?chosen:OverriddenWidgetTone(pos,chosen),true));
    }
    void CheckIndependentThemeAndMaterial(){
        var blue=BuildBackdropPalette(ColorBrush("#1C4375").Color,ColorBrush("#2E587F").Color,.8);
        var cream=BuildBackdropPalette(ColorBrush("#FAE3C5").Color,ColorBrush("#F3D0C0").Color,.8);
        CheckStudio(blue.Top!=cream.Top&&blue.AccentColor!=cream.AccentColor&&
            new[]{blue,cream}.All(c=>WidgetColorContrast(c.InkColor,c.Top)>=4.5&&WidgetColorContrast(c.InkColor,c.Bottom)>=4.5&&
                WidgetColorContrast(c.AccentColor,c.Top)>=4.5&&WidgetColorContrast(c.AccentColor,c.Bottom)>=4.5),
            "Wallpaper colors adapt both background stops and readable default foregrounds");
        var adapted=new Placement{Theme="Paper",Material="Под обои"};
        adapted.Look.Colors["accent"]="#663399";adapted.Look.Colors["text"]="#F49D3E";
        CheckStudio(((SolidColorBrush)ThemeWidgetAccent(adapted)).Color==ColorBrush("#663399").Color&&
            ((SolidColorBrush)WidgetBrush(adapted,"text",ThemeWidgetInk(adapted))).Color==ColorBrush("#F49D3E").Color,
            "Wallpaper adaptation respects explicit color choices");
        var dark=new Placement{Theme="Midnight",Material="Стекло"};
        var light=new Placement{Theme="Paper",Material="Стекло"};
        var first=((SolidColorBrush)ThemeWidgetAccent(dark)).Color;
        var second=((SolidColorBrush)ThemeWidgetAccent(light)).Color;
        var typical=ColorBrush("#253345").Color;
        CheckStudio(!WidgetThemeBackgroundActive(dark)&&first!=second&&
            WidgetColorContrast(first,typical)>=4.5&&WidgetColorContrast(second,typical)>=4.5,
            "Glass preserves independent theme accents with readable default contrast");
        light.Material="Сплошной цвет";light.Look.Colors["background"]="#F5F5F5";
        light.Look.Colors["accent"]="#663399";
        CheckStudio(((SolidColorBrush)ThemeWidgetAccent(light)).Color==ColorBrush("#663399").Color&&
            WidgetColorContrast(((SolidColorBrush)ThemeWidgetInk(light)).Color,ColorBrush("#F5F5F5").Color)>=4.5,
            "Custom accent wins and default text stays readable on an explicit solid background");
    }
}

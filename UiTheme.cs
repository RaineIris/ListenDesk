using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace ListenDesk{
 static class UI{
  public static readonly Brush Ink=B("#24332F"), Muted=B("#62706A"), Accent=B("#286B56"), Canvas=B("#F2F4F1"), Paper=B("#FFFFFF"), Border=B("#DDE4DE"), Soft=B("#E5F0E9"), Danger=B("#A03934"), ErrorBg=B("#FCEDEB");
  public static readonly FontFamily Font=new FontFamily("Microsoft YaHei UI, Segoe UI");
  static ResourceDictionary Styles;
  public static Brush B(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
  static UI(){
   Styles=(ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <Style x:Key='ListenButton' TargetType='Button'>
     <Setter Property='Padding' Value='13,8'/><Setter Property='MinHeight' Value='36'/><Setter Property='FontSize' Value='13'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Cursor' Value='Hand'/><Setter Property='BorderThickness' Value='1'/><Setter Property='HorizontalContentAlignment' Value='Center'/><Setter Property='VerticalContentAlignment' Value='Center'/>
     <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='shell' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>
       <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>
      </Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shell' Property='Opacity' Value='0.86'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='shell' Property='Opacity' Value='0.68'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='shell' Property='Opacity' Value='0.42'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='shell' Property='BorderThickness' Value='2'/><Setter TargetName='shell' Property='BorderBrush' Value='#87AE9A'/></Trigger></ControlTemplate.Triggers>
     </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='ListenSlider' TargetType='Slider'>
     <Setter Property='MinHeight' Value='22'/><Setter Property='Focusable' Value='True'/><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Slider'><Border x:Name='focusShell' Background='Transparent' Padding='4,0' BorderBrush='Transparent' BorderThickness='1' CornerRadius='3'><Track x:Name='PART_Track' Margin='0' VerticalAlignment='Center' Height='17' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{TemplateBinding Value}'>
       <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2' Background='#286B56' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
       <Track.Thumb><Thumb Width='15' Height='15'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='#286B56' Stroke='#FFFFFF' StrokeThickness='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
       <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2' Background='#D9E3DC' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
      </Track></Border><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='PART_Track' Property='Opacity' Value='0.4'/></Trigger><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='focusShell' Property='BorderBrush' Value='#286B56'/></Trigger></ControlTemplate.Triggers></ControlTemplate>
     </Setter.Value></Setter>
    </Style>
    <Style x:Key='ListenComboItem' TargetType='ComboBoxItem'><Setter Property='Padding' Value='10,7'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='item' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='#E5F0E9'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='#D5E9DB'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    <Style x:Key='ListenCombo' TargetType='ComboBox'><Setter Property='FontSize' Value='13'/><Setter Property='MinHeight' Value='36'/><Setter Property='Padding' Value='10,6'/><Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#24332F'/><Setter Property='BorderBrush' Value='#DDE4DE'/><Setter Property='ItemContainerStyle' Value='{StaticResource ListenComboItem}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
       <ToggleButton x:Name='toggle' Focusable='False' IsChecked='{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' HorizontalContentAlignment='Stretch' VerticalContentAlignment='Stretch'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border CornerRadius='8' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Background='{TemplateBinding Background}' Padding='10,6'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='16'/></Grid.ColumnDefinitions><ContentPresenter VerticalAlignment='Center'/><Path Grid.Column='1' Data='M 2,5 L 7,10 L 12,5' Stroke='#62706A' StrokeThickness='1.4' VerticalAlignment='Center' HorizontalAlignment='Center'/></Grid></Border></ControlTemplate></ToggleButton.Template><ContentPresenter Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='0,0,18,0' VerticalAlignment='Center'/></ToggleButton>
       <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Bottom' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}' PopupAnimation='Fade'><Border Background='White' CornerRadius='8' BorderBrush='#DDE4DE' BorderThickness='1' Padding='4' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='250'><ScrollViewer VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter/></ScrollViewer></Border></Popup>
      </Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='toggle' Property='Opacity' Value='0.5'/></Trigger><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='toggle' Property='BorderBrush' Value='#286B56'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    </Style>
   </ResourceDictionary>");
  }
  public static TextBlock Text(string s,double size=13,Brush brush=null,bool bold=false){return new TextBlock{Text=s,FontFamily=Font,FontSize=size,Foreground=brush??Ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};}
  public static Button Btn(string s,bool primary=false,double height=36){var b=new Button{Content=s,Style=(Style)Styles["ListenButton"],FontFamily=Font,Height=height,MinHeight=height,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Stretch};Paint(b,primary);AutomationProperties.SetName(b,s);return b;}
  static Style CaptionStyle(bool close){
   var xaml="<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='0'/><Setter Property='Foreground' Value='#35413D'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='bg' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Background' Value='"+(close?"#E81123":"#E6EAE7")+"'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='bg' Property='Background' Value='"+(close?"#B90F1C":"#D4DDD7")+"'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bg' Property='Background' Value='#D7E7DF'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
   return (Style)XamlReader.Parse(xaml);
  }
  static Button CaptionButton(string name,double width,double height,bool close=false){
   var b=new Button{Width=width,Height=height,Style=CaptionStyle(close),Focusable=true,IsTabStop=true};b.ToolTip=name;AutomationProperties.SetName(b,name);System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b,true);return b;
  }
  static System.Windows.Shapes.Path CaptionIcon(string data,Brush stroke,double size=12,bool fill=false){
   return new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=stroke,StrokeThickness=1.25,Fill=fill?stroke:Brushes.Transparent,Width=size,Height=size,Stretch=Stretch.Uniform,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  }
  public static Button CaptionPin(Window w,double width=44,double height=32){
   var b=CaptionButton("置顶窗口",width,height);
   Action sync=()=>{bool pinned=w.Topmost;var c=pinned?Accent:Muted;var icon=CaptionIcon("M 5,2 L 11,2 L 10,6 L 13,9 L 3,9 L 6,6 Z M 8,9 L 8,14",c,15,pinned);if(!pinned){icon.RenderTransformOrigin=new Point(.5,.5);icon.RenderTransform=new RotateTransform(38);}b.Content=icon;b.ToolTip=pinned?"取消置顶":"置顶窗口";AutomationProperties.SetName(b,pinned?"取消置顶":"置顶窗口");};
   b.Click+=(s,e)=>{w.Topmost=!w.Topmost;sync();};sync();return b;
  }
  public static Button CaptionClose(Window w,double width=44,double height=32){
   var b=CaptionButton("关闭窗口",width,height,true);var icon=CaptionIcon("M 1,1 L 11,11 M 11,1 L 1,11",Ink,11);b.Content=icon;b.MouseEnter+=(s,e)=>icon.Stroke=Brushes.White;b.MouseLeave+=(s,e)=>icon.Stroke=Ink;b.Click+=(s,e)=>w.Close();return b;
  }
  public static void AddCaption(Window w){
   var body=(UIElement)w.Content;w.Content=null;w.WindowStyle=WindowStyle.None;
   System.Windows.Shell.WindowChrome.SetWindowChrome(w,new System.Windows.Shell.WindowChrome{CaptionHeight=32,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
   var outer=Grid(Star);outer.Background=Canvas;Row(outer,Px(32));Row(outer,Star);
   var top=Grid(Star,Auto,Auto,Auto,Auto);top.Background=Paper;
   var name=Grid(Auto,Star);name.Margin=new Thickness(10,0,6,0);
   var appIcon=new Image{Source=w.Icon,Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};
   var title=Text(w.Title,12,Ink);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;Put(name,appIcon,0,0);Put(name,title,0,1);Put(top,name,0,0);
   Put(top,CaptionPin(w),0,1);
   var min=CaptionButton("最小化",44,32);min.Content=CaptionIcon("M 1,6 L 11,6",Ink,11);min.Click+=(s,e)=>SystemCommands.MinimizeWindow(w);Put(top,min,0,2);
   var max=CaptionButton("最大化",44,32);Action updateMax=()=>{bool restored=w.WindowState==WindowState.Maximized;max.Content=CaptionIcon(restored?"M 3,4 L 9,4 9,11 2,11 2,4 Z M 4,4 L 4,1 12,1 12,8 9,8":"M 1,1 L 11,1 11,11 1,11 Z",Ink,11);max.ToolTip=restored?"还原":"最大化";AutomationProperties.SetName(max,restored?"还原":"最大化");};max.Click+=(s,e)=>{if(w.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(w);else SystemCommands.MaximizeWindow(w);};w.StateChanged+=(s,e)=>updateMax();updateMax();Put(top,max,0,3);
   Put(top,CaptionClose(w),0,4);Put(outer,top,0,0);Put(outer,body,1,0);w.Content=outer;
   // The OS keeps the usual resize, drag and double-click caption semantics.
  }
  public static void Paint(Button b,bool primary){b.Background=primary?Accent:Paper;b.Foreground=primary?Paper:Ink;b.BorderBrush=primary?Accent:Border;}
  public static void SetText(Button b,string text){b.Content=text;AutomationProperties.SetName(b,text);}
  public static Slider Slider(double min,double max,double val,string name){var s=new Slider{Style=(Style)Styles["ListenSlider"],Minimum=min,Maximum=max,Value=val,TickFrequency=1,IsSnapToTickEnabled=true,LargeChange=1,SmallChange=1,VerticalAlignment=VerticalAlignment.Center};AutomationProperties.SetName(s,name);return s;}
  public static ComboBox Combo(string label){var c=new ComboBox{Style=(Style)Styles["ListenCombo"],FontFamily=Font,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};AutomationProperties.SetName(c,label);c.SelectionChanged+=(s,e)=>{c.ToolTip=c.SelectedItem==null?label:c.SelectedItem.ToString();};return c;}
  public static Border Card(UIElement child,Thickness? padding=null,double radius=12){return new Border{Background=Paper,BorderBrush=Border,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(radius),Padding=padding??new Thickness(0),Child=child,SnapsToDevicePixels=true};}
  public static Grid Grid(params GridLength[] cols){var g=new Grid();foreach(var c in cols)g.ColumnDefinitions.Add(new ColumnDefinition{Width=c});return g;}
  public static readonly GridLength Auto=GridLength.Auto,Star=new GridLength(1,GridUnitType.Star);
  public static GridLength Px(double n){return new GridLength(n);}
  public static void Row(Grid g,GridLength len){g.RowDefinitions.Add(new RowDefinition{Height=len});}
  public static void Put(Grid g,UIElement e,int row,int col,int span=1){System.Windows.Controls.Grid.SetRow(e,row);System.Windows.Controls.Grid.SetColumn(e,col);System.Windows.Controls.Grid.SetColumnSpan(e,span);g.Children.Add(e);}
  public static Border Divider(){return new Border{Background=Border,Height=1};}
  public static Border Logo(double size=32){
   var g=new Grid{Width=size,Height=size};
   var p=new Path{Data=Geometry.Parse("M4,5 L9,5 Q12,5 12,8 L12,19 Q10,17 7,17 L4,17 Z M20,5 L15,5 Q12,5 12,8 L12,19 Q14,17 17,17 L20,17 Z"),Stroke=Paper,StrokeThickness=1.4,StrokeLineJoin=PenLineJoin.Round,Fill=Brushes.Transparent,Stretch=Stretch.Uniform,Margin=new Thickness(7)};
   g.Children.Add(p);return new Border{Background=Accent,Height=size,Width=size,CornerRadius=new CornerRadius(8),Child=g};
  }
  public static string RateText(int r){return r==0?"标准":(r*10).ToString("+0;-0")+"%";}
  public static string VoiceName(string raw){return raw.Replace("Microsoft ","").Replace(" Desktop","");}
  public static void WindowDefaults(Window w){w.FontFamily=Font;w.FontSize=13;w.Background=Canvas;w.UseLayoutRounding=true;w.SnapsToDevicePixels=true;try{w.Icon=ImagingIcon();}catch{}}
  static ImageSource ImagingIcon(){var exe=System.Reflection.Assembly.GetEntryAssembly().Location;using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(exe)){var i=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());i.Freeze();return i;}}
 }
}


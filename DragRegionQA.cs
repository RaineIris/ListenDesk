using System;using System.IO;using System.Windows;using System.Windows.Controls;using System.Windows.Controls.Primitives;using System.Windows.Media;using System.Windows.Threading;using System.Reflection;
namespace ListenDesk{internal static class DragRegionQA{
 static int n;static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Console.WriteLine("PASS "+(++n)+" "+msg);}
 static T Field<T>(object o,string k){return (T)o.GetType().GetField(k,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o);}
 [STAThread]static int Main(){var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};FloatWindow f=null;try{f=new FloatWindow();var root=(FrameworkElement)f.Content;root.Measure(new Size(252,124));root.Arrange(new Rect(0,0,252,124));root.UpdateLayout();Point center=new Point(126,62);
 Check(FloatWindow.IsDragRegion(center,252,124,root),"blank frame interior draggable");
 Check(FloatWindow.IsDragRegion(new Point(100,16),252,124,root),"unused top strip draggable");
 Check(FloatWindow.IsDragRegion(new Point(104,110),252,124,root),"unused footer area draggable");
 Check(FloatWindow.IsDragRegion(center,252,124,Field<TextBlock>(f,"current")),"plain reading text draggable");
 Check(FloatWindow.IsDragRegion(center,252,124,Field<TimedReadingView>(f,"timed")),"timed transcript draggable");
 foreach(var p in new[]{new Point(3,60),new Point(249,60),new Point(126,3),new Point(126,121),new Point(2,2),new Point(250,122)})Check(!FloatWindow.IsDragRegion(p,252,124,root),"resize edge reserved "+p);
 foreach(var b in new[]{f.Play,f.Prev,f.Next,Field<Button>(f,"progressButton"),Field<Button>(f,"rateButton"),Field<Button>(f,"volumeButton")})Check(!FloatWindow.IsDragRegion(center,252,124,b),"control excluded: "+b.ToolTip);
 Check(!FloatWindow.IsDragRegion(center,252,124,new ScrollBar()),"scrollbar excluded");Check(!FloatWindow.IsDragRegion(center,252,124,f.Rate),"speed slider excluded");Check(!FloatWindow.IsDragRegion(center,252,124,f.Volume),"volume slider excluded");Check(!FloatWindow.IsDragRegion(center,252,124,new Thumb()),"resize/scroll thumb excluded");
 var nested=new Button{Content=new TextBlock{Text="nested"}};nested.ApplyTemplate();nested.Measure(new Size(60,30));nested.Arrange(new Rect(0,0,60,30));nested.UpdateLayout();Check(!FloatWindow.IsDragRegion(center,252,124,(TextBlock)nested.Content),"nested button text excluded");
 f.Close();f=null;Console.WriteLine("COMPLETE "+n+" tests");return 0;}catch(Exception e){Console.WriteLine("FAIL after "+n+" "+e);if(f!=null)f.Close();return 1;}}
}}
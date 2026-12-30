using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Microsoft.Win32;

namespace ListenDesk {
 internal sealed class LibraryWindow:Window {
  readonly ReadingLibrary library;readonly Func<ReadingEntry,Task> open;
  readonly Action<ReadingEntry> removed;readonly Action changed;
  readonly TextBox search;readonly StackPanel list;readonly TextBlock status;bool busy;
  internal LibraryWindow(Window owner,ReadingLibrary store,Func<ReadingEntry,Task> openEntry,Action<ReadingEntry> onRemove,Action onChange){
   library=store;open=openEntry;removed=onRemove;changed=onChange;
   Owner=owner;Title="听页 · 文档";ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
   var work=SystemParameters.WorkArea;Width=Math.Min(700,work.Width-32);Height=Math.Min(570,work.Height-32);MinWidth=Math.Min(470,Width);MinHeight=Math.Min(340,Height);
   UI.WindowDefaults(this);var root=UI.Grid(UI.Star);UI.Row(root,UI.Auto);UI.Row(root,UI.Auto);UI.Row(root,UI.Star);UI.Row(root,UI.Auto);root.Margin=new Thickness(18);Content=root;
   var title=UI.Text("文档",22,UI.Ink,true);title.MinHeight=34;title.VerticalAlignment=VerticalAlignment.Center;UI.Put(root,title,0,0);
   search=new TextBox{Height=36,Padding=new Thickness(10,6,10,6),FontFamily=UI.Font,FontSize=13,Foreground=UI.Ink,Background=UI.Paper,BorderBrush=UI.Border,BorderThickness=new Thickness(1),Margin=new Thickness(0,13,0,9),VerticalContentAlignment=VerticalAlignment.Center};
   AutomationProperties.SetName(search,"搜索文档名称");search.ToolTip="搜索文档名称";var searchArea=UI.Grid(UI.Star);searchArea.Margin=new Thickness(0,13,0,9);search.Margin=new Thickness(0);UI.Put(searchArea,search,0,0);var placeholder=UI.Text("搜索文档名称",13,UI.Muted);placeholder.Margin=new Thickness(11,0,0,0);placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.IsHitTestVisible=false;UI.Put(searchArea,placeholder,0,0);search.TextChanged+=(s,e)=>{placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Draw();};UI.Put(root,searchArea,1,0);
   list=new StackPanel();var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};UI.Put(root,scroll,2,0);
   status=UI.Text("",12,UI.Muted);status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,9,0,0);UI.Put(root,status,3,0);
   Loaded+=(s,e)=>{Draw();Focus();};PreviewKeyDown+=(s,e)=>{if(!busy&&e.Key==System.Windows.Input.Key.Escape){e.Handled=true;Close();}};UI.AddCaption(this);
  }
  internal static string Details(ReadingEntry e) {
   string progress=e.Finished?"已读完":e.SegmentCount>0?("第 "+(e.Segment+1)+" / "+e.SegmentCount+" 段"):"未开始";
   string when="";try{when=new DateTime(e.LastOpened,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm");}catch{}
   return progress+(when.Length>0?" · "+when:"")+(e.Corrected?" · 已校对":"");
  }
  void Draw(){
   if(list==null)return;list.Children.Clear();var rows=library.List(search.Text.Trim());if(rows.Count==0){var msg=UI.Text(search.Text.Length==0?"还没有阅读记录":"没有找到匹配的文档",14,UI.Muted);msg.Margin=new Thickness(4,15,4,0);list.Children.Add(msg);return;}
   foreach(var entry in rows){
    var item=entry;var card=new Border{Background=UI.Paper,BorderBrush=UI.Border,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(11,9,11,9),Margin=new Thickness(0,0,0,8)};
    var row=UI.Grid(UI.Star,UI.Auto);card.Child=row;var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};var name=UI.Text(Path.GetFileName(item.Path),14,UI.Ink,true);name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=item.Path;info.Children.Add(name);
    var meta=UI.Text(Details(item),12,UI.Muted);meta.TextWrapping=TextWrapping.Wrap;meta.Margin=new Thickness(0,4,0,0);info.Children.Add(meta);
    if(!File.Exists(item.Path)){var missing=UI.Text("原文件已移动，仍可阅读已保存的文字",11,UI.Muted);missing.TextWrapping=TextWrapping.Wrap;missing.Margin=new Thickness(0,3,0,0);info.Children.Add(missing);}
    UI.Put(row,info,0,0);
    var actions=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,MaxWidth=245};
    Action<string,Action> button=(label,handler)=>{var b=UI.Btn(label,false,30);b.Margin=new Thickness(4,2,0,2);b.Padding=new Thickness(9,4,9,4);b.Click+=(s,e)=>{if(!busy)handler();};actions.Children.Add(b);};
    button("继续",async()=>{if(busy)return;busy=true;status.Text="正在打开文档…";Close();try{await open(item);}catch{}});
    button(item.Pinned?"取消置顶":"置顶",()=>{try{library.Pin(item,!item.Pinned);changed();Draw();}catch{status.Text="无法保存置顶设置。";}});
    button("定位",()=>{Relink(item);});
    button("移除",()=>{actions.Children.Clear();var prompt=UI.Text("仅移除阅读记录和缓存文字，保留原文件。",11,UI.Muted);prompt.TextWrapping=TextWrapping.Wrap;prompt.MaxWidth=190;actions.Children.Add(prompt);button("取消",Draw);button("确认移除",()=>{try{library.Remove(item);removed(item);changed();Draw();}catch{status.Text="无法移除阅读记录。";}});});
    UI.Put(row,actions,0,1);list.Children.Add(card);
   }
  }
  async void Relink(ReadingEntry item){
   var picker=new OpenFileDialog{Title="重新定位原文件",CheckFileExists=true,RestoreDirectory=true,Filter="支持的文件|*.epub;*.psd;*.txt;*.md;*.docx;*.png;*.jpg;*.jpeg;*.bmp"};
   if(picker.ShowDialog(this)!=true)return;
   busy=true;status.Text="正在核对文件…";try{
    string path=Path.GetFullPath(picker.FileName);var identity=await Task.Run(()=>FileFingerprint.Read(path));
    if(!library.Relink(item,path,identity)){status.Text="选中的文件与原文档不一致，请选择原来的文件。";return;}
    status.Text="已找到原文件。";changed();Draw();
   }catch{status.Text="无法读取该文件，请确认文件完整。";}finally{busy=false;}
  }
 }
}

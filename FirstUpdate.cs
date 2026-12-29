using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Diagnostics;using System.Reflection;using System.Windows;using System.Windows.Controls;using System.Threading.Tasks;using System.Security.Cryptography;
namespace ListenDesk {
 internal static class FirstUpdate {
  static string Hash(string path){using(var sha=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
  static string[] Previous={"a0aada17a04a3ca5fb46213de373a295e778f1a1604cd62346ae4aadc5ea4c4b","c7ab54826a08ef4f5fa3c105b616fe10dd3bfa82b93bd5c6b4f5e39a91864c87"};
  static List<string> Running(){var paths=new List<string>();foreach(var p in Process.GetProcessesByName("ListenDesk"))using(p){try{string root=Path.GetDirectoryName(p.MainModule.FileName);if(AutoUpdate.IsInstall(root)&&!paths.Contains(root,StringComparer.OrdinalIgnoreCase))paths.Add(root);}catch{}}return paths;}
  static void Extract(string name,string path){using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))using(var output=File.Create(path)){if(input==null)throw new InvalidDataException();input.CopyTo(output);}}
  [STAThread]static void Main(){
   var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};var window=new Window{Title="ListenDesk 更新",Width=430,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen};UI.WindowDefaults(window);var panel=new StackPanel{Margin=new Thickness(23,18,23,20)};window.Content=panel;
   panel.Children.Add(UI.Text("ListenDesk 更新",20,UI.Ink,true));var status=UI.Text("请先打开旧版 ListenDesk。",14,UI.Ink);status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,15,0,13);panel.Children.Add(status);var button=UI.Btn("检测并更新",true,38);panel.Children.Add(button);
   bool updating=false,closing=false,applying=false;window.Closing+=(s,e)=>{if(applying)e.Cancel=true;else closing=true;};
   Func<Task> run=async()=>{
    if(updating||closing)return;var paths=Running();if(paths.Count!=1){status.Text=paths.Count==0?"请先打开旧版 ListenDesk，再点击检测。":"发现多份 ListenDesk，请只保留需要更新的一份。";return;}
    string target=paths[0],stage=null;updating=true;button.IsEnabled=false;
    try{
     stage=Path.Combine(Path.GetTempPath(),"ListenDesk-update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);var assets=Path.Combine(stage,"assets");Directory.CreateDirectory(assets);
     Extract("update.manifest",Path.Combine(stage,"manifest.json"));Extract("update.exe",Path.Combine(assets,"ListenDesk.exe"));Extract("update.readme",Path.Combine(assets,"使用说明.txt"));
     var manifest=AutoUpdate.ValidateEnvelope(File.ReadAllBytes(Path.Combine(stage,"manifest.json")),0);string actual=Hash(Path.Combine(target,"ListenDesk.exe"));if(actual==manifest.files.First(x=>x.path=="ListenDesk.exe").sha256){status.Text="已经是最新版，无需更新。";button.Content="关闭";return;}
     if(!Previous.Contains(actual)){status.Text="未识别到已知旧版本，未修改任何文件。请使用完整新版压缩包。";return;}
     status.Text="已找到旧版。请正常退出 ListenDesk，保持此窗口开启。";var watch=Stopwatch.StartNew();while(Running().Contains(target,StringComparer.OrdinalIgnoreCase)){if(closing)return;if(watch.Elapsed.TotalMinutes>15)throw new TimeoutException("等待旧版退出超时，请重新检测。");await Task.Delay(400);}
     if(closing)return;applying=true;status.Text="正在安装更新…";await Task.Run(()=>AutoUpdate.ApplyStaged(stage,target,0));status.Text="更新完成。可以正常打开原来的 ListenDesk 了。";button.Content="关闭";
    }catch(Exception ex){status.Text="更新未完成，原版仍可使用。请重新检测。";Debug.WriteLine(ex);}
    finally{if(stage!=null)try{if(Directory.Exists(stage)&&Path.GetFileName(stage).StartsWith("ListenDesk-update-"))Directory.Delete(stage,true);}catch{}updating=false;applying=false;if(!closing)button.IsEnabled=true;}
   };
   button.Click+=async(s,e)=>{if((string)button.Content=="关闭"){window.Close();return;}await run();};
   window.Loaded+=async(s,e)=>await run();app.Run(window);
  }
 }
}

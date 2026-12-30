using System;using System.Collections.Generic;using System.Net;using System.Net.Http;using System.Text;using System.Threading;using System.Threading.Tasks;using System.Web.Script.Serialization;using System.Windows;using System.Windows.Controls;using System.Windows.Input;using System.Windows.Automation;
namespace ListenDesk{
 internal static class FeedbackClient{
  internal const string Endpoint="https://listendesk-feedback.pages.dev/api/feedback";internal const int MaxLength=2000;
  internal static string Payload(string id,string message){if(string.IsNullOrWhiteSpace(message)||message.Trim().Length>MaxLength)throw new ArgumentException("反馈内容不能为空或超过2000字");Guid g;if(!Guid.TryParseExact(id,"N",out g))throw new ArgumentException("Invalid receipt");return new JavaScriptSerializer().Serialize(new Dictionary<string,string>{{"id",id},{"version",AutoUpdate.VersionText},{"message",message.Trim()}});}
  internal static async Task SendAsync(string id,string message,CancellationToken token){await SendTo(Endpoint,id,message,token).ConfigureAwait(false);}
  internal static async Task SendTo(string endpoint,string id,string message,CancellationToken token){
   ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;var body=Payload(id,message);
   using(var handler=new HttpClientHandler{AllowAutoRedirect=false})using(var client=new HttpClient(handler)){client.Timeout=TimeSpan.FromSeconds(20);using(var request=new StringContent(body,Encoding.UTF8,"application/json"))using(var response=await client.PostAsync(endpoint,request,token).ConfigureAwait(false)){
    if(!response.IsSuccessStatusCode)throw new InvalidOperationException((int)response.StatusCode==429?"反馈系统暂时繁忙，请稍后重试。":"暂时无法发送，请稍后重试。");
    var text=await response.Content.ReadAsStringAsync().ConfigureAwait(false);if(text.Length>4096)throw new InvalidOperationException("发送结果未确认，请重试。");var receipt=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);object ok,received;
    if(receipt==null||!receipt.TryGetValue("ok",out ok)||!(ok is bool)||(bool)ok==false||!receipt.TryGetValue("id",out received)||!string.Equals(received as string,id,StringComparison.Ordinal))throw new InvalidOperationException("发送结果未确认，请重试。");
   }}
  }
 }
 internal sealed class FeedbackWindow:Window{
  internal readonly TextBox MessageBox;internal readonly Button SendButton;internal readonly TextBlock Status;readonly TextBlock count;readonly Func<string,string,CancellationToken,Task> send;CancellationTokenSource pending;string receipt,priorMessage;bool closing,sent;
  internal FeedbackWindow(Window owner,Func<string,string,CancellationToken,Task> sender=null){send=sender??FeedbackClient.SendAsync; if(owner!=null)Owner=owner;Title="问题反馈";ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;UI.WindowDefaults(this);var work=SystemParameters.WorkArea;Width=Math.Min(470,work.Width-32);Height=Math.Min(375,work.Height-32);MinWidth=Math.Min(340,Width);MinHeight=Math.Min(300,Height);ResizeMode=ResizeMode.CanResize;
   var root=UI.Grid(UI.Star);UI.Row(root,UI.Auto);UI.Row(root,UI.Auto);UI.Row(root,UI.Star);UI.Row(root,UI.Auto);UI.Row(root,UI.Auto);root.Margin=new Thickness(20,16,20,18);Content=root;
   var title=UI.Text("问题反馈",21,UI.Ink,true);UI.Put(root,title,0,0);var description=UI.Text("直接发送给维护助手 dot，仅附软件版本，不会上传朗读文件或阅读记录。",12,UI.Muted);description.TextWrapping=TextWrapping.Wrap;description.Margin=new Thickness(0,8,0,12);UI.Put(root,description,1,0);
   MessageBox=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),FontFamily=UI.Font,FontSize=14,Foreground=UI.Ink,Background=UI.Paper,BorderBrush=UI.Border,BorderThickness=new Thickness(1),MaxLength=FeedbackClient.MaxLength};AutomationProperties.SetName(MessageBox,"反馈内容");UI.Put(root,MessageBox,2,0);
   var field=UI.Grid(UI.Star,UI.Auto);field.Margin=new Thickness(0,8,0,0);Status=UI.Text("",12,UI.Muted);Status.TextWrapping=TextWrapping.Wrap;UI.Put(field,Status,0,0);count=UI.Text("0 / "+FeedbackClient.MaxLength,12,UI.Muted);count.Margin=new Thickness(8,0,0,0);UI.Put(field,count,0,1);UI.Put(root,field,3,0);
   SendButton=UI.Btn("发送",true,38);SendButton.MinWidth=100;SendButton.HorizontalAlignment=HorizontalAlignment.Right;SendButton.Margin=new Thickness(0,13,0,0);SendButton.IsEnabled=false;UI.Put(root,SendButton,4,0);MessageBox.TextChanged+=(s,e)=>{count.Text=MessageBox.Text.Length+" / "+FeedbackClient.MaxLength;SendButton.IsEnabled=!sent&&pending==null&&!string.IsNullOrWhiteSpace(MessageBox.Text);};SendButton.Click+=async(s,e)=>await Submit();PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&pending==null){e.Handled=true;Close();}};Closing+=(s,e)=>{closing=true;if(pending!=null)pending.Cancel();};UI.AddCaption(this);
  }
  internal async Task Submit(){if(pending!=null||sent||closing||string.IsNullOrWhiteSpace(MessageBox.Text))return;string message=MessageBox.Text.Trim();if(receipt==null||message!=priorMessage){receipt=Guid.NewGuid().ToString("N");priorMessage=message;}var ct=new CancellationTokenSource();pending=ct;MessageBox.IsReadOnly=true;SendButton.IsEnabled=false;UI.SetText(SendButton,"发送中…");Status.Foreground=UI.Muted;Status.Text="正在发送…";
   try{await send(receipt,message,ct.Token);if(closing)return;sent=true;Status.Text="已发送，感谢反馈。";UI.SetText(SendButton,"已发送");}
   catch(Exception){if(closing)return;Status.Foreground=UI.Danger;Status.Text="发送未确认，内容已保留，请重试。";UI.SetText(SendButton,"重试");}
   finally{pending=null;ct.Dispose();if(!closing&&!sent){MessageBox.IsReadOnly=false;SendButton.IsEnabled=!string.IsNullOrWhiteSpace(MessageBox.Text);}}
  }
 }
}

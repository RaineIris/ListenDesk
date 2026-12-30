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
 internal sealed class FeedbackPanel:Grid{
  internal readonly TextBox MessageBox;internal readonly Button SendButton,BackButton;internal readonly TextBlock Status;readonly TextBlock count;readonly Func<string,string,CancellationToken,Task> send;CancellationTokenSource pending;string receipt,priorMessage;bool closing,sent;
  internal FeedbackPanel(Action back,Func<string,string,CancellationToken,Task> sender=null){send=sender??FeedbackClient.SendAsync;Margin=new Thickness(20,16,20,18);ColumnDefinitions.Add(new ColumnDefinition{Width=UI.Star});UI.Row(this,UI.Auto);UI.Row(this,UI.Auto);UI.Row(this,UI.Auto);UI.Row(this,UI.Star);UI.Row(this,UI.Auto);UI.Row(this,UI.Auto);
   var head=UI.Grid(UI.Star,UI.Auto);var title=UI.Text("问题反馈",21,UI.Ink,true);title.VerticalAlignment=VerticalAlignment.Center;UI.Put(head,title,0,0);BackButton=UI.Btn("‹ 返回设置",false,36);BackButton.MinWidth=100;BackButton.Margin=new Thickness(8,0,0,0);BackButton.Click+=(s,e)=>back();UI.Put(head,BackButton,0,1);UI.Put(this,head,0,0);
   var description=UI.Text("直接发送给维护助手 dot，仅附软件版本，不会上传朗读文件或阅读记录。",12,UI.Muted);description.TextWrapping=TextWrapping.Wrap;description.Margin=new Thickness(0,10,0,14);UI.Put(this,description,1,0);
   var label=UI.Text("反馈内容",13,UI.Ink,true);label.Margin=new Thickness(0,0,0,6);UI.Put(this,label,2,0);
   var input=UI.Grid(UI.Star);MessageBox=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12),FontFamily=UI.Font,FontSize=14,Foreground=UI.Ink,Background=UI.Paper,BorderBrush=UI.Border,BorderThickness=new Thickness(1),MaxLength=FeedbackClient.MaxLength};AutomationProperties.SetName(MessageBox,"反馈内容");UI.Put(input,MessageBox,0,0);var placeholder=UI.Text("请描述遇到的问题或建议…",14,UI.Muted);placeholder.Margin=new Thickness(13,12,8,0);placeholder.VerticalAlignment=VerticalAlignment.Top;placeholder.TextWrapping=TextWrapping.Wrap;placeholder.IsHitTestVisible=false;UI.Put(input,placeholder,0,0);UI.Put(this,input,3,0);
   var field=UI.Grid(UI.Star,UI.Auto);field.Margin=new Thickness(0,10,0,0);Status=UI.Text("",12,UI.Muted);Status.TextWrapping=TextWrapping.Wrap;UI.Put(field,Status,0,0);count=UI.Text("0 / "+FeedbackClient.MaxLength,12,UI.Muted);count.Margin=new Thickness(8,0,0,0);UI.Put(field,count,0,1);UI.Put(this,field,4,0);
   SendButton=UI.Btn("发送反馈",true,40);SendButton.Margin=new Thickness(0,14,0,0);SendButton.IsEnabled=false;UI.Put(this,SendButton,5,0);MessageBox.TextChanged+=(s,e)=>{placeholder.Visibility=MessageBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;count.Text=MessageBox.Text.Length+" / "+FeedbackClient.MaxLength;SendButton.IsEnabled=!sent&&pending==null&&!string.IsNullOrWhiteSpace(MessageBox.Text);};SendButton.Click+=async(s,e)=>await Submit();
  }
  internal void Cancel(){closing=true;if(pending!=null)pending.Cancel();}
  internal async Task Submit(){if(pending!=null||sent||closing||string.IsNullOrWhiteSpace(MessageBox.Text))return;string message=MessageBox.Text.Trim();if(receipt==null||message!=priorMessage){receipt=Guid.NewGuid().ToString("N");priorMessage=message;}var ct=new CancellationTokenSource();pending=ct;MessageBox.IsReadOnly=true;SendButton.IsEnabled=false;UI.SetText(SendButton,"发送中…");Status.Foreground=UI.Muted;Status.Text="正在发送…";
   try{await send(receipt,message,ct.Token);if(closing)return;sent=true;Status.Text="已发送，感谢反馈。";UI.SetText(SendButton,"已发送");}
   catch(Exception){if(closing)return;Status.Foreground=UI.Danger;Status.Text="发送未确认，内容已保留，请重试。";UI.SetText(SendButton,"重试");}
   finally{pending=null;ct.Dispose();if(!closing&&!sent){MessageBox.IsReadOnly=false;SendButton.IsEnabled=!string.IsNullOrWhiteSpace(MessageBox.Text);}}
  }
 }
}

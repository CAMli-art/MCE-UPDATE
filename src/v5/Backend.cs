using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Globalization;
using System.Threading;
class TimedClient:WebClient { protected override WebRequest GetWebRequest(Uri address){var r=base.GetWebRequest(address);r.Timeout=40000;var h=r as HttpWebRequest;if(h!=null)h.ReadWriteTimeout=40000;return r;} }
class ServerReplyException:Exception {public ServerReplyException(string message):base(message){}}
class UncertainWriteException:Exception { public readonly string RequestId; public UncertainWriteException(string id,string message,Exception inner):base(message,inner){RequestId=id;} }
class Backend {
 string path=Path.Combine(App.Home,"service_url.txt");
 string actorToken="",actorUrl="";DateTime actorUntil=DateTime.MinValue;Dictionary<string,object> actorCache;
 void ClearActor(){actorCache=null;actorToken=actorUrl="";actorUntil=DateTime.MinValue;}
 async Task<Dictionary<string,object>> GetActor(string u,string token,bool reuse){if(reuse&&actorCache!=null&&actorToken==token&&actorUrl==u&&DateTime.UtcNow<actorUntil)return actorCache;ClearActor();var actor=App.Obj(await Send(u,token,"whoami",null,Guid.NewGuid().ToString("D")));actorCache=actor;actorToken=token;actorUrl=u;actorUntil=DateTime.UtcNow.AddMinutes(5);return actor;}
 public string Url {get{try{return File.Exists(path)?App.Read(path).Trim():"";}catch{return "";}}}
 public bool Configured {get{return Valid(Url);}}
 static bool Valid(string x){return Regex.IsMatch(x??"",@"\Ahttps://script\.google\.com/macros/s/[A-Za-z0-9_-]+/exec\z");}
 public void Set(string url){url=(url??"").Trim();if(url!=""&&!Valid(url))throw new Exception("Chỉ chấp nhận URL HTTPS Web App của Google Apps Script dạng /exec.");App.Save(path,url);ClearActor();}
 public async Task<object> Call(string token,string action,Dictionary<string,object> data,string retryId=null){
  string u=Url;if(!Valid(u))throw new Exception("Chưa cấu hình dịch vụ.");
  if(action=="whoami")return await GetActor(u,token,false);if(action=="listUsers")return await Send(u,token,action,data,Guid.NewGuid().ToString("D"));
  if(!new[]{"transaction","addMaterial","editTransaction","setUser","transfer","locationBalances","photoGet"}.Contains(action))throw new Exception("Thao tác chưa được hỗ trợ trên máy chủ.");
  // Server must still authorize and validate every mutation; this preflight is only a client safeguard.
  var actor=await GetActor(u,token,action=="transaction");
  string role=MceSafety.Role(actor);
  if(action=="locationBalances"||action=="photoGet"){
   if(App.Str(App.Get(actor,"alias"))==""||!MceSafety.Capability(actor,action=="photoGet"?"photo_read_v58":"ledger_v58"))throw new Exception("Máy chủ chưa bật chức năng này.");
   return await Send(u,token,action,data,Guid.NewGuid().ToString("D"));
  }
  if(action=="transfer"&&!MceSafety.Capability(actor,"ledger_v58"))throw new Exception("Chưa xác minh chuyển kho trên máy chủ.");
  if((action=="transaction"||action=="editTransaction")&&MceSafety.Capability(actor,"ledger_v58"))throw new Exception("Nghiệp vụ nhập xuất cũ bị khóa khi sử dụng sổ vị trí mới. Chỉ mở lại sau khi hoàn tất tích hợp.");
  if((role!="admin"&&role!="kho")||(action=="setUser"&&role!="admin"))throw new Exception("Quyền ghi hiện tại không hợp lệ. Đồng bộ lại.");
  using(var gate=MceSafety.WriteGate()){
   string id=MceSafety.BeginPending(action,data,u,retryId);
   try{
    var watch=System.Diagnostics.Stopwatch.StartNew();var result=await Send(u,token,action,data,id);MceSafety.Log("write-server-ms-"+watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture),null);
    MceSafety.CompletePending(id);try{MceSafety.ClearUncertainId(id);}catch(Exception logError){MceSafety.Log("pending-cleanup-failed",logError);}MceSafety.Log("write-confirmed",null);return result;
   }catch(Exception e){ClearActor();MceSafety.Log("write-unconfirmed",e);try{MceSafety.ArchivePending(e is ServerReplyException?"server-replied":"");}catch(Exception logError){MceSafety.Log("pending-archive-failed",logError);}throw new UncertainWriteException(id,"Ghi kho chưa thành công hoặc chưa rõ kết quả: "+(e is ServerReplyException?e.Message:e is WebException?((WebException)e).Status.ToString():"Không đọc được phản hồi máy chủ")+". Mã yêu cầu: "+id,e);}
  }
 }
 async Task<object> Send(string u,string token,string action,Dictionary<string,object> data,string id){
  var req=new Dictionary<string,object>{{"token",token},{"action",action},{"data",data??new Dictionary<string,object>()},{"id",id}};
  return await Task.Run(()=>{using(var wc=new TimedClient()){wc.Encoding=Encoding.UTF8;wc.Headers[HttpRequestHeader.ContentType]="application/json; charset=utf-8";string raw=wc.UploadString(u,"POST",App.Json.Serialize(req));var obj=App.Obj(App.Json.DeserializeObject(raw));if(Object.Equals(App.Get(obj,"ok"),false)){string err=App.Str(App.Get(obj,"error"));throw new ServerReplyException(err==""?"Máy chủ từ chối yêu cầu":err.Substring(0,Math.Min(500,err.Length)));}if(!Object.Equals(App.Get(obj,"ok"),true))throw new Exception("Phản hồi không hợp lệ");return App.Get(obj,"data");}});
 }
 public static int SyncInterval(){try{string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"channel.json");var o=App.Obj(App.Json.DeserializeObject(App.Read(p)));int seconds=Convert.ToInt32(App.Get(o,"sync_seconds"));return Math.Max(30,Math.Min(600,seconds))*1000;}catch{return 300000;}}
}
static class Fields {
 public static string[] Ask(string title,string[] labels,string[] values,Dictionary<int,string[]> options){using(var f=new Form{Text=title,ClientSize=new Size(560,Math.Min(620,labels.Length*66+85)),Font=new Font("Segoe UI",11),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White}){var controls=new List<Control>();for(int i=0;i<labels.Length;i++){int y=10+i*66;f.Controls.Add(new Label{Text=labels[i],Left=20,Top=y,Width=520,Height=24});string[] choices;Control c;if(options!=null&&options.TryGetValue(i,out choices)){var cb=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};cb.Items.AddRange(choices);cb.SelectedIndex=Math.Max(0,Array.IndexOf(choices,values[i]));c=cb;}else c=new TextBox{Text=values[i]};c.SetBounds(20,y+25,520,32);controls.Add(c);f.Controls.Add(c);}var ok=new Button{Text="Xác nhận",DialogResult=DialogResult.OK,Left=325,Top=labels.Length*66+16,Width=105,Height=38,BackColor=Color.FromArgb(22,117,209),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};var cancel=new Button{Text="Hủy",DialogResult=DialogResult.Cancel,Left=435,Top=ok.Top,Width=105,Height=38};f.Controls.AddRange(new Control[]{ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;if(f.ShowDialog()!=DialogResult.OK)return null;return controls.Select(c=>c.Text.Trim()).ToArray();}}
}

static class MceSafety {
 static readonly object Gate=new object();
 static string PendingPath {get{return Path.Combine(App.Home,"pending-write-v58.txt");}}
 public static void Log(string evt,Exception e){
  // Do not log exception messages, payloads, URLs, emails, credentials or access tokens.
  try{lock(Gate){Directory.CreateDirectory(App.Home);string p=Path.Combine(App.Home,"diagnostics.log");if(File.Exists(p)&&new FileInfo(p).Length>1024*1024){File.Copy(p,p+".1",true);File.Delete(p);}File.AppendAllText(p,DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+" | "+evt+(e==null?"":" | "+e.GetType().Name)+Environment.NewLine,Encoding.UTF8);}}catch{}
 }
 public static bool Capability(Dictionary<string,object> actor,string key){return Object.Equals(App.Get(App.Obj(App.Get(actor,"capabilities")),key),true);}
 public static string Role(Dictionary<string,object> actor){
  string r=App.Str(App.Get(actor,"role")).Trim().ToLowerInvariant();
  string alias=App.Str(App.Get(actor,"alias")).Trim();
  object enabled=App.Get(actor,"enabled");
  if(alias==""||Object.Equals(enabled,false)||String.Equals(App.Str(enabled),"false",StringComparison.OrdinalIgnoreCase)||!new[]{"admin","kho","kythuat","xem"}.Contains(r))return "xem";
  return r;
 }
 public static string Pending(){return File.Exists(PendingPath)?App.Read(PendingPath).Trim():"";}
 static string UncertainPath {get{return Path.Combine(App.Home,"pending-uncertain.log");}}
 public static FileStream WriteGate(){Directory.CreateDirectory(App.Home);try{return new FileStream(Path.Combine(App.Home,"write-gate.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}catch(IOException){throw new Exception("Một tiến trình MCE khác đang ghi dữ liệu. Thử lại sau.");}}
 public static string Fingerprint(string action,Dictionary<string,object> data,string url){var sorted=new SortedDictionary<string,object>(data??new Dictionary<string,object>(),StringComparer.Ordinal);using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url+"|"+action+"|"+App.Json.Serialize(sorted)))).Replace("-","");}
 public static void ArchivePending(string outcome=""){lock(Gate){if(!File.Exists(PendingPath))return;string line=Pending();if(line!=""){if(outcome=="server-replied"){int at=line.LastIndexOf(" | ",StringComparison.Ordinal);if(at>=0&&line.Split(new[]{" | "},StringSplitOptions.None).Length==4)line=line.Insert(at," | server-replied");}File.AppendAllText(UncertainPath,line+Environment.NewLine,Encoding.UTF8);}File.Delete(PendingPath);Log("write-unconfirmed-archived",null);}}
 public static string Uncertain(){try{return File.Exists(UncertainPath)?String.Join(Environment.NewLine,File.ReadAllLines(UncertainPath).Reverse().Take(30)):"";}catch{return "Không đọc được nhật ký giao dịch chưa rõ kết quả.";}}
 public static string BeginPending(string action,Dictionary<string,object> data,string url,string retryId=null){
  Directory.CreateDirectory(App.Home);ArchivePending();string fingerprint=Fingerprint(action,data,url);
  var existing=File.Exists(UncertainPath)?File.ReadLines(UncertainPath).Where(line=>line.EndsWith(" | "+fingerprint,StringComparison.Ordinal)).ToArray():new string[0];
  if(existing.Length>0&&(String.IsNullOrEmpty(retryId)||existing.Any(line=>!line.StartsWith(retryId+" | ",StringComparison.Ordinal))))throw new Exception("Giao dịch cũ chưa rõ kết quả. Đồng bộ nhật ký trước khi gửi lại.");
  Guid parsed;if(!String.IsNullOrEmpty(retryId)&&(action!="transaction"||!Guid.TryParse(retryId,out parsed)||existing.Length==0))throw new Exception("Mã gửi lại không hợp lệ.");
  string id=String.IsNullOrEmpty(retryId)?Guid.NewGuid().ToString("D"):retryId;
  using(var fs=new FileStream(PendingPath,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){byte[] b=Encoding.UTF8.GetBytes(id+" | "+action+" | "+DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+" | "+fingerprint);fs.Write(b,0,b.Length);fs.Flush(true);}
  return id;
 }
 public static void CompletePending(string id){lock(Gate){if(!Pending().StartsWith(id+" | ",StringComparison.Ordinal))throw new Exception("Mã yêu cầu không khớp.");File.Delete(PendingPath);}}
 public static void ResolvePending(){ArchivePending();}
 public static string[] UncertainTransactions(){var lines=new List<string>();if(File.Exists(UncertainPath))lines.AddRange(File.ReadAllLines(UncertainPath));if(File.Exists(PendingPath))lines.Add(Pending());return lines.Where(x=>x.Split(new[]{" | "},StringSplitOptions.None).Length>=3&&x.Split(new[]{" | "},StringSplitOptions.None)[1]=="transaction").ToArray();}
 public static void ClearUncertainId(string id){if(!File.Exists(UncertainPath))return;var all=File.ReadAllLines(UncertainPath);var removed=all.Where(x=>x.StartsWith(id+" | ",StringComparison.Ordinal)).ToArray();if(removed.Length==0)return;File.AppendAllLines(Path.Combine(App.Home,"pending-resolved.log"),removed.Select(x=>DateTime.UtcNow.ToString("o")+" | resolved | "+x),Encoding.UTF8);App.Save(UncertainPath,String.Join(Environment.NewLine,all.Except(removed))+Environment.NewLine);}
 public static void ReleaseUncertainTransaction(string id){using(var gate=WriteGate()){ArchivePending();ClearUncertainId(id);}}
 public static bool Qty(string value,out decimal n){return Decimal.TryParse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n);}
 public static string Code(string value){return (value??"").Trim().ToUpperInvariant();}
 public static string Status(bool duplicate,bool unique,bool metadata,string qty,string original){
  decimal n;if(duplicate)return "TRÙNG MÃ";if(!unique||!Qty(qty,out n))return "CẦN ĐỐI SOÁT";if(n<0)return "ÂM KHO";if(!metadata)return "CẦN ĐỐI SOÁT";if(n==0)return "HẾT HÀNG";return new[]{"ĐỦ HÀNG","CẦN NHẬP"}.Contains(original)?original:"CẦN ĐỐI SOÁT";
 }
 public static void Backup(string snapshot){
  try{string dir=Path.Combine(App.Home,"backups-v58");Directory.CreateDirectory(dir);string p=Path.Combine(dir,DateTime.UtcNow.ToString("yyyy-MM-dd")+".bin");if(!File.Exists(p)){byte[] b=ProtectedData.Protect(Encoding.UTF8.GetBytes(snapshot),null,DataProtectionScope.CurrentUser);string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(tmp,b);if(!File.Exists(p))File.Move(tmp,p);}finally{if(File.Exists(tmp))File.Delete(tmp);} }foreach(string old in Directory.GetFiles(dir,"*.bin")){if(File.GetLastWriteTimeUtc(old)<DateTime.UtcNow.AddDays(-14))File.Delete(old);}}
  catch(Exception e){Log("backup-failed",e);}
 }
 public static bool SelfTest(){
  decimal n;return Code(" mce-0001 ")=="MCE-0001"&&Qty("-1.25",out n)&&n==-1.25m&&!Qty("1,234",out n)&&Status(false,true,true,"-1","ĐỦ HÀNG")=="ÂM KHO"&&Status(false,true,true,"0","ĐỦ HÀNG")=="HẾT HÀNG"&&Status(true,true,true,"1","ĐỦ HÀNG")=="TRÙNG MÃ"&&Status(false,true,false,"1","ĐỦ HÀNG")=="CẦN ĐỐI SOÁT"&&Status(false,false,true,"1","ĐỦ HÀNG")=="CẦN ĐỐI SOÁT"&&Role(new Dictionary<string,object>{{"role","admin"},{"alias","test"},{"enabled",false}})=="xem"&&Role(new Dictionary<string,object>{{"role"," KHO "},{"alias","test"}})=="kho";
 }
}

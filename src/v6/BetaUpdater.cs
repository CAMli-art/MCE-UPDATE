using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Threading;
class UpdateClient:WebClient { protected override WebRequest GetWebRequest(Uri address){var r=base.GetWebRequest(address);r.Timeout=40000;r.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);var h=r as HttpWebRequest;if(h!=null){h.ReadWriteTimeout=40000;h.Headers[HttpRequestHeader.CacheControl]="no-cache, no-store";h.Headers[HttpRequestHeader.Pragma]="no-cache";}return r;} }
static class Launcher {
 const string Root="https://raw.githubusercontent.com/CAMli-art/MCE-UPDATE/";
 static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
 static readonly JavaScriptSerializer J=new JavaScriptSerializer{MaxJsonLength=262144};
 static string P(string name){return Path.Combine(Dir,name);}
 static Dictionary<string,object> Read(string path){return (Dictionary<string,object>)J.DeserializeObject(File.ReadAllText(path,Encoding.UTF8));}
 static object Get(Dictionary<string,object>d,string k){object o;return d.TryGetValue(k,out o)?o:null;}
 static string Str(object o){return Convert.ToString(o)??"";}
 static byte[] Fetch(string url,int max){using(var wc=new UpdateClient())using(var stream=wc.OpenRead(url))using(var mem=new MemoryStream()){byte[] b=new byte[8192];int n;while((n=stream.Read(b,0,b.Length))>0){if(mem.Length+n>max)throw new Exception("Gói cập nhật quá lớn.");mem.Write(b,0,n);}return mem.ToArray();}}
 static string Hash(byte[] b){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
 static void Save(string path,byte[] bytes){string temp=path+".download";File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path);}
 static Version Ver(string s){Version v;if(!Regex.IsMatch(s,@"\A\d+\.\d+\.\d+\z")||!Version.TryParse(s,out v)||v.Major!=6)throw new Exception("Phiên bản không thuộc kênh V6 Beta.");return v;}
 static void Log(string s){try{File.AppendAllText(P("update.log"),DateTime.Now.ToString("s")+" | "+s+Environment.NewLine,Encoding.UTF8);}catch{}}
 static string Recovery {get{return P("update-recovery");}}
 static string LastGood {get{return P("update-last-good");}}
 static void WriteExact(string path,byte[] bytes){string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}
 static Version PairVersion(string dir){var c=Path.Combine(dir,"channel.json");var e=Path.Combine(dir,"MCE.Client.exe");if(!File.Exists(c)||!File.Exists(e))throw new Exception("Thiếu cặp EXE và cấu hình phục hồi.");using(var f=File.OpenRead(e)){if(f.Length<1024||f.ReadByte()!=77||f.ReadByte()!=90)throw new Exception("EXE phục hồi không hợp lệ.");}return Ver(Str(Get(Read(c),"version")));}
 static void BeginRecovery(string attempted){
  if(Directory.Exists(Recovery))throw new Exception("Có cập nhật chưa hoàn tất.");
  PairVersion(Dir);string tmp=Recovery+"."+Guid.NewGuid().ToString("N");
  try{Directory.CreateDirectory(tmp);foreach(string name in new[]{"MCE.Client.exe","channel.json"})File.Copy(P(name),Path.Combine(tmp,name));File.WriteAllText(Path.Combine(tmp,"attempted.txt"),attempted,Encoding.UTF8);PairVersion(tmp);Directory.Move(tmp,Recovery);}
  finally{if(Directory.Exists(tmp))Directory.Delete(tmp,true);}
 }
 static void RestorePair(string folder){PairVersion(folder);foreach(string name in new[]{"MCE.Client.exe","channel.json"})WriteExact(P(name),File.ReadAllBytes(Path.Combine(folder,name)));PairVersion(Dir);}
 static void Block(string version){if(version!="")WriteExact(P("rollback-block.txt"),Encoding.UTF8.GetBytes(version));}
 static void RecoverInterrupted(){
  if(!Directory.Exists(Recovery))return;
  string attempted=File.ReadAllText(Path.Combine(Recovery,"attempted.txt"),Encoding.UTF8).Trim();
  RestorePair(Recovery);Block(attempted);Directory.Delete(Recovery,true);Log("Đã phục hồi cặp EXE/cấu hình sau cập nhật gián đoạn.");
 }
 static void CommitRecovery(){if(Directory.Exists(LastGood))Directory.Delete(LastGood,true);Directory.Move(Recovery,LastGood);}
 static void ManualRollback(){
  string target=LastGood;
  if(!Directory.Exists(target))throw new Exception("Chưa có bản phục hồi đầy đủ từ bộ cập nhật mới.");
  var from=PairVersion(Dir);var to=PairVersion(target);
  if(to>=from)throw new Exception("Bản phục hồi không cũ hơn bản hiện tại.");
  BeginRecovery("");
  try{RestorePair(target);Block(from.ToString());Directory.Delete(Recovery,true);Log("Khôi phục "+to+"; không tự cài lại "+from+".");}
  catch{RecoverInterrupted();throw;}
 }
 static void Update(){
   var manifest=(Dictionary<string,object>)J.DeserializeObject(Encoding.UTF8.GetString(Fetch(Root+"upgrade/v6.0-wpf-beta/latest-v6-beta.json?mce="+Guid.NewGuid().ToString("N"),65536)));
   var version=Ver(Str(Get(manifest,"version")));string commit=Str(Get(manifest,"commit"));if(!Regex.IsMatch(commit,@"\A[0-9a-f]{40}\z"))throw new Exception("Commit không hợp lệ.");
   Version local=new Version(6,0,0);try{local=Ver(Str(Get(Read(P("channel.json")),"version")));}catch{}
   Log("Kiểm tra phiên bản: máy="+local+"; máy chủ="+version+"; commit="+commit);if(version<=local){Log("Đã ở phiên bản "+local);return;}if(File.Exists(P("rollback-block.txt"))&&File.ReadAllText(P("rollback-block.txt"),Encoding.UTF8).Trim()==version.ToString()){Log("Bỏ qua phiên bản đã phục hồi "+version);return;}
   var files=Get(manifest,"files") as Dictionary<string,object>;if(files==null||!files.ContainsKey("channel.json")||!files.ContainsKey("MCE.Client.exe")||files.Keys.Any(k=>k!="channel.json"&&k!="MCE.Client.exe"))throw new Exception("Danh sách file không hợp lệ.");
   var payload=new Dictionary<string,byte[]>();foreach(var item in files){string h=Str(item.Value);if(!Regex.IsMatch(h,@"\A[0-9a-f]{64}\z"))throw new Exception("SHA256 không hợp lệ.");byte[] bytes=Fetch(Root+commit+"/v6-beta/"+item.Key,item.Key=="channel.json"?32768:80*1024*1024);if(Hash(bytes)!=h)throw new Exception("Sai SHA256: "+item.Key);payload[item.Key]=bytes;}
   var config=(Dictionary<string,object>)J.DeserializeObject(Encoding.UTF8.GetString(payload["channel.json"]));if(Ver(Str(Get(config,"version")))!=version)throw new Exception("Phiên bản cấu hình không khớp.");
   bool binary=payload.ContainsKey("MCE.Client.exe");if(binary){var bytes=payload["MCE.Client.exe"];if(bytes.Length<1024||bytes[0]!=77||bytes[1]!=90)throw new Exception("Không phải file EXE.");string probe=P("MCE.Client.candidate.exe");File.WriteAllBytes(probe,bytes);try{using(var child=Process.Start(new ProcessStartInfo(probe,"--self-test"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Dir})){if(!child.WaitForExit(30000)){child.Kill();throw new Exception("Bản mới không qua kiểm tra khởi động.");}if(child.ExitCode!=0)throw new Exception("Bản mới không qua kiểm tra khởi động.");}}finally{File.Delete(probe);}}
   BeginRecovery(version.ToString());try{WriteExact(P("MCE.Client.exe"),payload["MCE.Client.exe"]);WriteExact(P("channel.json"),payload["channel.json"]);if(PairVersion(Dir)!=version)throw new Exception("Cặp cập nhật không khớp.");CommitRecovery();}catch{RecoverInterrupted();throw;}Log("Đã cập nhật "+version);
 }
 [STAThread]static void Main(string[] args){ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;Application.EnableVisualStyles();try{if(args.Contains("--self-test")){if(Ver("6.0.1").Major!=6)throw new Exception("Invalid V6 channel");return;}if(args.Length==2&&args[0]=="--wait"){int pid;if(Int32.TryParse(args[1],out pid)){try{using(var p=Process.GetProcessById(pid)){if(!p.WaitForExit(45000)){Log("Client chưa đóng; cập nhật bị hoãn.");MessageBox.Show("MCE chưa đóng hoàn toàn. Lưu dữ liệu, đóng MCE rồi mở lại bộ cập nhật.","MCE Update");return;}}}catch(ArgumentException){}}}using(var mutex=new Mutex(false,"Local\\MCE_V6_Beta_Launcher")){if(!mutex.WaitOne(0))return;try{if(Process.GetProcessesByName("MCE.Client").Any(p=>{try{return String.Equals(p.MainModule.FileName,P("MCE.Client.exe"),StringComparison.OrdinalIgnoreCase);}catch{return false;}})){MessageBox.Show("MCE đang chạy. Đóng ứng dụng trước khi cập nhật.");return;}RecoverInterrupted();if(args.Contains("--rollback")){ManualRollback();}else{try{Update();}catch(Exception ex){Log("Giữ bản cũ: "+ex.GetType().Name+" | "+ex.Message);MessageBox.Show("Không cập nhật được. MCE giữ bản cũ nếu cặp EXE/cấu hình còn hợp lệ. Xem update.log.","MCE Update");}}PairVersion(Dir);if(!File.Exists(P("MCE.Client.exe")))throw new Exception("Thiếu MCE.Client.exe, chạy bộ tạo EXE một lần.");Process.Start(new ProcessStartInfo(P("MCE.Client.exe")){WorkingDirectory=Dir,UseShellExecute=true});}finally{mutex.ReleaseMutex();}}}catch(Exception e){if(!args.Contains("--self-test"))MessageBox.Show(e.Message,"MCE Update");Environment.ExitCode=2;}}
}
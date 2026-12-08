using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
class BetaSetup {
 static byte[] Resource(string name){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){if(s==null)throw new Exception("Missing "+name);using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}}}
 static void Shortcut(string path,string exe,string args){var t=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(t);object link=t.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});var lt=link.GetType();lt.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{exe});lt.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{args});lt.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(exe)});lt.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);}
 [STAThread] static void Main(string[] args){try{
  var bytes=Resource("MCE.Client.exe");var channel=Resource("channel.json");var updater=Resource("MCE.BetaUpdater.exe");if(updater.Length<1024||updater[0]!=77||updater[1]!=90)throw new Exception("Invalid updater");if(bytes.Length<10000||bytes[0]!=77||bytes[1]!=90)throw new Exception("Invalid client");
  if(Array.IndexOf(args,"--self-test")>=0)return;
  if(MessageBox.Show("Cài MCE WORKSPACE V6.0 BETA riêng biệt? Bản V5 hiện tại không bị thay thế. Dùng lối tắt DEMO để kiểm tra giao diện trước.","MCE V6.0 BETA",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MCE","V6Beta");Directory.CreateDirectory(dir);
  string exe=Path.Combine(dir,"MCE.Client.exe");File.WriteAllBytes(exe,bytes);File.WriteAllBytes(Path.Combine(dir,"channel.json"),channel);File.WriteAllBytes(Path.Combine(dir,"MCE.BetaUpdater.exe"),updater);
  string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
  Shortcut(Path.Combine(desktop,"MCE V6.0 BETA - DEMO.lnk"),exe,"--beta-demo");
  Shortcut(Path.Combine(desktop,"MCE V6.0 BETA.lnk"),exe,"");
  if(MessageBox.Show("Đã cài V6.0 BETA. Mở bản DEMO ngay?","MCE",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)Process.Start(new ProcessStartInfo(exe,"--beta-demo"){WorkingDirectory=dir});
 }catch(Exception e){if(Array.IndexOf(args,"--self-test")<0)MessageBox.Show("Cài đặt chưa hoàn tất: "+e.Message,"MCE BETA",MessageBoxButtons.OK,MessageBoxIcon.Error);Environment.ExitCode=2;}}
}
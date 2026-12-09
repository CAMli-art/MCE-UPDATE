
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Printing;
using Microsoft.Win32;

namespace MceV6 {
 public sealed class VoucherRow : INotifyPropertyChanged {
  public string[] Data {get;private set;}
  public int Index {get;set;}
  public string Code {get{return Data[2];}} public string Name {get{return Data[3];}} public string Spec {get{return Data[4];}} public string Unit {get{return Data[5];}} public string Qty {get{return Data[6];}} public string Note {get{return Data[9];}} public string Project {get{return Data[7];}}
  bool selected;public bool Selected{get{return selected;}set{if(selected==value)return;selected=value;if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Selected"));}}
  public event PropertyChangedEventHandler PropertyChanged;
  public VoucherRow(string[] data,int i){Data=data;Index=i;}
 }
 public sealed class VoucherWorkspace {
  readonly Window w;readonly List<VoucherRow> source;List<VoucherRow> visible=new List<VoucherRow>();
  readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
  readonly Func<string[],bool,DateTime,DateTime,string,string,string,bool> match;
  readonly string logo;string kind="XUẤT";bool ready,bulk;FixedDocument document;string next="";
  T C<T>(string name) where T:FrameworkElement{return (T)w.FindName(name);}
  DateTime Day(string n){return C<DatePicker>(n).SelectedDate??DateTime.Today;}
  string Text(string n){var x=w.FindName(n);return x is TextBox?((TextBox)x).Text.Trim():((ComboBox)x).Text.Trim();}
  Button B(string n){return C<Button>(n);}
  VoucherWorkspace(string[][] data,string alias,string role,string logo,Func<string[],bool,DateTime,DateTime,string,string,string,bool> filter,Action csvCurrent,bool demo){
   this.logo=logo;match=filter;source=data.Where(r=>r!=null&&r.Length>=13).Select((r,i)=>new VoucherRow((string[])r.Clone(),i+1)).ToList();
   using(var stream=typeof(VoucherWorkspace).Assembly.GetManifestResourceStream("MceV6.VoucherWindow.xaml")){if(stream==null)throw new Exception("Thiếu giao diện WPF");w=(Window)XamlReader.Load(stream);}
   C<TextBlock>("Account").Text=(demo?"DEMO | ":"")+alias+" / "+role;
   var projects=source.Select(r=>r.Data[7]).Where(x=>x!="").Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x=>x).ToArray();
   C<ComboBox>("Project").ItemsSource=new[]{"Tất cả"}.Concat(projects);C<ComboBox>("Project").SelectedIndex=0;
   C<ComboBox>("Receiver").ItemsSource=projects;C<ComboBox>("ProjectPrint").ItemsSource=projects;
   C<ComboBox>("Maker").ItemsSource=source.Select(r=>r.Data[8]).Concat(new[]{alias}).Where(x=>x!="").Distinct().OrderBy(x=>x);C<ComboBox>("Maker").Text=alias;
   C<DatePicker>("From").SelectedDate=DateTime.Today.AddDays(-30);C<DatePicker>("To").SelectedDate=DateTime.Today;C<DatePicker>("Issue").SelectedDate=DateTime.Today;
   var nav=C<StackPanel>("Navigation");
   foreach(var p in new[]{new[]{"▣  Dashboard","Dashboard"},new[]{"⌕  Tra cứu vật tư","Danh mục và tồn kho"},new[]{"↕  Lịch sử nhập xuất","Lịch sử nhập xuất"},new[]{"⇩  Nhập từ ảnh","Nhập từ ảnh"},new[]{"+  Thêm vật tư","Thêm vật tư"},new[]{"▤  Xuất / In phiếu",""},new[]{"▦  Danh mục vật tư","Danh mục vật tư"},new[]{"⚙  Danh mục máy móc","Danh mục máy móc"},new[]{"▧  BOQ / mua hàng","BOQ / mua hàng"},new[]{"↻  Kiểm kê / đối soát","Kiểm kê / đối soát"}}){
    var target=p[1];var b=new Button{Content=p[0],Style=(Style)w.Resources["Nav"]};if(target==""){b.Background=Brush("#008A60");b.BorderBrush=b.Background;}else b.Click+=(a,e)=>{next=target;w.Close();};nav.Children.Add(b);
   }
   if(role=="admin"&&!demo){nav.Children.Add(new TextBlock{Text="QUẢN TRỊ",Foreground=Brush("#7DDAEA"),Margin=new Thickness(10,14,0,4),FontWeight=FontWeights.Bold});foreach(string p in new[]{"Quản lý tài khoản","Đồng bộ Google","Cấu hình Google","Cấu hình dịch vụ","Chẩn đoán hệ thống"}){string target=p;var b=new Button{Content=p,Style=(Style)w.Resources["Nav"]};b.Click+=(a,e)=>{next=target;w.Close();};nav.Children.Add(b);}}
   B("Out").Click+=(a,e)=>SetKind("XUẤT");B("In").Click+=(a,e)=>SetKind("NHẬP");
   foreach(var n in new[]{"From","To"})C<DatePicker>(n).SelectedDateChanged+=(a,e)=>Refresh();
   C<CheckBox>("AllDates").Checked+=(a,e)=>Refresh();C<CheckBox>("AllDates").Unchecked+=(a,e)=>Refresh();
   C<ComboBox>("Project").SelectionChanged+=(a,e)=>Refresh();C<TextBox>("Search").TextChanged+=(a,e)=>Refresh();
   foreach(var n in new[]{"Receiver","ProjectPrint","Maker"})C<ComboBox>(n).AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((a,e)=>Queue()));
   foreach(var n in new[]{"Address","Number"})C<TextBox>(n).TextChanged+=(a,e)=>Queue();C<DatePicker>("Issue").SelectedDateChanged+=(a,e)=>Queue();
   foreach(var r in source)r.PropertyChanged+=(a,e)=>{if(!bulk)Summary();};
   B("SelectAll").Click+=(a,e)=>Mark(true);B("ClearAll").Click+=(a,e)=>Mark(false);
   B("Reset").Click+=(a,e)=>{C<DatePicker>("From").SelectedDate=DateTime.Today.AddDays(-30);C<DatePicker>("To").SelectedDate=DateTime.Today;C<CheckBox>("AllDates").IsChecked=false;C<ComboBox>("Project").SelectedIndex=0;C<TextBox>("Search").Clear();};
   B("Columns").Click+=(a,e)=>Columns();
   B("Csv").Click+=(a,e)=>ExportCsv();B("CsvCurrent").Click+=(a,e)=>csvCurrent();
   B("RefreshPreview").Click+=(a,e)=>Render();B("Print").Click+=(a,e)=>Print(false);B("Pdf").Click+=(a,e)=>Print(true);
   timer.Tick+=(a,e)=>Render();w.Closed+=(a,e)=>timer.Stop();ready=true;Refresh();
  }
  static SolidColorBrush Brush(string s){return (SolidColorBrush)new BrushConverter().ConvertFromString(s);}
  void SetKind(string value){kind=value;B("Out").Style=(Style)w.Resources[value=="XUẤT"?(object)"Action":typeof(Button)];B("In").Style=(Style)w.Resources[value=="NHẬP"?(object)"Action":typeof(Button)];C<TextBlock>("ReceiverLabel").Text=value=="NHẬP"?"Người giao hàng":"Người nhận hàng";Refresh();}
  void Refresh(){if(!ready)return;bool all=C<CheckBox>("AllDates").IsChecked==true;C<DatePicker>("From").IsEnabled=C<DatePicker>("To").IsEnabled=!all;string p=C<ComboBox>("Project").SelectedIndex<=0?"":C<ComboBox>("Project").Text;
   visible=source.Where(r=>match(r.Data,all,Day("From"),Day("To"),kind,p,Text("Search"))).ToList();for(int i=0;i<visible.Count;i++)visible[i].Index=i+1;C<DataGrid>("Materials").ItemsSource=visible;Summary();}
  VoucherRow[] Chosen(){return visible.Where(x=>x.Selected).ToArray();}
  void Mark(bool value){bulk=true;foreach(var r in visible)r.Selected=value;bulk=false;Summary();}
  void Summary(){if(!ready)return;var rows=Chosen();C<TextBlock>("Total").Text=visible.Count.ToString();C<TextBlock>("SelectedCount").Text=rows.Length.ToString();
   var units=new List<string>();foreach(var g in rows.GroupBy(x=>x.Unit)){decimal sum=0;bool ok=true;foreach(var r in g){decimal n;if(!Decimal.TryParse(r.Qty.Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n)){ok=false;break;}sum+=n;}units.Add(ok?sum.ToString("0.###",CultureInfo.InvariantCulture)+" "+g.Key:"Kiểm tra SL "+g.Key);}
   C<TextBlock>("Quantity").Text=units.Count==0?"—":String.Join(" · ",units);Queue();}
  void Queue(){if(!ready)return;timer.Stop();timer.Start();}
  void Columns(){var box=new StackPanel{Margin=new Thickness(16)};var d=new Window{Title="Tùy chỉnh cột",Width=310,Height=440,Owner=w,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=box};var grid=C<DataGrid>("Materials");var items=new List<CheckBox>();foreach(var c in grid.Columns.Skip(1)){var check=new CheckBox{Content=c.Header,IsChecked=c.Visibility==Visibility.Visible,Margin=new Thickness(4)};items.Add(check);box.Children.Add(check);}var ok=new Button{Content="Áp dụng",Margin=new Thickness(4,14,4,4)};box.Children.Add(ok);ok.Click+=(a,e)=>{for(int i=0;i<items.Count;i++)grid.Columns[i+1].Visibility=items[i].IsChecked==true?Visibility.Visible:Visibility.Collapsed;d.Close();};d.ShowDialog();}
  static string Csv(string v){v=v??"";if(v.Length>0&&"=+-@\t\r".IndexOf(v[0])>=0)v="'"+v;return "\""+v.Replace("\"","\"\"")+"\"";}
  void ExportCsv(){var rows=Chosen();if(rows.Length==0){MessageBox.Show(w,"Chọn dòng trước khi xuất.");return;}try{var d=new SaveFileDialog{Filter="CSV UTF-8|*.csv",FileName="MCE_Phieu.csv"};if(d.ShowDialog(w)==true)File.WriteAllLines(d.FileName,new[]{String.Join(",",new[]{"Ngày","Loại phiếu","Mã MCE","Tên vật tư","Thông số","ĐVT","Số lượng","Bộ phận / dự án","Người lập","Ghi chú","Tồn hiện tại","Kiểm tra","Dòng nguồn"}.Select(Csv))}.Concat(rows.Select(r=>String.Join(",",r.Data.Select(Csv)))),new UTF8Encoding(true));}catch(Exception e){MessageBox.Show(w,e.Message);}}
  const double W=793.7,H=1122.5,M=40;
  static TextBlock Txt(string s,double size,bool bold=false){return new TextBlock{Text=s,FontFamily=new FontFamily("Times New Roman"),FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Black};}
  StackPanel Header(string project){var panel=new StackPanel();var header=new Grid();header.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(165)});header.ColumnDefinitions.Add(new ColumnDefinition());
   try{var img=new BitmapImage();using(var ms=new MemoryStream(Convert.FromBase64String(logo))){img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=ms;img.EndInit();}header.Children.Add(new Image{Source=img,Width=150,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left});}catch{header.Children.Add(Txt("MCE",34,true));}
   var contact=new StackPanel();Grid.SetColumn(contact,1);var company=Txt("MINH CHAU ENGINEERING CO., LTD",18,true);company.Foreground=Brush("#004575");company.TextAlignment=TextAlignment.Right;contact.Children.Add(company);var details=Txt("Head Office: 632/3 Lê Văn Thọ Str., Ward An Hoi Dong, HCMC, Vietnam\nOffice: No. 9/21/7/15, TX 24 Street, Bao Minh Residence, Thoi An Ward, HCMC.\nTel: 08 2560 6868. Fax 028 36364849\nEmail: sales@mce.com.vn  Website: www.mce.com.vn",13);details.TextAlignment=TextAlignment.Right;contact.Children.Add(details);header.Children.Add(contact);panel.Children.Add(header);
   panel.Children.Add(new Border{Height=2,Background=Brush("#B5272B"),Margin=new Thickness(0,10,0,12)});
   foreach(var t in new[]{Txt(kind=="NHẬP"?"PHIẾU NHẬP KHO":"PHIẾU XUẤT KHO",25,true),Txt("Ngày "+Day("Issue").ToString("dd")+" tháng "+Day("Issue").ToString("MM")+" năm "+Day("Issue").Year,16,true),Txt("Số: "+Text("Number"),16,true)}){t.TextAlignment=TextAlignment.Center;t.Margin=new Thickness(0,0,0,5);panel.Children.Add(t);}
   foreach(string line in new[]{(kind=="NHẬP"?"Người giao hàng: ":"Người nhận hàng: ")+Text("Receiver"),"Địa chỉ: "+Text("Address"),"Dự án: "+project}){var t=Txt(line,16,true);t.Margin=new Thickness(0,9,0,1);panel.Children.Add(t);}panel.Margin=new Thickness(0,0,0,14);return panel;}
  Grid Row(string[] cells,bool head){var grid=new Grid();double[] sizes={.07,.50,.13,.11,.19};for(int i=0;i<sizes.Length;i++)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(sizes[i],GridUnitType.Star)});for(int i=0;i<cells.Length;i++){var text=Txt(cells[i],15,head);text.VerticalAlignment=VerticalAlignment.Center;text.TextAlignment=head||i==0||i==2||i==3?TextAlignment.Center:TextAlignment.Left;var b=new Border{BorderBrush=Brushes.Black,BorderThickness=new Thickness(i==0?1:0,1,1,0),Padding=new Thickness(6),MinHeight=38,Child=text};Grid.SetColumn(b,i);grid.Children.Add(b);}return grid;}
  double Measure(FrameworkElement el){el.Measure(new Size(W-2*M,double.PositiveInfinity));return el.DesiredSize.Height;}

  static string PrintCompare(string value){return System.Text.RegularExpressions.Regex.Replace((value??"").Normalize(NormalizationForm.FormC).Trim(),@"\s+"," ");}
  static string DiameterCompare(string value){return System.Text.RegularExpressions.Regex.Replace(PrintCompare(value),@"[Øø⌀Φφ]\s*(?=\d)","");}
  internal static string PrintItemName(string name,string spec){
   name=(name??"").Trim();spec=(spec??"").Trim();
   if(name=="")return spec;if(spec=="")return name;
   if(String.Equals(PrintCompare(name),PrintCompare(spec),StringComparison.OrdinalIgnoreCase))return name;
   // Only collapse diameter notation when the rest of the entire text is identical.
   // Prefer the entry retaining the diameter symbol, never discard a different size or descriptor.
   if(String.Equals(DiameterCompare(name),DiameterCompare(spec),StringComparison.OrdinalIgnoreCase)){
    bool nameDia=System.Text.RegularExpressions.Regex.IsMatch(name,@"[Øø⌀Φφ]\s*(?=\d)");
    bool specDia=System.Text.RegularExpressions.Regex.IsMatch(spec,@"[Øø⌀Φφ]\s*(?=\d)");
    if(nameDia!=specDia)return specDia?spec:name;
   }
   return name+"\n"+spec;
  }
  public static bool PrintNameSelfTest(){
   return PrintItemName("Măng xông Ø49","Măng xông Ø49")=="Măng xông Ø49"
    &&PrintItemName("Mũi khoét 49","Mũi khoét Ø49")=="Mũi khoét Ø49"
    &&PrintItemName("Mũi khoét Ø22","  mũi  khoét Ø22 ")=="Mũi khoét Ø22"
    &&PrintItemName("Mũi khoan chống tâm","Ø3")=="Mũi khoan chống tâm\nØ3"
    &&PrintItemName("Ti ren thép M10","Ti thép M10")=="Ti ren thép M10\nTi thép M10"
    &&PrintItemName("Co Ø49","Co Ø48")=="Co Ø49\nCo Ø48"
    &&PrintItemName("Taro M8","")=="Taro M8";
  }

  FixedDocument MakeDocument(VoucherRow[] rows){
   if(rows.Length==0)throw new InvalidOperationException("Tích chọn vật tư để xem trước phiếu A4.");
   var projects=rows.Select(r=>r.Data[7]).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
   string project=Text("ProjectPrint");if(projects.Length>1)project=(project==""?"Nhiều dự án":project)+" (xem từng dòng)";else if(project=="")project=projects[0];var doc=new FixedDocument();doc.DocumentPaginator.PageSize=new Size(W,H);
   int idx=0,page=0;while(idx<rows.Length){page++;var fixedPage=new FixedPage{Width=W,Height=H,Background=Brushes.White};var stack=new StackPanel{Width=W-2*M};FixedPage.SetLeft(stack,M);FixedPage.SetTop(stack,M);fixedPage.Children.Add(stack);
    var header=Header(project);double used=Measure(header);stack.Children.Add(header);var th=Row(new[]{"STT","Tên hàng hóa","ĐVT","Số lượng","Ghi chú"},true);used+=Measure(th);stack.Children.Add(th);int start=idx;
    while(idx<rows.Length){var r=rows[idx];var row=Row(new[]{(idx+1).ToString(),PrintItemName(r.Name,r.Spec),r.Unit,r.Qty,projects.Length>1?("DA: "+(r.Data[7]==""?"Chưa ghi":r.Data[7])+(r.Note==""?"":"\n"+r.Note)):r.Note},false);double h=Measure(row);if(used+h>H-2*M-200){if(idx==start)throw new InvalidOperationException("Nội dung quá dài cho A4. Rút ngắn thông tin đầu phiếu hoặc xuất CSV.");break;}stack.Children.Add(row);used+=h;idx++;}
    stack.Children.Add(new Border{Height=1,Background=Brushes.Black});if(idx==rows.Length){var note=Txt("- Phiếu "+(kind=="NHẬP"?"nhập":"xuất")+" kho này được lập thành 02 (hai) bản, có giá trị như nhau. Mỗi bên giữ 01 (một) bản.",15);note.Margin=new Thickness(0,18,0,12);stack.Children.Add(note);var sign=new Grid();sign.ColumnDefinitions.Add(new ColumnDefinition());sign.ColumnDefinitions.Add(new ColumnDefinition());var a=Txt(kind=="NHẬP"?"Người Giao Hàng":"Người Nhận Hàng",16,true);a.TextAlignment=TextAlignment.Center;sign.Children.Add(a);var b=Txt("Người Lập Phiếu",16,true);b.TextAlignment=TextAlignment.Center;Grid.SetColumn(b,1);sign.Children.Add(b);stack.Children.Add(sign);var maker=Txt(Text("Maker"),16,true);maker.TextAlignment=TextAlignment.Center;maker.Width=(W-2*M)/2;maker.HorizontalAlignment=HorizontalAlignment.Right;maker.Margin=new Thickness(0,76,0,0);stack.Children.Add(maker);}
    var pn=Txt(page.ToString(),12);FixedPage.SetLeft(pn,W/2);FixedPage.SetTop(pn,H-25);fixedPage.Children.Add(pn);var content=new PageContent();((System.Windows.Markup.IAddChild)content).AddChild(fixedPage);doc.Pages.Add(content);
   }return doc;
  }
  void Render(){timer.Stop();try{document=MakeDocument(Chosen());C<DocumentViewer>("Preview").Document=document;C<TextBlock>("Empty").Visibility=Visibility.Collapsed;C<DocumentViewer>("Preview").FitToWidth();}catch(Exception e){document=null;C<DocumentViewer>("Preview").Document=null;var label=C<TextBlock>("Empty");label.Text=e.Message;label.Visibility=Visibility.Visible;}}
  void Print(bool pdf){Render();if(document==null)return;try{var d=new PrintDialog();if(pdf){using(var server=new LocalPrintServer()){var q=server.GetPrintQueues().FirstOrDefault(x=>x.Name.IndexOf("Microsoft Print to PDF",StringComparison.OrdinalIgnoreCase)>=0);if(q==null){MessageBox.Show(w,"Chưa cài Microsoft Print to PDF.");return;}d.PrintQueue=q;d.PrintTicket.PageMediaSize=new PageMediaSize(PageMediaSizeName.ISOA4);d.PrintTicket.PageOrientation=PageOrientation.Portrait;d.PrintDocument(document.DocumentPaginator,"MCE - "+kind);}}else if(d.ShowDialog()==true){d.PrintTicket.PageMediaSize=new PageMediaSize(PageMediaSizeName.ISOA4);d.PrintTicket.PageOrientation=PageOrientation.Portrait;d.PrintDocument(document.DocumentPaginator,"MCE - "+kind);}}catch(Exception e){MessageBox.Show(w,e.Message);}}
  public static string Open(string[][] data,string alias,string role,string logo,Func<string[],bool,DateTime,DateTime,string,string,string,bool> filter,Action csvCurrent){var ui=new VoucherWorkspace(data,alias,role,logo,filter,csvCurrent,false);ui.w.WindowState=WindowState.Maximized;ui.w.ShowDialog();return ui.next;}
  public static void Demo(string logo,Func<string[],bool,DateTime,DateTime,string,string,string,bool> filter){Capture(null,logo,filter);}
  public static void Capture(string path,string logo,Func<string[],bool,DateTime,DateTime,string,string,string,bool> filter){
   string[] names={"Mũi khoan chống tâm","Mũi khoét 49","Taro M8","Taro M8 ren xoắn","Taro M10","Taro M10 ren xoắn","Taro M12","Mũi khoan bê tông thường Ø10","Mũi khoan bê tông thường Ø8","Nối nhanh Ø8"};
   var rows=names.Select((n,i)=>new[]{DateTime.Today.ToString("dd/MM/yyyy"),"XUẤT","DEMO-"+(i+1).ToString("D4"),n,i==0?"Ø3":i==1?"Mũi khoét Ø49":i==4?"Taro M10":i>=7?"Ø10 mm":"","Cái",(i%3+1).ToString(),i%2==0?"Xưởng":"Tài Ký","Demo","","","OK",(i+8).ToString()}).ToArray();
   var ui=new VoucherWorkspace(rows,"DEMO","xem",logo,filter,()=>{},true);ui.w.Width=1600;ui.w.Height=900;ui.w.Show();
   ui.C<ComboBox>("Receiver").Text="Xưởng sản xuất";ui.C<ComboBox>("ProjectPrint").Text="Dự án minh họa";ui.C<TextBox>("Number").Text="DEMO/PXK";ui.source[0].Selected=true;ui.source[1].Selected=true;ui.source[4].Selected=true;ui.source[6].Selected=true;
   ui.Render();ui.w.UpdateLayout();ui.w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));ui.w.UpdateLayout();
   if(ui.document==null||ui.document.Pages.Count!=1||ui.Chosen().Length!=4||!PrintNameSelfTest())throw new Exception("WPF voucher preview test failed");
   var printed=((StackPanel)((FixedPage)ui.document.Pages[0].Child).Children[0]).Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<Border>()).Select(border=>border.Child as TextBlock).Where(t=>t!=null).Select(t=>t.Text).ToArray();
   if(!printed.Contains("Mũi khoét Ø49")||!printed.Contains("Taro M10")||!printed.Contains("Mũi khoan chống tâm\nØ3")||printed.Any(t=>t=="Mũi khoét 49\nMũi khoét Ø49"||t=="Taro M10\nTaro M10"))throw new Exception("Printed item deduplication failed");
   if(path==null){var frame=new DispatcherFrame();ui.w.Closed+=(a,e)=>frame.Continue=false;Dispatcher.PushFrame(frame);return;}
   var b=new RenderTargetBitmap((int)ui.w.ActualWidth,(int)ui.w.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(ui.w);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(b));using(var stream=File.Create(path))encoder.Save(stream);ui.w.Close();
  }
 }
}

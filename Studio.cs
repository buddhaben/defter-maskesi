using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly:AssemblyProduct("Defter Maskesi by TaxLabs")]
[assembly:AssemblyTitle("Defter Maskesi")]
[assembly:AssemblyCompany("TaxLabs")]
[assembly:AssemblyVersion("2.4.0.0")]
[assembly:AssemblyFileVersion("2.4.0.0")]
// csc bu bilgiyi kendiliğinden eklemez. Eksik olduğunda .NET, 4.0 uyumluluk kipinde çalışır ve
// güncelleme denetimi GitHub'a TLS 1.0 ile bağlanmaya çalışıp reddedilir.
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8",FrameworkDisplayName=".NET Framework 4.8")]
namespace Defter {
internal sealed class OutputSelection {
    readonly string path,stem;
    public OutputSelection(string selected,string automaticStem){path=Path.GetFullPath(selected);stem=automaticStem;}
    internal static string NextName(string folder,string stem,DateTime day){
        string stamp=day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        long highest=0;
        foreach(string file in Directory.EnumerateFiles(folder,"*_"+stamp+"_*")){
            string name=Path.GetFileNameWithoutExtension(file);
            int split=name.LastIndexOf('_');
            if(split<0)continue;
            string prefix=name.Substring(0,split);
            if(!String.Equals(prefix,"Maskeli_"+stamp,StringComparison.OrdinalIgnoreCase) &&
               !String.Equals(prefix,"Yerel-Rapor_"+stamp,StringComparison.OrdinalIgnoreCase))continue;
            long number;
            if(Int64.TryParse(name.Substring(split+1),NumberStyles.None,CultureInfo.InvariantCulture,out number))highest=Math.Max(highest,number);
        }
        return stem+"_"+stamp+"_"+checked(highest+1).ToString("D3",CultureInfo.InvariantCulture);
    }
    public string Write(Action<string> save){
        if(stem==null){save(path);return path;}
        string folder=Path.GetDirectoryName(path),key;
        using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(folder.ToUpperInvariant()))).Replace("-","");
        using(var mutex=new Mutex(false,"DefterMaskesi_Save_"+key)){
            try{mutex.WaitOne();}catch(AbandonedMutexException){}
            try{
                string dest=Path.Combine(folder,NextName(folder,stem,DateTime.Today)+Path.GetExtension(path));
                save(dest);return dest;
            }finally{mutex.ReleaseMutex();}
        }
    }
}
internal sealed class RuleItem : INotifyPropertyChanged {
    readonly Column column;
    readonly Masks vault;
    readonly Action changed;
    public RuleItem(Column c,Masks v,Action onChange){column=c;vault=v;changed=onChange;}
    public string Name {get{return Book.Letter(column.Index)+"  "+column.Source;}}
    public string Sample {get{return column.Example;}}
    public string Title {get{return column.Title;}set{column.Title=String.IsNullOrWhiteSpace(value)?"Alan "+Book.Letter(column.Index):value;changed();}}
    public string Rule {get{return column.Rule;}set{if(value==null || column.Rule==value)return;column.Rule=value;Notify("Preview");changed();}}
    public string Preview {get{return Format(vault,column.ExampleCell,Rule);}}
    public static string Format(Masks v,Value cell,string rule){
        if(cell==null)return "";if(v==null)return "Kasa seçin";
        try{var val=Book.Shared(v,cell,rule);return val==null?"":val.Raw;}catch(InvalidDataException){return "Formülü hesaplatın";}
    }
    public event PropertyChangedEventHandler PropertyChanged;
    void Notify(string key){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(key));}
}
internal sealed class Studio : IDisposable {
    const string Inputs="Desteklenen dosyalar|*.xlsx;*.csv;*.docx;*.pdf;*.txt;*.md|Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|Word (*.docx)|*.docx|PDF (*.pdf)|*.pdf|Metin (*.txt, *.md)|*.txt;*.md";
    const string Vaults="Firma kasası (*.kasa)|*.kasa";
    const string Backups="Parolalı kasa yedeği (*.kasayedek)|*.kasayedek";
    const string Outputs="Metin belgesi (*.txt)|*.txt|Word belgesi (*.docx)|*.docx|PDF belgesi (*.pdf)|*.pdf";
    internal readonly Window View;
    Masks vault;Book book;
    string document,sourcePath;
    string lastOutputFolder;
    bool reporting,preview,busy,switching;
    int matchCount;
    string matchSummary="";
    sealed class WorkPage {
        public int Number,SheetIndex;
        public Book Excel;
        public string Path,Text,Input="",Output="",Message="Yeni belge seçebilirsiniz.";
        public bool Report,Preview,Settings;
        public override string ToString(){return Number+"  ·  "+(Path==null?"Yeni çalışma":System.IO.Path.GetFileName(Path));}
    }
    readonly List<WorkPage> pages=new List<WorkPage>();
    WorkPage active;
    int pageNumber;
    bool changingPage;
    T Get<T>(string name) where T:FrameworkElement{return (T)View.FindName(name);}
    void Show(string name,bool visible){Get<FrameworkElement>(name).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
    void Enable(string name,bool enabled){Get<FrameworkElement>(name).IsEnabled=enabled;}
    void Label(string name,string value){Get<TextBlock>(name).Text=value;}
    void Status(string text){Label("Status",text);}
    TextBox Box(string name){return Get<TextBox>(name);}
    ComboBox Combo(string name){return Get<ComboBox>(name);}
    DataGrid Grid(string name){return Get<DataGrid>(name);}
    Sheet Current {get{int i=Combo("SheetPick").SelectedIndex;return book!=null && i>=0 && i<book.Sheets.Count?book.Sheets[i]:null;}}
    void Bind(string name,Action action){Get<Button>(name).Click+=delegate{Guard(action);};}
    public Studio(){
        using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Workspace.xaml"))View=(Window)XamlReader.Load(xaml);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("TaxLabs.png")){
            var logo=new BitmapImage();logo.BeginInit();logo.CacheOption=BitmapCacheOption.OnLoad;logo.StreamSource=stream;logo.EndInit();logo.Freeze();
            Get<Image>("BrandLogo").Source=logo;View.Icon=logo;
        }
        var area=SystemParameters.WorkArea;View.Width=Math.Min(View.Width,area.Width);View.Height=Math.Min(View.Height,area.Height);
        View.MinWidth=Math.Min(View.MinWidth,area.Width);View.MinHeight=Math.Min(View.MinHeight,area.Height);
        Bind("NavMask",()=>Navigate(false));Bind("NavReport",()=>Navigate(true));
        var help=new HelpCenter(View);
        Bind("Help",help.Show);
        View.Loaded+=delegate{help.CheckOnStart();};
        Bind("NewVault",()=>VaultDialog(true));Bind("OpenVault",()=>VaultDialog(false));
        Bind("BackupVault",BackupVault);Bind("RestoreVault",RestoreVault);
        Bind("PickFirst",()=>OpenDialog(false));Bind("PickAgain",()=>OpenDialog(false));Bind("LoadReport",()=>OpenDialog(true));
        Bind("SettingsButton",()=>Show("Settings",Get<FrameworkElement>("Settings").Visibility!=Visibility.Visible));
        Bind("RulesButton",()=>Preview(false));Bind("PreviewButton",()=>Preview(true));Bind("ApplyHeader",ApplyHeader);
        Bind("Mark",Mark);Bind("Undo",Unmark);
        Bind("Export",Export);Bind("Reveal",Reveal);Bind("SaveReport",()=>SaveText(Box("Output").Text,false));
        Bind("Copy",()=>{Clipboard.SetText(Box("Output").Text);Status("Çözümlenmiş rapor panoya kopyalandı.");});
        Combo("Kind").ItemsSource=Sheet.Kinds;
        Combo("SheetPick").SelectionChanged+=delegate{if(!switching)Guard(ShowSheet);};
        Combo("Kind").SelectionChanged+=delegate{if(!switching && Current!=null)Current.Kind=(string)Combo("Kind").SelectedItem;};
        Get<CheckBox>("Include").Click+=delegate{if(Current!=null)Current.Include=Get<CheckBox>("Include").IsChecked==true;Refresh();};
        Box("Source").SelectionChanged+=delegate{Enable("Mark",vault!=null && Box("Source").SelectionLength>0);};
        Box("Input").TextChanged+=delegate{Box("Output").Clear();if(reporting)Status("Raporu çözümlemek için aynı firma kasasını kullanın.");Refresh();};
        View.PreviewDragOver+=delegate(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=busy?DragDropEffects.None:DragDropEffects.Copy;e.Handled=true;}};
        View.PreviewDrop+=delegate(object sender,DragEventArgs e){if(!e.Data.GetDataPresent(DataFormats.FileDrop))return;e.Handled=true;var files=(string[])e.Data.GetData(DataFormats.FileDrop);if(files.Length==1 && !busy)Guard(()=>Open(files[0],reporting));else Status("Tek bir dosya bırakın.");};
        View.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control && !busy){e.Handled=true;Guard(()=>OpenDialog(reporting));}};
        View.Closing+=delegate(object sender,CancelEventArgs e){if(busy)e.Cancel=true;};
        var grid=Grid("RuleGrid");
        grid.Columns.Add(TextColumn("Kaynak sütun","Name",1.05,true));
        grid.Columns.Add(TextColumn("Gerçek örnek","Sample",1.2,true));
        var choice=new FrameworkElementFactory(typeof(ComboBox));
        choice.SetValue(ItemsControl.ItemsSourceProperty,Rules.All);
        choice.SetBinding(ComboBox.SelectedItemProperty,new Binding("Rule"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        choice.SetValue(Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
        grid.Columns.Add(new DataGridTemplateColumn{Header="Maskeleme kuralı",CellTemplate=new DataTemplate{VisualTree=choice},Width=new DataGridLength(1.4,DataGridLengthUnitType.Star),MinWidth=135});
        grid.Columns.Add(TextColumn("Çıktı başlığı","Title",1,false));grid.Columns.Add(TextColumn("Paylaşılacak örnek","Preview",1.5,true));
        grid.SizeChanged+=delegate{
            double available=Math.Max(0,grid.ActualWidth-22);
            double[] minimum={110,115,166,105,205};
            double[] share={.17,.21,.19,.16,.27};
            double extra=Math.Max(0,available-minimum.Sum());
            for(int i=0;i<minimum.Length;i++)grid.Columns[i].Width=new DataGridLength(minimum[i]+extra*share[i]);
        };
        Bind("NewPage",NewPage);Bind("ClosePage",ClosePage);
        Combo("Pages").SelectionChanged+=delegate{if(!changingPage && Combo("Pages").SelectedItem!=null)Guard(()=>Activate((WorkPage)Combo("Pages").SelectedItem));};
        View.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control && !busy){e.Handled=true;NewPage();}};
        NewPage();
    }
    void NewPage(){
        var page=new WorkPage{Number=++pageNumber};pages.Add(page);Activate(page);
    }
    void PageList(){
        changingPage=true;
        try{Combo("Pages").ItemsSource=pages.ToArray();Combo("Pages").SelectedItem=active;}
        finally{changingPage=false;}
    }
    void Activate(WorkPage page){
        if(page==active)return;
        if(active!=null){
            Grid("RuleGrid").CommitEdit(DataGridEditingUnit.Cell,true);Grid("RuleGrid").CommitEdit(DataGridEditingUnit.Row,true);
            active.Excel=book;active.Path=sourcePath;active.Text=document;
            active.SheetIndex=Combo("SheetPick").SelectedIndex;active.Report=reporting;active.Preview=preview;
            active.Settings=Get<FrameworkElement>("Settings").Visibility==Visibility.Visible;
            active.Input=Box("Input").Text;active.Output=Box("Output").Text;active.Message=Get<TextBlock>("Status").Text;
        }
        book=null;ClearSource();active=page;book=page.Excel;sourcePath=page.Path;document=page.Text;
        preview=page.Preview;reporting=page.Report;
        if(sourcePath!=null)Label("FileName",Path.GetFileName(sourcePath));
        if(book!=null){
            switching=true;Combo("SheetPick").ItemsSource=book.Sheets.Select(s=>s.Name).ToArray();Combo("SheetPick").SelectedIndex=Math.Max(0,page.SheetIndex);switching=false;
            ShowSheet();Show("Settings",page.Settings);
        }else if(document!=null){Box("Source").Text=document;DocumentInfo();DocumentPreview();}
        Box("Input").Text=page.Input;Box("Output").Text=page.Output;PageList();Refresh();Status(page.Message);
    }
    void ClosePage(){
        if((sourcePath!=null || Box("Input").Text.Length!=0) && MessageBox.Show(View,"Bu çalışmayı kapatmak istiyor musunuz? Kaydedilmemiş düzenlemeler kaldırılır.","Çalışmayı kapat",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        var old=active;int index=pages.IndexOf(old);pages.Remove(old);
        if(pages.Count==0)NewPage();else Activate(pages[Math.Min(index,pages.Count-1)]);
        if(old.Excel!=null)old.Excel.Dispose();
    }
    void ResetPages(){
        foreach(var page in pages)if(page!=active && page.Excel!=null)page.Excel.Dispose();
        ClearSource();pages.Clear();active=null;NewPage();
    }
    static DataGridTextColumn TextColumn(string header,string prop,double width,bool readOnly){
        return new DataGridTextColumn{Header=header,Binding=new Binding(prop){Mode=readOnly?BindingMode.OneWay:BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(width,DataGridLengthUnitType.Star),MinWidth=85,IsReadOnly=readOnly};
    }
    void Guard(Action action){try{action();}catch(Exception ex){Error(ex);}}
    void Error(Exception ex){
        string msg=ex is CryptographicException?"Bu kasa başka bir Windows hesabında ya da bilgisayarda oluşturulmuş. O hesabı kullanın veya kasanın parolalı yedeğini \"Yedekten yükle\" ile açın.":ex.Message;
        Status("İşlem tamamlanamadı.");MessageBox.Show(View,msg,"Defter Maskesi",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    async void Run<T>(string message,Func<T> work,Action<T> done){
        if(busy)return;busy=true;View.IsEnabled=false;Show("Progress",true);Status(message);
        try{T result=await Task.Run(work);done(result);}catch(Exception ex){Error(ex);}
        finally{busy=false;View.IsEnabled=true;Show("Progress",false);Refresh();}
    }
    void Navigate(bool toReport){
        reporting=toReport;Refresh();
        Status(toReport?"Kodların tamamını içeren bir rapor açın veya raporu yapıştırın.":"Dosyalarınız bu bilgisayarda işlenir.");
    }
    void Refresh(){
        bool hasFile=sourcePath!=null,hasVault=vault!=null,isExcel=book!=null;
        Show("Report",reporting);Show("Empty",!reporting && !hasFile);Show("Editor",!reporting && hasFile);
        Get<Button>("NavMask").Tag=reporting?null:"active";Get<Button>("NavReport").Tag=reporting?"active":null;
        Label("Title",reporting?"Rapor çözümleme":"Dosya maskeleme");
        Label("Subtitle",reporting?"Yapay zekânın yanıtındaki kodları firma kasanızla gerçek değerlerine çevirin.":"Paylaşacağınız bilgileri seçin ve belgenizin maskeli bir kopyasını oluşturun.");
        Label("VaultTitle",hasVault?Path.GetFileNameWithoutExtension(vault.PathName):"Firma kasasını seçin");
        Label("VaultHint",hasVault?"Kasa açık · Bu Windows hesabına bağlı":"İlk kullanımda yeni kasa oluşturun. Önceki belgeler için aynı kasayı açın.");
        Get<Button>("OpenVault").Content=hasVault?"Kasa değiştir":"Kasa aç";Enable("BackupVault",hasVault);
        Show("SheetBar",isExcel);Show("ExcelPane",isExcel);Show("DocumentPane",!isExcel);
        Enable("Export",hasFile && hasVault && (isExcel?book.Sheets.Any(s=>s.Include):!String.IsNullOrWhiteSpace(document)));
        Enable("Mark",hasVault && Box("Source").SelectionLength>0);Enable("Undo",hasVault && vault.Phrases.Count>0);
        Enable("Reveal",hasVault && !String.IsNullOrWhiteSpace(Box("Input").Text));
        bool output=Box("Output").Text.Length>0;Enable("Copy",output);Enable("SaveReport",output);
        Show("Placeholder",Box("Input").Text.Length==0);Show("OutputHint",!output);
        if(!hasVault)Label("EditorHint","Önizleme ve kayıt için üstten bir firma kasası seçin.");
        else if(isExcel && Current!=null){
            bool duplicates=Current.Columns.GroupBy(c=>c.Title,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1);
            Label("EditorHint",duplicates?"Aynı çıktı başlığı birden fazla sütunda kullanılıyor. Dönem veya para birimini ayırmak için başlığa çift tıklayın.":preview?"İlk 10 veri satırı gösterilir. Gizli satırlar, sütunlar ve sayfalar aktarılmaz.":"Çıktı başlığına çift tıklayarak düzenleyebilirsiniz. Gizli satırlar, sütunlar ve sayfalar aktarılmaz.");
        }else if(hasFile)Label("EditorHint",matchCount+" eşleşme maskelendi"+(matchSummary.Length>0?" ("+matchSummary+")":"")+". Ad, unvan ve adresleri kaynak metinden seçin; seçtikleriniz kasaya kaydedilir. Kayıtlı ifade: "+vault.Phrases.Count+".");
    }
    string AskPassword(string title,string hint,bool confirm){
        var win=new Window{Owner=View,Title=title,Width=430,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Icon=View.Icon};
        var panel=new StackPanel{Margin=new Thickness(20,16,20,16)};
        panel.Children.Add(new TextBlock{Text=hint,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});
        var first=new PasswordBox{Padding=new Thickness(6)};panel.Children.Add(first);
        PasswordBox second=null;
        if(confirm){
            panel.Children.Add(new TextBlock{Text="Parolayı tekrar yazın",Margin=new Thickness(0,10,0,4)});
            second=new PasswordBox{Padding=new Thickness(6)};panel.Children.Add(second);
        }
        var note=new TextBlock{Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};panel.Children.Add(note);
        var ok=new Button{Content="Tamam",IsDefault=true,MinWidth=90,Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,12,6,0)};
        var cancel=new Button{Content="Vazgeç",IsCancel=true,MinWidth=90,Padding=ok.Padding,Margin=new Thickness(0,12,0,0)};
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        row.Children.Add(ok);row.Children.Add(cancel);panel.Children.Add(row);
        string result=null;
        ok.Click+=delegate{
            if(first.Password.Length==0){note.Text="Parolayı yazın.";return;}
            if(confirm && first.Password.Length<Masks.MinPassword){note.Text="Parola en az "+Masks.MinPassword+" karakter olmalıdır.";return;}
            if(confirm && first.Password!=second.Password){note.Text="İki parola aynı değil.";return;}
            result=first.Password;win.DialogResult=true;
        };
        win.Content=panel;win.Loaded+=delegate{first.Focus();};
        return win.ShowDialog()==true?result:null;
    }
    void BackupVault(){
        string password=AskPassword("Kasayı yedekle","Yedek bu parolayla şifrelenir; başka bir bilgisayarda ya da Windows hesabında \"Yedekten yükle\" ile açılır. Parolayı unutursanız yedek açılamaz.",true);
        if(password==null)return;
        string path=SavePath(Backups,"Kasa yedeğini kaydet",Path.GetFileNameWithoutExtension(vault.PathName)+"-yedek",1);
        if(path==null)return;
        Run("Kasa yedeği şifreleniyor…",()=>{vault.ExportBackup(path,password);return path;},saved=>Status("Kasa yedeği kaydedildi  ·  "+saved));
    }
    void RestoreVault(){
        string backup=OpenPath(Backups,"Kasa yedeğini aç");
        if(backup==null)return;
        string password=AskPassword("Yedekten yükle","Yedeği alırken belirlediğiniz parolayı yazın.",false);
        if(password==null)return;
        string stem=Path.GetFileNameWithoutExtension(backup);
        if(stem.EndsWith("-yedek",StringComparison.OrdinalIgnoreCase))stem=stem.Substring(0,stem.Length-6);
        string path=SavePath(Vaults,"Kasanın bu bilgisayarda kaydedileceği yer",stem,1);
        if(path==null)return;
        Run("Yedek çözülüyor…",()=>{Masks.Restore(backup,password,path);return path;},restored=>OpenVault(restored,false));
    }
    void VaultDialog(bool create){
        string path=create?SavePath(Vaults,"Yeni firma kasası","Firma",1):OpenPath(Vaults,"Firma kasasını aç");
        if(path==null || (vault!=null && String.Equals(path,vault.PathName,StringComparison.OrdinalIgnoreCase)))return;
        OpenVault(path,create);
    }
    internal void OpenVault(string path,bool create){
        Masks next;
        try{next=new Masks(path,create);}catch(IOException ex){if(File.Exists(path+".lock"))throw new IOException("Bu kasa başka bir Defter Maskesi penceresinde açık. O pencereyi kapatıp kasayı yeniden açın.",ex);throw;}
        if(vault!=null){vault.Dispose();ResetPages();}
        vault=next;Box("Output").Clear();if(book!=null)ShowSheet();else if(document!=null)DocumentPreview();
        Refresh();Status("Firma kasası açıldı.");
    }
    string OpenPath(string filters,string title){var d=new OpenFileDialog{Title=title,Filter=filters};return d.ShowDialog(View)==true?d.FileName:null;}
    string SavePath(string filters,string title,string stem,int index){
        var d=new SaveFileDialog{Title=title,Filter=filters,FilterIndex=index,FileName=stem,OverwritePrompt=false,AddExtension=true};
        while(d.ShowDialog(View)==true){if(!File.Exists(d.FileName))return d.FileName;MessageBox.Show(View,"Bu adla bir dosya var. Kopya için farklı bir ad seçin.","Dosya adı",MessageBoxButton.OK,MessageBoxImage.Information);}
        return null;
    }
    OutputSelection PickOutput(string filters,string title,string stem,int index){
        string folder=lastOutputFolder;
        if(!Directory.Exists(folder))folder=sourcePath==null?null:Path.GetDirectoryName(Path.GetFullPath(sourcePath));
        if(!Directory.Exists(folder))folder=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string suggested=OutputSelection.NextName(folder,stem,DateTime.Today);
        var dialog=new SaveFileDialog{Title=title,Filter=filters,FilterIndex=index,InitialDirectory=folder,FileName=suggested,OverwritePrompt=false,AddExtension=true};
        while(dialog.ShowDialog(View)==true){
            string path=dialog.FileName;
            bool automatic=String.Equals(Path.GetFileNameWithoutExtension(path),suggested,StringComparison.OrdinalIgnoreCase);
            if(automatic || !File.Exists(path)){
                lastOutputFolder=Path.GetDirectoryName(path);
                return new OutputSelection(path,automatic?stem:null);
            }
            MessageBox.Show(View,"Bu adla bir dosya var. Farklı bir ad seçin.","Dosya adı",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        return null;
    }
    void OpenDialog(bool report){string p=OpenPath(Inputs,report?"Yapay zekâ raporunu aç":"Maskelenecek belgeyi aç");if(p!=null)Open(p,report);}
    void Open(string path,bool report){
        if(report){Run("Rapor okunuyor…",()=>Reports.Read(path),s=>{Box("Input").Text=s;if(vault!=null)Reveal();});return;}
        string kind=Path.GetExtension(path).ToLowerInvariant();
        if(kind==".xlsx" || kind==".csv"){Run(kind==".csv"?"CSV tablosu okunuyor…":"Excel sayfaları okunuyor…",()=>new Book(path),b=>SetBook(b,path));return;}
        Run("Belge metni okunuyor…",()=>Reports.Read(path),s=>SetDocument(s,path));
    }
    void ClearSource(){
        switching=true;Combo("SheetPick").ItemsSource=null;Grid("RuleGrid").ItemsSource=null;Grid("PreviewGrid").ItemsSource=null;switching=false;
        if(book!=null)book.Dispose();book=null;document=null;sourcePath=null;Box("Source").Clear();Box("Masked").Clear();Show("Settings",false);preview=false;
    }
    internal void SetBook(Book b,string path){
        ClearSource();book=b;sourcePath=path;Label("FileName",Path.GetFileName(path));
        active.Path=path;PageList();
        switching=true;Combo("SheetPick").ItemsSource=b.Sheets.Select(s=>s.Name).ToArray();Combo("SheetPick").SelectedIndex=0;switching=false;ShowSheet();
        Status("Dosya hazır. Atlanan gizli, boş veya tablo dışı sayfa sayısı: "+b.Skipped+".");
    }
    void ShowSheet(){
        Sheet s=Current;if(s==null)return;switching=true;
        try{
            Combo("Kind").SelectedItem=s.Kind;Get<CheckBox>("Include").IsChecked=s.Include;Box("Header").Text=s.Header.ToString();
            Grid("RuleGrid").ItemsSource=s.Columns.Select(c=>new RuleItem(c,vault,Refresh)).ToList();
            Label("FileInfo",book.Sheets.Count+" sayfa  ·  Bu sayfada "+s.Columns.Count+" sütun");
        }finally{switching=false;}
        Preview(preview);
    }
    void ApplyHeader(){
        var s=Current;int n;if(s==null)return;
        if(!Int32.TryParse(Box("Header").Text,out n) || n<0 || n>s.LastRow)throw new InvalidDataException("Başlık satırı 0 ile "+s.LastRow+" arasında olmalıdır.");
        if(s.Header!=n){book.ChangeHeader(s,n);ShowSheet();}
    }
    void Preview(bool value){
        preview=value;Show("RuleGrid",!value);Show("PreviewGrid",value);
        Enable("RulesButton",value);Enable("PreviewButton",!value);
        if(value && Current!=null){
            Sheet s=Current;var pg=Grid("PreviewGrid");pg.ItemsSource=null;pg.Columns.Clear();
            for(int i=0;i<s.Columns.Count;i++){pg.Columns.Add(new DataGridTextColumn{Header=s.Columns[i].Title,Binding=new Binding("["+i+"]"),MinWidth=115,MaxWidth=310,Width=DataGridLength.Auto});}
            var data=book.Rows(s).Where(r=>r.Index>s.Header && r.Cells.Count>0).Take(10).Select(row=>s.Columns.Select(c=>{Value cell;return row.Cells.TryGetValue(c.Index,out cell)?RuleItem.Format(vault,cell,c.Rule):"";}).ToArray()).ToList();
            pg.ItemsSource=data;
        }
        Refresh();
    }
    internal void SetDocument(string s,string path){
        if(String.IsNullOrWhiteSpace(s))throw new InvalidDataException("Belgede okunabilir metin bulunamadı.");
        ClearSource();document=s;sourcePath=path;Box("Source").Text=s;Label("FileName",Path.GetFileName(path));
        active.Path=path;PageList();DocumentInfo();
        DocumentPreview();Status("Kaynak metindeki ek hassas ifadeleri fareyle seçebilirsiniz.");
    }
    void DocumentInfo(){string ext=Path.GetExtension(sourcePath).ToLowerInvariant();Label("FileInfo",ext==".docx"?"Word olarak kaydedince gövdenin paragraf ve tablo düzeni korunur. Görseller ve üst/alt bilgiler aktarılmaz.":ext==".pdf"?"PDF olarak kaydedince sayfalar ve metin konumları korunur. Görseller aktarılmaz; yazı tipleri ve karmaşık grafikler farklı görünebilir.":"Kaynak metin ve paylaşılacak kopya.");}
    void Mark(){
        string term=Box("Source").SelectedText.Trim();if(term.Length==0)return;
        // İfade kasaya yazılır; böylece aynı firmanın sonraki belgelerinde yeniden seçmek gerekmez.
        if(vault.AddPhrase(term))vault.Save(true);
        DocumentPreview();Status("“"+Brief(term)+"” kasaya kaydedildi. Bu kasayla açılan her belgede maskelenir.");
    }
    void Unmark(){
        string removed=vault.RemoveLastPhrase();if(removed==null)return;
        vault.Save(true);
        if(document!=null)DocumentPreview();else Refresh();
        Status("“"+Brief(removed)+"” kasadaki maskeleme listesinden çıkarıldı.");
    }
    static string Brief(string s){s=s.Replace("\r"," ").Replace("\n"," ");return s.Length<=40?s:s.Substring(0,40)+"…";}
    void DocumentPreview(){
        matchCount=0;matchSummary="";
        if(vault==null)Box("Masked").Text="";
        else{
            var plan=vault.Plan(document,vault.Phrases);
            matchCount=plan.Spans.Count;matchSummary=Masks.Summary(plan);Box("Masked").Text=plan.Slice(0,document.Length);
        }
        Refresh();
    }
    void Export(){
        if(book==null){SaveText(Box("Masked").Text,true);return;}
        Grid("RuleGrid").CommitEdit(DataGridEditingUnit.Cell,true);Grid("RuleGrid").CommitEdit(DataGridEditingUnit.Row,true);
        // CSV kaynağı varsayılan olarak yine CSV kaydedilir; istenirse Excel seçilebilir.
        var target=book.IsCsv?PickOutput("CSV dosyası (*.csv)|*.csv|Excel çalışma kitabı (*.xlsx)|*.xlsx","Maskeli tabloyu kaydet","Maskeli",1):PickOutput("Excel çalışma kitabı (*.xlsx)|*.xlsx","Maskeli Excel kopyasını kaydet","Maskeli",1);
        int rows=0;
        if(target!=null)Run("Maskeli kopya ve kasa kaydediliyor…",()=>target.Write(p=>rows=book.Export(p,vault,true)),p=>Status(rows.ToString("N0")+" satır kaydedildi."+book.AmountNotice+"  ·  "+p));
    }
    void Reveal(){
        int ok,unknown;var result=vault.Reveal(Box("Input").Text,out ok,out unknown);
        Box("Output").Text=result;Refresh();
        Status(ok==0?"Hiçbir kod eşleşmedi. Kullanılan firma kasasını ve rapordaki kodları kontrol edin.":ok+" kod çözümlendi. Eşleşmeyen kod sayısı: "+unknown+".");
    }
    void SaveText(string text,bool masked){
        string ext=masked?Path.GetExtension(sourcePath).ToLowerInvariant():"";
        var target=PickOutput(Outputs,masked?"Maskeli belgeyi kaydet":"Çözümlenmiş raporu kaydet",masked?"Maskeli":"Yerel-Rapor",ext==".docx"?2:ext==".pdf"?3:1);
        if(target!=null)Run("Belge kaydediliyor…",()=>target.Write(p=>{
            if(masked)DocumentOutput.SaveMasked(p,sourcePath,vault.Plan(document,vault.Phrases),vault);
            else DocumentOutput.Save(p,text,null);
        }),saved=>Status("Kaydedildi  ·  "+saved));
    }
    public void Dispose(){foreach(var p in pages)if(p!=active && p.Excel!=null)p.Excel.Dispose();if(book!=null)book.Dispose();if(vault!=null)vault.Dispose();}
    [STAThread] public static void Main(){
        var app=new Application();using(var studio=new Studio())app.Run(studio.View);
    }
}
}

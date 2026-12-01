using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Defter {
internal sealed class HelpCenter {
    readonly Window owner;
    internal const string DefaultRepository="buddhaben/defter-maskesi";
    string repo;
    bool autoCheck;
    static readonly Version current=Assembly.GetExecutingAssembly().GetName().Version;
    static readonly string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TaxLabs","DefterMaskesi","updates.xml");
    public HelpCenter(Window view){
        owner=view;
        ReadSettings(config,out repo,out autoCheck);
    }
    // Yayın deposu hazır gelir; kullanıcının depo adını bilmesi gerekmez. Açılış denetimi ise kullanıcı açmadıkça kapalıdır,
    // yani uygulama kendiliğinden ağa çıkmaz. Ayar dosyası yoksa, bozuksa ya da depo boş kaydedilmişse varsayılan kullanılır.
    internal static void ReadSettings(string file,out string repository,out bool onStart){
        repository=DefaultRepository;onStart=false;
        try{
            if(!File.Exists(file))return;
            var x=XElement.Load(file);
            string saved=Repository((string)x.Attribute("repo")??"");
            bool start=(bool?)x.Attribute("onStart")??false;
            if(saved.Length>0)repository=saved;
            onStart=start;
        }catch{repository=DefaultRepository;onStart=false;}
    }
    internal static string Repository(string input){
        string s=input.Trim().TrimEnd('/');
        if(s.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase))s=s.Substring(19);
        if(s.Length==0)return "";
        if(!Regex.IsMatch(s,@"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_-][A-Za-z0-9._-]{0,99}$"))throw new FormatException("GitHub depo adresini sahip/depo biçiminde girin.");
        return s;
    }
    internal static Version Release(string json){
        var fields=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
        object tag;if(fields==null || !fields.TryGetValue("tag_name",out tag))throw new InvalidDataException("Sürüm etiketi bulunamadı.");
        Version parsed;
        if(!Version.TryParse(Convert.ToString(tag).TrimStart('v','V'),out parsed))throw new InvalidDataException("Sürüm etiketi v2.2.1 gibi sayısal bir etiket olmalıdır.");
        return new Version(parsed.Major,parsed.Minor,Math.Max(0,parsed.Build),Math.Max(0,parsed.Revision));
    }
    static async Task<Version> Latest(string project){
        var req=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+project+"/releases/latest");
        req.UserAgent="DefterMaskesi/"+current.ToString(3);req.Accept="application/vnd.github+json";req.AllowAutoRedirect=false;
        using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(12)))
        using(timeout.Token.Register(req.Abort))
        using(var response=await req.GetResponseAsync())
        using(var reader=new StreamReader(response.GetResponseStream()))return Release(await reader.ReadToEndAsync());
    }
    static void OpenRelease(string project){Process.Start(new ProcessStartInfo("https://github.com/"+project+"/releases/latest"){UseShellExecute=true});}
    public async void CheckOnStart(){
        string project=repo;if(!autoCheck || project.Length==0)return;
        try{
            var version=await Latest(project);
            if(owner.IsVisible && autoCheck && repo==project && version>current && MessageBox.Show(owner,"Defter Maskesi "+version.ToString(3)+" yayımlandı. Sürüm sayfası açılsın mı?","Güncelleme var",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)OpenRelease(project);
        }catch(Exception){
            // Açılış denetimi isteğe bağlıdır. Ağ hatası, taşınmış depo ya da sayısal olmayan sürüm etiketi
            // uygulamanın açılmasını engellememelidir; ayrıntı "Şimdi denetle" ile görülebilir.
        }
    }
    static TextBlock Text(string s,double size=14){return new TextBlock{Text=s,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};}
    public void Show(){
        var win=new Window{Owner=owner,Title="Hakkında ve yardım",Width=570,Height=Math.Min(690,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner,Icon=owner.Icon};
        var panel=new StackPanel{Margin=new Thickness(22,12,22,15)};
        win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(Text("Defter Maskesi by TaxLabs  ·  "+current.ToString(3),22));
        panel.Children.Add(Text("Muhasebe belgelerindeki hassas bilgileri yapay zekâ ile çalışmadan önce bilgisayarınızda kodlayın. Gelen rapordaki kodları aynı firma kasasıyla çözümleyebilirsiniz."));
        panel.Children.Add(Text("Nasıl kullanılır?",18));
        panel.Children.Add(Text("1. Bir firma kasası oluşturun veya mevcut kasayı açın. Eşleştirmeler bu Windows hesabına bağlıdır."));
        panel.Children.Add(Text("2. Dosyanızı açın. Excel ve CSV’de sütun kurallarını, Word ve PDF’de metin önizlemesini inceleyin. Gereken kişi ve firma adlarını seçip maskeleyin."));
        panel.Children.Add(Text("3. Maskeli kopyayı kaydedin ve paylaşmadan önce kontrol edin. Kaynak biçiminde kayıt, desteklenen düzen öğelerini korur. Yeni bir belge için + Yeni çalışma düğmesini kullanın."));
        panel.Children.Add(Text("4. Rapor çözümle ekranına yanıtı yapıştırın veya dosyayı seçin. Kodların yanıt içinde yer alması gerekir; küçük harfe çevrilmiş ya da ek almış kodlar da çözülür."));
        panel.Children.Add(Text("5. Kasa bu Windows hesabına bağlıdır. Bilgisayar değişirse ya da Windows yeniden kurulursa raporları çözebilmek için Yedekle düğmesiyle parolalı yedek alın ve güvenli bir yerde saklayın."));
        panel.Children.Add(Text("Sürüm bildirimleri",18));
        panel.Children.Add(Text("Yayın deposu hazır gelir. Yeni sürümleri öğrenmek için Şimdi denetle düğmesine basın ya da açılış denetimini işaretleyip ayarları kaydedin. Denetim yalnızca sürüm bilgisini sorgular."));
        var box=new TextBox{Text=repo,Padding=new Thickness(5),ToolTip="Örnek: sahip/depo"};panel.Children.Add(box);
        var check=new CheckBox{Content="Uygulama açıldığında güncellemeleri denetle",IsChecked=autoCheck,Margin=new Thickness(0,8,0,4)};panel.Children.Add(check);
        var status=Text("");var buttons=new WrapPanel();panel.Children.Add(buttons);panel.Children.Add(status);
        var save=new Button{Content="Ayarları kaydet",Padding=new Thickness(10,5,10,5)};
        var test=new Button{Content="Şimdi denetle",Padding=save.Padding,Margin=new Thickness(6,0,0,0)};
        var open=new Button{Content="Sürüm sayfası",Padding=save.Padding,Margin=test.Margin,Visibility=Visibility.Collapsed};
        buttons.Children.Add(save);buttons.Children.Add(test);buttons.Children.Add(open);
        string checkedRepo="";
        box.TextChanged+=delegate{open.Visibility=Visibility.Collapsed;};
        save.Click+=delegate{
            try{
                string r=Repository(box.Text);bool on=check.IsChecked==true;
                if(on && r=="")throw new FormatException("Açılış denetimi için yayın deposunu girin.");
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                Atomic.Write(config,File.Exists(config),s=>new XElement("updates",new XAttribute("repo",r),new XAttribute("onStart",on)).Save(s));
                repo=r;autoCheck=on;status.Text="Güncelleme tercihleri kaydedildi.";
            }catch(Exception e){status.Text=e.Message;}
        };
        test.Click+=async delegate{
            test.IsEnabled=false;open.Visibility=Visibility.Collapsed;
            try{
                checkedRepo=Repository(box.Text);if(checkedRepo=="")throw new FormatException("Önce yayın deposunu girin.");
                status.Text="Yayımlanmış sürüm denetleniyor…";Version latest=await Latest(checkedRepo);
                if(Repository(box.Text)!=checkedRepo){status.Text="Depo değişti. Yeniden denetleyin.";return;}
                status.Text=latest>current?"Yeni sürüm hazır: "+latest.ToString(3):"Kullandığınız sürüm güncel.";
                if(latest>current)open.Visibility=Visibility.Visible;
            }catch(WebException){status.Text="Yayımlanmış sürüme erişilemedi. Depo adresini, Releases bölümünü ve bağlantınızı kontrol edin.";}
            catch(Exception e){status.Text=e.Message;}finally{test.IsEnabled=true;}
        };
        open.Click+=delegate{try{OpenRelease(checkedRepo);}catch(Exception e){status.Text=e.Message;}};
        win.ShowDialog();
    }
}
}

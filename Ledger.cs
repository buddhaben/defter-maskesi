using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Globalization;

namespace Defter {
internal sealed class Field {
    public string Title, Rule;
    public Field(string title, string rule) { Title=title; Rule=rule; }
}
internal static class Rules {
    public const string Party="Kişi / firma kodu", Id="Kimlik kodu", Ref="Belge kodu", Text="Metni maskele", Account="Ana hesabı koru", Amount="Tutarı koru", Date="Tarihi koru", Clear="Boş bırak", Keep="Aynen aktar";
    public const string Caption="Standart kalemleri koru";
    public static readonly string[] All={Party,Id,Ref,Text,Account,Amount,Date,Caption,Clear,Keep};
    static readonly Dictionary<string,Field> names=new Dictionary<string,Field>();
    static readonly HashSet<string> amountLabels=new HashSet<string>(
        new[]{"Toplam","Ara toplam","Genel toplam","Sayfa toplamı","Nakli yekûn","Devreden","Devir"},
        StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"),true));
    static Rules() {
        Add("Tablo kalemi",Caption,"kalem|tablo kalemi|bilanço kalemi|gelir tablosu kalemi|kalem adı|hesap grubu|kalem açıklaması");
        Add("Aktif",Caption,"aktif|varlıklar");
        Add("Pasif",Caption,"pasif|kaynaklar");
        Add("Cari dönem",Amount,"cari dönem|cari dönem tutarı|bu dönem");
        Add("Önceki dönem",Amount,"önceki dönem|önceki dönem tutarı|geçmiş dönem");
        Add("Hesap kodu",Account,"hesap kodu|hesap no|hesap numarası|hesap kod|muhasebe kodu|muhasebe hesap kodu|ana hesap kodu|alt hesap kodu|kebir kodu|hesapkodu|hesap");
        Add("Karşı hesap kodu",Account,"karşı hesap|karşı hesap kodu|karşı hesap no");
        Add("Hesap adı",Caption,"hesap adı|hesap ismi|hesap açıklaması|hesap tanımı|hesapadi|hesap unvanı");
        Add("Cari unvan",Party,"cari|cari adı|cari hesap adı|cari hesap unvanı|cari unvan|cari ünvanı|unvan|ünvan|firma adı|firma|firma unvanı|ticaret unvanı|müşteri|tedarikçi|müşteri adı|tedarikçi adı");
        Add("Ad soyad",Party,"adı soyadı|ad soyad|adı ve soyadı|ad|soyad|personel adı");
        Add("Kimlik numarası",Id,"vkn|tckn|tc kimlik numarası|tc kimlik no|t c kimlik no|vkn tckn|tckn vkn|vergi kimlik numarası|vergi numarası|vergi no");
        Add("IBAN",Id,"iban|iban no|banka hesap no");
        Add("İletişim",Id,"telefon|telefon numarası|gsm|e posta|eposta|email|adres");
        Add("Cari kod",Id,"cari kod|cari kodu|cari hesap kodu|müşteri kodu|tedarikçi kodu");
        Add("Borç",Amount,"borç|borç tutarı|borç toplamı|toplam borç|dönem borç|borç hareketi|borç tutar");
        Add("Alacak",Amount,"alacak|alacak tutarı|alacak toplamı|toplam alacak|dönem alacak|alacak hareketi|alacak tutar");
        Add("Borç bakiyesi",Amount,"borç bakiye|borç bakiyesi|bakiye borç|kalan borç|borç kalan");
        Add("Alacak bakiyesi",Amount,"alacak bakiye|alacak bakiyesi|bakiye alacak|kalan alacak|alacak kalan");
        Add("Bakiye",Amount,"bakiye|devir|açılış bakiyesi|kapanış bakiyesi|kalan");
        Add("Tutar",Amount,"tutar|işlem tutarı|matrah|döviz tutarı|net tutar|toplam tutar");
        Add("Tarih",Date,"tarih|işlem tarihi|yevmiye tarihi|fiş tarihi|kayıt tarihi|belge tarihi|fatura tarihi|tarihi|madde tarihi");
        Add("Yevmiye no",Ref,"yevmiye no|yevmiye numarası|madde no|yevmiye madde no|yevmiye madde numarası");
        Add("Fiş no",Ref,"fiş no|fiş numarası|fiş sıra no");
        Add("Belge no",Ref,"belge no|belge numarası|fatura no|evrak no|referans no|dekont no");
        Add("Açıklama",Text,"açıklama|satır açıklaması|işlem açıklaması|fiş açıklaması|belge açıklaması|madde açıklaması|izahat|not");
    }
    static void Add(string title,string rule,string keys) {
        foreach(string k in keys.Split('|')) {
            names[Key(k)]=new Field(title,rule);
            if(rule==Amount) amountLabels.Add(k);
        }
    }
    public static bool IsAmountLabel(string text) {
        string label=Regex.Replace(text.TrimEnd(':').Trim(),@"\s+"," ");
        label=Regex.Replace(label,@"\s*\(?(?:TL|TRY|USD|EUR|GBP|₺|\$|€|£)\)?$","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).TrimEnd();
        return amountLabels.Contains(label);
    }
    internal static string Key(string s) {
        s=s.ToUpperInvariant().Replace('İ','I').Replace('ı','I').Normalize(NormalizationForm.FormD);
        return Regex.Replace(s,@"[^A-Z0-9]","");
    }
    public static Field Lookup(string s) {
        if(s==null || s.Length>100) return null;
        string k=Key(s);
        DateTime end;
        if(DateTime.TryParseExact(s.Trim(),new[]{"d.M.yyyy","yyyy-MM-dd","d/M/yyyy"},CultureInfo.InvariantCulture,DateTimeStyles.None,out end)) return new Field(end.ToString("dd.MM.yyyy"),Amount);
        if(Regex.IsMatch(k,@"^(19|20)[0-9]{2}$")) return new Field(k,Amount);
        Field f;
        if(names.TryGetValue(k,out f)) return f;
        foreach(string unit in new[]{"TRY","TL","USD","EUR"}) if(k.EndsWith(unit,StringComparison.Ordinal) && names.TryGetValue(k.Substring(0,k.Length-unit.Length),out f) && f.Rule==Amount) return new Field(f.Title+" ("+unit+")",Amount);
        return null;
    }
}
internal sealed class Value {
    public string Raw,Type;
    public bool Missing;
    public bool Masked;
    public Value(string raw,string type) { Raw=raw; Type=type; }
}
internal sealed class Row {
    public int Index;
    public SortedDictionary<int,Value> Cells=new SortedDictionary<int,Value>();
}
internal sealed class Column {
    public int Index;
    public string Source,Title,Rule,Example;
    public Value ExampleCell;
}
internal sealed class Sheet {
    public static readonly string[] Kinds={"Defter","Mizan","Yevmiye","Kebir","Muavin","Bilanço","Gelir Tablosu"};
    public bool Include=true;
    public string Kind="Defter";
    public string Name,Path;
    public int Header, LastRow;
    public SortedSet<int> Used=new SortedSet<int>();
    public HashSet<int> HiddenColumns=new HashSet<int>();
    public List<Row> Sample=new List<Row>();
    public List<Column> Columns=new List<Column>();
    public void Configure(int header,List<Row> sample) {
        Header=header; Columns.Clear();
        Row titles=sample.FirstOrDefault(r=>r.Index==header);
        foreach(int i in Used) {
            Value v;
            string name=titles!=null && titles.Cells.TryGetValue(i,out v) ? v.Raw : "";
            Field f=Rules.Lookup(name);
            Column c=new Column {Index=i, Source=name,Title=f==null?"Alan "+Book.Letter(i):f.Title,Rule=f==null?Rules.Text:f.Rule};
            foreach(Row r in sample) if(r.Index>header && r.Cells.TryGetValue(i,out v)) { c.ExampleCell=v; c.Example=v.Raw; break; }
            Columns.Add(c);
        }
    }
}
internal sealed partial class Masks {
    static readonly HashSet<string> captions=new HashSet<string>("AKTİF|PASİF|VARLIKLAR|KAYNAKLAR|DÖNEN VARLIKLAR|DURAN VARLIKLAR|HAZIR DEĞERLER|KASA|BANKALAR|ALICILAR|SATICILAR|STOKLAR|TİCARİ ALACAKLAR|TİCARİ BORÇLAR|DİĞER ALACAKLAR|MADDİ DURAN VARLIKLAR|MADDİ OLMAYAN DURAN VARLIKLAR|KISA VADELİ YABANCI KAYNAKLAR|UZUN VADELİ YABANCI KAYNAKLAR|ÖZKAYNAKLAR|ÖDENMİŞ SERMAYE|SERMAYE|BRÜT SATIŞLAR|YURTİÇİ SATIŞLAR|YURTDIŞI SATIŞLAR|SATIŞ İNDİRİMLERİ|NET SATIŞLAR|SATIŞLARIN MALİYETİ|BRÜT SATIŞ KARI VEYA ZARARI|BRÜT KAR|FAALİYET GİDERLERİ|FAALİYET KARI VEYA ZARARI|FİNANSMAN GİDERLERİ|DÖNEM KARI VEYA ZARARI|DÖNEM NET KARI VEYA ZARARI|DÖNEM NET KARI|DÖNEM NET ZARARI|AKTİF TOPLAMI|PASİF TOPLAMI|GENEL TOPLAM|TOPLAM".Split('|').Select(Rules.Key));
    static readonly Regex Number=new Regex(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?$",RegexOptions.CultureInvariant);
    const string Currency=@"(?:TL|TRY|USD|EUR|GBP|CHF|JPY|CAD|AUD|AED|SAR|RUB|CNY|₺|\$|€|£|¥)";
    static readonly Regex AmountText=new Regex(
        @"^(?:(?:[+\-−(]|"+Currency+@")\s*){0,3}[0-9]+(?:[.,'\u2019\p{Zs}][0-9]+)*(?:[eE][+\-]?[0-9]+)?(?:\s*(?:[+\-−)]|"+Currency+@")){0,3}$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public Value Apply(Value v,string rule) {
        if(rule==Rules.Clear) return null;
        if(v.Missing) {
            throw new InvalidDataException("Formülün kayıtlı sonucu bulunamadı. Kaynak dosyayı Excel’de hesaplatıp kaydettikten sonra tekrar deneyin.");
        }
        string s=v.Raw.Trim();
        if(s.Length==0) return null;
        if(rule==Rules.Caption) {
            string caption=Regex.Replace(s,@"^(?:[IVX]{1,5}|[A-Z]|[0-9]{1,3})[.)\-]\s*","");
            if(captions.Contains(Rules.Key(caption)) && !Regex.IsMatch(caption,@"[^\p{L}\s()/+\-]")) return new Value(s,"s");
        }
        if(rule==Rules.Keep) return new Value(v.Raw,v.Type=="n" && Number.IsMatch(s)?"n":"s");
        if(rule==Rules.Amount) {
            if(v.Type=="n" && Number.IsMatch(s)) return new Value(s,"n");
            if(v.Type=="s" && (AmountText.IsMatch(s) || Rules.IsAmountLabel(s) || Regex.IsMatch(s,@"^[-–—−=_]+$"))) return new Value(v.Raw,"s");
        }
        if(rule==Rules.Date) {
            double d;
            if(v.Type=="n" && Double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out d) && d>=0 && d<2958466) return new Value(s,"date");
            DateTime dt;
            if(DateTime.TryParseExact(s,new[]{"d.M.yyyy","dd.MM.yyyy","d/M/yyyy","yyyy-MM-dd","yyyy-MM-ddTHH:mm:ss","yyyy-MM-ddTHH:mm:ssZ","d.M.yyyy HH:mm:ss"},CultureInfo.InvariantCulture,DateTimeStyles.None,out dt)) return new Value(s,"s");
        }
        if(rule==Rules.Account) {
            if(Regex.IsMatch(s,@"^[0-9]{3}$")) return new Value(s,"s");
            Match m=Regex.Match(s,@"^([0-9]{3})(?:[. /_-]|[0-9])");
            return new Value(Token((m.Success?m.Groups[1].Value+".":"")+"ALT",v.Raw),"s");
        }
        string prefix=rule==Rules.Party || rule==Rules.Caption?"TARAF":rule==Rules.Id?"KIMLIK":rule==Rules.Ref?"BELGE":"METIN";
        return new Value(Token(prefix,v.Raw),"s"){Masked=true};
    }
}
internal sealed partial class Book : IDisposable {
    internal const string Main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    internal const string Rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal static readonly XNamespace M=Main;
    FileStream source;
    ZipArchive zip;
    List<string> strings=new List<string>();
    public readonly List<Sheet> Sheets=new List<Sheet>();
    public bool Date1904;
    string stylePart,themePart;
    public int Skipped;
    public readonly string FilePath;
    static string Attr(XElement el,string key) { return (string)el.Attribute(key); }
    static XmlReader Reader(Stream s) { return XmlReader.Create(s,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,CloseInput=true,MaxCharactersInDocument=512L*1024*1024 }); }
    XmlReader Read(string path) {
        ZipArchiveEntry entry=zip.GetEntry(path);
        if(entry==null) throw new InvalidDataException("Excel dosyasının bir bölümü eksik.");
        return Reader(entry.Open());
    }
    XElement Root(string path) { using(XmlReader r=Read(path)) return XElement.Load(r); }
    static string Resolve(string parent,string target) {
        Uri baseUri=new Uri("http://package.local/"+parent);
        Uri u=new Uri(baseUri,target);
        if(u.Host!=baseUri.Host || u.Scheme!=baseUri.Scheme) throw new InvalidDataException("Geçersiz çalışma kitabı bağlantısı.");
        return Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'));
    }
    static string Rich(XElement el) {
        return String.Concat(el.Elements().SelectMany(x=>x.Name==M+"t"?new[]{x.Value}:x.Name==M+"r"?x.Elements(M+"t").Select(t=>t.Value):Enumerable.Empty<string>()));
    }
    static IEnumerable<XElement> Items(XmlReader reader,string name) {
        while(reader.Read()) if(reader.NodeType==XmlNodeType.Element && reader.LocalName==name && reader.NamespaceURI==Main) {
            using(XmlReader item=reader.ReadSubtree()) yield return XElement.Load(item);
        }
    }
    public Book(string path) {
        FilePath=Path.GetFullPath(path);
        try {
            source=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(String.Equals(Path.GetExtension(FilePath),".csv",StringComparison.OrdinalIgnoreCase)) { OpenCsv();return; }
            zip=new ZipArchive(source,ZipArchiveMode.Read);
            XElement rootRel=Root("_rels/.rels").Elements().FirstOrDefault(e=>((string)e.Attribute("Type")??"").EndsWith("/officeDocument"));
            if(rootRel==null) throw new InvalidDataException("Çalışma kitabı bulunamadı.");
            string mainPath=Resolve("",Attr(rootRel,"Target"));
            XElement wb=Root(mainPath);
            if(wb.Name!=M+"workbook") throw new InvalidDataException("Bu Excel biçimi desteklenmiyor. Excel Çalışma Kitabı (.xlsx) olarak kaydedin.");
            var pr=wb.Element(M+"workbookPr");
            Date1904=pr!=null && new[]{"1","true"}.Contains(Attr(pr,"date1904"));
            int sep=mainPath.LastIndexOf('/')+1;
            var rels=Root(mainPath.Substring(0,sep)+"_rels/"+mainPath.Substring(sep)+".rels").Elements().ToDictionary(e=>Attr(e,"Id"));
            var ss=rels.Values.FirstOrDefault(e=>Attr(e,"Type").EndsWith("/sharedStrings"));
            var styleRel=rels.Values.FirstOrDefault(e=>Attr(e,"Type").EndsWith("/styles"));
            var themeRel=rels.Values.FirstOrDefault(e=>Attr(e,"Type").EndsWith("/theme"));
            if(styleRel!=null)stylePart=Resolve(mainPath,Attr(styleRel,"Target"));
            if(themeRel!=null)themePart=Resolve(mainPath,Attr(themeRel,"Target"));
            if(ss!=null) using(XmlReader r=Read(Resolve(mainPath,Attr(ss,"Target")))) foreach(var si in Items(r,"si")) strings.Add(Rich(si));
            foreach(XElement e in wb.Element(M+"sheets").Elements(M+"sheet")) {
                XElement rel=rels[(string)e.Attribute(XName.Get("id",Rel))];
                if((Attr(e,"state")??"visible")!="visible" || !Attr(rel,"Type").EndsWith("/worksheet")) { Skipped++; continue; }
                Sheet sh=new Sheet {Name=Attr(e,"name"),Path=Resolve(mainPath,Attr(rel,"Target"))};
                using(XmlReader layout=Read(sh.Path)) {
                    while(layout.Read()) {
                        if(layout.NodeType!=XmlNodeType.Element || layout.NamespaceURI!=Main) continue;
                        if(layout.LocalName=="sheetData") break;
                        if(layout.LocalName!="col" || !new[]{"1","true"}.Contains(layout.GetAttribute("hidden"))) continue;
                        int start=Int32.Parse(layout.GetAttribute("min"),CultureInfo.InvariantCulture);
                        int end=Int32.Parse(layout.GetAttribute("max"),CultureInfo.InvariantCulture);
                        if(start<1 || end>16384 || end<start) throw new InvalidDataException("Geçersiz gizli sütun aralığı.");
                        for(int col=start;col<=end;col++)sh.HiddenColumns.Add(col);
                    }
                }
                if(!Inspect(sh)) Skipped++;
            }
            if(Sheets.Count==0) throw new InvalidDataException("Veri içeren görünür çalışma sayfası bulunamadı.");
        } catch { Dispose(); throw; }
    }
    // Sayfayı bir kez tarar: dolu sütunları, son satırı ve başlık satırını bulur. Boş sayfada false döner.
    bool Inspect(Sheet sh) {
        foreach(Row row in Rows(sh)) {
            if(row.Cells.Count==0) continue;
            sh.Used.UnionWith(row.Cells.Keys);
            sh.LastRow=row.Index;
            if(sh.Sample.Count<120) sh.Sample.Add(row);
        }
        if(sh.Used.Count==0) return false;
        int best=0,header=0;
        foreach(Row row in sh.Sample) {
            int score=row.Cells.Values.Count(v=>v.Type=="s" && !Regex.IsMatch(v.Raw,@"^\s*[0-9]") && Rules.Lookup(v.Raw)!=null);
            if(score>best) { best=score;header=row.Index; }
        }
        foreach(string kind in Sheet.Kinds.Skip(1)) if(Rules.Key(sh.Name).Contains(Rules.Key(kind))) {sh.Kind=kind;break;}
        sh.Configure(header,sh.Sample); Sheets.Add(sh);
        return true;
    }
    public void ChangeHeader(Sheet sh,int header) {
        if(sh.Sample.Count>0 && header<sh.Sample[sh.Sample.Count-1].Index) sh.Configure(header,sh.Sample);
        else sh.Configure(header,Rows(sh).Where(r=>r.Index>=header && r.Cells.Count>0).Take(30).ToList());
    }
    public IEnumerable<Row> Rows(Sheet sh) {
        if(csv) { foreach(Row line in CsvRows()) yield return line; yield break; }
        using(XmlReader reader=Read(sh.Path)) {
            int last=0;
            foreach(XElement el in Items(reader,"row")) {
                int index=(int?)el.Attribute("r")??last+1;
                if(index<=last || index>1048576) throw new InvalidDataException("Geçersiz Excel satır numarası.");
                Row row=new Row {Index=index};last=index;
                if(new[]{"1","true"}.Contains(Attr(el,"hidden")))continue;
                int col=0;
                foreach(XElement c in el.Elements(M+"c")) {
                    string addr=Attr(c,"r");
                    if(addr==null) col++; else {
                        col=0;
                        foreach(char a in addr) { if(a<'A'||a>'Z') break; col=checked(col*26+a-'A'+1); }
                    }
                    if(col<1 || col>16384) throw new InvalidDataException("Geçersiz Excel sütunu.");
                    if(sh.HiddenColumns.Contains(col))continue;
                    string type=Attr(c,"t")??"n";
                    XElement val=c.Element(M+"v");
                    string raw=val==null?"":val.Value;
                    bool missing=c.Element(M+"f")!=null && (val==null || (raw.Length==0 && type!="str"));
                    if(type=="s" && raw!="") raw=strings[Int32.Parse(raw,CultureInfo.InvariantCulture)];
                    if(type=="inlineStr") { XElement si=c.Element(M+"is"); raw=si==null?"":Rich(si); }
                    if(raw.Length>0 || missing) row.Cells[col]=new Value(raw,type=="n"?"n":"s"){Missing=missing};
                }
                yield return row;
            }
        }
    }
    public static string Letter(int i) { string s=""; while(i>0) { i--; s=(char)('A'+i%26)+s;i/=26; } return s; }
    public void Dispose() { if(zip!=null) zip.Dispose(); if(source!=null) source.Dispose(); }
}
}

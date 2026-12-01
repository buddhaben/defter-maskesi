// Defter Maskesi sızıntı ve geri dönüş testleri. Çalıştırmak için: .\test.ps1
// Uygulama kaynaklarıyla aynı derlemeye girer; bu yüzden internal sınıflara doğrudan erişir.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Defter;

internal static class Tests {
    static int passed,failed;
    static string dir;
    static void Section(string s){Console.WriteLine();Console.WriteLine("== "+s);}
    static void Check(bool ok,string what){
        if(ok)passed++;else{failed++;Console.WriteLine("  BAŞARISIZ: "+what);}
    }
    static void Absent(string haystack,string label,params string[] secrets){
        foreach(string s in secrets)Check(haystack.IndexOf(s,StringComparison.Ordinal)<0,label+": çıktıda '"+s+"' kalmamalı");
    }
    static bool Throws<T>(Action a) where T:Exception{try{a();return false;}catch(T){return true;}}
    static string Temp(string name){string p=Path.Combine(dir,name);if(File.Exists(p))File.Delete(p);return p;}

    static void Entry(ZipArchive z,string name,string xml){
        using(var w=new StreamWriter(z.CreateEntry(name).Open(),new UTF8Encoding(false)))w.Write(xml);
    }
    static string Cell(string addr,object v){
        if(v==null)return "";
        if(v is string)return "<c r='"+addr+"' t='inlineStr'><is><t>"+System.Security.SecurityElement.Escape((string)v)+"</t></is></c>";
        return "<c r='"+addr+"'><v>"+Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture)+"</v></c>";
    }
    // Firma adı başlık satırlarında, üst bilgide, sayfa adında, tanımlı adda, gizli satırda ve belge özelliklerinde geçen örnek mizan.
    static void MakeXlsx(string path){
        const string M="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var rows=new List<object[]>{
            new object[]{"ABC TEKSTİL SANAYİ A.Ş."},
            new object[]{"01.01.2025 - 31.12.2025 MİZAN"},
            null,
            new object[]{"Hesap Kodu","Hesap Adı","Borç","Alacak","Vergi No",null},
            new object[]{"100","KASA",1500.5,0,null,null},
            new object[]{"120.01.001","AHMET YILMAZ",25000,0,1234567890L,"özel not: Mehmet Kaya"},
            new object[]{"320.01.002","XYZ GIDA LTD. ŞTİ.",0,"1.250,00 TL",null,null},
            new object[]{"TOPLAM",null,26500.5,null,null,null},
        };
        var sb=new StringBuilder("<worksheet xmlns='"+M+"'><sheetData>");
        for(int r=0;r<rows.Count;r++){
            if(rows[r]==null)continue;
            sb.Append("<row r='"+(r+1)+"'>");
            for(int c=0;c<rows[r].Length;c++)sb.Append(Cell(((char)('A'+c)).ToString()+(r+1),rows[r][c]));
            sb.Append("</row>");
        }
        sb.Append("<row r='9' hidden='1'>"+Cell("A9","GIZLI SATIR Veli Can")+"</row>");
        sb.Append("</sheetData><headerFooter><oddHeader>&amp;CABC TEKSTİL ÜSTBİLGİ</oddHeader></headerFooter></worksheet>");
        using(var fs=File.Create(path))using(var z=new ZipArchive(fs,ZipArchiveMode.Create)){
            Entry(z,"[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='xml' ContentType='application/xml'/></Types>");
            Entry(z,"_rels/.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='"+R+"/officeDocument' Target='xl/workbook.xml'/></Relationships>");
            Entry(z,"xl/workbook.xml","<workbook xmlns='"+M+"' xmlns:r='"+R+"'><sheets><sheet name='ABC Tekstil Mizan' sheetId='1' r:id='rId1'/></sheets><definedNames><definedName name='Firma'>\"ABC TEKSTİL\"</definedName></definedNames></workbook>");
            Entry(z,"xl/_rels/workbook.xml.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='"+R+"/worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
            Entry(z,"xl/worksheets/sheet1.xml",sb.ToString());
            Entry(z,"docProps/core.xml","<cp xmlns='x'><creator>Gizli Yazar</creator></cp>");
        }
    }
    static string DumpZip(string path){
        var sb=new StringBuilder();
        using(var z=ZipFile.OpenRead(path))foreach(var e in z.Entries)using(var r=new StreamReader(e.Open(),Encoding.UTF8))sb.AppendLine(r.ReadToEnd());
        return sb.ToString();
    }
    static string Mask(Masks vault,string text,params string[] phrases){int n;return vault.MaskDocument(text,phrases,out n);}

    static void Documents(Masks vault){
        Section("Türkçe büyük/küçük harf");
        string t="ALİ DEMİR geldi. Ali Demir gitti. ali demir yazdı. IŞIK TİCARET / Işık Ticaret / ışık ticaret.";
        string m=Mask(vault,t,"Ali Demir","Işık Ticaret");
        Absent(Masks.Fold(m),"Türkçe harf","ALI DEMIR","IŞIK TICARET");
        Check(m.Split(new[]{"TARAF-"},StringSplitOptions.None).Length-1==6,"altı yazımın hepsi maskelenmeli: "+m);
        Check(m.Split(' ').Where(w=>w.StartsWith("TARAF-")).Select(w=>w.TrimEnd('.',',')).Distinct().Count()==2,"aynı adın farklı yazımları tek kod almalı: "+m);

        Section("Kelime sınırı ve ekler");
        m=Mask(vault,"Ali geldi. Maliyet ve kalite raporu. Halil ile Salih.","Ali");
        Check(m.Contains("Maliyet") && m.Contains("kalite") && m.Contains("Halil") && m.Contains("Salih"),"kelime ortasındaki eşleşme maskelenmemeli: "+m);
        Check(!m.StartsWith("Ali"),"kelimenin kendisi maskelenmeli: "+m);
        m=Mask(vault,"Ali'nin borcu, ABC Tekstilin alacağı.","Ali","ABC Tekstil");
        Absent(m,"ek alan ad","Ali","ABC Tekstil");
        m=Mask(vault,"Sayın Ahmet\r\nYılmaz ve AHMET   YILMAZ","Ahmet Yılmaz");
        Absent(Masks.Fold(m),"satıra bölünen ad","AHMET","YILMAZ");
        int found,unknown;
        Check(vault.Reveal(m,out found,out unknown)=="Sayın Ahmet Yılmaz ve Ahmet Yılmaz","yazım farkları ilk görülen yazımla, tek satırda çözülmeli: "+vault.Reveal(m,out found,out unknown));

        Section("Otomatik tanıma");
        foreach(string s in new[]{
            "TR33 0006 1005 1978 6457 8413 26","TR330006100519786457841326","ahmet.yilmaz@ornek.com.tr",
            "0532 123 45 67","+90 532 123 45 67","5321234567",
            "0212 555 12 34","(0212) 555 12 34","+90 212 555 12 34","(212) 555 12 34","0 (312) 555 12 34","0850 555 12 34",
            "1234567890","12345678901","0123456789012345","4111111111111111"})
            Check(Mask(vault,"Bilgi: "+s+" olarak kayıtlı.").IndexOf(s,StringComparison.Ordinal)<0,"otomatik maskelenmeli: "+s);
        foreach(string s in new[]{"1.250.000,00 TL","25.000,00","31.12.2025","2021 2022 2023 2024","120.01.001","%18","123456789"})
            Check(Mask(vault,"Değer "+s+" olarak yazıldı.")=="Değer "+s+" olarak yazıldı.","tutar ve tarih değişmemeli: "+s);

        Section("Özet");
        var plan=vault.Plan("Ahmet Yılmaz, 1234567890, ahmet@ornek.com",new[]{"Ahmet Yılmaz"});
        Check(Masks.Summary(plan)=="1 ad/unvan, 2 kimlik/iletişim","özet: "+Masks.Summary(plan));
    }
    static void Codes(Masks vault){
        Section("Aynı değer, tek kod");
        string a=vault.Apply(new Value("ABC Ltd","s"),Rules.Party).Raw;
        foreach(string s in new[]{"ABC LTD","ABC Ltd ","abc ltd","  ABC   Ltd"})Check(vault.Apply(new Value(s,"s"),Rules.Party).Raw==a,"'"+s+"' aynı kodu almalı");
        Check(vault.Apply(new Value("ABC Ltd","s"),Rules.Id).Raw!=a,"farklı kural farklı kod almalı");
        Check(vault.Apply(new Value("ABD Ltd","s"),Rules.Party).Raw!=a,"farklı değer farklı kod almalı");

        Section("Çözümleme toleransı");
        string code=vault.Apply(new Value("ABC TEKSTİL A.Ş.","s"),Rules.Party).Raw;
        int ok,miss;
        foreach(string s in new[]{code,"**"+code+"**","`"+code+"`",code+"'nin",code+"nin",code.ToLowerInvariant(),code.ToLower(new System.Globalization.CultureInfo("tr-TR")),code.Replace('-','‑'),code.Replace('-','–')}){
            string r=vault.Reveal(s+" borçlu.",out ok,out miss);
            Check(ok==1 && r.Contains("ABC TEKSTİL A.Ş."),"çözülmeli: "+s+" -> "+r);
        }
        string acc=vault.Apply(new Value("120.01.001","s"),Rules.Account).Raw;
        Check(acc.StartsWith("120.ALT-"),"ana hesap korunmalı: "+acc);
        Check(vault.Reveal(acc,out ok,out miss)=="120.01.001","hesap kodu çözülmeli");
        vault.Reveal("TARAF-000000000000-00001",out ok,out miss);
        Check(ok==0 && miss==1,"başka kasanın kodu çözülmemeli");
    }
    static void Excel(Masks vault){
        Section("Excel çıktısı");
        string src=Temp("kaynak.xlsx");MakeXlsx(src);
        string[] secrets={"ABC TEKST","AHMET","YILMAZ","XYZ","Mehmet","1234567890","Veli Can","Gizli Yazar","ÜSTBİLGİ","ABC Tekstil"};
        foreach(bool layout in new[]{true,false}){
            string dst=Temp(layout?"maskeli_duzen.xlsx":"maskeli_duz.xlsx");
            using(var b=new Book(src))Check(b.Export(dst,vault,layout)==4,"dört veri satırı aktarılmalı");
            string dump=DumpZip(dst);
            Absent(dump,layout?"düzenli":"düz",secrets);
            Check(dump.Contains("<v>25000</v>") && dump.Contains("KASA") && dump.Contains(">100<") && dump.Contains("120.ALT-"),"tutar, standart kalem ve ana hesap korunmalı");
        }
    }
    static List<string[]> CsvCells(Book b){
        return b.Rows(b.Sheets[0]).Select(r=>Enumerable.Range(1,b.Sheets[0].Used.Max).Select(i=>r.Cells.ContainsKey(i)?r.Cells[i].Raw:"").ToArray()).ToList();
    }
    static void Csv(Masks vault){
        Section("CSV: noktalı virgül, Windows-1254, başlık üstünde firma satırı");
        string src=Temp("mizan.csv");
        File.WriteAllText(src,
            "ABC TEKSTİL SANAYİ A.Ş.;;;;\r\n2025 MİZAN;;;;\r\n\r\n"+
            "Hesap Kodu;Hesap Adı;Borç;Alacak;Vergi No\r\n"+
            "100;KASA;1.500,50;0,00;\r\n"+
            "120.01.001;AHMET YILMAZ;25.000,00;0,00;1234567890\r\n"+
            "320.01.002;\"XYZ GIDA; LTD. ŞTİ.\";0,00;1.250,00;\r\n"+
            "TOPLAM;;26.500,50;1.250,00;\r\n",Encoding.GetEncoding(1254));
        string[] secrets={"ABC TEKST","AHMET","YILMAZ","XYZ","1234567890","MİZAN"};
        using(var b=new Book(src)){
            Sheet sh=b.Sheets[0];
            Check(b.IsCsv && b.Delimiter==';' && b.Sheets.Count==1,"noktalı virgül tanınmalı");
            Check(sh.Header==4 && sh.Columns.Count==5,"başlık 4. satırda, beş sütun olmalı: "+sh.Header+"/"+sh.Columns.Count);
            Check(sh.Columns[1].Title=="Hesap adı" && sh.Columns[2].Rule==Rules.Amount && sh.Columns[4].Rule==Rules.Id,"Türkçe başlıklar 1254 kodlamasıyla okunup tanınmalı");
            Check(sh.Kind=="Mizan","dosya adından tablo türü bulunmalı");
            Check(CsvCells(b)[6][1]=="XYZ GIDA; LTD. ŞTİ.","tırnak içindeki ayraç alanı bölmemeli");
            Check(RuleItem.Format(vault,new Value("TOPLAM","s"),Rules.Account)=="TOPLAM" && RuleItem.Format(vault,new Value("120.01.001","s"),Rules.Account).StartsWith("120.ALT-"),"önizleme kayıtla aynı sonucu göstermeli");
            foreach(string ext in new[]{".csv",".xlsx"}){
                string dst=Temp("maskeli_mizan"+ext);
                Check(b.Export(dst,vault,true)==4,ext+": dört veri satırı aktarılmalı");
                string dump=ext==".csv"?File.ReadAllText(dst,Encoding.UTF8):DumpZip(dst);
                Absent(dump,"CSV kaynağı "+ext,secrets);
                Check(dump.Contains("1.500,50") && dump.Contains("KASA") && dump.Contains("120.ALT-") && dump.Contains("TOPLAM"),ext+": tutar, standart kalem ve ana hesap korunmalı");
                if(ext!=".csv")continue;
                Check(File.ReadAllBytes(dst).Take(3).SequenceEqual(new byte[]{0xEF,0xBB,0xBF}),"CSV çıktısı BOM'lu UTF-8 olmalı");
                string[] lines=dump.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries);
                Check(lines.Length==5 && lines[0]=="Hesap kodu;Hesap adı;Borç;Alacak;Kimlik numarası","CSV çıktısının başlığı: "+lines[0]);
                Check(lines.All(l=>l.Split(';').Length==5),"her satırda beş alan olmalı");
                int ok,miss;
                Check(Masks.Fold(vault.Reveal(lines[2],out ok,out miss))=="120.01.001;AHMET YILMAZ;25.000,00;0,00;1234567890" && miss==0,"maskeli satır çözülmeli: "+vault.Reveal(lines[2],out ok,out miss));
                using(var again=new Book(dst))Check(again.Sheets[0].Header==1 && again.Sheets[0].Columns.Count==5,"maskeli CSV yeniden açılabilmeli");
            }
        }

        Section("CSV: virgül, UTF-8, tırnak ve satır sonu");
        src=Temp("yevmiye.csv");
        File.WriteAllText(src,
            "Hesap Kodu,Hesap Adı,Açıklama,Borç\r\n"+
            "120.01.001,\"Deniz \"\"Yıldız\"\" İnşaat\",\"birinci satır\nikinci satır\",\"1.250,00\"\r\n"+
            "100,KASA,,\"300,00\"\r\n",new UTF8Encoding(true));
        using(var b=new Book(src)){
            var cells=CsvCells(b);
            Check(b.Delimiter==',' && cells.Count==3,"virgül tanınmalı, tırnak içindeki satır sonu kaydı bölmemeli: "+cells.Count);
            Check(cells[1][1]=="Deniz \"Yıldız\" İnşaat" && cells[1][2]=="birinci satır\nikinci satır" && cells[1][3]=="1.250,00","çift tırnak ve tırnaklı tutar doğru okunmalı");
            Check(cells[0][0]=="Hesap Kodu","BOM başlığa karışmamalı");
            string dst=Temp("maskeli_yevmiye.csv");b.Export(dst,vault,true);
            string dump=File.ReadAllText(dst,Encoding.UTF8);
            Absent(dump,"virgüllü CSV","Deniz","Yıldız","birinci satır");
            Check(dump.Contains("\"1.250,00\"")==false && dump.Contains(";1.250,00"),"tutar noktalı virgüllü çıktıda tırnaksız yazılmalı");
        }

        Section("CSV: sekme, sep= satırı ve hatalı dosyalar");
        src=Temp("sekme.csv");
        File.WriteAllText(src,"Hesap Kodu\tHesap Adı\tBorç\r\n100\tKASA\t10,00\r\n",new UTF8Encoding(false));
        using(var b=new Book(src))Check(b.Delimiter=='\t' && b.Sheets[0].Columns.Count==3,"sekme tanınmalı");
        src=Temp("ipucu.csv");
        File.WriteAllText(src,"sep=|\r\nHesap Kodu|Hesap Adı|Borç\r\n100|KASA|10,00\r\n",new UTF8Encoding(false));
        using(var b=new Book(src))Check(b.Delimiter=='|' && b.Sheets[0].Header==1 && b.Sheets[0].Columns.Count==3,"sep= satırı ayraç olarak kullanılmalı ve veri sayılmamalı");
        src=Temp("tek.csv");
        File.WriteAllText(src,"Ahmet Yılmaz\r\nMehmet Kaya\r\n",new UTF8Encoding(false));
        using(var b=new Book(src)){
            string dst=Temp("maskeli_tek.csv");b.Export(dst,vault,true);
            Absent(File.ReadAllText(dst,Encoding.UTF8),"başlıksız CSV","Ahmet","Mehmet");
        }
        src=Temp("bos.csv");File.WriteAllText(src,"\r\n\r\n");
        Check(Throws<InvalidDataException>(()=>{using(var b=new Book(src)){}}),"boş CSV reddedilmeli");
        src=Temp("tirnak.csv");File.WriteAllText(src,"Hesap Adı;Borç\r\n\"kapanmayan"+new string('x',1100000));
        Check(Throws<InvalidDataException>(()=>{using(var b=new Book(src)){}}),"kapanmayan tırnak anlaşılır hatayla durmalı");
        Check(Reports.Read(Temp2("rapor.csv","TARAF;1\r\n")).StartsWith("TARAF;1"),"CSV rapor olarak metin gibi okunmalı");
    }
    static string Temp2(string name,string content){string p=Temp(name);File.WriteAllText(p,content,new UTF8Encoding(false));return p;}
    static void Files(){
        Section("Word ve PDF gidiş-dönüş");
        using(var vault=new Masks(Temp("belge.kasa"),true)){
        string body="Sayın Ahmet Yılmaz,\r\nABC TEKSTİL SANAYİ A.Ş. adına 1234567890 vergi numarası ile\r\nTR33 0006 1005 1978 6457 8413 26 hesabına 25.000,00 TL ödeme yapılmıştır.\r\nİletişim: ahmet@ornek.com, 0212 555 12 34";
        foreach(string ext in new[]{".docx",".pdf",".txt"}){
            string src=Temp("kaynak"+ext),dst=Temp("maskeli"+ext);
            DocumentOutput.Save(src,body,null);
            string read=Reports.Read(src);
            DocumentOutput.SaveMasked(dst,src,vault.Plan(read,new[]{"ahmet yılmaz","ABC Tekstil Sanayi A.Ş."}),vault);
            string back=Reports.Read(dst);
            Absent(back,ext,"Ahmet","Yılmaz","ABC TEKST","1234567890","TR33","ornek.com","0212");
            Check(back.Contains("25.000,00 TL"),ext+": tutar korunmalı");
            int ok,miss;string revealed=vault.Reveal(back,out ok,out miss);
            Check(miss==0 && revealed.Replace("\r","").Trim()==read.Replace("\r","").Trim(),ext+": çözümleme özgün metni geri vermeli");
        }
        }
    }
    static void Vault(){
        Section("Kasa kalıcılığı");
        string path=Temp("kalici.kasa"),code;
        using(var v=new Masks(path,true)){
            code=v.Apply(new Value("ABC Ltd","s"),Rules.Party).Raw;
            Check(v.AddPhrase("Ahmet  Yılmaz") && !v.AddPhrase("AHMET YILMAZ"),"aynı ifade iki kez eklenmemeli");
            v.Save(true);
        }
        using(var v=new Masks(path,false)){
            Check(v.Apply(new Value("abc ltd","s"),Rules.Party).Raw==code,"yeniden açılan kasa aynı kodu vermeli");
            Check(v.Phrases.Count==1 && v.Phrases[0]=="Ahmet Yılmaz","ifade listesi saklanmalı");
            Check(Mask(v,"AHMET YILMAZ geldi",v.Phrases.ToArray()).StartsWith("TARAF-"),"kayıtlı ifade yeni belgede maskelenmeli");
            Check(v.RemoveLastPhrase()=="Ahmet Yılmaz" && v.Phrases.Count==0,"son ifade çıkarılabilmeli");
        }
        Check(Throws<IOException>(()=>{using(var a=new Masks(path,false))using(var b=new Masks(path,false)){}}),"aynı kasa iki kez açılamamalı");

        Section("2.2 kasasıyla uyum");
        // 2.2 biçimi: ifade listesi yok, aynı tarafın iki yazımı iki ayrı kod almış.
        string old=Temp("eski.kasa");
        using(var mem=new MemoryStream()){
            using(var w=new BinaryWriter(mem,Encoding.UTF8,true)){
                w.Write("DEFTER1");w.Write("AAAAAAAAAAAA");w.Write(2);
                w.Write("TARAF\tABC Ltd");w.Write("TARAF-AAAAAAAAAAAA-00001");w.Write("ABC Ltd");
                w.Write("TARAF\tABC LTD");w.Write("TARAF-AAAAAAAAAAAA-00002");w.Write("ABC LTD");
            }
            File.WriteAllBytes(old,ProtectedData.Protect(mem.ToArray(),Encoding.UTF8.GetBytes("DefterMaskesi/Kasa/v1"),DataProtectionScope.CurrentUser));
        }
        for(int round=0;round<2;round++)using(var v=new Masks(old,false)){
            int ok,miss;
            Check(v.Reveal("TARAF-AAAAAAAAAAAA-00001 ve TARAF-AAAAAAAAAAAA-00002",out ok,out miss)=="ABC Ltd ve ABC LTD","eski kodların ikisi de çözülmeli (tur "+round+")");
            Check(v.Apply(new Value("abc ltd","s"),Rules.Party).Raw=="TARAF-AAAAAAAAAAAA-00001","eski kasada ilk kod kullanılmalı");
            Check(v.Apply(new Value("Yeni Firma","s"),Rules.Party).Raw=="TARAF-AAAAAAAAAAAA-00003","numara kaldığı yerden sürmeli");
            v.Save(true);
        }

        Section("Parolalı yedek");
        string backup=Temp("yedek.kasayedek"),restored=Temp("geri.kasa");
        using(var v=new Masks(path,false)){
            v.AddPhrase("Mehmet Kaya");
            Check(Throws<InvalidDataException>(()=>v.ExportBackup(backup,"kısa")),"kısa parola reddedilmeli");
            v.ExportBackup(backup,"doğru-parola-123");
        }
        byte[] bytes=File.ReadAllBytes(backup);
        Check(Encoding.UTF8.GetString(bytes).IndexOf("ABC Ltd",StringComparison.Ordinal)<0 && Encoding.Unicode.GetString(bytes).IndexOf("ABC Ltd",StringComparison.Ordinal)<0,"yedek dosyası açık metin içermemeli");
        Check(Throws<InvalidDataException>(()=>Masks.Restore(backup,"yanlış-parola-123",restored)) && !File.Exists(restored),"yanlış parola reddedilmeli");
        bytes[bytes.Length/2]^=1;string broken=Temp("bozuk.kasayedek");File.WriteAllBytes(broken,bytes);
        Check(Throws<InvalidDataException>(()=>Masks.Restore(broken,"doğru-parola-123",restored)) && !File.Exists(restored),"değiştirilmiş yedek reddedilmeli");
        Check(Throws<InvalidDataException>(()=>Masks.Restore(path,"doğru-parola-123",restored)),"yedek olmayan dosya reddedilmeli");
        Masks.Restore(backup,"doğru-parola-123",restored);
        using(var v=new Masks(restored,false)){
            int ok,miss;
            Check(v.Reveal(code,out ok,out miss)=="ABC Ltd","yedekten açılan kasa kodu çözmeli");
            Check(v.Phrases.Contains("Mehmet Kaya"),"yedek ifade listesini taşımalı");
        }
        Check(Throws<IOException>(()=>Masks.Restore(backup,"doğru-parola-123",restored)),"var olan kasanın üzerine yazılmamalı");
    }
    static void Updates(bool network){
        Section("Güncelleme denetimi");
        Check(HelpCenter.Release("{\"tag_name\":\"v2.3.1\"}")==new Version(2,3,1,0),"v2.3.1 okunmalı");
        Check(HelpCenter.Release("{\"tag_name\":\"v2.3\"}")==new Version(2,3,0,0),"v2.3 okunmalı");
        Check(Throws<InvalidDataException>(()=>HelpCenter.Release("{\"message\":\"Moved Permanently\"}")),"etiketsiz yanıt hata vermeli");
        Check(HelpCenter.Repository("https://github.com/buddhaben/defter-maskesi/")=="buddhaben/defter-maskesi","depo adresi sadeleşmeli");
        Check(Throws<FormatException>(()=>HelpCenter.Repository("https://ornek.com/a/b")),"GitHub dışı adres reddedilmeli");
        string repo;bool onStart;
        HelpCenter.ReadSettings(Path.Combine(dir,"yok.xml"),out repo,out onStart);
        Check(repo==HelpCenter.DefaultRepository && !onStart,"ayar yokken depo hazır gelmeli, açılış denetimi kapalı olmalı");
        Check(HelpCenter.Repository(HelpCenter.DefaultRepository)==HelpCenter.DefaultRepository,"varsayılan depo geçerli biçimde olmalı");
        string settings=Temp("ayar.xml");
        File.WriteAllText(settings,"<updates repo=\"baska/depo\" onStart=\"true\" />");
        HelpCenter.ReadSettings(settings,out repo,out onStart);
        Check(repo=="baska/depo" && onStart,"kayıtlı ayar korunmalı");
        File.WriteAllText(settings,"<updates repo=\"\" onStart=\"false\" />");
        HelpCenter.ReadSettings(settings,out repo,out onStart);
        Check(repo==HelpCenter.DefaultRepository && !onStart,"boş kaydedilmiş depo varsayılana dönmeli");
        File.WriteAllText(settings,"bozuk dosya");
        HelpCenter.ReadSettings(settings,out repo,out onStart);
        Check(repo==HelpCenter.DefaultRepository && !onStart,"bozuk ayar dosyası varsayılana dönmeli");
        var target=Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(System.Runtime.Versioning.TargetFrameworkAttribute),false);
        Check(target.Length==1,"derleme hedef çerçeve bilgisini içermeli");
        var protocol=ServicePointManager.SecurityProtocol;
        Check((int)protocol==0 || (protocol&SecurityProtocolType.Tls12)!=0,"TLS 1.2 kullanılabilmeli; şimdiki ayar: "+protocol);
        if(!network)return;
        var latest=(Task<Version>)typeof(HelpCenter).GetMethod("Latest",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{"buddhaben/defter-maskesi"});
        try{latest.Wait();Console.WriteLine("  GitHub son sürüm: "+latest.Result);Check(true,"");}
        catch(AggregateException ex){Check(false,"GitHub sorgusu: "+ex.InnerException.Message);}
    }
    // Arayüz dosyasındaki her düğmenin kodda karşılığı olduğunu doğrular; pencere gösterilmez.
    static void Window(){
        Section("Arayüz yüklemesi");
        if(!Environment.UserInteractive){Console.WriteLine("  atlandı (etkileşimli oturum yok)");return;}
        Exception error=null;
        var thread=new Thread(()=>{try{using(var studio=new Studio())Check(studio.View.FindName("BackupVault")!=null && studio.View.FindName("RestoreVault")!=null,"yedek düğmeleri bulunmalı");}catch(Exception ex){error=ex;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        Check(error==null,"pencere kurulmalı: "+(error==null?"":error.ToString()));
    }
    static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        dir=Path.GetFullPath(args.Length>0 && !args[0].StartsWith("--")?args[0]:"test-work");
        Directory.CreateDirectory(dir);
        using(var vault=new Masks(Temp("test.kasa"),true)){Documents(vault);Codes(vault);Excel(vault);Csv(vault);}
        Files();Vault();Updates(args.Contains("--ag"));Window();
        Console.WriteLine();
        Console.WriteLine(failed==0?"TAMAM: "+passed+" denetim geçti.":"BAŞARISIZ: "+failed+" denetim kaldı, "+passed+" geçti.");
        return failed==0?0:1;
    }
}

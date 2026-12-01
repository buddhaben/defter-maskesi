using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace Defter {
// CSV dosyası tek sayfalı bir çalışma kitabı gibi okunur; sütun kuralları, önizleme ve kayıt Excel ile aynı yoldan geçer.
// Dosya belleğe alınmaz: her okumada baştan, satır satır taranır. Bütün hücreler metindir.
internal sealed partial class Book {
    const int CsvFieldLimit=1000000;
    bool csv,csvHint;
    Encoding csvEncoding;
    char csvDelimiter;
    public bool IsCsv {get{return csv;}}
    internal char Delimiter {get{return csvDelimiter;}}
    void OpenCsv() {
        csv=true;
        csvEncoding=DetectEncoding(source);
        DetectDelimiter();
        var sh=new Sheet {Name=Path.GetFileNameWithoutExtension(FilePath),Path=FilePath};
        if(!Inspect(sh)) throw new InvalidDataException("CSV dosyasında veri bulunamadı.");
    }
    TextReader CsvReader() {
        return new StreamReader(new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.Read,65536),csvEncoding,true,65536);
    }
    // Muhasebe programları CSV'yi çoğunlukla Windows-1254 ile yazar. Dosyanın tamamı geçerli UTF-8 değilse 1254 kabul edilir.
    static Encoding DetectEncoding(Stream s) {
        byte[] buf=new byte[65536];char[] chars=new char[buf.Length+16];
        int n=s.Read(buf,0,buf.Length);
        if(n>=2 && buf[0]==0xFF && buf[1]==0xFE) return Encoding.Unicode;
        if(n>=2 && buf[0]==0xFE && buf[1]==0xFF) return Encoding.BigEndianUnicode;
        Decoder strict=new UTF8Encoding(false,true).GetDecoder();
        try {
            while(n>0) { strict.GetChars(buf,0,n,chars,0,false);n=s.Read(buf,0,buf.Length); }
            strict.GetChars(buf,0,0,chars,0,true);
            return new UTF8Encoding(false);
        } catch(DecoderFallbackException) { return Encoding.GetEncoding(1254); }
    }
    static int Count(string line,char delimiter) {
        int n=0;bool quoted=false;
        foreach(char ch in line) { if(ch=='"') quoted=!quoted; else if(ch==delimiter && !quoted) n++; }
        return n;
    }
    // İlk satırların en az yarısında aynı sayıda geçen ayraç seçilir. Virgül en sona bırakılır,
    // çünkü Türkçe tutarlarda ondalık ayracıdır ve noktalı virgüllü dosyalarda da düzenli görünür.
    void DetectDelimiter() {
        var lines=new List<string>();
        using(TextReader reader=CsvReader()) {
            string line;
            while(lines.Count<40 && (line=reader.ReadLine())!=null) if(line.Trim().Length>0) lines.Add(line);
        }
        csvDelimiter=';';
        if(lines.Count>0 && lines[0].Length==5 && lines[0].StartsWith("sep=",StringComparison.OrdinalIgnoreCase)) { csvDelimiter=lines[0][4];csvHint=true;return; }
        foreach(char candidate in new[]{'\t',';','|',','}) {
            var counts=lines.Select(l=>Count(l,candidate)).Where(c=>c>0).ToList();
            if(counts.Count==0) continue;
            int mode=counts.GroupBy(c=>c).OrderByDescending(g=>g.Count()).ThenByDescending(g=>g.Key).First().Key;
            if(counts.Count(c=>c==mode)*2>=lines.Count) { csvDelimiter=candidate;return; }
        }
    }
    // Tırnak içindeki ayraç ve satır sonu alanın parçasıdır; çift tırnak tek tırnak demektir.
    static IEnumerable<List<string>> Records(TextReader reader,char delimiter) {
        var record=new List<string>();var field=new StringBuilder();
        bool quoted=false,any=false;int c;
        while((c=reader.Read())>=0) {
            char ch=(char)c;
            if(field.Length>CsvFieldLimit) throw new InvalidDataException("CSV dosyasında kapanmamış bir tırnak işareti var; "+(record.Count+1)+". sütundaki alan bitmiyor.");
            if(quoted) {
                if(ch!='"') field.Append(ch);
                else if(reader.Peek()=='"') { reader.Read();field.Append('"'); }
                else quoted=false;
                continue;
            }
            if(ch=='"' && field.Length==0) { quoted=true;any=true;continue; }
            if(ch==delimiter) { record.Add(field.ToString());field.Length=0;any=true;continue; }
            if(ch=='\r' || ch=='\n') {
                if(ch=='\r' && reader.Peek()=='\n') reader.Read();
                record.Add(field.ToString());field.Length=0;
                yield return record;
                record=new List<string>();any=false;continue;
            }
            field.Append(ch);any=true;
        }
        if(any || field.Length>0) { record.Add(field.ToString());yield return record; }
    }
    IEnumerable<Row> CsvRows() {
        using(TextReader reader=CsvReader()) {
            int index=0;bool first=true;
            foreach(List<string> record in Records(reader,csvDelimiter)) {
                if(first) { first=false;if(csvHint) continue; }
                Row row=new Row {Index=++index};
                if(record.Count>16384) throw new InvalidDataException("CSV dosyasının "+index+". satırında çok fazla sütun var.");
                for(int i=0;i<record.Count;i++) if(record[i].Trim().Length>0) row.Cells[i+1]=new Value(record[i],"s");
                yield return row;
            }
        }
    }
    static string CsvField(string s) {
        return s.IndexOfAny(new[]{';','"','\r','\n'})>=0?"\""+s.Replace("\"","\"\"")+"\"":s;
    }
    // Çıktı her zaman noktalı virgül ayraçlı ve BOM'lu UTF-8'dir; Türkçe Excel bu biçimi doğrudan açar.
    int ExportCsv(string output,Masks vault) {
        var sheets=Sheets.Where(s=>s.Include).ToList();
        if(sheets.Count!=1) throw new InvalidOperationException("CSV tek bir tablo içerebilir. Birden fazla sayfa için Excel olarak kaydedin.");
        Sheet sh=sheets[0];
        int rows=0,maskedAmounts=0;
        var locations=new List<string>();
        Atomic.Write(output,false,stream=>{
            using(var w=new StreamWriter(stream,new UTF8Encoding(true),65536,true)) {
                w.NewLine="\r\n";
                w.WriteLine(String.Join(";",sh.Columns.Select(c=>CsvField(c.Title))));
                var line=new string[sh.Columns.Count];
                foreach(Row r in Rows(sh)) {
                    if(r.Index<=sh.Header || r.Cells.Count==0) continue;
                    for(int i=0;i<line.Length;i++) {
                        Column col=sh.Columns[i];Value cell,result=null;
                        if(r.Cells.TryGetValue(col.Index,out cell)) {
                            try { result=Shared(vault,cell,col.Rule); }
                            catch(InvalidDataException ex) { throw new InvalidDataException(sh.Name+" / "+Letter(col.Index)+r.Index+" — "+ex.Message,ex); }
                            if(col.Rule==Rules.Amount && result!=null && result.Masked) { maskedAmounts++;if(locations.Count<3) locations.Add(sh.Name+"!"+Letter(col.Index)+r.Index); }
                        }
                        line[i]=result==null?"":CsvField(result.Raw);
                    }
                    w.WriteLine(String.Join(";",line));rows++;
                }
            }
            vault.Save(true);
        });
        if(maskedAmounts>0) AmountNotice=" Tutar sütunlarında tanınmayan "+maskedAmounts+" metin maskelendi. Kaynak hücre: "+String.Join(", ",locations)+".";
        return rows;
    }
}
}

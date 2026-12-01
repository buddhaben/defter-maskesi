using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Defter {
internal sealed class MaskSpan {public int Start,End;public string Code;}
internal sealed class MaskedText {
    public readonly string Source;
    public readonly List<MaskSpan> Spans;
    public MaskedText(string source,List<MaskSpan> spans){Source=source;Spans=spans;}
    public string Slice(int start,int length){
        int end=start+length,from=start,lo=0,hi=Spans.Count;
        while(lo<hi){int mid=lo+(hi-lo)/2;if(Spans[mid].End<=start)lo=mid+1;else hi=mid;}
        var output=new StringBuilder();
        for(int i=lo;i<Spans.Count && Spans[i].Start<end;i++){
            MaskSpan mark=Spans[i];
            if(mark.Start>=start){output.Append(Source,from,mark.Start-from);output.Append(mark.Code);}
            from=Math.Min(end,mark.End);
        }
        return output.Append(Source,from,end-from).ToString();
    }
}
internal sealed partial class Masks {
    sealed class Hit {public int Start,End;public string Kind;}
    // Sırasıyla: Türk IBAN'ı, e-posta, 0 veya +90 ile başlayan cep/sabit/0850 telefonu, parantezli alan kodlu telefon,
    // 10-26 haneli bitişik sayı (VKN, TCKN, MERSİS, kart, hesap numarası). Sayılarda sağlama basamağı bilerek
    // denetlenmez: yanlış yazılmış bir kimlik numarasının açıkta kalması, fazladan bir sayının maskelenmesinden kötüdür.
    static readonly Regex identifiers=new Regex(
        @"(?<id>(?<![A-Za-z0-9])TR(?:[ \t-]*[0-9]){24}(?![0-9])"+
        @"|(?<![\p{L}0-9._%+\-])[\p{L}0-9._%+\-]+@[\p{L}0-9.-]+\.[\p{L}]{2,}"+
        @"|(?<!\d)(?:\+90[ \t-]*|0)[( ]*[2-58]\d{2}[) \t-]*\d{3}[ \t-]*\d{2}[ \t-]*\d{2}(?!\d)"+
        @"|(?<![\d(])\([2-58]\d{2}\)[ \t-]*\d{3}[ \t-]*\d{2}[ \t-]*\d{2}(?!\d)"+
        @"|(?<![A-Za-z0-9])[0-9]{10,26}(?![A-Za-z0-9]))",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    // Büyük/küçük harf farkını giderir ve uzunluğu korur. i, İ, I, ı tek harfe iner; böylece "Işık", "IŞIK" ve "ışık" eşleşir.
    internal static string Fold(string s) {
        char[] a=s.ToCharArray();
        for(int i=0;i<a.Length;i++) a[i]=a[i]=='İ' || a[i]=='ı'?'I':Char.ToUpperInvariant(a[i]);
        return new string(a);
    }
    // İfade bir kelimenin ortasından başlayamaz ("Ali", "Maliyet" içinde aranmaz) ama ek alabilir ("Ali'nin", "Tekstilin").
    // Kelimeler arasındaki boşluk satır sonu da olabilir; PDF'te alt satıra bölünen adlar da yakalanır.
    static Regex Finder(string phrase) {
        string[] words=Fold(phrase).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(words.Length==0) return null;
        string start=Char.IsLetterOrDigit(words[0][0])?@"(?<![\p{L}\p{N}])":"";
        return new Regex(start+String.Join(@"\s+",words.Select(Regex.Escape)),RegexOptions.CultureInvariant);
    }
    public string MaskDocument(string source,IEnumerable<string> phrases,out int count) {
        var plan=Plan(source,phrases);count=plan.Spans.Count;return plan.Slice(0,source.Length);
    }
    internal static string Summary(MaskedText plan) {
        var names=new Dictionary<string,string>{{"KIMLIK","kimlik/iletişim"},{"TARAF","ad/unvan"},{"METIN","karma"}};
        return String.Join(", ",plan.Spans.GroupBy(s=>s.Code.Substring(0,s.Code.IndexOf('-'))).Select(g=>g.Count()+" "+(names.ContainsKey(g.Key)?names[g.Key]:g.Key)));
    }
    internal MaskedText Plan(string source,IEnumerable<string> phrases) {
        var hits=identifiers.Matches(source).Cast<Match>().Select(m=>new Hit{Start=m.Index,End=m.Index+m.Length,Kind="KIMLIK"}).ToList();
        string folded=Fold(source);
        foreach(string phrase in phrases) {
            Regex finder=Finder(phrase);
            if(finder==null) continue;
            foreach(Match m in finder.Matches(folded)) hits.Add(new Hit{Start=m.Index,End=m.Index+m.Length,Kind="TARAF"});
        }
        var merged=new List<Hit>();
        foreach(var hit in hits.OrderBy(h=>h.Start).ThenByDescending(h=>h.End)) {
            var last=merged.Count==0?null:merged[merged.Count-1];
            if(last==null || hit.Start>=last.End) merged.Add(hit);
            else if(hit.End>last.End) {last.End=hit.End;last.Kind="METIN";}
        }
        // Satıra bölünmüş bir ad kasaya tek satır olarak yazılır; yoksa çözümlenen her raporda satır sonuyla geri gelir.
        return new MaskedText(source,merged.Select(hit=>{
            string text=source.Substring(hit.Start,hit.End-hit.Start);
            return new MaskSpan{Start=hit.Start,End=hit.End,Code=Token(hit.Kind,hit.Kind=="TARAF"?spaces.Replace(text," "):text)};
        }).ToList());
    }
}
internal static class DocumentOutput {
    internal static void SaveMasked(string path,string sourceFile,MaskedText plan,Masks vault){
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(!String.Equals(ext,Path.GetExtension(sourceFile),StringComparison.OrdinalIgnoreCase) || (ext!=".docx" && ext!=".pdf")){
            Save(path,plan.Slice(0,plan.Source.Length),vault);return;
        }
        Atomic.Write(path,false,stream=>{
            if(ext==".docx")WordLayout.Write(stream,sourceFile,plan);else LocalPdf.WriteLayout(stream,sourceFile,plan);
            vault.Save(true);
        });
    }
    public static void Save(string path,string text,Masks vault) {
        Atomic.Write(path,false,stream=>{
            switch(Path.GetExtension(path).ToLowerInvariant()){
                case ".pdf":LocalPdf.Write(stream,text);break;
                case ".docx":Word(stream,text);break;
                case ".txt":case ".md":
                    using(var writer=new StreamWriter(stream,new UTF8Encoding(true),4096,true))writer.Write(text);
                    break;
                default:throw new InvalidDataException("Çıktı için DOCX, PDF veya TXT seçin.");
            }
            if(vault!=null)vault.Save(true);
        });
    }
    static void Word(Stream stream,string text){
        WriteWordPackage(stream,PlainBody(text),null);
    }
    static XElement PlainBody(string text){
        XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var body=new XElement(w+"body");
        foreach(string line in Regex.Split(text,"\r\n|\r|\n")){
            var run=new XElement(w+"r");string[] chunks=line.Split('\t');
            for(int i=0;i<chunks.Length;i++){if(i>0)run.Add(new XElement(w+"tab"));run.Add(new XElement(w+"t",new XAttribute(XNamespace.Xml+"space","preserve"),chunks[i]));}
            body.Add(new XElement(w+"p",run));
        }
        return body;
    }
    internal static void WriteWordPackage(Stream stream,XElement body,XElement styles){
        using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true)){
            XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main",ct="http://schemas.openxmlformats.org/package/2006/content-types",rel="http://schemas.openxmlformats.org/package/2006/relationships";
            Action<string,XElement> part=(path,xml)=>{using(var s=z.CreateEntry(path).Open())xml.Save(s);};
            var types=new XElement(ct+"Types",new XElement(ct+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),new XElement(ct+"Override",new XAttribute("PartName","/word/document.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")));
            if(styles!=null){
                types.Add(new XElement(ct+"Override",new XAttribute("PartName","/word/styles.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml")));
                part("word/styles.xml",styles);
                part("word/_rels/document.xml.rels",new XElement(rel+"Relationships",new XElement(rel+"Relationship",new XAttribute("Id","styles"),new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),new XAttribute("Target","styles.xml"))));
            }
            part("[Content_Types].xml",types);
            part("_rels/.rels",new XElement(rel+"Relationships",new XElement(rel+"Relationship",new XAttribute("Id","doc"),new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),new XAttribute("Target","word/document.xml"))));
            part("word/document.xml",new XElement(w+"document",new XAttribute(XNamespace.Xmlns+"w",w),body));
        }
    }
}
}

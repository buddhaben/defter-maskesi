using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Defter {
internal static class WordLayout {
    static readonly XNamespace W="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly HashSet<string> Tags=new HashSet<string>(("body p r t tab br cr tbl tr tc tblGrid gridCol pPr rPr sectPr pgSz pgMar cols col type tblPr tblW tblLayout tblBorders tblCellMar tblLook tblStyle trPr trHeight tblHeader cantSplit tcPr tcW gridSpan vMerge vAlign tcBorders tcMar shd top left start bottom right end insideH insideV pBdr between spacing ind jc keepNext keepLines pageBreakBefore widowControl tabs b i u strike color sz szCs rFonts vertAlign smallCaps caps pStyle rStyle styles style basedOn next link docDefaults rPrDefault pPrDefault tblStylePr").Split(' '));
    static readonly HashSet<string> Attrs=new HashSet<string>(("val w h top bottom left right start end header footer gutter orient type fill color sz space before after line lineRule firstLine hanging pos leader ascii hAnsi eastAsia cs default customStyle num equalWidth sep hRule firstRow lastRow firstColumn lastColumn noHBand noVBand").Split(' '));
    static readonly HashSet<string> Words=new HashSet<string>(("true false on off auto clear nil none portrait landscape dxa pct exact atLeast multiple center left right both start end top bottom baseline superscript subscript single double thick dashed dotted dashSmallGap dotDash dotDotDash wave fixed autofit restart continue paragraph character table numbering page column textWrapping nextPage continuous evenPage oddPage firstRow lastRow firstCol lastCol band1Vert band2Vert band1Horz band2Horz nwCell neCell swCell seCell wholeTable solid decimal bar hyphen underscore").Split(' '));
    static XElement Part(ZipArchive z,string path){
        var part=z.GetEntry(path);if(part==null)return null;
        using(var stream=part.Open())using(var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=64000000}))return XElement.Load(reader);
    }
    static XElement Body(ZipArchive z){
        var doc=Part(z,"word/document.xml");var body=doc==null?null:doc.Element(W+"body");
        if(body==null)throw new InvalidDataException("Word belge gövdesi bulunamadı.");return body;
    }
    static bool Excluded(XElement el){
        return el.AncestorsAndSelf().Any(n=>n.Name==W+"del" || n.Name==W+"moveFrom" || n.Name==W+"drawing" || n.Name==W+"pict" || n.Name==W+"object" || (n.Name==W+"r" && n.Element(W+"rPr")!=null && n.Element(W+"rPr").Element(W+"vanish")!=null));
    }
    static string Text(XElement body,Dictionary<XElement,string> replacements,MaskedText plan){
        var sb=new StringBuilder();bool first=true;
        foreach(var p in body.Descendants(W+"p").Where(p=>!Excluded(p))){
            if(!first)sb.Append(Environment.NewLine);first=false;
            foreach(var n in p.Descendants().Where(n=>n.Name==W+"t" || n.Name==W+"tab" || n.Name==W+"br" || n.Name==W+"cr")){
                if(n.Parent==null || n.Parent.Name!=W+"r" || Excluded(n))continue;
                string v=n.Name==W+"t"?n.Value:n.Name==W+"tab"?"\t":"\n";
                if(plan!=null){
                    if(sb.Length+v.Length>plan.Source.Length || String.CompareOrdinal(plan.Source,sb.Length,v,0,v.Length)!=0)throw Changed();
                    replacements[n]=plan.Slice(sb.Length,v.Length);
                }
                sb.Append(v);
            }
        }
        return sb.ToString();
    }
    internal static IOException Changed(){return new IOException("Kaynak belge önizlemeden sonra değişti. Dosyayı tekrar açıp maskelemeyi kontrol edin.");}
    public static string Read(string path){using(var z=ZipFile.OpenRead(path))return Text(Body(z),null,null);}
    static string StyleID(Dictionary<string,string> ids,string key){
        string id;if(!ids.TryGetValue(key,out id))ids[key]=id="Style"+(ids.Count+1);return id;
    }
    static IEnumerable<XElement> Clean(XElement el,Dictionary<XElement,string> text,Dictionary<string,string> ids){
        if(Excluded(el) || el.Name.Namespace!=W)yield break;
        string tag=el.Name.LocalName;
        if(tag=="hyperlink"||tag=="ins"||tag=="sdt"||tag=="sdtContent"||tag=="smartTag"||tag=="fldSimple"){
            foreach(var child in el.Elements())foreach(var item in Clean(child,text,ids))yield return item;
            yield break;
        }
        if(!Tags.Contains(tag))yield break;
        string replacement;
        if(text.TryGetValue(el,out replacement)){
            if(replacement.Length>0){
                if((tag=="tab" && replacement=="\t") || ((tag=="br" || tag=="cr") && replacement=="\n")){
                    var br=new XElement(el.Name);
                    if(tag=="br" && (string)el.Attribute(W+"type")=="page")br.SetAttributeValue(W+"type","page");yield return br;
                }else yield return new XElement(W+"t",new XAttribute(XNamespace.Xml+"space","preserve"),replacement);
            }
            yield break;
        }
        if(tag=="t")yield break;
        var output=new XElement(el.Name);
        foreach(var a in el.Attributes().Where(a=>a.Name.Namespace==W)){
            string k=a.Name.LocalName,v=a.Value;
            if(k=="styleId" || (k=="val" && new[]{"basedOn","next","link","pStyle","rStyle","tblStyle"}.Contains(tag)))output.SetAttributeValue(a.Name,StyleID(ids,v));
            else if(Attrs.Contains(k) && (Words.Contains(v) || Regex.IsMatch(v,@"^-?[0-9]{1,8}$") || ((k=="color"||k=="fill"||tag=="color"||tag=="tblLook") && Regex.IsMatch(v,@"^[0-9a-fA-F]{4,8}$")) || (tag=="rFonts" && Book.FontNames.Contains(v))))output.SetAttributeValue(a.Name,v);
        }
        if(tag=="style")output.Add(new XElement(W+"name",new XAttribute(W+"val",(string)output.Attribute(W+"styleId")??"Style")));
        foreach(var child in el.Elements())output.Add(Clean(child,text,ids));
        yield return output;
    }
    public static void Write(Stream dest,string path,MaskedText plan){
        using(var z=ZipFile.OpenRead(path)){
            var body=Body(z);var text=new Dictionary<XElement,string>();var ids=new Dictionary<string,string>();
            if(Text(body,text,plan)!=plan.Source)throw Changed();
            XElement styles=Part(z,"word/styles.xml");
            DocumentOutput.WriteWordPackage(dest,Clean(body,text,ids).Single(),styles==null?null:Clean(styles,text,ids).Single());
        }
    }
}
}

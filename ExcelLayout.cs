using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Defter {
internal sealed partial class Book {
    static readonly HashSet<string> styleTags=new HashSet<string>(("styleSheet numFmts numFmt fonts font sz name color b i u strike vertAlign family charset scheme outline shadow fills fill patternFill fgColor bgColor borders border left right top bottom diagonal vertical horizontal cellStyleXfs cellXfs xf alignment protection colors indexedColors rgbColor").Split(' '));
    static readonly HashSet<string> styleValues=new HashSet<string>(("true false none minor major single double singleAccounting doubleAccounting baseline superscript subscript solid gray125 gray0625 darkGray mediumGray lightGray lightHorizontal lightVertical lightDown lightUp lightGrid lightTrellis darkHorizontal darkVertical darkDown darkUp darkGrid darkTrellis thin medium dashed dotted thick hair mediumDashed dashDot mediumDashDot dashDotDot mediumDashDotDot slantDashDot general left center right fill justify centerContinuous distributed top bottom").Split(' '));
    static readonly HashSet<string> styleAttrs=new HashSet<string>(("count numFmtId fontId fillId borderId xfId applyFont applyFill applyBorder applyNumberFormat applyAlignment applyProtection val rgb indexed theme tint auto patternType style diagonalUp diagonalDown outline horizontal vertical textRotation wrapText shrinkToFit indent relativeIndent readingOrder justifyLastLine locked hidden pivotButton quotePrefix").Split(' '));
    internal static readonly HashSet<string> FontNames=new HashSet<string>(new[]{"Arial","Arial Narrow","Arial Black","Calibri","Calibri Light","Aptos","Aptos Display","Times New Roman","Tahoma","Verdana","Cambria","Cambria Math","Segoe UI","Courier New","Georgia","Garamond","Helvetica","Consolas","Trebuchet MS"},StringComparer.OrdinalIgnoreCase);
    static readonly Regex Scalar=new Regex(@"^-?(?:[0-9]{1,12}(?:\.[0-9]{1,18})?|\.[0-9]{1,18})$");
    XElement LayoutStyles(){
        var colors=new Dictionary<int,string>();
        if(themePart!=null){
            XNamespace a="http://schemas.openxmlformats.org/drawingml/2006/main";
            var scheme=Root(themePart).Descendants(a+"clrScheme").FirstOrDefault();
            string[] keys="lt1 dk1 lt2 dk2 accent1 accent2 accent3 accent4 accent5 accent6 hlink folHlink".Split(' ');
            if(scheme!=null)for(int i=0;i<keys.Length;i++){
                var c=scheme.Element(a+keys[i]);var v=c==null?null:c.Elements().FirstOrDefault();
                string rgb=v==null?"":(string)v.Attribute("lastClr")??(string)v.Attribute("val")??"";
                if(Regex.IsMatch(rgb,@"^[0-9a-fA-F]{6}$"))colors[i]="FF"+rgb;
            }
        }
        return CleanStyle(Root(stylePart),colors);
    }
    static XElement CleanStyle(XElement el,Dictionary<int,string> colors){
        if(el.Name.Namespace!=M || !styleTags.Contains(el.Name.LocalName))return null;
        var safe=new XElement(el.Name);
        foreach(var a in el.Attributes().Where(a=>a.Name.Namespace==XNamespace.None)){
            string k=a.Name.LocalName,v=a.Value;int themeIndex;
            if(k=="formatCode"){
                string grammar=Regex.Replace(v,@"\[\$(?:₺|€|\$|£|TL|USD|TRY|EUR)?(?:-[0-9a-fA-F]{1,4})?\]|""(?:TL|USD|TRY|EUR|₺|€|\$|£| )""|\[(?:Red|Blue|Green|Black|White|Yellow|Cyan|Magenta)\]|AM/PM","",RegexOptions.IgnoreCase);
                safe.SetAttributeValue(k,v.Length<=200 && Regex.IsMatch(grammar,@"^[0#?,. /_()*+\-:;@%\\dmyhsEe₺€£$[\]]*$",RegexOptions.IgnoreCase)?v:"General");
            }else if(el.Name==M+"name" && k=="val")safe.SetAttributeValue(k,FontNames.Contains(v)?v:"Calibri");
            else if(k=="theme" && Int32.TryParse(v,out themeIndex) && colors.ContainsKey(themeIndex))safe.SetAttributeValue("rgb",colors[themeIndex]);
            else if(styleAttrs.Contains(k) && (Scalar.IsMatch(v) || styleValues.Contains(v) || (k=="rgb" && Regex.IsMatch(v,@"^[a-fA-F0-9]{8}$"))))safe.SetAttributeValue(k,v);
        }
        foreach(var child in el.Elements())safe.Add(CleanStyle(child,colors));
        return safe;
    }
    static XElement Geometry(XElement el,string keys){
        var result=new XElement(el.Name);
        foreach(string key in keys.Split(' ')){
            string v=(string)el.Attribute(key);
            if(v!=null && (Scalar.IsMatch(v) || v=="true" || v=="false" || v=="portrait" || v=="landscape"))result.SetAttributeValue(key,v);
        }
        return result;
    }
    static readonly HashSet<string> PublicTitles=new HashSet<string>(new[]{"YEVMİYE DEFTERİ","MİZAN","BİLANÇO","GELİR TABLOSU","MUAVİN","DEFTERİ KEBİR","HESAP PLANI","TOPLAM","FİŞ AÇIKLAMA","DÖNEM","TARİH ARALIĞI","TL","TRY","USD","EUR"},StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"),true));
    static bool FixedTitle(Value v){return v.Type=="s" && PublicTitles.Contains(v.Raw.Trim().TrimEnd(':').TrimEnd());}
    // Veri satırındaki bir hücrenin paylaşılacak hali. Önizleme ve kayıt aynı yoldan geçer:
    // hesap sütunundaki "TOPLAM" gibi genel satır başlıkları kodlanmaz.
    internal static Value Shared(Masks vault,Value cell,string rule){return rule==Rules.Account && FixedTitle(cell)?cell:vault.Apply(cell,rule);}
    int LayoutSheet(XmlWriter w,Sheet sh,Masks vault,Dictionary<int,Column> columns,List<string> locations,ref int masked){
        int rows=0;
        w.WriteStartElement("worksheet",Main);
        using(var reader=Read(sh.Path))while(reader.Read()){
            if(reader.Depth!=1 || reader.NodeType!=XmlNodeType.Element || reader.NamespaceURI!=Main)continue;
            string name=reader.LocalName;
            if(name=="sheetData"){
                w.WriteStartElement(name,Main);
                using(var branch=reader.ReadSubtree())
                using(var values=Rows(sh).GetEnumerator()){
                    foreach(var sourceRow in Items(branch,"row")){
                        var layout=Geometry(sourceRow,"r ht customHeight hidden s customFormat outlineLevel collapsed thickTop thickBot");
                        w.WriteStartElement("row",Main);foreach(var a in layout.Attributes())w.WriteAttributeString(a.Name.LocalName,a.Value);
                        string hidden=(string)sourceRow.Attribute("hidden");
                        if(hidden!="1" && hidden!="true"){
                            if(!values.MoveNext())throw new InvalidDataException("Sayfa satırları eşleştirilemedi.");
                            var row=values.Current;
                            bool repeated=row.Index>sh.Header && row.Cells.Count(p=>columns.ContainsKey(p.Key) && p.Value.Raw==columns[p.Key].Source && !String.IsNullOrWhiteSpace(p.Value.Raw))>=2;
                            int i=0;
                            foreach(var c in sourceRow.Elements(M+"c")){
                                string addr=(string)c.Attribute("r");
                                if(addr==null)i++;else{i=0;foreach(char ch in addr.TakeWhile(ch=>ch>='A' && ch<='Z'))i=i*26+ch-'A'+1;}
                                if(sh.HiddenColumns.Contains(i))continue;
                                int style=(int?)c.Attribute("s")??0;Value value,result=null;Column col;
                                if(row.Cells.TryGetValue(i,out value) && columns.TryGetValue(i,out col)){
                                    if(row.Index==sh.Header || (repeated && value.Raw==col.Source))result=new Value(col.Title,"s");
                                    else if(row.Index<sh.Header)result=FixedTitle(value)?value:vault.Apply(value,Rules.Text);
                                    else if(col.Rule==Rules.Account && FixedTitle(value))result=value;
                                    else{
                                        try{result=vault.Apply(value,col.Rule);}
                                        catch(InvalidDataException ex){throw new InvalidDataException(sh.Name+" / "+Letter(i)+row.Index+" — "+ex.Message,ex);}
                                        if(col.Rule==Rules.Amount && result!=null && result.Masked){masked++;if(locations.Count<3)locations.Add(sh.Name+"!"+Letter(i)+row.Index);}
                                    }
                                }
                                WriteCell(w,i,row.Index,result,false,style);
                            }
                            if(row.Index>sh.Header && row.Cells.Count>0)rows++;
                        }
                        w.WriteEndElement();
                    }
                }
                w.WriteEndElement();
            }else if(new[]{"sheetFormatPr","cols","mergeCells","pageMargins","pageSetup"}.Contains(name)){
                XElement part;using(var subtree=reader.ReadSubtree())part=XElement.Load(subtree);
                if(name=="cols")new XElement(M+"cols",part.Elements(M+"col").Select(c=>Geometry(c,"min max width customWidth hidden bestFit style outlineLevel collapsed"))).WriteTo(w);
                else if(name=="mergeCells"){
                    var refs=part.Elements(M+"mergeCell").Select(c=>(string)c.Attribute("ref")).Where(s=>s!=null && Regex.IsMatch(s,@"^[A-Z]{1,3}[0-9]{1,7}:[A-Z]{1,3}[0-9]{1,7}$")).ToList();
                    if(refs.Count>0)new XElement(M+"mergeCells",new XAttribute("count",refs.Count),refs.Select(s=>new XElement(M+"mergeCell",new XAttribute("ref",s)))).WriteTo(w);
                }else Geometry(part,name=="sheetFormatPr"?"baseColWidth defaultColWidth defaultRowHeight customHeight zeroHeight":name=="pageMargins"?"left right top bottom header footer":"paperSize orientation scale fitToWidth fitToHeight").WriteTo(w);
            }
        }
        w.WriteEndElement();return rows;
    }
}
}

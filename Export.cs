using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;

namespace Defter {
internal sealed partial class Book {
    public string AmountNotice {get; private set;}
    const string P="http://schemas.openxmlformats.org/package/2006/relationships";
    const string CT="http://schemas.openxmlformats.org/package/2006/content-types";
    static XmlWriter Writer(ZipArchive z,string name) {
        return XmlWriter.Create(z.CreateEntry(name,CompressionLevel.Fastest).Open(),new XmlWriterSettings{Encoding=new UTF8Encoding(false),CloseOutput=true});
    }
    static void Part(ZipArchive z,string name,XElement root) {
        using(XmlWriter w=Writer(z,name)) root.Save(w);
    }
    static XElement Link(string id,string type,string target) {
        return new XElement(XName.Get("Relationship",P),new XAttribute("Id",id),new XAttribute("Type",Rel+"/"+type),new XAttribute("Target",target));
    }
    static void WriteCell(XmlWriter w,int index,int row,Value val,bool title,int style=-1) {
        if(val==null && style<0) return;
        w.WriteStartElement("c",Main);
        w.WriteAttributeString("r",Letter(index)+row.ToString(CultureInfo.InvariantCulture));
        if(style>=0)w.WriteAttributeString("s",style.ToString(CultureInfo.InvariantCulture));
        else if(title || val.Type=="date") w.WriteAttributeString("s",title?"1":"2");
        if(val==null){w.WriteEndElement();return;}
        if(val.Type=="s") {
            w.WriteAttributeString("t","inlineStr");
            w.WriteStartElement("is",Main);w.WriteStartElement("t",Main);
            w.WriteAttributeString("xml","space",null,"preserve");w.WriteString(val.Raw);
            w.WriteEndElement();w.WriteEndElement();
        } else w.WriteElementString("v",Main,val.Raw);
        w.WriteEndElement();
    }
    public int Export(string output,Masks vault) {return Export(output,vault,false);}
    public int Export(string output,Masks vault,bool layout) {
        if(String.Equals(Path.GetFullPath(output),FilePath,StringComparison.OrdinalIgnoreCase)) throw new IOException("Yeni bir çıktı dosyası seçin.");
        var sheets=Sheets.Where(s=>s.Include).ToList();
        if(sheets.Count==0) throw new InvalidOperationException("En az bir sayfayı aktarıma dahil edin.");
        AmountNotice="";
        if(String.Equals(Path.GetExtension(output),".csv",StringComparison.OrdinalIgnoreCase)) return ExportCsv(output,vault);
        // CSV kaynağında korunacak hücre düzeni yoktur; Excel çıktısı düz tablo olarak yazılır.
        layout=layout && !csv;
        int rows=0;
        int maskedAmounts=0;
        var locations=new List<string>();
        AmountNotice="";
        Atomic.Write(output,false,stream=>{
            using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true)) {
                XNamespace ct=CT, p=P;
                var types=new XElement(ct+"Types",new XElement(ct+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),new XElement(ct+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")));
                Action<string,string> type=(path,t)=>types.Add(new XElement(ct+"Override",new XAttribute("PartName","/"+path),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml."+t+"+xml")));
                type("xl/workbook.xml","sheet.main");type("xl/styles.xml","styles");
                var rels=new XElement(p+"Relationships",Link("style","styles","styles.xml"));
                var list=new XElement(M+"sheets");
                for(int i=0;i<sheets.Count;i++) {
                    Sheet sh=sheets[i];
                    int n=i+1;string path="worksheets/sheet"+n+".xml",rid="rId"+n;
                    type("xl/"+path,"worksheet");rels.Add(Link(rid,"worksheet",path));
                    list.Add(new XElement(M+"sheet",new XAttribute("name",sh.Kind+" "+n),new XAttribute("sheetId",n),new XAttribute(XName.Get("id",Rel),rid)));
                    var columns=sh.Columns.ToDictionary(c=>c.Index);
                    if(layout){
                        using(XmlWriter w=Writer(z,"xl/"+path)) rows+=LayoutSheet(w,sh,vault,columns,locations,ref maskedAmounts);
                        continue;
                    }
                    using(XmlWriter w=Writer(z,"xl/"+path)) {
                        w.WriteStartElement("worksheet",Main);
                        new XElement(M+"sheetViews",new XElement(M+"sheetView",new XAttribute("workbookViewId","0"),new XElement(M+"pane",new XAttribute("ySplit","1"),new XAttribute("topLeftCell","A2"),new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen")))).WriteTo(w);
                        w.WriteStartElement("cols",Main);
                        foreach(var c in sh.Columns) {
                            int width=c.Rule==Rules.Date?22:c.Rule==Rules.Amount?20:34;
                            new XElement(M+"col",new XAttribute("min",c.Index),new XAttribute("max",c.Index),new XAttribute("width",width),new XAttribute("customWidth","1")).WriteTo(w);
                        }
                        w.WriteEndElement();w.WriteStartElement("sheetData",Main);
                        w.WriteStartElement("row",Main);w.WriteAttributeString("r","1");
                        foreach(var c in sh.Columns) WriteCell(w,c.Index,1,new Value(c.Title,"s"),true);
                        w.WriteEndElement();
                        foreach(Row r in Rows(sh)) {
                            if(r.Index<=sh.Header || r.Cells.Count==0) continue;
                            int dest=r.Index-sh.Header+1;
                            if(dest>1048576) throw new InvalidDataException(csv?"Excel en çok 1.048.576 satır alır. Bu tabloyu CSV olarak kaydedin.":"Bu sayfada başlık için boş satır yok. Başlık satırını seçin.");
                            w.WriteStartElement("row",Main);w.WriteAttributeString("r",dest.ToString(CultureInfo.InvariantCulture));
                            foreach(var pair in r.Cells) {
                                try {
                                    string rule=columns[pair.Key].Rule;
                                    Value result=Shared(vault,pair.Value,rule);
                                    if(rule==Rules.Amount && result!=null && result.Masked){
                                        maskedAmounts++;
                                        if(locations.Count<3) locations.Add(sh.Name+"!"+Letter(pair.Key)+r.Index);
                                    }
                                    WriteCell(w,pair.Key,dest,result,false);
                                }
                                catch(InvalidDataException ex) { throw new InvalidDataException(sh.Name+" / "+Letter(pair.Key)+r.Index+" — "+ex.Message,ex); }
                            }
                            w.WriteEndElement();rows++;
                        }
                        w.WriteEndElement();w.WriteEndElement();
                    }
                }
                Part(z,"[Content_Types].xml",types);
                Part(z,"_rels/.rels",new XElement(p+"Relationships",Link("rId1","officeDocument","xl/workbook.xml")));
                Part(z,"xl/_rels/workbook.xml.rels",rels);
                Part(z,"xl/workbook.xml",new XElement(M+"workbook",new XAttribute(XNamespace.Xmlns+"r",Rel),new XElement(M+"workbookPr",new XAttribute("date1904",Date1904?"1":"0")),list));
                string styles="<styleSheet xmlns='"+Main+"'><fonts count='2'><font><sz val='11'/><name val='Calibri'/></font><font><b/><color rgb='FFFFFFFF'/><sz val='11'/><name val='Calibri'/></font></fonts><fills count='3'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill><fill><patternFill patternType='solid'><fgColor rgb='FF155954'/><bgColor indexed='64'/></patternFill></fill></fills><borders count='1'><border/></borders><cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs><cellXfs count='3'><xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/><xf numFmtId='0' fontId='1' fillId='2' borderId='0' xfId='0' applyFill='1' applyFont='1'/><xf numFmtId='22' fontId='0' fillId='0' borderId='0' xfId='0' applyNumberFormat='1'/></cellXfs><cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>";
                Part(z,"xl/styles.xml",layout && stylePart!=null?LayoutStyles():XElement.Parse(styles));
            }
            vault.Save(true);
        });
        if(maskedAmounts>0) AmountNotice=" Tutar sütunlarında tanınmayan "+maskedAmounts+" metin maskelendi. Kaynak hücre: "+String.Join(", ",locations)+".";
        return rows;
    }
}
}

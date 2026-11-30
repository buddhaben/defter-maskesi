using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;

[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
namespace Defter {
internal static partial class LocalPdf {
    const string Dll="pdfium.dll";
    [DllImport(Dll)] static extern void FPDF_InitLibrary();
    [DllImport(Dll)] static extern IntPtr FPDF_LoadMemDocument64(IntPtr data,UIntPtr size,IntPtr password);
    [DllImport(Dll)] static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport(Dll)] static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport(Dll)] static extern IntPtr FPDF_LoadPage(IntPtr doc,int n);
    [DllImport(Dll)] static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(Dll)] static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(Dll)] static extern void FPDFText_ClosePage(IntPtr text);
    [DllImport(Dll)] static extern int FPDFText_CountChars(IntPtr text);
    [DllImport(Dll)] static extern int FPDFText_GetText(IntPtr text,int start,int count,[Out] ushort[] chars);
    [DllImport(Dll)] static extern IntPtr FPDF_CreateNewDocument();
    [DllImport(Dll)] static extern IntPtr FPDFPage_New(IntPtr doc,int index,double width,double height);
    [DllImport(Dll)] static extern IntPtr FPDFText_LoadFont(IntPtr doc,byte[] font,uint size,int type,int cid);
    [DllImport(Dll)] static extern void FPDFFont_Close(IntPtr font);
    [DllImport(Dll)] static extern IntPtr FPDFPageObj_CreateTextObj(IntPtr doc,IntPtr font,float size);
    [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int FPDFText_SetText(IntPtr obj,string text);
    [DllImport(Dll)] static extern void FPDFPageObj_Transform(IntPtr obj,double a,double b,double c,double d,double e,double f);
    [DllImport(Dll)] static extern void FPDFPage_InsertObject(IntPtr page,IntPtr obj);
    [DllImport(Dll)] static extern int FPDFPage_GenerateContent(IntPtr page);
    [DllImport(Dll)] static extern void FPDFPageObj_Destroy(IntPtr obj);
    delegate int WriteBlock(IntPtr writer,IntPtr data,uint size);
    [StructLayout(LayoutKind.Sequential)] struct FileWriter {public int Version; public WriteBlock Block;}
    [DllImport(Dll)] static extern int FPDF_SaveAsCopy(IntPtr doc,ref FileWriter writer,uint flags);
    static LocalPdf(){FPDF_InitLibrary();}
    static IntPtr Required(IntPtr obj){if(obj==IntPtr.Zero)throw new InvalidDataException("PDF açılamadı. Dosya şifreliyse önce şifresiz bir kopyasını kaydedin.");return obj;}
    public static string Read(string path){
        byte[] bytes=File.ReadAllBytes(path);
        GCHandle pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        try{
            IntPtr doc=Required(FPDF_LoadMemDocument64(pin.AddrOfPinnedObject(),new UIntPtr((uint)bytes.Length),IntPtr.Zero));
            try{
                var result=new StringBuilder();
                for(int i=0;i<FPDF_GetPageCount(doc);i++){
                    IntPtr page=Required(FPDF_LoadPage(doc,i));
                    try{
                        IntPtr txt=Required(FPDFText_LoadPage(page));
                        try{
                            int n=FPDFText_CountChars(txt);var chars=new ushort[Math.Max(0,n)+1];
                            int used=n>0?FPDFText_GetText(txt,0,n,chars):0;
                            var row=new StringBuilder();for(int j=0;j<used && chars[j]!=0;j++)row.Append((char)chars[j]);
                            if(String.IsNullOrWhiteSpace(row.ToString()))throw new InvalidDataException((i+1)+". sayfada okunabilir metin bulunamadı. Taranmış PDF için önce OCR ile metin katmanı ekleyin.");
                            if(i>0)result.AppendLine().AppendLine();result.Append(row);
                        }finally{FPDFText_ClosePage(txt);}
                    }finally{FPDF_ClosePage(page);}
                }
                return result.ToString();
            }finally{FPDF_CloseDocument(doc);}
        }finally{pin.Free();}
    }
    static IEnumerable<string> Lines(string text){
        using(var bitmap=new Bitmap(1,1))
        using(var g=Graphics.FromImage(bitmap))
        using(var font=new Font("Arial",11,GraphicsUnit.Pixel)){
            var format=StringFormat.GenericTypographic;
            foreach(string raw in Regex.Split(text,"\r\n|\r|\n")){
                string line=raw.Replace("\t","    ");
                while(line.Length>0 && g.MeasureString(line,font,Int32.MaxValue,format).Width>487){
                    int low=1,high=line.Length;
                    while(low<high){int mid=(low+high+1)/2;if(g.MeasureString(line.Substring(0,mid),font,Int32.MaxValue,format).Width<=487)low=mid;else high=mid-1;}
                    int space=line.LastIndexOf(' ',Math.Min(low,line.Length-1));
                    int cut=space>0?space:low;
                    if(cut>1 && Char.IsHighSurrogate(line[cut-1]))cut--;
                    yield return line.Substring(0,cut);line=line.Substring(cut).TrimStart(' ');
                }
                yield return line;
            }
        }
    }
    static void SaveDocument(IntPtr doc,Stream stream){
                Exception failure=null;
                var sink=new FileWriter {Version=1,Block=delegate(IntPtr _,IntPtr p,uint size){
                    try{var buf=new byte[checked((int)size)];Marshal.Copy(p,buf,0,buf.Length);stream.Write(buf,0,buf.Length);return 1;}
                    catch(Exception ex){failure=ex;return 0;}
                }};
                if(FPDF_SaveAsCopy(doc,ref sink,0)==0 || failure!=null)throw new IOException("PDF kaydedilemedi.",failure);
                GC.KeepAlive(sink.Block);
    }
    public static void Write(Stream stream,string text){
        IntPtr doc=Required(FPDF_CreateNewDocument());
        try{
            byte[] data=File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"arial.ttf"));
            IntPtr font=Required(FPDFText_LoadFont(doc,data,(uint)data.Length,2,1));
            try{
                using(var lines=Lines(text).GetEnumerator()){
                    bool more=lines.MoveNext();int index=0;
                    while(more){
                        IntPtr page=Required(FPDFPage_New(doc,index++,595,842));
                        try{
                            for(int y=790;y>=48 && more;y-=17){
                                if(lines.Current.Length>0){
                                    IntPtr obj=Required(FPDFPageObj_CreateTextObj(doc,font,11));
                                    if(FPDFText_SetText(obj,lines.Current)==0){FPDFPageObj_Destroy(obj);throw new IOException("PDF metni yazılamadı.");}
                                    FPDFPageObj_Transform(obj,1,0,0,1,48,y);FPDFPage_InsertObject(page,obj);
                                }
                                more=lines.MoveNext();
                            }
                            if(FPDFPage_GenerateContent(page)==0)throw new IOException("PDF sayfası oluşturulamadı.");
                        }finally{FPDF_ClosePage(page);}
                    }
                }
                SaveDocument(doc,stream);
            }finally{FPDFFont_Close(font);}
        }finally{FPDF_CloseDocument(doc);}
    }
}
}

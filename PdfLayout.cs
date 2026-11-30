using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace Defter {
internal static partial class LocalPdf {
    [StructLayout(LayoutKind.Sequential)]struct Matrix{public float a,b,c,d,e,f;}
    [DllImport(Dll)] static extern int FPDFPage_CountObjects(IntPtr page);
    [DllImport(Dll)] static extern IntPtr FPDFPage_GetObject(IntPtr page,int i);
    [DllImport(Dll)] static extern int FPDFPageObj_GetType(IntPtr obj);
    [DllImport(Dll)] static extern int FPDFPath_CountSegments(IntPtr obj);
    [DllImport(Dll)] static extern IntPtr FPDFPath_GetPathSegment(IntPtr obj,int i);
    [DllImport(Dll)] static extern int FPDFPathSegment_GetType(IntPtr seg);
    [DllImport(Dll)] static extern int FPDFPathSegment_GetPoint(IntPtr seg,out float x,out float y);
    [DllImport(Dll)] static extern int FPDFPathSegment_GetClose(IntPtr seg);
    [DllImport(Dll)] static extern IntPtr FPDFPageObj_CreateNewPath(float x,float y);
    [DllImport(Dll)] static extern int FPDFPath_MoveTo(IntPtr obj,float x,float y);
    [DllImport(Dll)] static extern int FPDFPath_LineTo(IntPtr obj,float x,float y);
    [DllImport(Dll)] static extern int FPDFPath_BezierTo(IntPtr obj,float x1,float y1,float x2,float y2,float x3,float y3);
    [DllImport(Dll)] static extern int FPDFPath_Close(IntPtr obj);
    [DllImport(Dll)] static extern int FPDFPath_GetDrawMode(IntPtr obj,out int fill,out int stroke);
    [DllImport(Dll)] static extern int FPDFPath_SetDrawMode(IntPtr obj,int fill,int stroke);
    [DllImport(Dll)] static extern int FPDFPageObj_GetMatrix(IntPtr obj,out Matrix m);
    [DllImport(Dll)] static extern int FPDFPageObj_GetStrokeWidth(IntPtr obj,out float width);
    [DllImport(Dll)] static extern int FPDFPageObj_SetStrokeWidth(IntPtr obj,float width);
    [DllImport(Dll)] static extern int FPDFPageObj_GetStrokeColor(IntPtr obj,out uint r,out uint g,out uint b,out uint a);
    [DllImport(Dll)] static extern int FPDFPageObj_SetStrokeColor(IntPtr obj,uint r,uint g,uint b,uint a);
    [DllImport(Dll)] static extern int FPDFPageObj_GetFillColor(IntPtr obj,out uint r,out uint g,out uint b,out uint a);
    [DllImport(Dll)] static extern int FPDFPageObj_SetFillColor(IntPtr obj,uint r,uint g,uint b,uint a);
    [DllImport(Dll)] static extern int FPDFPageObj_GetBounds(IntPtr obj,out float left,out float bottom,out float right,out float top);
    [DllImport(Dll)] static extern int FPDFText_GetCharIndexFromTextIndex(IntPtr txt,int i);
    [DllImport(Dll)] static extern IntPtr FPDFText_GetTextObject(IntPtr txt,int i);
    [DllImport(Dll)] static extern double FPDFText_GetFontSize(IntPtr txt,int i);
    [DllImport(Dll)] static extern int FPDFText_GetFontWeight(IntPtr txt,int i);
    [DllImport(Dll)] static extern int FPDFText_GetCharOrigin(IntPtr txt,int i,out double x,out double y);
    [DllImport(Dll)] static extern int FPDFText_GetCharBox(IntPtr txt,int i,out double left,out double right,out double bottom,out double top);
    [DllImport(Dll)] static extern float FPDFText_GetCharAngle(IntPtr txt,int i);
    [DllImport(Dll)] static extern int FPDFTextObj_GetTextRenderMode(IntPtr obj);
    [DllImport(Dll)] static extern int FPDFPage_GetMediaBox(IntPtr page,out float l,out float b,out float r,out float t);
    [DllImport(Dll)] static extern int FPDFPage_GetCropBox(IntPtr page,out float l,out float b,out float r,out float t);
    [DllImport(Dll)] static extern void FPDFPage_SetMediaBox(IntPtr page,float l,float b,float r,float t);
    [DllImport(Dll)] static extern void FPDFPage_SetCropBox(IntPtr page,float l,float b,float r,float t);
    [DllImport(Dll)] static extern int FPDFPage_GetRotation(IntPtr page);
    [DllImport(Dll)] static extern void FPDFPage_SetRotation(IntPtr page,int rotation);
    static void LinesAndBoxes(IntPtr source,IntPtr target){
        for(int i=0;i<FPDFPage_CountObjects(source);i++){
            IntPtr obj=FPDFPage_GetObject(source,i);
            if(FPDFPageObj_GetType(obj)!=2)continue;
            int n=FPDFPath_CountSegments(obj);
            if(n<2 || n>20)continue;
            var segs=Enumerable.Range(0,n).Select(j=>FPDFPath_GetPathSegment(obj,j)).ToArray();
            if(segs.Any(s=>s==IntPtr.Zero))continue;
            int curves=segs.Count(s=>FPDFPathSegment_GetType(s)==1);
            if(n>5 && (curves!=12 || FPDFPathSegment_GetClose(segs[n-1])==0))continue;
            float x,y,width;int fill,stroke;Matrix m;uint r,g,b,a;
            if(FPDFPathSegment_GetPoint(segs[0],out x,out y)==0)continue;
            IntPtr line=Required(FPDFPageObj_CreateNewPath(x,y));
            for(int j=1;j<n;j++){
                FPDFPathSegment_GetPoint(segs[j],out x,out y);
                int move=FPDFPathSegment_GetType(segs[j]);
                if(move==1 && j+2<n){
                    float x2,y2,x3,y3;FPDFPathSegment_GetPoint(segs[++j],out x2,out y2);FPDFPathSegment_GetPoint(segs[++j],out x3,out y3);
                    FPDFPath_BezierTo(line,x,y,x2,y2,x3,y3);
                }else if(move==2)FPDFPath_MoveTo(line,x,y);else FPDFPath_LineTo(line,x,y);
                if(FPDFPathSegment_GetClose(segs[j])!=0)FPDFPath_Close(line);
            }
            if(FPDFPath_GetDrawMode(obj,out fill,out stroke)!=0)FPDFPath_SetDrawMode(line,fill,stroke);
            if(FPDFPageObj_GetStrokeWidth(obj,out width)!=0)FPDFPageObj_SetStrokeWidth(line,width);
            if(FPDFPageObj_GetStrokeColor(obj,out r,out g,out b,out a)!=0)FPDFPageObj_SetStrokeColor(line,r,g,b,a);
            if(FPDFPageObj_GetFillColor(obj,out r,out g,out b,out a)!=0)FPDFPageObj_SetFillColor(line,r,g,b,a);
            if(FPDFPageObj_GetMatrix(obj,out m)!=0)FPDFPageObj_Transform(line,m.a,m.b,m.c,m.d,m.e,m.f);
            FPDFPage_InsertObject(target,line);
        }
    }
    static IntPtr LoadLayoutFont(IntPtr doc,string file){
        byte[] bytes=File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),file));return Required(FPDFText_LoadFont(doc,bytes,(uint)bytes.Length,2,1));
    }
    static int LayoutPage(IntPtr doc,IntPtr target,IntPtr source,IntPtr txt,MaskedText plan,int offset,IntPtr regular,IntPtr bold){
        int count=FPDFText_CountChars(txt);var buf=new ushort[Math.Max(0,count)+1];
        int used=count==0?0:FPDFText_GetText(txt,0,count,buf);
        string str=new string(buf.Take(Math.Max(0,used-1)).Select(v=>(char)v).ToArray());
        if(offset+str.Length>plan.Source.Length || String.CompareOrdinal(plan.Source,offset,str,0,str.Length)!=0)throw WordLayout.Changed();
        LinesAndBoxes(source,target);
        for(int start=0;start<str.Length;){
            if(Char.IsWhiteSpace(str[start])){start++;continue;}
            int index=FPDFText_GetCharIndexFromTextIndex(txt,start);
            if(index<0)throw new InvalidDataException("PDF karakter konumları okunamadı.");
            IntPtr original=FPDFText_GetTextObject(txt,index);
            int end=start+1;
            while(end<str.Length && str[end]!='\n' && str[end]!='\r'){
                int k=FPDFText_GetCharIndexFromTextIndex(txt,end);
                if(k<0 || FPDFText_GetTextObject(txt,k)!=original)break;
                end++;
            }
            string safe=plan.Slice(offset+start,end-start);
            if(original!=IntPtr.Zero && FPDFTextObj_GetTextRenderMode(original)!=3 && !String.IsNullOrWhiteSpace(safe)){
                double x,y;
                if(FPDFText_GetCharOrigin(txt,index,out x,out y)==0)throw new InvalidDataException("PDF metninin konumu okunamadı.");
                double angle=FPDFText_GetCharAngle(txt,index),cos=Math.Cos(angle),sin=Math.Sin(angle),extent=0;
                for(int j=start;j<end;j++){
                    double l,r,b,t;int k=FPDFText_GetCharIndexFromTextIndex(txt,j);
                    if(k>=0 && FPDFText_GetCharBox(txt,k,out l,out r,out b,out t)!=0)extent=Math.Max(extent,Math.Max((l-x)*cos,(r-x)*cos)+Math.Max((b-y)*sin,(t-y)*sin));
                }
                float size=(float)Math.Max(1,FPDFText_GetFontSize(txt,index));
                IntPtr ob=Required(FPDFPageObj_CreateTextObj(doc,FPDFText_GetFontWeight(txt,index)>=600?bold:regular,size));
                if(FPDFText_SetText(ob,safe)==0){FPDFPageObj_Destroy(ob);throw new IOException("PDF metni yerleştirilemedi.");}
                uint rr,gg,bb,aa;if(FPDFPageObj_GetFillColor(original,out rr,out gg,out bb,out aa)!=0)FPDFPageObj_SetFillColor(ob,rr,gg,bb,aa);
                float left,bottom,right,top;FPDFPageObj_GetBounds(ob,out left,out bottom,out right,out top);
                double scale=extent>0 && right>0?extent/right:1;
                FPDFPageObj_Transform(ob,cos*scale,sin*scale,-sin,cos,x,y);FPDFPage_InsertObject(target,ob);
            }else if(original==IntPtr.Zero && !String.IsNullOrWhiteSpace(safe))throw new InvalidDataException("PDF içindeki bir metin öğesi konumlandırılamadı.");
            start=end;
        }
        return str.Length;
    }
    internal static void WriteLayout(Stream dest,string path,MaskedText plan){
        byte[] data=File.ReadAllBytes(path);var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
        IntPtr old=IntPtr.Zero,doc=IntPtr.Zero,regular=IntPtr.Zero,bold=IntPtr.Zero;
        try{
            old=Required(FPDF_LoadMemDocument64(pin.AddrOfPinnedObject(),new UIntPtr((uint)data.Length),IntPtr.Zero));
            doc=Required(FPDF_CreateNewDocument());regular=LoadLayoutFont(doc,"arial.ttf");bold=LoadLayoutFont(doc,"arialbd.ttf");
            int offset=0;
            for(int i=0;i<FPDF_GetPageCount(old);i++){
                if(i>0)offset+=Environment.NewLine.Length*2;
                IntPtr src=Required(FPDF_LoadPage(old,i)),dst=IntPtr.Zero,txt=IntPtr.Zero;
                try{
                    float l,b,r,t;if(FPDFPage_GetMediaBox(src,out l,out b,out r,out t)==0)throw new InvalidDataException("PDF sayfa ölçüleri okunamadı.");
                    dst=Required(FPDFPage_New(doc,i,r-l,t-b));FPDFPage_SetMediaBox(dst,l,b,r,t);
                    if(FPDFPage_GetCropBox(src,out l,out b,out r,out t)!=0)FPDFPage_SetCropBox(dst,l,b,r,t);
                    FPDFPage_SetRotation(dst,FPDFPage_GetRotation(src));txt=Required(FPDFText_LoadPage(src));
                    offset+=LayoutPage(doc,dst,src,txt,plan,offset,regular,bold);
                    if(FPDFPage_GenerateContent(dst)==0)throw new IOException("PDF sayfası oluşturulamadı.");
                }finally{if(txt!=IntPtr.Zero)FPDFText_ClosePage(txt);if(dst!=IntPtr.Zero)FPDF_ClosePage(dst);FPDF_ClosePage(src);}
            }
            if(offset!=plan.Source.Length)throw WordLayout.Changed();SaveDocument(doc,dest);
        }finally{if(bold!=IntPtr.Zero)FPDFFont_Close(bold);if(regular!=IntPtr.Zero)FPDFFont_Close(regular);if(doc!=IntPtr.Zero)FPDF_CloseDocument(doc);if(old!=IntPtr.Zero)FPDF_CloseDocument(old);pin.Free();}
    }
}
}

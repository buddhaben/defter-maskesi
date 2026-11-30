using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace Defter {
internal static class Atomic {
    public static void Write(string dest,bool replace,Action<Stream> write) {
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dest)),Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { write(file);file.Flush(true); }
            if(replace) File.Replace(temp,dest,null); else File.Move(temp,dest);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
internal sealed partial class Masks : IDisposable {
    static readonly byte[] context=Encoding.UTF8.GetBytes("DefterMaskesi/Kasa/v1");
    static readonly Regex codes=new Regex(@"(?<![A-Za-z0-9])(?:[0-9]{3}\.)?(?:ALT|TARAF|KIMLIK|BELGE|METIN)-[0-9A-F]{12}-[0-9]{5,}(?![A-Za-z0-9])",RegexOptions.CultureInvariant | RegexOptions.Compiled);
    readonly Dictionary<string,string> forward=new Dictionary<string,string>(StringComparer.Ordinal);
    readonly Dictionary<string,string> reverse=new Dictionary<string,string>(StringComparer.Ordinal);
    readonly string id;
    readonly FileStream lease;
    public readonly string PathName;
    public Masks(string path,bool create) {
        PathName=Path.GetFullPath(path);
        try {
            lease=new FileStream(PathName+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
            if(create) {
                id=Guid.NewGuid().ToString("N").Substring(0,12).ToUpperInvariant();
                Save(false);
            } else {
                byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(PathName),context,DataProtectionScope.CurrentUser);
                try {
                    using(var r=new BinaryReader(new MemoryStream(raw),Encoding.UTF8)) {
                        if(r.ReadString()!="DEFTER1") throw new InvalidDataException("Geçersiz kasa.");
                        id=r.ReadString();
                        int count=r.ReadInt32();
                        for(int i=0;i<count;i++) {
                            string key=r.ReadString(),token=r.ReadString(),original=r.ReadString();
                            forward.Add(key,token);reverse.Add(token,original);
                        }
                    }
                } finally { Array.Clear(raw,0,raw.Length); }
            }
        } catch { Dispose(); throw; }
    }
    string Token(string prefix,string raw) {
        string key=prefix+"\t"+raw;
        string token;
        if(!forward.TryGetValue(key,out token)) {
            token=prefix+"-"+id+"-"+(forward.Count+1).ToString("00000",CultureInfo.InvariantCulture);
            forward.Add(key,token);reverse.Add(token,raw);
        }
        return token;
    }
    public void Save(bool replace) {
        Atomic.Write(PathName,replace,s=>{
            using(var mem=new MemoryStream()) {
                using(var w=new BinaryWriter(mem,Encoding.UTF8,true)) {
                    w.Write("DEFTER1");w.Write(id);w.Write(forward.Count);
                    foreach(var p in forward) { w.Write(p.Key);w.Write(p.Value);w.Write(reverse[p.Value]); }
                }
                byte[] data=mem.GetBuffer();
                byte[] clear=mem.ToArray();
                try { byte[] enc=ProtectedData.Protect(clear,context,DataProtectionScope.CurrentUser);s.Write(enc,0,enc.Length); }
                finally { Array.Clear(data,0,data.Length);Array.Clear(clear,0,clear.Length); }
            }
        });
    }
    public string Reveal(string input,out int found,out int unknown) {
        int ok=0,miss=0;
        string result=codes.Replace(input,m=>{
            string raw;
            if(reverse.TryGetValue(m.Value,out raw)) {ok++;return raw;}
            miss++;return m.Value;
        });
        found=ok;unknown=miss;return result;
    }
    public void Dispose() { if(lease!=null) lease.Dispose(); }
}
internal static class Reports {
    public static string Read(string path) {
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext==".pdf") return LocalPdf.Read(path);
        if(ext==".txt" || ext==".md") {
            try {return File.ReadAllText(path,new UTF8Encoding(false,true));}
            catch(DecoderFallbackException){return File.ReadAllText(path,Encoding.GetEncoding(1254));}
        }
        if(ext==".docx") return WordLayout.Read(path);
        if(ext==".xlsx") {
            var result=new StringBuilder();
            using(Book b=new Book(path)) foreach(var sh in b.Sheets) {
                result.AppendLine(sh.Name);
                foreach(Row row in b.Rows(sh)) result.AppendLine(String.Join("\t",row.Cells.Values.Select(v=>v.Raw)));
                result.AppendLine();
            }
            return result.ToString();
        }
        throw new InvalidDataException("XLSX, DOCX, PDF, TXT veya MD dosyası seçin.");
    }
}
}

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
    sealed class Entry {public string Prefix,Token,Original;}
    static readonly byte[] context=Encoding.UTF8.GetBytes("DefterMaskesi/Kasa/v1");
    // Yapay zekâ kodu küçük harfle ya da farklı bir tire karakteriyle geri yazabilir; ikisi de kabul edilir.
    const string Dash=@"[-‐-―−]";
    static readonly Regex codes=new Regex(@"(?<![0-9])(?:[0-9]{3}\.)?(?:ALT|TARAF|K[Iıİi]ML[Iıİi]K|BELGE|MET[Iıİi]N)"+Dash+"[0-9A-F]{12}"+Dash+"[0-9]{5,}",RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex dashes=new Regex(Dash,RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex spaces=new Regex(@"\s+",RegexOptions.CultureInvariant | RegexOptions.Compiled);
    // forward: yazım farkları giderilmiş anahtar -> kod. entries: kasadaki her kod, oluşturulma sırasıyla.
    readonly Dictionary<string,string> forward=new Dictionary<string,string>(StringComparer.Ordinal);
    readonly Dictionary<string,string> reverse=new Dictionary<string,string>(StringComparer.Ordinal);
    readonly List<Entry> entries=new List<Entry>();
    readonly List<string> phrases=new List<string>();
    string id;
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
                try { Load(raw); } finally { Array.Clear(raw,0,raw.Length); }
            }
        } catch { Dispose(); throw; }
    }
    void Load(byte[] raw) {
        using(var r=new BinaryReader(new MemoryStream(raw),Encoding.UTF8)) {
            if(r.ReadString()!="DEFTER1") throw new InvalidDataException("Geçersiz kasa.");
            id=r.ReadString();
            int count=r.ReadInt32();
            for(int i=0;i<count;i++) {
                string key=r.ReadString(),token=r.ReadString(),original=r.ReadString();
                int tab=key.IndexOf('\t');
                Remember(tab<0?"METIN":key.Substring(0,tab),token,original);
            }
            // 2.3 ve sonrası: kayıtların ardından "her zaman maskele" listesi gelir. Eski kasalarda bu bölüm yoktur.
            if(r.BaseStream.Position<r.BaseStream.Length) {
                int extra=r.ReadInt32();
                for(int i=0;i<extra;i++) AddPhrase(r.ReadString());
            }
        }
    }
    // Aynı değerin farklı yazımları ("ABC Ltd", "ABC LTD", sonda boşluk) tek koda bağlanır.
    static string KeyOf(string prefix,string raw) { return prefix+"\t"+Fold(spaces.Replace(raw.Trim()," ")); }
    void Remember(string prefix,string token,string original) {
        if(reverse.ContainsKey(token)) return;
        reverse.Add(token,original);
        entries.Add(new Entry{Prefix=prefix,Token=token,Original=original});
        string key=KeyOf(prefix,original);
        if(!forward.ContainsKey(key)) forward.Add(key,token);
    }
    string Token(string prefix,string raw) {
        string token;
        if(!forward.TryGetValue(KeyOf(prefix,raw),out token)) {
            token=prefix+"-"+id+"-"+(entries.Count+1).ToString("00000",CultureInfo.InvariantCulture);
            Remember(prefix,token,raw);
        }
        return token;
    }
    public IList<string> Phrases {get{return phrases.AsReadOnly();}}
    public bool AddPhrase(string phrase) {
        string clean=spaces.Replace(phrase.Trim()," "),key=Fold(clean);
        if(clean.Length==0 || phrases.Any(p=>Fold(p)==key)) return false;
        phrases.Add(clean);return true;
    }
    public string RemoveLastPhrase() {
        if(phrases.Count==0) return null;
        string last=phrases[phrases.Count-1];
        phrases.RemoveAt(phrases.Count-1);return last;
    }
    byte[] Serialize() {
        using(var mem=new MemoryStream()) {
            using(var w=new BinaryWriter(mem,Encoding.UTF8,true)) {
                w.Write("DEFTER1");w.Write(id);w.Write(entries.Count);
                // Anahtar eski biçimde (önek + özgün değer) yazılır; böylece 2.2 sürümü de bu kasayı açabilir.
                foreach(Entry e in entries) { w.Write(e.Prefix+"\t"+e.Original);w.Write(e.Token);w.Write(e.Original); }
                w.Write(phrases.Count);
                foreach(string p in phrases) w.Write(p);
            }
            byte[] clear=mem.ToArray(),buffer=mem.GetBuffer();
            Array.Clear(buffer,0,buffer.Length);
            return clear;
        }
    }
    public void Save(bool replace) {
        Atomic.Write(PathName,replace,s=>{
            byte[] clear=Serialize();
            try { byte[] enc=ProtectedData.Protect(clear,context,DataProtectionScope.CurrentUser);s.Write(enc,0,enc.Length); }
            finally { Array.Clear(clear,0,clear.Length); }
        });
    }
    public string Reveal(string input,out int found,out int unknown) {
        int ok=0,miss=0;
        string result=codes.Replace(input,m=>{
            string code=dashes.Replace(Fold(m.Value),"-"),raw;
            if(reverse.TryGetValue(code,out raw)) {ok++;return raw;}
            // "120." ile başlayan eşleşme aslında önünde hesap numarası duran sade bir kod olabilir.
            if(Char.IsDigit(code[0]) && reverse.TryGetValue(code.Substring(4),out raw)) {ok++;return m.Value.Substring(0,4)+raw;}
            miss++;return m.Value;
        });
        found=ok;unknown=miss;return result;
    }
    public void Dispose() { if(lease!=null) lease.Dispose(); }

    // Parolalı yedek: kasa Windows hesabına bağlı olduğu için başka bilgisayara ancak bu yedekle taşınır.
    // Dosya düzeni: "DMYEDEK1" | 16 bayt tuz | 16 bayt IV | AES-256-CBC gövde | 32 bayt HMAC-SHA256.
    static readonly byte[] backupMagic=Encoding.ASCII.GetBytes("DMYEDEK1");
    internal const int BackupRounds=600000;
    internal const int MinPassword=8;
    // Paroladan 32 baytlık ana anahtar türetilir, şifreleme ve doğrulama anahtarları ondan ayrılır.
    // PBKDF2'den doğrudan 64 bayt istemek süreyi ikiye katlar ama saldırganın işini zorlaştırmaz.
    static byte[] Derive(string password,byte[] salt) {
        byte[] master;
        using(var kdf=new Rfc2898DeriveBytes(password,salt,BackupRounds,HashAlgorithmName.SHA256)) master=kdf.GetBytes(32);
        try {
            using(var expand=new HMACSHA256(master))
                return expand.ComputeHash(Encoding.ASCII.GetBytes("DefterMaskesi/yedek/sifreleme")).Concat(expand.ComputeHash(Encoding.ASCII.GetBytes("DefterMaskesi/yedek/dogrulama"))).ToArray();
        } finally { Array.Clear(master,0,master.Length); }
    }
    static Aes Cipher(byte[] keys) {
        var aes=Aes.Create();
        aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;aes.Key=keys.Take(32).ToArray();
        return aes;
    }
    public void ExportBackup(string path,string password) {
        if(password==null || password.Length<MinPassword) throw new InvalidDataException("Parola en az "+MinPassword+" karakter olmalıdır.");
        byte[] clear=Serialize(),salt=new byte[16],keys=null;
        try {
            using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(salt);
            keys=Derive(password,salt);
            using(Aes aes=Cipher(keys))
            using(var mac=new HMACSHA256(keys.Skip(32).ToArray())) {
                aes.GenerateIV();
                byte[] body;
                using(var enc=aes.CreateEncryptor()) body=enc.TransformFinalBlock(clear,0,clear.Length);
                byte[] head=backupMagic.Concat(salt).Concat(aes.IV).ToArray();
                mac.TransformBlock(head,0,head.Length,null,0);mac.TransformFinalBlock(body,0,body.Length);
                byte[] tag=mac.Hash;
                Atomic.Write(path,false,s=>{s.Write(head,0,head.Length);s.Write(body,0,body.Length);s.Write(tag,0,tag.Length);});
            }
        } finally { Array.Clear(clear,0,clear.Length);if(keys!=null) Array.Clear(keys,0,keys.Length); }
    }
    public static void Restore(string backup,string password,string dest) {
        byte[] all=File.ReadAllBytes(backup);
        int head=backupMagic.Length+32;
        if(all.Length<head+16+32 || !backupMagic.SequenceEqual(all.Take(backupMagic.Length))) throw new InvalidDataException("Bu dosya bir Defter Maskesi kasa yedeği değil.");
        byte[] keys=Derive(password??"",all.Skip(backupMagic.Length).Take(16).ToArray()),clear=null;
        try {
            using(var mac=new HMACSHA256(keys.Skip(32).ToArray())) {
                byte[] tag=mac.ComputeHash(all,0,all.Length-32);
                int diff=0;
                for(int i=0;i<tag.Length;i++) diff|=tag[i]^all[all.Length-32+i];
                if(diff!=0) throw new InvalidDataException("Parola yanlış ya da yedek dosyası bozuk.");
            }
            using(Aes aes=Cipher(keys)) {
                aes.IV=all.Skip(backupMagic.Length+16).Take(16).ToArray();
                using(var dec=aes.CreateDecryptor()) clear=dec.TransformFinalBlock(all,head,all.Length-head-32);
            }
            using(var r=new BinaryReader(new MemoryStream(clear),Encoding.UTF8)) if(r.ReadString()!="DEFTER1") throw new InvalidDataException("Geçersiz kasa yedeği.");
            byte[] plain=clear;
            Atomic.Write(dest,false,s=>{byte[] enc=ProtectedData.Protect(plain,context,DataProtectionScope.CurrentUser);s.Write(enc,0,enc.Length);});
        } finally { Array.Clear(keys,0,keys.Length);if(clear!=null) Array.Clear(clear,0,clear.Length); }
    }
}
internal static class Reports {
    public static string Read(string path) {
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext==".pdf") return LocalPdf.Read(path);
        if(ext==".txt" || ext==".md" || ext==".csv") {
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
        throw new InvalidDataException("XLSX, CSV, DOCX, PDF, TXT veya MD dosyası seçin.");
    }
}
}

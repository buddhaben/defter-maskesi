# Defter Maskesi by TaxLabs

Defter Maskesi, muhasebe tabloları ve belgeler üzerinde yerel maskeleme yapan bir Windows masaüstü uygulamasıdır. Aynı firma kasası, yapay zekâ yanıtında geçen kodları özgün değerlere çevirmek için kullanılır.

## Windows için indir

[Son sürümün Windows ZIP paketini indir](https://github.com/buddhaben/defter-maskesi/releases/latest/download/DefterMaskesi-TaxLabs-Windows.zip), klasöre çıkar ve içindeki `DefterMaskesi.exe` dosyasını çalıştır. Uygulamada güncelleme bildirimlerini kullanmak için **Hakkında ve yardım** bölümündeki yayın deposuna `buddhaben/defter-maskesi` yaz.

## Derleme

64 bit Windows ve .NET Framework 4.8 ile, kaynak klasöründe PowerShell üzerinden çalıştırın.

```powershell
.\build.ps1
.\bin\DefterMaskesi.exe
```

Dağıtım için `bin` klasörünün tamamını birlikte taşıyın. PDF işleme motoru PDFium 153.0.7999.0 ve bileşenlerinin bildirimleri `vendor/PDFium-licenses` altında bulunur. Derleme, paketteki PDFium ikilisini kullanır.

## Kullanım

1. Firma için bir kasa oluşturun veya aynı Windows hesabında mevcut kasayı açın. Eşleştirmeler Windows DPAPI ile şifrelenir. Eski Defter Maskesi kasaları da açılabilir. Aynı kasa aynı anda tek pencerede açılır.
2. **Dosya maskele** ekranına bir belge bırakın. Excel dosyalarında sütun kurallarını, çıktı başlıklarını ve ilk on veri satırını inceleyin. Görünür sayfalar işlenir, gizli satır ve sütunlar atlanır. Formüllerde kayıtlı sonuç kullanılır.
3. Word, metin içeren PDF, TXT ve Markdown dosyalarında otomatik eşleşmeleri önizleyin. Uygulama Türk IBAN'ı, e-posta, belirli telefon biçimleri ve 10–11 haneli sayı kalıplarını arar. Kişi adı, firma unvanı, adres ve diğer hassas ifadeleri kaynak metinde seçip **Seçili ifadeyi maskele** düğmesine basın. Seçim metindeki tekrarlarına da uygulanır.
4. Excel kopyaları XLSX, metin belgeleri TXT, DOCX veya PDF olarak kaydedilir. Aynı biçimde kayıtta Excel'in hücre yerleşimi, birleşimleri, satır yükseklikleri, sütun genişlikleri ve desteklenen biçimleri korunur. Word'de ana gövdenin paragraf, tablo ve bölüm düzeni, PDF'de sayfa ölçüleri, metnin konumu ve temel çizgiler yeniden oluşturulur. Uzun kodlar, yazı tipleri ve karmaşık tasarımlar görünümü değiştirebilir. Kaynak görseller, ekler, Word üst/alt bilgileri ve etkin içerikler aktarılmaz. Taranmış PDF sayfaları önce OCR gerektirir.
5. **Rapor çözümle** ekranına yapay zekâ yanıtını yapıştırın veya rapor dosyasını açın. Kodların raporda aynen yazılması gerekir. Çözümlenen metni kopyalayabilir veya TXT, DOCX ya da PDF olarak kaydedebilirsiniz.

Kasa ve gerçek belgeler yerelde kalır. Kaynak kodunu paylaşırken kasa dosyalarını, muhasebe verilerini ve çözümlenmiş raporları depo dışında tutun. Paylaşmadan önce maskeli kopyadaki metinleri, tarihleri ve tutarları inceleyin.

## Çalışmalar ve kayıt adları

**+ Yeni çalışma** veya **Ctrl+N**, açık belgelerin ayarlarını koruyarak aynı kasada ayrı bir çalışma açar. **Açık çalışmalar** listesinden önceki belgeye dönebilirsiniz. Çalışmalar oturum boyunca tutulur. Maskeli kopyaların ve çözümlenmiş raporların önerilen dosya adlarında yerel tarih ve üç haneli günlük sıra bulunur. Örneğin `Maskeli_2026-12-01_001.xlsx`. Sıra hedef klasördeki mevcut tarihli çıktı adlarına göre belirlenir. Elle farklı bir ad da girebilirsiniz.

## Hakkında ve güncellemeler

**Hakkında ve yardım** içinde kısa kullanım kılavuzu ile güncelleme ayarları bulunur. Yayıncının herkese açık GitHub depo adresini girin. İsteğe bağlı açılış denetimi veya **Şimdi denetle** düğmesi GitHub Releases üzerindeki son kararlı sürümü sorgular. Sürüm etiketini `v2.2.1` gibi verin. Yeni bir GitHub Release yayımlandığında sürüm sayfası kullanıcıya sunulur. Denetim, muhasebe belgelerini veya kasayı göndermez.

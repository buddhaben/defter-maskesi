# Defter Maskesi by TaxLabs

Defter Maskesi, muhasebe tabloları ve belgeler üzerinde yerel maskeleme yapan bir Windows masaüstü uygulamasıdır. Aynı firma kasası, yapay zekâ yanıtında geçen kodları özgün değerlere çevirmek için kullanılır.

TaxLabs: [aligntally.com](https://aligntally.com)

## Windows için indir

[Son sürümün Windows ZIP paketini indir](https://github.com/buddhaben/defter-maskesi/releases/latest/download/DefterMaskesi-TaxLabs-Windows.zip), klasöre çıkar ve içindeki `DefterMaskesi.exe` dosyasını çalıştır. Yeni sürümlerden haberdar olmak için **Hakkında ve yardım** bölümünde **Uygulama açıldığında güncellemeleri denetle** kutusunu işaretleyip **Ayarları kaydet**'e bas; yayın deposu hazır gelir.

## Derleme

64 bit Windows ve .NET Framework 4.8 ile, kaynak klasöründe PowerShell üzerinden çalıştırın.

```powershell
.\build.ps1
.\bin\DefterMaskesi.exe
```

Testleri çalıştırmak için:

```powershell
.\test.ps1
```

Testler örnek bir mizan, Word, PDF ve metin belgesi üretir, maskeler ve çıktıda gerçek değer kalmadığını, çözümlemenin özgün metni geri verdiğini denetler. Maskeleme kurallarına dokunan her değişiklikten sonra çalıştırın. Aynı testler GitHub Actions üzerinde her gönderimde çalışır ve ZIP paketi ile SHA-256 özetini üretir.

Dağıtım için `bin` klasörünün tamamını birlikte taşıyın. PDF işleme motoru PDFium 153.0.7999.0 ve bileşenlerinin bildirimleri `vendor/PDFium-licenses` altında bulunur. Derleme, paketteki PDFium ikilisini kullanır.

## Kullanım

1. Firma için bir kasa oluşturun veya aynı Windows hesabında mevcut kasayı açın. Eşleştirmeler Windows DPAPI ile şifrelenir. Eski Defter Maskesi kasaları da açılabilir. Aynı kasa aynı anda tek pencerede açılır. Kasa Windows hesabına bağlı olduğu için bilgisayar değişirse ya da Windows yeniden kurulursa açılamaz; **Yedekle** düğmesiyle parolalı yedek alın ve başka bilgisayarda **Yedekten yükle** ile açın. Parola unutulursa yedek açılamaz.
2. **Dosya maskele** ekranına bir belge bırakın. Excel dosyalarında sütun kurallarını, çıktı başlıklarını ve ilk on veri satırını inceleyin. Görünür sayfalar işlenir, gizli satır ve sütunlar atlanır. Formüllerde kayıtlı sonuç kullanılır. CSV dosyaları da aynı ekranda, tek sayfalı bir tablo olarak açılır: ayraç (noktalı virgül, virgül, sekme veya dikey çizgi) ve kodlama (UTF-8 veya Windows-1254) kendiliğinden tanınır.
3. Word, metin içeren PDF, TXT ve Markdown dosyalarında otomatik eşleşmeleri önizleyin. Uygulama Türk IBAN'ı, e-posta, 0 veya +90 ile başlayan cep, sabit ve 0850 telefonları ile 10–26 haneli bitişik sayıları (VKN, TCKN, MERSİS, kart ve hesap numarası) arar. Kişi adı, firma unvanı ve adres otomatik tanınmaz; bunları kaynak metinde seçip **Seçili ifadeyi maskele** düğmesine basın. Seçilen ifade kasaya kaydedilir ve aynı kasayla açılan sonraki belgelerde kendiliğinden maskelenir. Büyük/küçük harf farkı (İ/i, I/ı dahil), ek almış yazımlar ve satıra bölünmüş adlar da yakalanır; ifade bir kelimenin ortasında aranmaz. **Son ifadeyi çıkar** en son eklenen ifadeyi listeden siler. Aynı değerin farklı yazımları tek kod alır ve çözümlemede ilk görülen yazımla geri gelir.
4. Excel kopyaları XLSX, CSV kopyaları CSV veya XLSX, metin belgeleri TXT, DOCX veya PDF olarak kaydedilir. Maskeli CSV noktalı virgül ayraçlı UTF-8 olarak yazılır; başlığın üstündeki satırlar aktarılmaz ve tutarlar metin olarak kalır. Aynı biçimde kayıtta Excel'in hücre yerleşimi, birleşimleri, satır yükseklikleri, sütun genişlikleri ve desteklenen biçimleri korunur. Word'de ana gövdenin paragraf, tablo ve bölüm düzeni, PDF'de sayfa ölçüleri, metnin konumu ve temel çizgiler yeniden oluşturulur. Uzun kodlar, yazı tipleri ve karmaşık tasarımlar görünümü değiştirebilir. Kaynak görseller, ekler, Word üst/alt bilgileri ve etkin içerikler aktarılmaz. Taranmış PDF sayfaları önce OCR gerektirir.
5. **Rapor çözümle** ekranına yapay zekâ yanıtını yapıştırın veya rapor dosyasını açın. Kodların raporda yer alması gerekir; küçük harfe çevrilmiş, farklı tire karakteriyle yazılmış ya da ek almış kodlar da çözülür. Çözümlenen metni kopyalayabilir veya TXT, DOCX ya da PDF olarak kaydedebilirsiniz.

Kasa ve gerçek belgeler yerelde kalır. Kaynak kodunu paylaşırken kasa dosyalarını, muhasebe verilerini ve çözümlenmiş raporları depo dışında tutun. Paylaşmadan önce maskeli kopyadaki metinleri, tarihleri ve tutarları inceleyin.

## Çalışmalar ve kayıt adları

**+ Yeni çalışma** veya **Ctrl+N**, açık belgelerin ayarlarını koruyarak aynı kasada ayrı bir çalışma açar. **Açık çalışmalar** listesinden önceki belgeye dönebilirsiniz. Çalışmalar oturum boyunca tutulur. Maskeli kopyaların ve çözümlenmiş raporların önerilen dosya adlarında yerel tarih ve üç haneli günlük sıra bulunur. Örneğin `Maskeli_2026-12-01_001.xlsx`. Sıra hedef klasördeki mevcut tarihli çıktı adlarına göre belirlenir. Elle farklı bir ad da girebilirsiniz.

## Hakkında ve güncellemeler

**Hakkında ve yardım** içinde kısa kullanım kılavuzu ile güncelleme ayarları bulunur. Yayın deposu `buddhaben/defter-maskesi` olarak hazır gelir; kendi derlemenizi dağıtıyorsanız kendi herkese açık GitHub deponuzla değiştirin. Açılış denetimi siz işaretlemedikçe kapalıdır, yani uygulama kendiliğinden internete bağlanmaz. İsteğe bağlı açılış denetimi veya **Şimdi denetle** düğmesi GitHub Releases üzerindeki son kararlı sürümü sorgular. Sürüm etiketini `v2.2.1` gibi verin. Yeni bir GitHub Release yayımlandığında sürüm sayfası kullanıcıya sunulur. Denetim, muhasebe belgelerini veya kasayı göndermez.

## Lisans

Defter Maskesi [MIT lisansı](LICENSE) ile dağıtılır: ücretsiz kullanılabilir, değiştirilebilir ve yeniden dağıtılabilir; yazılım hiçbir garanti verilmeden sunulur. Maskeli kopyayı paylaşmadan önce denetlemek kullanıcının sorumluluğundadır. Pakete dahil PDFium ve bileşenleri kendi lisanslarına tabidir; metinleri `vendor/PDFium-licenses` altındadır.

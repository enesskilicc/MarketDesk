# MarketDesk

Windows için sade market kasası: barkodla satış, nakit/kart tahsilat, stok takibi, Excel'den ürün yükleme, otomatik gün sonu ve satış istatistikleri. .NET 10 WinForms ve PostgreSQL ile çalışır.

## Özellikler

**Giriş**
- Uygulama her açılışta kasa şifresini sorar. Şifre veritabanında PBKDF2 (SHA-256) ile özetlenmiş olarak saklanır, düz metin tutulmaz.
- İlk açılışta şifre belirlenir; giriş ekranındaki **Şifreyi değiştir** ile değiştirilebilir.

**Satış**
- Barkodu okutun veya ürün adını yazın, Enter ile sepete eklensin. Arama Türkçe karakterlere duyarsızdır (`sut` → *Süt*).
- `3*barkod` yazarak tek seferde 3 adet ekleyin.
- Son 30 günün en çok satan ürünleri **Sık satılanlar** kutucuklarında; barkodsuz ürünler (ekmek, simit) tek tıkla eklenir.
- Sepette her satırda **− / +** ve **×** düğmeleri, toplam ve adet özeti.
- **Nakit** ödemede alınan tutarı girin (veya hazır tutarlardan seçin), para üstü anında hesaplanır.
- **Kart / POS** ödemesinde POS cihazından çekim sonrası tek tıkla onay.
- Kayıtlı olmayan bir barkod okutulursa ürün hemen tanımlanıp sepete eklenir.
- Stok yetersizse satıştan çıkmadan stok girişi yapılabilir.
- Satış tamamlanınca satış numarası ve para üstü sepetin altında görünür; **Son fişi yazdır** ile bilgi fişi basılabilir.
- **İndirim**: Sepete tutar (₺) ya da yüzde (%5, %10…) olarak indirim uygulanır.
- **Beklet**: Parası eksik müşterinin sepeti bekletilir, sıradaki müşteriye satış yapılır; bekleyen sepete tek tıkla dönülür.
- **Veresiye** (F4): Satış seçilen müşterinin hesabına borç olarak yazılır; yeni müşteri bu ekrandan da eklenebilir.

**Ürünler ve Stok**
- Ürün çeşidi, stok değeri, azalan ve tükenen ürün özet kartları (kartlara tıklayınca liste filtrelenir).
- **Stok girişi** (gelen malı ekler), **Sayım** (raftaki adedi kaydeder, farkı gösterir), **Düzenle**, **Sil**.
- Silinen ürün listeden kalkar; geçmiş satışlar ve raporlar korunur, barkodu yeni ürüne verilebilir.
- Stok girişleri ve sayımlar ayrı tablolarda iz kaydı olarak tutulur.
- **Excel'den yükle**: `.xlsx` veya `.csv` dosyasıyla toplu ürün ekleme/güncelleme. Sütunlar: *Ürün adı* ve *Satış fiyatı* zorunlu, *Barkod* ve *Stok* isteğe bağlı. Barkodu (barkod yoksa adı) aynı olan ürünler güncellenir, diğerleri yeni ürün olur. Yüklemeden önce önizleme yeni / güncellenecek / değişmeyen / hatalı satırları gösterir; hatalı satırlar atlanır. Mevcut ürünlerin stoğu yalnızca istenirse (sayım olarak) değiştirilir.
- Aynı pencereden mevcut ürün listesi (veya boş şablon) Excel dosyası olarak indirilebilir; düzenleyip geri yüklemek toplu fiyat güncellemenin en kolay yoludur.
- İsteğe bağlı **alış fiyatı**: Girilirse ürün formunda birim kâr ve marj, raporlarda brüt kâr gösterilir. Satış anındaki alış fiyatı satış kaydına işlenir; sonradan değişse de geçmiş kâr bozulmaz.
- **Sipariş listesi**: Azalan, tükenen ve son 30 günün satış hızına göre 7 gün içinde bitecek ürünler, 14 günlük önerilen sipariş adediyle Excel dosyasına aktarılır.

**Veresiye defteri**
- Müşteri listesi, toplam alacak, borçlu müşteri sayısı, bu ayki veresiye satış ve tahsilatlar.
- Müşteriye çift tıklayınca hesap dökümü (borç, ödeme, bakiye) açılır; yazdırılabilir.
- **Tahsilat al**: Nakit veya kartla tam ya da kısmi ödeme. İptal edilen veresiye satışı müşterinin borcundan düşer.

**Raporlar** (yan menüde üç alt bölüm)
- *Satış raporu*: Bugün, Dün, Bu hafta, Bu ay, Geçen ay.
- Toplam ciro (önceki döneme göre değişimle), brüt kâr ve marj, nakit, kart ve veresiye payları.
- Saatlik / günlük satış grafiği.
- En çok satanlar ve satış geçmişi. Satışa çift tıklayınca fiş ayrıntısı açılır; buradan satış iptal edilebilir, ürünler stoğa geri eklenir.
- Excel ile açılabilen CSV dışa aktarma.
- *İstatistikler* (son 7 / 30 / 90 gün, bu yıl): günlük ortalama ciro, en iyi gün, brüt kâr, sepet başına ürün, iptal oranı, en çok satanlar, en çok ciro ve en çok kâr getirenler, saatlere ve haftanın günlerine göre satış, satış hızına göre yakında tükenecek ürünler, hiç satılmayan ürünler, ödeme türü dağılımı.
- *Gün sonları*: Her gece 00:00'da günün gün sonu (Z raporu benzeri özet: satış/iptal adedi, satılan ürün, nakit, kart, veresiye, indirim, toplam, veresiye tahsilatı, kasadaki nakit, brüt kâr, ürün bazında satışlar) otomatik alınır. Uygulama gece kapalıysa ilk açılışta eksik günlerin hepsi tamamlanır. Kayda çift tıklayınca fiş görünümü açılır ve 80 mm fiş yazıcısına ya da normal yazıcıya basılabilir; liste CSV olarak dışa aktarılabilir. Yazdırılan fişler bilgi fişidir, mali değeri yoktur.

### Klavye kısayolları

| Tuş | İşlem |
| --- | --- |
| Enter | Okutulan / seçili ürünü sepete ekle |
| ↓ ↑ | Ürün listesinde gezin |
| F2 | Nakit ödeme |
| F3 | Kart / POS ödeme |
| F4 | Veresiyeye yaz |
| + / − | Seçili sepet satırının adedini değiştir (arama kutusu boşken) |
| Delete | Seçili sepet satırını sil (arama kutusu boşken) |
| Esc | Arama kutusunu temizle, diyaloğu kapat |
| F1 | Arama kutusuna dön |
| Ctrl+N | Yeni ürün (Ürünler ekranında) |

## Kurulum

1. Windows'a .NET 10 Desktop Runtime ve PostgreSQL kurun. Kaynak koddan çalıştırmak için .NET 10 SDK gerekir.
2. MarketDesk'i açın. İlk açılışta bağlantı penceresi gelir; sunucu, port, veritabanı, kullanıcı ve şifreyi girin. Veritabanı yoksa (kullanıcının yetkisi varsa) otomatik oluşturulur, tablolar ilk açılışta kurulur ve eski sürüm veritabanları otomatik güncellenir.
3. Bağlantı `%LOCALAPPDATA%\MarketDesk\connection.txt` dosyasına kaydedilir. Değiştirmek için bu dosyayı silin; uygulama bir sonraki açılışta bağlantı penceresini tekrar gösterir. Veritabanına ulaşılamazsa pencere kendiliğinden açılır.
4. Ardından kasa şifresini belirleyin. Şifre unutulursa veritabanında `DELETE FROM settings WHERE key = 'password';` çalıştırın; bir sonraki açılışta yeni şifre sorulur.

İsterseniz bağlantıyı ortam değişkeniyle de verebilirsiniz (bu, kayıtlı ayardan önceliklidir). MarketDesk.exe yanındaki `connection.txt` dosyası da desteklenir. Bu dosyaları Git'e eklemeyin.

~~~powershell
$env:MARKETDESK_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=marketdesk;Username=marketdesk;Password=YOUR_PASSWORD;Timeout=5'
dotnet run --project MarketDesk.csproj
~~~

Dağıtım klasörünü oluşturmak için:

~~~powershell
dotnet publish MarketDesk.csproj -c Release -o publish
~~~

## Entegrasyon testi

Test için ayrı ve boş bir PostgreSQL veritabanı kullanın. Test ürün ve satış kayıtları oluşturur ve WinForms ekranlarını açtığı için etkileşimli bir Windows oturumu gerektirir.

~~~powershell
$env:MARKETDESK_TEST_CONNECTION = 'Host=127.0.0.1;Database=marketdesk_test;Username=marketdesk;Password=YOUR_PASSWORD'
dotnet build MarketDesk.csproj
$result = Join-Path $env:TEMP 'marketdesk-test-result.txt'
$test = Start-Process .\bin\Debug\net10.0-windows\MarketDesk.exe -ArgumentList "--integration-test `"$result`"" -PassThru -Wait
Get-Content -LiteralPath $result
if ($test.ExitCode -ne 0) { throw 'MarketDesk integration test failed.' }
~~~

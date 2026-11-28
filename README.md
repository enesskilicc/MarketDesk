# MarketDesk

Windows için sade ve modern market kasası: barkodla satış, nakit/kart tahsilat, stok takibi ve satış raporları. .NET 10 WinForms ve PostgreSQL ile çalışır.

## Özellikler

**Satış**
- Barkodu okutun veya ürün adını yazın, Enter ile sepete eklensin. Arama Türkçe karakterlere duyarsızdır (`sut` → *Süt*).
- `3*barkod` yazarak tek seferde 3 adet ekleyin.
- Son 30 günün en çok satan ürünleri **Sık satılanlar** kutucuklarında; barkodsuz ürünler (ekmek, simit) tek tıkla eklenir.
- Sepette her satırda **− / +** ve **×** düğmeleri, toplam ve adet özeti.
- **Nakit** ödemede alınan tutarı girin (veya hazır tutarlardan seçin), para üstü anında hesaplanır.
- **Kart / POS** ödemesinde POS cihazından çekim sonrası tek tıkla onay.
- Kayıtlı olmayan bir barkod okutulursa ürün hemen tanımlanıp sepete eklenir.
- Stok yetersizse satıştan çıkmadan stok girişi yapılabilir.
- Satış tamamlanınca satış numarası ve para üstü sepetin altında görünür.

**Ürünler ve Stok**
- Ürün çeşidi, stok değeri, azalan ve tükenen ürün özet kartları (kartlara tıklayınca liste filtrelenir).
- **Stok girişi** (gelen malı ekler), **Sayım** (raftaki adedi kaydeder, farkı gösterir), **Düzenle**, **Sil**.
- Silinen ürün listeden kalkar; geçmiş satışlar ve raporlar korunur, barkodu yeni ürüne verilebilir.
- Stok girişleri ve sayımlar ayrı tablolarda iz kaydı olarak tutulur.

**Raporlar**
- Bugün, Dün, Bu hafta, Bu ay, Geçen ay.
- Toplam ciro (önceki döneme göre değişimle), nakit ve kart payı, ortalama sepet.
- Saatlik / günlük satış grafiği.
- En çok satanlar ve satış geçmişi. Satışa çift tıklayınca fiş ayrıntısı açılır; buradan satış iptal edilebilir, ürünler stoğa geri eklenir.
- Excel ile açılabilen CSV dışa aktarma.

### Klavye kısayolları

| Tuş | İşlem |
| --- | --- |
| Enter | Okutulan / seçili ürünü sepete ekle |
| ↓ ↑ | Ürün listesinde gezin |
| F2 | Nakit ödeme |
| F3 | Kart / POS ödeme |
| + / − | Seçili sepet satırının adedini değiştir (arama kutusu boşken) |
| Delete | Seçili sepet satırını sil (arama kutusu boşken) |
| Esc | Arama kutusunu temizle, diyaloğu kapat |
| F1 | Arama kutusuna dön |
| Ctrl+N | Yeni ürün (Ürünler ekranında) |

## Kurulum

1. Windows'a .NET 10 Desktop Runtime ve PostgreSQL kurun. Kaynak koddan çalıştırmak için .NET 10 SDK gerekir.
2. MarketDesk'i açın. İlk açılışta bağlantı penceresi gelir; sunucu, port, veritabanı, kullanıcı ve şifreyi girin. Veritabanı yoksa (kullanıcının yetkisi varsa) otomatik oluşturulur, tablolar ilk açılışta kurulur ve eski sürüm veritabanları otomatik güncellenir.
3. Bağlantı `%LOCALAPPDATA%\MarketDesk\connection.txt` dosyasına kaydedilir. Sonradan değiştirmek için sol alttaki **Bağlantı ayarları**'nı kullanın.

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

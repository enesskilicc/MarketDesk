# MarketDesk

Windows için market kasası, stok sayımı ve satış raporları. .NET 10 WinForms ve PostgreSQL ile çalışır.

## Kurulum

1. Windows'a .NET 10 Desktop Runtime ve PostgreSQL kurun. Kaynak koddan çalıştırmak için .NET 10 SDK gerekir.
2. PostgreSQL'de uygulamaya özel bir kullanıcı ve boş bir veritabanı oluşturun. Kullanıcının veritabanında tablo oluşturma yetkisi olmalıdır. Uygulama tabloları ilk açılışta oluşturur.
3. Aşağıdaki örneği kendi bağlantı bilgilerinizle düzenleyin. PowerShell üzerinden çalıştırabilir veya bağlantı metnini yayımlanan MarketDesk.exe dosyasının yanındaki connection.txt dosyasına yazabilirsiniz. Bu dosyayı Git'e eklemeyin.

~~~powershell
$env:MARKETDESK_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=marketdesk;Username=marketdesk;Password=YOUR_PASSWORD;Timeout=5'
dotnet run --project MarketDesk.csproj
~~~

Dağıtım klasörünü oluşturmak için:

~~~powershell
dotnet publish MarketDesk.csproj -c Release -o publish
~~~

## Kullanım

- **Ürünler ve Stok** bölümünde ürün, fiyat, isteğe bağlı barkod ve başlangıç adedini girin. Fiziksel sayımdan sonra **Stok sayımı** ile yeni toplam adedi kaydedin.
- **Satış** ekranında ürüne çift tıklayın veya arama alanına barkodu girip Enter'a basın. Sepeti kontrol edin, ödemeyi alın ve **Nakit** veya **Kart / POS** ile kaydı onaylayın. Kart tahsilatı harici POS cihazında yapılır. Satış onaylanınca stok otomatik azalır.
- **Raporlar** bölümünde bugün, bu hafta veya bu ay için işlem sayısını, nakit ve kart tutarlarını ve satış adedine göre ürün sıralamasını görün. Haftalık dönem Türkiye saatine göre pazartesi başlar. **Güncel stok** sekmesi mevcut adetleri gösterir.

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

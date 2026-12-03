# Oto19

Oto19, otomotiv yedek parça kataloğunu ve sipariş taleplerini yönetmek için hazırlanmış bir ASP.NET Core MVC uygulamasıdır. Veriler PostgreSQL'de tutulur.

[Canlı site](https://oto19-web-production.up.railway.app/)

## Özellikler

- Marka, OEM kodu ve araç modeline göre parça arama ve filtreleme
- Sipariş listesi, sipariş talebi ve bayi başvuru formu
- Ürün, stok, görsel, sipariş ve site ayarları için yönetim paneli

## Yerel kurulum

.NET 10 SDK ve çalışan bir PostgreSQL sunucusu gerekir.

1. PostgreSQL'de boş bir veritabanı oluştur.
2. `.env.example` dosyasını `.env` olarak kopyala ve kendi `DATABASE_URL` ile `ADMIN_PASSWORD` değerlerini gir. Visual Studio kullanıyorsan bu değerleri **Manage User Secrets** ile de tanımlayabilirsin.
3. Proje klasöründe `dotnet run --project oto19web.csproj --launch-profile http` komutunu çalıştır. Visual Studio'da `oto19web.slnx` dosyasını `http` profiliyle açabilirsin.

Site `http://localhost:3000`, yönetici girişi `http://localhost:3000/admin/giris` adresinde açılır. Uygulama ilk açılışta gerekli tabloları otomatik oluşturur. Boş veritabanıyla katalog boş başlar. Ürünleri yönetim panelinden ekleyebilirsin.

## Proje yapısı

- `Controllers` web isteklerini ve yönetim işlemlerini işler.
- `Views` Razor sayfalarını, `wwwroot` arayüz kaynaklarını içerir.
- `Data/Store.cs` Dapper ve Npgsql ile PostgreSQL'e erişir.
- `Dockerfile` projeyi derleyip pakete dönüştürür. Canlı ortamda bağlantı bilgileri Railway değişkenlerinde tutulur.

`/saglik` uygulamanın PostgreSQL bağlantısını kontrol eder.

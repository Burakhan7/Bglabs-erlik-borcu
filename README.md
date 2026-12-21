# Erlik Borcu

Erlik Borcu, BG Labs'in geliştirdiği, sunucu otoriteli bir Unity oyunudur. Oyun kuralları
Unity'den bağımsız, deterministik bir C# çekirdeğinde (`ErlikBorcu.Core`) yaşar; aynı çekirdeği
hem istemci (tahmin/gösterim için) hem de sunucu (karar için) kullanır. Son sözü her zaman sunucu
söyler: istemci yalnızca niyet gönderir, sonucu sunucu hesaplar.

## Klasör yapısı

```
.
├── ErlikBorcu.sln              # Tüm .NET projelerini içeren çözüm
├── global.json                 # .NET SDK sürümü (8.0+, daha yenisine izin verir)
├── core/
│   ├── ErlikBorcu.Core/        # netstandard2.1 — deterministik oyun kuralları (Unity de kullanır)
│   └── ErlikBorcu.Core.Tests/  # xUnit testleri (net8.0)
├── server/
│   ├── ErlikBorcu.Api/             # ASP.NET Core giriş noktası (net8.0)
│   ├── ErlikBorcu.Application/     # Kullanım senaryoları, port arayüzleri
│   ├── ErlikBorcu.Domain/          # Sunucu tarafı alan modeli
│   ├── ErlikBorcu.Infrastructure/  # Veritabanı, dış servisler (Application portlarını uygular)
│   └── ErlikBorcu.Api.Tests/       # /health testleri (Docker isteyenler Category=Docker)
├── client/                     # Unity 6 LTS istemcisi (2D URP)
├── content/
│   └── sheets/                 # Tasarım CSV'leri (F0-06)
└── ops/                        # docker-compose ve işletim dosyaları
```

### Bağımlılık yönü

```
Api ──► Application ──► Domain
          ▲
Infrastructure ◄── Api (yalnızca servis kaydı)
(hepsi) ──► Core        Core ──► (hiçbir şey)
```

- `Api` → `Application` → `Domain`; `Infrastructure` → `Application`.
- `Api` → `Infrastructure` yalnızca başlangıçtaki `AddInfrastructure` çağrısı içindir.
- Her proje `Core`'u kullanabilir; `Core` hiçbir projeye ve Unity'ye bağlı değildir.

## Derleme ve test

Gereken: [.NET SDK 8.0](https://dotnet.microsoft.com/download) veya daha yenisi
(testler net8.0 çalışma zamanında koşar).

```bash
dotnet build      # tüm çözümü derler
dotnet test --filter "Category!=Docker"   # Docker gerektirmeyen testler (CI da bunu koşar)
```

## Yerel ortamı çalıştır

Gereken: çalışan [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```bash
cp ops/.env.example ops/.env      # sonra ops/.env içindeki şifreyi değiştir
docker compose -f ops/docker-compose.yml up --build
```

API, PostgreSQL ve Redis birlikte kalkar; portlar yalnızca `127.0.0.1`'e açılır. Başka bir uçbirimde:

```bash
curl -i http://localhost:8080/health      # ikisi de ayaktaysa 200, biri düşükse 503
dotnet test --filter "Category=Docker"    # ayaktaki ortama karşı entegrasyon testi
docker compose -f ops/docker-compose.yml down      # durdurur; veriyi de silmek için: down -v
```

- Port doluysa (ör. bilgisayarda kurulu PostgreSQL 5432'yi kullanıyorsa) `ops/.env` içindeki
  `POSTGRES_PORT`, `REDIS_PORT` veya `API_PORT` değerini değiştir. API portu değişirse testte
  `ERLIK_API_URL` ortam değişkenini ayarla.
- PostgreSQL şifresi yalnızca ilk kurulumda okunur; sonradan değiştirirsen `down -v` ile veriyi sıfırla.
- API'yi Docker dışında `dotnet run` ile çalıştırmak için `ConnectionStrings__Postgres` ve
  `ConnectionStrings__Redis` ortam değişkenleri gerekir.

## Unity istemcisi (client/)

Unity Hub'da `client/` klasörünü ekle; editör sürümü `client/ProjectSettings/ProjectVersion.txt`
içindedir (6000.7 LTS). Pixel Perfect Camera, Universal RP paketinin içindedir; ayrı paket gerekmez.

- Karo boyutu 32 px (32 PPU).
- `Assets/Scenes/TestPortrait.unity`: dikey (mobil), 360×640 referans çözünürlük.
- `Assets/Scenes/TestLandscape.unity`: yatay (PC), 640×360 referans çözünürlük.

Unity, `ErlikBorcu.Core`'u `client/Assets/Plugins/ErlikBorcu/` altındaki DLL'den kullanır ve bu DLL
depoya işlenir. **Core değişince** DLL'i yenileyip aynı PR'a ekle (CI bunu denetlemez):

```bash
dotnet build core/ErlikBorcu.Core -c Release -p:SyncUnity=true
```

Unity testleri editörde Window > General > Test Runner'dan çalışır; CI yalnızca .NET testlerini koşar.

## Çekirdek kuralları (ErlikBorcu.Core)

Determinizm için `ErlikBorcu.Core` içinde şunlar **yasaktır**:

- `float` / `double` — sayılar tamsayı ya da sabit noktalıdır.
- `DateTime.Now` / `DateTime.UtcNow` — zaman dışarıdan parametre olarak verilir.
- `UnityEngine` — çekirdek Unity'ye bağlı olamaz.

`ErlikBorcu.Core.Tests` içindeki koruma testleri bu kuralların bir kısmını otomatik denetler.

## Çalışma akışı

- `main` korumalıdır: doğrudan push yoktur; her değişiklik PR ile ve CI kontrolü geçtikten sonra girer.
- Branch adı görev kimliğiyle başlar: `f0-02-dotnet-solution`, `f1-04-combat-resolver` …
- Commit mesajı görev kimliğini taşır: `F0-02: .NET çözümünü kur`.

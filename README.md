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
│   └── ErlikBorcu.Infrastructure/  # Veritabanı, dış servisler (Application portlarını uygular)
├── client/                     # Unity 6 LTS istemcisi (2D URP)
├── content/
│   └── sheets/                 # Tasarım CSV'leri (F0-06)
└── ops/                        # docker-compose ve işletim dosyaları (F0-04)
```

### Bağımlılık yönü

```
Api ──► Application ──► Domain
          ▲
Infrastructure
(hepsi) ──► Core        Core ──► (hiçbir şey)
```

- `Api` → `Application` → `Domain`; `Infrastructure` → `Application`.
- Her proje `Core`'u kullanabilir; `Core` hiçbir projeye ve Unity'ye bağlı değildir.

## Derleme ve test

Gereken: [.NET SDK 8.0](https://dotnet.microsoft.com/download) veya daha yenisi
(testler net8.0 çalışma zamanında koşar).

```bash
dotnet build      # tüm çözümü derler
dotnet test       # tüm testleri çalıştırır
```

API'yi yerelde çalıştırmak için:

```bash
dotnet run --project server/ErlikBorcu.Api
```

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

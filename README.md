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
│   ├── sheets/                 # Tasarım CSV'leri
│   └── dist/                   # Üretilen içerik paketi (git'e girmez)
├── tools/
│   ├── ErlikBorcu.ContentBuilder/  # CSV doğrulayıcı ve paketleyici (+ .Tests)
│   ├── BalanceSim/                 # Denge simülatörü, konsol (+ BalanceSim.Tests)
│   ├── ErlikCli/                   # Komut satırı test istemcisi, yalnızca HTTP (+ ErlikCli.Tests: Faz 2 kapısı)
│   ├── ErlikBorcu.ClientNet.Tests/ # Unity istemcisinin ağ katmanı gerçek sunucuya karşı (sözleşme, oturum, akış)
│   └── reference/                  # Core'un bağımsız Python referansları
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
- `Api` → `Infrastructure` yalnızca başlangıçtaki `AddInfrastructure` ve `MigrateDatabaseAsync` çağrıları içindir;
  uç noktalar yalnızca `Application` servislerini çağırır.
- Her proje `Core`'u kullanabilir; `Core` hiçbir projeye ve Unity'ye bağlı değildir.
- `tools/ErlikCli` yalnızca `Core`'a bağlıdır. Sunucuyla Unity istemcisi gibi yalnızca HTTP üzerinden konuşur. Bu kuralı
  `ErlikCli.Tests` denetler.
- Unity istemcisinin ağ katmanı (`client/Assets/Scripts/Net`) yalnızca `Core`'a ve Newtonsoft.Json'a bağlıdır; Unity'ye
  de bağlı değildir. Sunucu kodunu görmez, sözleşmeyi kendi modelleriyle tutar. Bu kuralları istemcinin EditMode testleri,
  modellerin sunucunun gerçek yanıtlarıyla örtüşmesini `ErlikBorcu.ClientNet.Tests` denetler.

## Derleme ve test

Gereken: [.NET SDK 8.0](https://dotnet.microsoft.com/download) veya daha yenisi
(testler net8.0 çalışma zamanında koşar).

```bash
dotnet build      # tüm çözümü derler
dotnet test --filter "Category!=Docker"   # Docker gerektirmeyen testler
```

## Yerel ortamı çalıştır

Gereken: çalışan [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```bash
cp ops/.env.example ops/.env      # sonra ops/.env içindeki şifreyi değiştir
sed -i "s|^JWT_SIGNING_KEY=.*|JWT_SIGNING_KEY=$(openssl rand -base64 48)|" ops/.env
docker compose -f ops/docker-compose.yml up --build
```

API, PostgreSQL ve Redis birlikte kalkar; portlar yalnızca `127.0.0.1`'e açılır. Başka bir uçbirimde:

```bash
curl -i http://localhost:8080/health      # ikisi de ayaktaysa 200, biri düşükse 503
ERLIK_TEST_POSTGRES="Host=127.0.0.1;Port=5432;Database=erlik_borcu;Username=erlik;Password=…" \
  dotnet test --filter "Category=Docker"  # ayaktaki API'ye ve PostgreSQL'e karşı entegrasyon testleri
docker compose -f ops/docker-compose.yml down      # durdurur; veriyi de silmek için: down -v
```

- Port doluysa (ör. bilgisayarda kurulu PostgreSQL 5432'yi kullanıyorsa) `ops/.env` içindeki
  `POSTGRES_PORT`, `REDIS_PORT` veya `API_PORT` değerini değiştir. API portu değişirse testte
  `ERLIK_API_URL` ortam değişkenini ayarla.
- PostgreSQL şifresi yalnızca ilk kurulumda okunur; sonradan değiştirirsen `down -v` ile veriyi sıfırla.
- API'yi Docker dışında `dotnet run` ile çalıştırmak için `ConnectionStrings__Postgres`,
  `ConnectionStrings__Redis` ve `Auth__SigningKey` ortam değişkenleri gerekir.
- `ERLIK_TEST_POSTGRES` veritabanı açabilen bir kullanıcıyla bağlanır; kimlik testleri her test için
  `erlik_test_…` adlı boş bir veritabanı açar, migration'ı uygular ve sonunda siler.

Staging sunucusu (`https://erlik-staging.sonoyun.space`): [ops/deploy-staging.md](ops/deploy-staging.md).

## Kimlik: misafir hesap ve JWT (server/)

İstemci ilk açılışta en az 32 baytlık rastgele bir **kurulum sırrı** üretip cihazda saklar ve kimliğini yalnızca
onunla kanıtlar; hesabı sunucu açar. JSON alan adları snake_case.

| Uç nokta | Gövde | Başarı | Hata |
|---|---|---|---|
| `POST /auth/guest` | `install_secret` | 201 + jetonlar | 400 `invalid_install_secret`, 409 `already_registered`, 429 |
| `POST /auth/login` | `account_id`, `install_secret` | 200 + jetonlar | 401 `invalid_credentials` (her durumda aynı), 429 |
| `POST /auth/refresh` | `refresh_token` | 200 + yeni jetonlar | 401 `invalid_refresh_token` |
| `POST /auth/logout` | `refresh_token` | 204 (bilinmeyen jetonda da) | |
| `GET /me` | `Authorization: Bearer <access_token>` | 200 `account_id` | 401 |

Jetonlar: `account_id`, `access_token`, `access_token_expires_at`, `refresh_token`, `refresh_token_expires_at`,
`token_type` (`Bearer`).

- **Erişim jetonu**: JWT, HS256, 15 dakika. İçinde yalnızca `sub` (hesap kimliği), `jti`, `iat`, `nbf`, `exp`
  var. Süre sunucu saatiyle denetlenir, kayma payı yok.
- **Yenileme jetonu**: 32 rastgele bayt (base64url), veritabanında SHA-256 karması. Süre her döndürmede
  yeniden başlar (`Auth:RefreshTokenDays`, yer tutucu 30). Her kullanımda yenisiyle değişir. Döndürülmüş ya da
  iptal edilmiş bir jeton yeniden gelirse aynı girişten doğan bütün jetonlar (aile) iptal edilir. Çıkış ailenin
  tamamını iptal eder; erişim jetonu süresi bitene kadar (en çok 15 dakika) geçerli kalır.
- **Saklanan**: kurulum sırrının SHA-256 karması. Ham sır, ham jeton ve cihaz kimliği saklanmaz.
- **İmza anahtarı**: `Auth:SigningKey` (ortam değişkeni `Auth__SigningKey`), base64, en az 32 bayt; yoksa ya da
  kısaysa API açılmaz. Yerelde `ops/.env`, staging'de `ops/.env.staging` (`JWT_SIGNING_KEY`), CI'da GitHub
  Secrets (`JWT_SIGNING_KEY`; yoksa koşuya özel geçici anahtar).
- **Hız sınırı**: IP başına sabit pencere, `RateLimits:Guest` 10 / 10 dk, `RateLimits:Login` 30 / 10 dk
  (yer tutucu). Pencere sunucunun `TimeProvider` saatine göre işler ve Unix zamanına hizalıdır
  (`Auth/ClockWindowLimiter.cs`); testler sahte saatle gerçek zamana bağlı kalmadan koşar. Staging'de `ReverseProxy:Enabled` ile istemci IP'si Caddy'nin `X-Forwarded-For`'undan okunur.
- **Tablolar**: `accounts`, `guest_credentials`, `refresh_tokens`. API açılırken migration'ları uygular
  (`Database:MigrateOnStartup`). Hesap kimliği sağlayıcıdan bağımsızdır; Play Games, Game Center ve Steam
  (F8-01) kendi tablolarıyla aynı `accounts.id`'ye bağlanacak.

Migration eklemek: `dotnet ef migrations add Ad --project server/ErlikBorcu.Infrastructure --output-dir Persistence/Migrations`

## Veri modeli (server/)

Kurgu İncili › Teknik notlar'daki tablolar (F2-02). Varlıklar `ErlikBorcu.Domain.Game`'de, EF Core eşlemesi
`Infrastructure/Persistence/GameModel.cs`'te. Migration'lar: `InitialAuth` (F2-01), `GameDataModel` (F2-02), `SyncState` (F2-03), `Expeditions` (F2-04).

| Tablo | Bağlı olduğu | Tutar |
|---|---|---|
| `accounts` | | + `state_version`: hesabın durum sürümü, EF Core eşzamanlılık belirteci; `kol_seed` (yalnızca sunucu), `last_synced_at` |
| `account_resources` | hesap | Yol Tütsüsü bakiyesi, süreli ve kalıcı Kuyu Kandili |
| `daily_budgets` | hesap | kuyruk başına günlük yol bütçesi (oyun günü, kullanılan dakika, son işleme, son dönüş) |
| `world_flags` | hesap | hikâye ve dünya bayrakları (anahtar → değer) |
| `tamu_lords` | hesap | kat 1-9, efendi türü (yazılı, oyuncu verisi, gölge), kaynak kuşak; kat başına bir efendi |
| `generations` | hesap | kuşak no, mirasçı adı, başlangıç Karalığı, son, mektup, Yadigâr; kor, can özü, Ak Kam güveni; iniş no, başlatılan sefer sayısı |
| `karalik`, `karalik_log` | kuşak | 0-100 değer; günlük: olay, konu, delta, önce, sonra |
| `generation_stats` | kuşak | reroll, eritilen ve gömülen kahraman, yalan, pazarlık |
| `heroes` | kuşak | sınıf, hikâyeli mi, güven 0-5, durum (yaşıyor, yaralı, gömüldü, eritildi, düştü: göm/erit kararı bekliyor) |
| `graveyard` | kuşak | gömülen kahraman, öldüğü kat, anı bonusu, adandığı Karakız |
| `story_choices` | kuşak | `kat3`, `kat6`, `kat8`, `final`; (kuşak, seçim) benzersiz |
| `items` | kuşak | `ItemInstance`: nadirlik, affixler (jsonb), iz, set, Heirloom, reroll sayacı, kuşanan kahraman |
| `ordinary_expeditions` | kuşak, kuyruk | süren sıradan sefer: plan anlık görüntüsü (kat, süre, takım ve kuşamı jsonb), ilerleme (dakika, öldürme, kor, derinlik, ganimet jsonb) |
| `deep_expeditions` | kuşak; hesap başına tek satır (tek yuva) | süren derin sefer: kuşaktaki sıra no, iniş, kat, takım (jsonb), gerçek/yalan, başlangıç dakikası |
| `action_requests` | hesap | yinelenen istek kaydı: istek kimliği, eylem, sonuç ve ilk yanıtın gövdesi (`json`, bayt bayt aynı döner); 7 gün |

- **Kısıtlar veritabanında da durur:** güven, Ak Kam güveni ve kat aralıkları, Karalık 0-100, negatif olmayan
  bakiyeler. Ayrıca hesabın tek açık kuşağı, (kuşak, seçim) benzersizliği ve bir kahramanın tek mezarı da
  veritabanında zorlanır. Kuşağa bağlı her satır `(account_id, generation_id)` bileşik yabancı anahtarıyla
  `generations(account_id, id)`'ye bağlanır, bu yüzden başka hesabın kuşağına bağlanamaz.
- **Kuşak Değişimi** tek SaveChanges'tir (`LineageRules.Succeed`). Eski kuşak kapanır, yeni kuşak ve karalik
  satırı açılır, Yadigâr yeni kuşağa taşınır. Mezarlık hesapta kalır, seçimler yeni kuşakta yeniden verilebilir.
- **Korunan alanlar:** karalik, kahraman güveni ve durumu, Ak Kam güveni, mezarlık, kor, can özü ve story_choices.
  Bunların setter'ı private, yazan metotları internal (`[RuleProtected]`). Tek yazma yolu `Domain.Game.Rules`'tur.
  Bu sınıflar Core'un sonucunu (`Blackening`, `HeroTrust`, `YsoldeTrust`) ya da yalnızca oyun kaynaklarını sayan
  bir enum alır (`EmberSource`: sefer, derin sefer, eritme, mezar taşı). Satın alma tarafı F8-03'te.
- **Karalık gizliliği:** sayılar (`Value`, `Delta`, `Before`, `After`, `StartingBlackening`) internal'dır. Domain'in
  internal'larını yalnızca Infrastructure ve onun testleri görür. `Karalik.Tier` kademeyi verir. `Karalik` ve
  `KaralikLogEntry`'nin `ToString`'i sayı yazmaz (kademe, sıra, olay), günlüğe düşerse de sayı görünmez.
- **Mimari testler** (`Api.Tests/Architecture`) derlenmiş kodun IL'ini okur ve şunları denetler:
  - Api karalik satırlarına dokunmaz ve Infrastructure'dan yalnızca `DependencyInjection`'ı kullanır.
  - Application Infrastructure'a bağlı değildir.
  - Korunan yazıcıları yalnızca `Domain.Game.Rules` çağırır.
- PostgreSQL'li testler `server/ErlikBorcu.Infrastructure.Tests`'te (`Category=Docker`, `ERLIK_TEST_POSTGRES`).
  Kapsam: iki migration yolu (boştan ve F2-01 şemasından) aynı şemayı vermeli; ayrıca her tabloya yazıp okuma,
  kısıt ihlalleri, `state_version` çakışması ve Kuşak Değişimi.

## Senkron: POST /sync (server/)

Sunucu karar verir: istemci yalnızca bildiği `state_version`'ı gönderir, zaman göndermez. Sunucu son işlenen andan
şimdiye kadar geçen süreyi kendi saatiyle (`TimeProvider`) bulur. Bu süre Core'da işlenir
(`ExpeditionQueue.Visit`): 12 saatlik çevrimdışı sınır (Kuyu Kandiliyle 24), kuyruk başına 1.440 dakikalık günlük
bütçe ve 01:00 UTC gün dönümü. Bütün akış `GameState.Sync` (Domain) → `SyncService` (Application) → `/sync` (Api)
zincirindedir.

```http
POST /sync
Authorization: Bearer <JWT>
{ "state_version": 3, "heir_name": "Ay Kağan" }
```

| Yanıt | Gövde |
|---|---|
| 200 | oyun özeti + yeni `state_version` (aşağıda) |
| 409 | `{ "error": "stale_state_version", "state_version": 4 }`: sürüm tutmadı, hiçbir şey yazılmadı |
| 400 | `{ "error": … }`: `state_version_required`, ilk sync'te `heir_name_required` ya da `invalid_heir_name` |
| 401 | JWT yok ya da süresi dolmuş |

200 gövdesi (`Application/Sync/SyncContracts.cs`):

- **Kök alanlar:** `state_version`, `server_time`, `content_version`, `game_day`, `next_day_starts_at`.
- **`generation`:** `number`, `heir_name`, `embers`, `descent`, `ember_multiplier` (milyonda; 1 000 000 = ×1).
- **`crow_address`** (Karga'nın hitabı: `er`, `erlik`, `master`, `master_low_voice`) ve **`mirror_face`**
  (aynadaki yüz: `own_face`, `anvil_soot`, `fathers_lines`, `unknown_face`): Karalıktan giden tek bilgi, ikisi de
  kademenin adı. Sayı, kademe sırası ve adında karalık geçen alan yoktur (aşağıda, Blackening gizliliği).
- **`bark_seed`** (F3-03): kuşağın o oyun günündeki replik yaprağı `H(gen, BARK, gün_no)`, 16 haneli onaltılık. İstemci
  Crow'un satırını bununla seçer (aşağıda, Replik motoru). Kök ve kuşak seed'i gitmez; yaprak Karalıktan türemez.
- **`well_lamp`:** `active`, `permanent`, `until`, `offline_cap_minutes`.
- **`queues[]`:** `index`, `budget_remaining_minutes`, `minutes_processed`, `expedition`, `incense_minutes` ve
  `incense_closed` (F3-05: bir Yol Tütsüsünün şimdi tamamlayacağı dakika ve kapalıysa gerekçesi, Core'un önizlemesi).
  - `expedition` boş olabilir. Alanları: `layer`, `team`, `duration_minutes`, `minutes_elapsed`, `finished`,
    `defeated`, `depth`, `kills`, `embers` ve `loot[]`.
  - `loot[]` öğeleri: `item`, `slot`, `rarity`, `affixes[]` (her biri `affix` ve `value`), `set`.
- **`heroes[]`:** `id`, `name`, `class`, `status`, `trust`, `story` (gömülen ve eritilen listede yok).
- **`inventory[]`:** `id` (opak), `item`, `slot`, `rarity`, `affixes[]`, `set`, `equipped_hero`, `heirloom`, `trace`
  (F3-05, eşya kartı: `kind` `ancestor`|`hero`, `ancestor` sözlük kimliği, `erlik_generation`, `hero`, `read`; izsiz
  eşyada boş), `melt_embers` ve `reroll_cost` (F3-06, örsün fiyatları; dövülemeyen eşyada bedel boş).
- **`deep`:** süren derin sefer ya da boş: `layer`, `team`, `telling`, `duration_minutes`, `minutes_elapsed`,
  `finished`, `ends_at`, `depth`, `kills`, `embers`, `loot[]`, `incense_closed` (`deep_expedition`). Ölüm zarı dönüşe
  kadar görünmez.
- **`incense`** (F3-05): `held` (eldeki Yol Tütsüsü) ve `minutes` (bir tütsünün süresi, 120). Satış bilgisi yok.
  **`incense_used`** yalnızca `/expeditions/incense` yanıtında: `queue_index`, `minutes`, `status`
  (`completed` | `partial`).
- **`locks`:** `pending_death_decision`, `pending_deaths`, `locked_actions`.
- **`collected`:** yalnızca `/expeditions/collect` yanıtında dolu (aşağıda).
- **`floors[]`:** paketteki her kat: `layer`, `depth` (on binde; 10 000 = %100), `boss_gate_open`, `boss_defeated`.
- **`boss_session`:** açık boss oturumu ya da boş (aşağıda, /boss).
- **`boss_result`:** yalnızca `/boss/submit` ve `/boss/abandon` yanıtında dolu.
- **`graveyard[]`** (F3-02): gömülen kahramanların taşları, gömülme sırasıyla: `hero`, `name`, `class`,
  `generation` (kuşak numarası), `death_layer` (düştüğü katın sırası), `buried_at`. Eritilen ve ayrılan kahraman
  burada yoktur.
- **`intro`** (F3-04): girişin adımı, hikâye anı ve öğretici sefer (aşağıda, Giriş).
- **`ledger`** (F3-07): Ledger of Debt, kuşaklar boyunca bütün satırlarıyla (Succession ve Redescent silmez).
  `paid[]`: `number`, `source` (`first_melt`, `melt`, `hero_melt`), `item` (içerik kimliği, varsa), `slot`, `rarity`,
  `hero` (eritilen kahramanın adı), `page` (bu eritmenin yazdığı sayfa), `generation` (kuşak numarası), `written_at`.
  `pages[]`: `number`, `kind` (şimdilik yalnızca `ancestor_memory`), `memory` (`ani_…`), `ancestor` (`soz_…`),
  `generation`, `written_at`. Sayfanın metni yanıtta yok: istemci `memory` ile içerikten okur. Owed sütunu (Kat 6)
  ve Blackening hiçbir alanda yok.

- **İlk sync** oyunu açar: ilk kuşak, karalik satırı, ilk sıradan kuyruk ve temel kadro. Mirasçı adı bu istekte
  gelir (`heir_name`); sonraki sync'lerde okunmaz. Kural (`Domain/Game/HeirName.cs`): NFC'ye çevrilir, 2-20 harf
  (metin öğesi); harf ve birleşik işaret, iki harfin arasında tek boşluk, kesme işareti (`'`, `’`) ya da tire.
  Rakam, simge, baştaki ya da sondaki boşluk reddedilir. Giriş açıksa (`Intro:Enabled`) ilk kuşak girişin ilk
  adımıyla ve boş kadroyla açılır (aşağıda, Giriş).
- **Temel kadro (yer tutucu):** giriş kapalıysa ilk kuşak paketin bütün kahramanlarıyla, kimlik sırasıyla açılır.
  Girişte kadro kapıdan dolar (F3-04). Kahraman gelişi F2-08/F4-01'de.
- **kol_seed** `accounts.kol_seed`'dedir. Hesap açılırken Domain'de CSPRNG ile üretilir. Var olan hesapları
  migration PostgreSQL'in `gen_random_uuid()`'iyle doldurur. Seed ağacının köküdür ve hiçbir yanıtta yoktur.
  Seed yaprakları ve RNG'den doğrudan gelen değerler de yanıtta yoktur (eşya `instance_id`). Dönüşte doğan her
  eşyaya sunucu rastgele bir kimlik (UUID v4, RNG akışından bağımsız) verir; istemci eşyaya bu `id` ile başvurur.
  Süren seferin `loot[]` önizlemesinde kimlik yoktur, kimlik dönüşte doğar.
- **Bölünme kuralı:** seferin her dakikası `sefer_seed → MINUTE → dakika_no` yaprağından türer. Aynı süre tek
  sync'te ya da birçok küçük sync'te işlense de sonuç aynıdır (`GameStateSyncTests`, `SyncApiTests`).
  Çevrimdışı sınır her sync'te yeniden başlar: 20 saatlik tek bir boşluk 12 saat sayılır, saatlik sync'ler hepsini
  sayar.
- **Eşzamanlılık:** oturum bir işlemdir ve hesap satırını `SELECT … FOR UPDATE` ile kilitler. Aynı hesap için
  ikinci istek bekler, sonra güncel sürümü görür ve 409 alır. `state_version` ayrıca EF eşzamanlılık belirtecidir.
- **Bekleyen karar kilidi:** düşmüş bir kahraman (`HeroStatus.Fallen`) varken süre yine işlenir. Kilitli eylem
  (`start_deep`) `locks`'ta görünür.
- **İçerik paketi:** sunucu istemcinin `client/Assets/Resources/Content/content.json`'unu kullanır. Api bunu
  `content/content.json` olarak yayınlar; yolu `Content:PackPath` ayarıyla değiştirebilirsin. Paket yoksa uygulama
  açılmaz.
- **Core köprüsü:** `Domain/Game/Expeditions/CoreState.cs` saklanan durumu Core'un açık geri yükleme API'leriyle
  kurar: `ExpeditionQueue.Restore`, `DeepSlot.Restore`, `ItemInstance.Restore`/`ItemTrace.Restore`,
  `YsoldeTrust.Restore`. Yansıma yok. `QueueRestore_MatchesCore` her adımda geri yüklenen kuyruğu Core'un kendisiyle
  karşılaştırır; `Core.Tests/RestoreTests.cs` aynısını Core içinde yapar.
- **Liste sırası sabittir:** depo kuşakları, kahramanları, eşyaları, seçimleri ve kuyrukları sabit sırayla okur.

## Sefer uçları: /expeditions (server/)

Beş uç, F2-03'teki kurallarla çalışır: JWT, `state_version`, hesap satırı kilidi (`SELECT … FOR UPDATE`). Her eylem
önce geçen süreyi işler (sync gibi), sonra kuralı uygular. Ganimet, kor, yaralanma ve ölüm zarı sunucuda, Core'dan
gelir. Akış: `GameState` (Domain) → `ExpeditionService` (Application) → `ExpeditionEndpoints` (Api).

| Uç | Gövde |
|---|---|
| `POST /expeditions/ordinary/start` | `state_version`, `request_id`, `queue_index`, `hero_ids[]` (1-4), `layer` (`kat_…`), `duration_minutes` (30-1440) |
| `POST /expeditions/deep/start` | `state_version`, `request_id`, `hero_ids[]` (1-4), `layer`, `telling` (`truth` \| `lie`) |
| `POST /expeditions/collect` | `state_version`, `request_id`, `kind` (`ordinary` \| `deep`), sıradan için `queue_index` |
| `POST /expeditions/death-decision` | `state_version`, `request_id`, `hero_id`, `decision` (`bury` \| `melt`) |
| `POST /expeditions/incense` (F3-05) | `state_version`, `request_id`, `queue_index` |

| Yanıt | Gövde |
|---|---|
| 200 | `/sync` ile aynı oyun özeti + yeni `state_version`; collect'te `collected` dolu |
| 400 | `{ "error" }`: eksik ya da biçimsiz alan (`state_version_required`, `request_id_required`, `telling_must_be_truth_or_lie` …); ya da `{ "error", "state_version", "hero"? }`: kural için geçersiz değer (`invalid_duration`, `invalid_team`, `unknown_hero`, `unknown_layer`, `unknown_queue`) |
| 409 | `{ "error", "state_version", "hero"? }`: kural reddi (`queue_busy`, `deep_slot_occupied`, `pending_death_decision`, `hero_on_deep_expedition`, `not_finished`, `not_fallen`, `budget_exhausted`, `no_incense`, `no_running_expedition` …) ya da `stale_state_version` |
| 422 | `{ "error": "request_id_reused" }`: aynı `request_id` başka bir eylemde kullanıldı |

- **Derin sefer** (Kurgu İncili): 2 saat, elle başlar, tek yuva, kuyruğa alınmaz, ×3 ganimet ve kor. Takımla gider
  (sıradan seferdeki takım sınırı, yer tutucu 4). Tek zar %6: takımdan bir kahraman ölür, oran takım büyüklüğünden
  bağımsız (Core: descent → deep → DEATH yaprağı); ölen VICTIM yaprağından, içerik kimliğine göre sıralı takımdan
  seçilir. Zar kahraman başına atılmaz. Derin seferdeki kahraman aynı anda sıradan sefere çıkamaz (ve tersi): 409.
  Yuva doluysa (bitmiş ama toplanmamış sefer de yuvayı tutar) ya da bekleyen ölüm kararı varsa reddedilir.
  Road Incense derin seferde kapalıdır: derin sefer ucu tütsü almaz, `daily_budgets` ve tütsü bakiyesine dokunmaz.
- **Gerçek/yalan:** risk ekranında oyuncu takıma gerçeği (`truth`) ya da yalanı (`lie`) söyler, sefer başına bir kez.
  Güven her üyede değişir (gerçek +1, yalan −1). Yalanın +2 Karalığı sefer başına bir kez yazılır, takım
  büyüklüğünden bağımsız; günlükteki konusu takımın içerik kimliğine göre ilk kahramanı. Plan söylenenden sonraki
  güvenle kurulur. Reddedilen başlatmada hiçbiri yazılmaz.
  Teklif görünmez; Karalık yanıtta yine yalnızca kademe/hitap/ayna.
- **Dönüş (`collect`):** ganimet envantere opak kimlikle girer, kor kuşağa eklenir. Sıradan yenilgi kimseyi
  öldürmez: takım yaralı döner, yaralı kahraman beklemez, sonraki seferinde %20 zayıftır; sağlam dönerse iyileşir.
  Derin seferde ölen kahraman `fallen` olur, kuşamı üzerinden çıkar ve `PendingDeathDecision` kilidi başlar;
  hayatta kalanlar ganimetle döner (yaralılık kuralı aynı).
  `collected`: `kind`, `queue_index`, `defeated`, `embers`, `items[]` (envanter öğesi), `returned[]` (`hero`,
  `status`; düşen dahil), `fallen`.
- **Ölüm kararı:** `bury` Karalık −3, mezarlığa taşı (öldüğü kat, anı bonusu) ve Ak Kam güveni; `melt` Karalık +4
  ve Ak Kam güveni. İkisi de kilidi kaldırır. Bir kez verilir.
- **Yinelenen istek:** her eylem `request_id` (UUID) taşır. Aynı kimlikle gelen ikinci istek ilk yanıtı bayt bayt
  döner (sürüm eskimiş olsa bile), eylemi tekrarlamaz. Kural reddi de saklanır; sürüm çakışması ve 400 saklanmaz.
  Kayıtlar 7 gün tutulur.
- **Kor çarpanı:** `EmberGain.Multiplier` (Core): örs ısısı kat başına +%10 (yer tutucu; F4-09'da kazanılır,
  `generations.anvil_heat_layers`) ve Kat 3 reddinde Kat 6 seçimine kadar −%15. İkisi çarpılır. BalanceSim aynı
  fonksiyonu kullanır.
- **Bütçe bitince başlatma reddedilir** (F3-05): kuyruğun bugünkü yol bütçesi (1.440 dk) bittiyse sıradan sefer
  başlamaz, 409 `budget_exhausted`; gün dönümünde (01:00 UTC, 04:00 TR) yenilenir. Core kuyruğu bekletirdi; ret Domain'de,
  Core'un `BudgetRemaining`'iyle (`GameState.StartOrdinary`).
- **Yol Tütsüsü** (F3-05, `GameState.Incense.cs`): eldeki bir tütsü kuyruktaki süren sıradan seferin 120 dakikasını
  anında tamamlar; kalan bütçe ya da seferin kalanı daha azsa yalnızca kalanı (`partial`). Tamamlanan süre günlük
  bütçeden düşer. Kural Core'dadır (`ExpeditionQueue.UseIncense`). Kapalıysa tütsü harcanmaz: süren sefer yok
  (409 `no_running_expedition`), bütçe bitti (409 `budget_exhausted`), eldeki yok (409 `no_incense`). Derin sefer ve boss
  kuyrukta değildir; gerekçeleri `deep.incense_closed` ve `boss_session.incense_closed` (Core: `RoadIncense.ClosedReasonFor`).
  Tütsü yalnızca elde olanla yanar; edinme yolu (F8) bu uçta yok.
- **Para hikâyeye dokunmaz:** uçlar yalnızca oyun kaynaklarıyla çalışır; satın alma yolu yok.
- Testler: `Infrastructure.Tests/Sync/ExpeditionActionsTests.cs` (Domain, sahte saat), `ExpeditionStoreTests`
  (PostgreSQL) ve `Api.Tests/Sync/ExpeditionApiTests.cs` (uçtan uca, PostgreSQL, sahte saat).
- Eylem akışı (oturum, `request_id`, `state_version`, ret kaydı) `Application/Sync/GameActionRunner.cs`'te; sefer ve
  envanter uçları aynısını kullanır.

## Envanter uçları: /inventory (server/)

Sefer uçlarıyla aynı kurallar: JWT, `state_version`, `request_id`, satır kilidi, aynı durum kodları. Eşyaya hep opak
kimlikle (`item_id` = envanterdeki `id`) başvurulur. Akış: `GameState.Equip/Unequip/Melt/Reroll` (Domain,
`GameState.Inventory.cs`) → `InventoryService` (Application) → `InventoryEndpoints` (Api).

| Uç | Gövde |
|---|---|
| `POST /inventory/equip` | `state_version`, `request_id`, `item_id`, `hero_id`, `slot` (`weapon` \| `armor` \| `ring`) |
| `POST /inventory/unequip` | `state_version`, `request_id`, `item_id` |
| `POST /inventory/melt` | `state_version`, `request_id`, `item_id` |
| `POST /inventory/reroll` | `state_version`, `request_id`, `item_id` |

- **200:** oyun özeti; erit ve reroll'da ayrıca `anvil`: `action` (`melt` \| `reroll`), `item`, `embers_gained`,
  `embers_spent`, `result` (reroll'da eşyanın yeni hali), `crow_tone` (reroll'da Crow'un tepkisinin bandı:
  `mocking` 1-9, `waning` 10-20, `uneasy` 21 ve üstü; sayaç gitmez, F3-06) ve `page_written` (eritme Ledger'a sayfa
  yazdıysa numarası; şimdilik yalnızca girişin ilk eritmesi).
- **Fiyatlar (F3-06):** `inventory[]`'deki her eşyada `melt_embers` (eritmenin vereceği kor) ve `reroll_cost` (bir sonraki
  reroll'un bedeli; dövülecek affix yoksa null). İkisi de Core'un `AnvilBalance`'ından; ekran hesaplamaz.
- **400:** `item_id_required`, `item_id_and_hero_id_required`, `slot_must_be_weapon_armor_or_ring`; kurala göre
  geçersiz: `unknown_item`, `unknown_hero`, `wrong_slot`.
- **409:** `hero_on_ordinary_expedition`, `hero_on_deep_expedition` (`hero` alanında kahraman),
  `hero_awaiting_death_decision`, `item_equipped`, `not_equipped`, `cannot_reroll`, `not_enough_embers`,
  `stale_state_version`.
- **Kuşan:** yuva eşyanınkiyle aynı olmalı. F1-04 modelinde sınıf kısıtı yoktur; kahraman yuva başına bir eşya
  kuşanır. Yuvadaki önceki eşya envantere döner; eşya başka kahramandaysa ondan alınır.
- **Tam set:** bir kahraman bir atanın bütün set parçalarını kuşanınca Karalık +5, set başına bir kez (Core'un kuralı:
  kuşak başına); çıkarınca geri düşmez. Karalık yanıtta yine yalnızca kademe/hitap/ayna.
- **Erit:** kor kuşağa yazılır (`AnvilBalance`, yer tutucu), eşya silinir. Heirloom da elle eritilebilir. Kuşanılmış
  eşya doğrudan eritilmez: önce çıkarılır (`item_equipped`).
- **Reroll:** bedel kordan düşer (`AnvilBalance`, yer tutucu). Sonuç sunucu seed'inden gelir:
  `kol_seed → REROLL(instance_id, eşyanın reroll sayacı)`. Aynı eşyanın aynı sıradaki reroll'u her zaman aynı
  sonucu verir; isteği tekrarlamak, yeniden girmek ya da uygulamayı silip kurmak sonucu değiştirmez. İstemci seed,
  `instance_id` ve reroll sayacı görmez. 21. reroll'da Karalık +1, eşya başına bir kez.
- **Seferdeki kahraman:** sıradan ya da derin seferdeki (toplanana kadar) kahramanın kuşamı değiştirilemez, o
  kuşamdaki eşya başka kahramana verilemez, reroll edilemez (409). Seferin sonucu başlarken sabitlenen takıma ve
  kuşama bağlıdır, dönüşte o kuşam geri yazılır.
- Testler: `Infrastructure.Tests/Sync/InventoryActionsTests.cs` (Domain) ve `Api.Tests/Sync/InventoryApiTests.cs`
  (uçtan uca, PostgreSQL, sahte saat).

## Blackening gizliliği (server/, F2-07)

Kanon kuralı 12: hiçbir uç nokta Karalık sayısını dönmez. İstemciye yalnızca `crow_address` ve `mirror_face` gider.
Sayıyı bir kez gösterecek final ekranı (F5-05) henüz yoktur; `BlackeningPrivacyTests.RevealOnce` onun için ayrılmış boş
listedir. Denetim çalışma zamanında, `Api.Tests/Privacy` altındadır (PostgreSQL, `Category=Docker`, core-server'da koşar).

- **Koşular (`PrivacyRuns`):** aynı senaryo takımı, karalığı 25, 26, 37, 41, 49, 60, 61, 63, 85, 86 ve 88 olan on bir
  hesapta koşar.
  - Her hesabın karalık günlüğü, Core'un yeniden oynatmasıyla tutan gerçek olaylardan kurulur.
  - kol_seed ve saat aynıdır, ortam Production'dır, günlük düzeyi Debug'dır.
  - Senaryo takımı her uca en az bir başarılı ve bir hatalı çağrı yapar: 400, 401, 409, 503, boss reddi, idempotent
    tekrar ve bozuk JSON. 18 uç, 51 adlı senaryo; her yetkili istekten önceki refresh de kaydedilir, koşu başına
    90 istek.
- **Uç envanteri:** `EndpointDataSource`'taki her uç için başarılı ve hatalı senaryo aranır. Senaryosu olmayan yeni
  bir uç testi kırar. Bilerek kapsam dışı bırakılanların listesi (`OutOfScope`) boştur.
- **Alan adları:** gövdede ve başlıklarda `kara`, `black`, `dark` geçen ad yoktur.
- **Sayılar:** koşunun karalık sayıları, yani değer, günlükteki önce/sonra değerleri ve kurulan olayların deltaları,
  hiçbir gövde alanında, metnin içinde, başlıkta ve günlük kaydında çıkmaz.
  - Çakışma açıkça ele alınır. Sayı o koşunun kümesindeyse, kümesinde olmayan bir koşuda aynı yerde de aynı olmalıdır;
    o zaman alan karalığı izlemiyordur.
  - Kümeden bilerek çıkarılanlar iki sayıdır: başlangıç 20 ve senaryonun kendi gömme kararının -3'ü. İkisi de
    kanon sabitidir.
- **Yan kanal:** aynı kademedeki 41 ve 49 için bütün yanıtlar, zaman damgaları, kimlikler ve jetonlar dışında bayt
  bayt aynıdır. Bu, ölçeklenmiş bir çarpan gibi dolaylı sızıntıyı da yakalar. Kahraman güveni çarpanı
  (×1.00–1.10) güvene bağlıdır, karalığa değil.
- **Hata yolları:** Development dışında işlenmeyen istisna ayrıntısız bir ProblemDetails (500) olur
  (`AddProblemDetails` + `UseExceptionHandler`). Staging ve Production bunu gösterir, Development geliştirici
  sayfasını açar (`ErrorPageTests`).
- **Şema ve önbellek:**
  - Yayınlanan OpenAPI/Swagger belgesi yoktur.
  - Yanıt sözleşmelerinde karalık adlı alan, Core `Lineage` tipi ya da enum yoktur (`SchemaAndCacheTests`).
  - Yanıt, çıktı ya da dağıtık önbellek kayıtlı değildir. Redis yalnızca sağlık denetiminde kullanılır
    (`Redis_IsUsedOnlyByTheHealthCheck`).

## Boss uçları: /boss (server/)

Sunucu seed verir; istemci girdi kaydını gönderir; sunucu kaydı donmuş takımla yeniden oynatıp doğrular. Tutmazsa
ödül yoktur. Kurallar ve akış: `GameState.StartBoss/SubmitBoss/AbandonBoss` (Domain, `GameState.Boss.cs`) →
`BossService` (Application) → `BossEndpoints` (Api). Sefer uçlarıyla aynı kurallar geçerlidir: JWT, `state_version`,
`request_id`, satır kilidi ve aynı durum kodları.

| Uç | Gövde |
|---|---|
| `POST /boss/start` | `state_version`, `request_id`, `hero_ids[]`, `layer` |
| `POST /boss/submit` | `state_version`, `request_id`, `session_id`, `log[]`, `outcome` (`victory` \| `defeat`), `hash` |
| `POST /boss/abandon` | `state_version`, `request_id`, `session_id` |

- **Kat ilerlemesi (`floor_progress`):** derinlik kat başına saklanır. Sefer toplanınca kazanılan derinlik
  (bitiş − başlangıç) kata yazılır. Sonraki sefer katın derinliğinden başlar. Derinlik %100 olunca boss kapısı açılır.
  Enerji yoktur.
- **start:** oturum açar ve takımı (stat, yara, eşya) dondurur. `oturum_no` katta her açılışta +1 olur.
  Yanıttaki `boss_session` şunları taşır:
  - `id`, `layer`, `boss`, `boss_name`, `difficulty` (milyonda), `boss_max_hp`, `opened_at`, `expires_at`;
  - `boss_seed`: bu oturumun yaprağı, 16 haneli onaltılık. Başka seed gitmez;
  - `team[]`: `hero`, `combat_id`, `class`, `injured`, `trust`, `max_hp`, `damage`, `toughness`, `speed`,
    `equipment[]`. Statlar Core'dan hesaplanır.

  409 dönen durumlar:
  - `depth_not_full`;
  - `boss_session_open`;
  - `pending_death_decision`: göm ya da erit kararı bekleyen ölü var;
  - `floor_locked`: önceki katın boss'u yenilmedi;
  - `boss_already_defeated`;
  - `boss_not_available`: savaş tanımı yok, şimdilik yalnızca Goldblack var;
  - kahraman seferdeyse `hero_on_*`.
- **submit:** `log[]` her satırda bir girdi taşır (`hero_0001 Attack boss`, Core `BattleLog`). En fazla 1 000 satır
  ve satır başına 128 karakter kabul edilir. Sunucu kaydı `BattleReplay.Run` ile oynatır. Kayıt geçerliyse ve hem
  sonuç hem hash istemcinin iddiasıyla aynıysa:
  - zaferde ödül yazılır: kor (`BattleBalance.VictoryEmbersPerLayer` × kat sırası × kor çarpanı), 1 ganimet
    (`BossLoot` yaprağından), kat ilerlemesi (`boss_defeated`) ve takıma güven +1;
  - yenilgide herkes yaralı döner, kimse ölmez (F1-09).

  Yanıt 200'dür ve `boss_result` taşır: `session`, `status` (`won`, `lost`, `rejected`), `error`, `error_index`,
  `hash`, `embers`, `items[]`, `returned[]`, `floor_cleared`. Bırakmada `status` `abandoned` olur.
  - **Reddedilen kayıt:** ödül verilmez, oturum yenilgi olarak kapanır ve takım yaralı döner. `error` Core'un
    hatasıdır (`not_your_turn`, `malformed_input`, `incomplete_log`, …), `error_index` kaydın bozulduğu satırdır.
    Kayıt geçerli ama sonuç ya da hash tutmuyorsa `result_mismatch` döner ve satır yoktur. Uydurulmuş bir "kazandım"
    böyle reddedilir.
- **Tekrar avına kapı yok:** açılan her oturum sayılır.
  - `abandon` ve süresi dolan oturum (24 saat, yer tutucu) yenilgidir: takım yaralı döner.
  - Süre her eylemin sync'inde işlenir. Süresi dolmuş oturuma gönderim `boss_session_expired` (409) alır.
  - Yeni oturum yeni `oturum_no` ve yeni seed alır.
- **Oturumdaki kahraman** sefere çıkamaz ve kuşamı değişmez (`hero_in_boss_battle`, 409).
- **Yinelenen istek:** aynı `request_id` ile gelen ikinci gönderim ilk yanıtı döner, ödül ikinci kez yazılmaz.
- **Neden `boss_seed` istemciye gider:** istemci savaşı kendisi oynar: PC'de elle, mobilde otomatik oyuncuyla. Bunun
  için o yaprağa ihtiyacı vardır. Sunucu yine de her kaydı aynı yaprakla yeniden oynatır. Yaprak yalnızca bu
  savaşın çekişlerini taşır. Ganimet kardeş bir yapraktan (`BossLoot`) gelir ve o yaprak istemciye gitmez.
  `boss_seed`'i bilmek ya da kaydı değiştirmek ganimeti öngörmez, yönlendiremez. Kök ve diğer yapraklar da gitmez.
- **Yüzleşme (F3-08):** kuşağın bir inişinde ataya ilk varışta (o inişin o boss'taki ilk oturumu) `start` bir yüzleşme
  açar ve yazar (`confrontations`: kuşak, `descent_number`, boss başına bir satır). Yenilgiden sonraki oturum açmaz.
  Seçim Core'dadır (`ConfrontationRules`): kuşakta 1. iniş sahne ve özeti, 2. iniş "Yine mi sen?", 3. ve sonrası
  sessizlik; yüksek Blackening (Master ve Abyss) 2. inişten itibaren "Sen de benim gibisin." Yeni kuşak yeni bir
  Erlik'tir: sahne yeniden açılır.
  - `boss_session.confrontation` (yalnızca açan oturumda): `session`, `boss`, `generation`, `descent`, `kind`
    (`scene` ya da `greeting`), `lines[]` (PC), `summary[]` (mobil; karşılamada `lines` ile aynı), `opened_at`. Satırlar
    içerik kimlikleridir (`yzl_…`); seçimin durumu, Blackening ya da kademe yanıtta yoktur.
  - `/sync` `confrontations[]`: açılmış bütün yüzleşmeler, açılış sırasıyla (yeniden okunur).
  - Migration `GoldenPit` geriye dönük satır yazmaz: Goldblack'i henüz yenmemiş hesap, bir sonraki oturumunda sahneyi görür.
- **Sefer dalgası (F3-08):** sıradan ve derin seferin görünümü `wave` (takımın savaştığı dalga, `dlg_…`; kapıda null) ve
  `waves_left` (boss'a kalan dalga, şimdiki dahil; kapıda 0) taşır. Derinlik katın dalgalarına eşit bölünür
  (Core `ExpeditionWaves`); seferin kuralı değişmez.
- Testler:
  - `Infrastructure.Tests/Sync/BossActionsTests.cs` (Domain);
  - `Api.Tests/Sync/BossApiTests.cs` (uçtan uca, PostgreSQL, sahte saat): otomatik oyuncunun gerçek kaydı, tek girdi
    değişikliği, uydurma sonuç/hash, derinlik, ikinci oturum, bırakma/süre dolumu, yinelenen gönderim ve yanıtta
    seed taraması;
  - `Api.Tests/Sync/ConfrontationApiTests.cs` (F3-08): ilk oturumda sahne, yenilgiden sonra yok, Redescent
    karşılamaları (iniş ve Blackening SQL ile), yanıtta kademe yok, seferin dalgası; F2-07 taramasında Redescent
    karşılaması (`boss_start_greeting`).

## Kapı, kadro alt sınırı ve zamanlanmış işler (server/, F2-08)

Kapıya şablon kahramanlar gelir. Kaynak zamanlanmış bir iş değil, tembel hesaptır:
- her süre işlemede (`/sync` ve her eylemin başı) son işlenen oyun gününden bugüne kadar işlenir;
- her toplamada (`/expeditions/collect`) bir Ata Yurdu dönüşü sayılır.

İkisi de hesabın satır kilidi altında çalışır, yani aynı gün ya da aynı dönüş iki kez işlenmez. Oyun günü Core'un
`GameDay`'idir (04:00 TR = 01:00 UTC). Günlük bütçe ve günlük sayaçlar da bu aynı tanımı kullanır. Kurallar Domain'de
(`GameState.Door.cs`); sayılar ve üretim Core'da (`ErlikBorcu.Core.Lodge`).

- **Günlük kahraman.**
  - Seed `kol.Door(gün)` yaprağıdır, yani aynı gün her zaman aynı kahramanı verir (yeniden kurulum, tekrarlanan ya da
    eşzamanlı sync bunu değiştirmez).
  - Kapıda en fazla bir günlük kahraman bekler. Yeni gün bekleyenin yerini alır (`superseded`) ve kaçırılan günler
    birikmez.
  - İlk sync ilk günün kahramanını getirir.
- **Kadro alt sınırı.**
  - Temel sayı `(açık sıradan kuyruk + derin yuva) × takım sınırı` formülüyle hesaplanır (`ExpeditionCapacity.BaseRoster`).
    Bugünkü değer `(1 + 1) × 4 = 8`.
  - Kadro, kapıda bekleyen alt sınır kahramanlarıyla birlikte temel sayının altındaysa her dönüşte kapıya bir kahraman
    gelir. Seed `kol.Door(gün).Roster(dönüş_no)` yaprağıdır.
  - Kadroda yaşayan ve yaralı kahramanlar sayılır. Ölen, gömülen, eritilen ve ayrılan sayılmaz. Sync bir dönüş
    sayılmaz.
- **Konak.** Yuva sayısı `temel sayı + 2 + 2 × Konak Odası` (`LodgeCapacity`; yer tutucu, oda yapısı yok). Konak Odası
  eşzamanlı sefer ve takım büyüklüğünü artırmaz.
- **Şablon kahraman.**
  - Sınıf ve köken içerikteki şablon satırından gelir (`kahramanlar.csv`, `sablon`). Ad, meslek ve dilek sınıfın yer
    tutucu havuzundan gelir (`TemplateHeroes.Pools`; ilk havuzlar F4-02'de içeriğe taşınır).
  - Kabul edilen kahraman kadroda `{şablon}_{kapı sırası}` kimliğiyle durur (`hero_0003_004`). Aynı şablondan gelenler
    bu sayede aynı takıma girebilir.
  - İçerikte şablon satırı yoksa (determinizm paketi) kapıya kimse gelmez.

| Uç | Gövde |
|---|---|
| `POST /door/accept` | `state_version`, `request_id`, `door_hero_id` |
| `POST /door/replace` | `state_version`, `request_id`, `door_hero_id`, `hero_id` |
| `POST /door/decline` | `state_version`, `request_id`, `door_hero_id` |

- **Hata kodları:**
  - 400 `unknown_door_hero`, `unknown_hero`;
  - 409 `door_hero_not_waiting` (kabul edildi, geri çevrildi ya da gün döndü), `lodge_full` (yalnızca `accept`);
  - `replace` çıkarılamayan kahraman için 409 döner: seferdeyse `hero_on_ordinary_expedition` ya da
    `hero_on_deep_expedition`, boss oturumundaysa `hero_in_boss_battle`, karar bekliyorsa `hero_awaiting_death_decision`.
- **Kadrodan ayrılma ölüm değildir.** `replace` ile çıkan kahramanın durumu `departed` (5) olur. Karalık olayı ve mezar
  yoktur; gömme ya da eritme de sayılmaz. Kuşandıkları envantere döner.
- **Yanıt:** `lodge` (`roster`, `base_roster`, `slots`, `door[]`: `id`, `kind` daily/floor/intro, `name`, `class`,
  `profession`, `wish`, `origin`, `arrived_at`) ve kapı eyleminde `door_result` (`door_hero`, `status`, `hero`,
  `departed`) taşır.
- **Günlük sayaçlar:**
  - `daily_counters` tablosunda (hesap, oyun günü) başına bir satır vardır; yeni gün yeni satırdır.
  - Sütunlar: `daily_hero`, `ads` (en fazla 3) ve `lamp_incense` (yer tutucu 1). Sınırlar Core'da (`DailyLimits`).
  - Reklam ve Kandil F8'de bağlanır; artıran uç henüz yok.
- **Zamanlanmış temizlik (Hangfire, PostgreSQL deposu, `hangfire` şeması):**
  - `cleanup-boss-sessions`: 10 dakikada bir süresi dolmuş boss oturumlarını yenilgi olarak kapatır. Sonuç tembel
    kapanışla aynıdır ve `state_version` artar.
  - `cleanup-refresh-tokens`: her gün 02:00 UTC'de süresi dolmuş refresh token'ları siler.
  - `cleanup-action-requests`: her gün 02:30 UTC'de 7 günden (yer tutucu) eski eylem kayıtlarını siler.

  Üç iş de idempotenttir. Hangfire veritabanına arka planda bağlanır, bu yüzden PostgreSQL kapalıyken de uygulama açılır.
  Açılınca günlüğe `Hangfire: 3 temizlik işi kuruldu …` satırı yazılır. `Hangfire:Enabled=false` Hangfire'ı kapatır
  (testler). Pano (`/hangfire`) yalnızca Development'ta ve yerel istekte açılır.
- Testler:
  - `Core.Tests/LodgeTests.cs`;
  - `Infrastructure.Tests/Sync/DoorActionsTests.cs` (Domain, sahte saat);
  - `Api.Tests/Sync/DoorApiTests.cs` ve `CleanupJobsTests.cs` (PostgreSQL): 00:59/01:00 sınırı, üç günlük ara, eşzamanlı
    sync, kilitli kahraman, elle tetiklenen işler.

## Giriş: Night of Inheritance (server/, F3-04)

Oyunun ilk on dakikası. Sunucu karar verir: adım sunucuda (`generations.intro_step`) tutulur, istemci yalnızca niyet
gönderir. Uygulama yeniden açılınca giriş kaldığı adımdan sürer. Atlama, geri alma ve tekrar 409 ile reddedilir.
Kurallar `Domain/Game/Rules/IntroRules.cs` (korunan alanları yalnızca o yazar) ve `GameState.Intro.cs`'tedir.

| Adım | Ne olur | Sonraki adıma geçiren |
|---|---|---|
| `death` (0) | Silent Erlik örsün başında ölü; mektup | `POST /intro/advance` `witness_death` |
| `name` (1) | Crow ilk kez konuşur (`on_intro_name`); defterin Paid sütunu | `POST /intro/advance` `accept_name` |
| `first_hero` (2) | Kapı çalınır: paketin ilk hikâyeli kahramanı dileğiyle (`kind: intro`) | `POST /door/accept` (o kahraman) |
| `tutorial_expedition` (3) | Öğretici sefer: kahraman kuyuya iner | `start_tutorial`, süre dolunca `collect_tutorial` |
| `first_melt` (4) | Seferin eşyası örste eritilir | `POST /inventory/melt` |
| `done` (5) | Defterin ilk sayfası ve bir Paid satırı yazıldı; Crow `on_intro_first_melt` | — |

```http
POST /intro/advance
Authorization: Bearer <JWT>
{ "state_version": 7, "request_id": "…", "intent": "witness_death" }
```

- **Niyetler:** `witness_death`, `accept_name`, `start_tutorial`, `collect_tutorial`. Kapı ve eritme kendi uçlarından
  gider (`/door/accept`, `/inventory/melt`); ayrı bir giriş ucu yoktur. Uç sayısı bu yüzden bir tane.
- **Hata kodları:**
  - 400 `intent_required`, `invalid_intent`;
  - 409 `intro_step_mismatch` (niyet bu adımın değil: atlama ya da geri alma), `intro_done` (giriş bitti),
    `tutorial_already_started`, `not_finished` (öğretici sefer sürüyor), `nothing_to_collect`;
  - giriş sürerken avlunun bütün eylemleri (sefer, derin sefer, ölüm kararı, kuşanma, reroll, boss, kapının diğer
    işleri) 409 `intro_in_progress` döner. O adımın kendi eylemi (`first_hero`'da kapı, `first_melt`'te eritme) açıktır.
- **Öğretici sefer:** bir kez, 60 saniye (yer tutucu), bir kormos, garanti bir Common eşya (`ItemGenerator.GenerateCommon`).
  Günlük yol bütçesinden düşmez, tütsü harcamaz, yeniden çalışmaz. Kor `EmberSource.Tutorial` ile yazılır. Loot Core'da,
  kuşağın giriş dalından türer (`kol.Gen(n).Intro()`, `TutorialExpedition.Run`).
- **Ledger of Debt:** ilk eritme `ledger_pages`'e defterin ilk sayfasını (Goldblack'in sıradaki anısı, F3-07) ve
  `ledger_paid`'e bir Paid satırını (`source: first_melt`) yazar. İkisi de kalıcıdır ve kol boyunca sayılır.
- **Kadro:** giriş boş kadroyla ve boş kapıyla başlar. Girişin kahramanı kadroya girer; temel kadronun kalanı girişi
  izleyen ilk Ata Yurdu dönüşünde kapıya gelir (F2-08 alt sınır kuralı, aynı dönüşün yaprağından sırayla:
  `kol.Door(gün).Roster(dönüş_no)`, `door_heroes.return_order`). Giriş bitene kadar günlük kahraman gelmez; gün
  işlenmez, giriş bitince işlenir.
- **Hikâye anı (`intro.story_moment`):** giriş boyunca ve girişi izleyen ilk dönüşte açık; ikinci dönüşte kapanır.
  İstemci bu sırada hiçbir satış yüzeyi, rozet, reklam ya da bildirim göstermez (aşağıda, Giriş katmanı).
- **Sürüm (`intro.variant`):** şimdilik yalnızca `first_generation` (ilk kuşak, 20 Blackening, hitap Er). Yeni kuşak
  (`LineageRules.Succeed`) girişi atlar; kısa giriş F6'da.
- **Var olan hesaplar:** migration `IntroAndLedger` var olan kuşakları `done` işaretler. Kadroları, kapıları ve
  sürümleri değişmez; hikâye anı kapalıdır.
- **`Intro:Enabled`** (varsayılan `true`): kapalı sunucuda yeni hesap F3-04'ten önceki gibi açılır (giriş `done`,
  kadro içerikten). Testlerin çoğu bunu kapatır (`TestApi`); giriş testleri açar.
- **Yanıt:** `intro` (`step`, `variant`, `story_moment`, `tutorial`: `hero`, `layer`, `duration_seconds`,
  `started_at`, `ends_at`, `finished`; yalnızca `tutorial_expedition` adımında) ve `ledger` (yukarıda, `/sync`).
- Testler: `Infrastructure.Tests/IntroRulesTests.cs`, `MigrationTests` (var olan hesaplar), `Api.Tests/Sync/IntroApiTests.cs`
  (adım sırası, yeniden başlatma, bütçe, ilk dönüş), F2-07 gizlilik taraması (`PrivacyRuns`, giriş açık ikinci sunucu),
  `tools/ErlikCli.Tests/IntroGateTests` (`play-intro`, kapı adımı).

## İçerik paketi

`tools/ErlikBorcu.ContentBuilder`, `content/sheets/*.csv` dosyalarını doğrular ve tek bir JSON paketine
çevirir. Deponun kökünden:

```bash
dotnet run --project tools/ErlikBorcu.ContentBuilder -- validate   # yalnızca doğrula
dotnet run --project tools/ErlikBorcu.ContentBuilder -- build      # doğrula + content/dist/content.json
```

Çıkış kodu 0 ise geçti (uyarı olabilir), 1 ise hata düzeyinde ihlal var, 2 ise kullanım hatası.
Satırlar `dosya:satır: [kural] açıklama` biçimindedir; uyarılarda açıklamanın başında `uyarı:` yazar. CI, `core-server` işinde `validate` çalıştırır;
geçmezse `build-test` kırmızı olur. Paket zaman damgası taşımaz: `contentVersion`, CSV'lerin
hash'inden gelir, yani aynı CSV'ler her zaman aynı paketi üretir.

| Kural | Ne denetler |
|---|---|
| `satir-uzunlugu` | Replik ve oyuncunun okuduğu metinlerde (`metin`, `lore_metni`, `dilek`, `koken_metni`) bir satır en fazla 90 karakter |
| `replik-sayisi` | `replikler.csv`'de her tetikleyici için en az 5 replik. **Şimdilik uyarı**; F3-11'de hataya çevrilecek |
| `eksik-hitap` | Crow'un (`soz_0003`) her tetikleyicisinde `er`, `erlik` ve `master` hitaplarının her biri için en az bir satır (hitapsız satır hepsine sayılır) |
| `kosul` | `kosul` sütunu Core'un ayrıştırıcısından geçer (`BarkConditions.Parse`): bilinen anahtar, tamsayı, tek `hitap==` |
| `satis` | `satis` etiketli satırın konuşanı hikâye karakteri (`karakter`, `ata`) olamaz (kanon kuralı 16) |
| `sozluk` | Metinlerde, adlarda, `mekanik_notu`'nda ve sözlük tanımlarında geçen özel adlar `sozluk.csv`'de olmalı |
| `zorunlu-sutun` | Zorunlu sütunlar boş değil |
| `kimlik-bicimi`, `benzersiz-kimlik` | Kimlik tablonun önekiyle başlar (`soz_0001`) ve tablosunda tektir |
| `baglanti` | Başka tabloya verilen kimlik var olmalı (`konusan`, `boss_id`, `kat_id`, `sozluk_id`, `iz_sahibi`) |
| `baslik`, `csv` | Sütunlar eksiksiz, dosya okunabilir UTF-8 CSV |

`set_`, `dhv_` ve `ghv_` başvuruları, tabloları açılana kadar (F1) denetlenmez.

**Özel ad nasıl bulunur:** Sözlük terimleri ve muaf sözcükler metinden çıkarılır, ekli biçimleri de
(`Goldblack’s`, `Tamu’da`). Kalanlardan büyük harfle başlayan her sözcük adaydır. Cümle başındaki sözcük
aday sayılmaz, üç istisna dışında: kesme işaretiyle ek almışsa (`Ötüken’de`), ardından sayı geliyorsa
(`Kat 1’in`) ya da çok sözcüklü bir terimin parçasıysa (`Sage`, `Crow`). Sözlük tanımlarının sonundaki "Eski Türkçe adı: X." notu denetlenmez.

**Muafiyet listesi:** Büyük harfle yazılan ama özel ad olmayan sözcükler
[tools/ErlikBorcu.ContentBuilder/exemptions.txt](tools/ErlikBorcu.ContentBuilder/exemptions.txt)
dosyasına girer, satır başına bir tane (örneğin `Oath Ring`, `Staff`, `Hammer`; yer tutucu replik öneki `PH`).
Gerçek bir özel ad buraya değil, sözlüğe eklenir.

**Kural düzeyleri:** [tools/ErlikBorcu.ContentBuilder/rule-levels.txt](tools/ErlikBorcu.ContentBuilder/rule-levels.txt)
her kuralı `hata` ya da `uyari` yapar (`replik-sayisi = uyari`). Listede olmayan kural hatadır. Uyarı
çıktıda ve PR'da görünür ama CI'ı kırmaz. F3-11'de `replik-sayisi` satırı `hata` yapılacak.

### Paketi okumak (ErlikBorcu.Core.Content)

`ContentPack.Load(json)` paketi tipli, değişmez modellere çevirir: `Item`, `Affix`, `Layer` (kat), `Boss`,
`Hero`, `Bark` (replik), `GlossaryEntry` (sözlük), `Memory` (ata anısı, `MemoriesOf(ata)` sırayla). Kimlikler tiplidir (`ItemId`, `LayerId`…), CSV'deki
Türkçe anahtarlar enum'a çevrilir (`ata` → `Rarity.Ancestral`, `hasar` → `StatType.Damage`), affix değer
aralığı (tam yüzde puanı) `Fixed.FromPercent` ile `Fixed`'e geçer. Tablolar arası başvurular yüklerken
çözülür; eksik alan, bilinmeyen değer ya da kırık başvuru tabloyu, satırı ve alanı söyleyen bir
`ContentPackException` verir. Erişim kimlikle (`GetItem(id)`, `TryGetItem`) ya da kimliğe göre sıralı
listelerle olur; `ContentVersion`, `ContentHash` ve `Sources` dışarı açıktır. JSON'u Core'un kendi küçük
okuyucusu ayrıştırır (yansıma ve dış bağımlılık yok, IL2CPP'de de çalışır; yalnızca tamsayı sayılar).

Nadirlik basamakları, düşükten yükseğe (onaylı adlar):

| CSV (`nadirlik`) | Kod (`Rarity`) |
|---|---|
| `siradan` | `Common` |
| `islenmis` | `Wrought` |
| `nadir` | `Rare` |
| `destan` | `Epic` |
| `ata` | `Ancestral` |

Unity paketi `client/Assets/Resources/Content/content.json`'dan okur. CSV'ler değişince bu kopyayı da
yenile; güncel değilse `ErlikBorcu.Core.Tests` (dolayısıyla `build-test`) kırılır:

```bash
dotnet run --project tools/ErlikBorcu.ContentBuilder -- build --out client/Assets/Resources/Content/content.json
```

### Replik motoru (ErlikBorcu.Core.Barks)

Crow'un satırını seçen saf fonksiyon (F3-03): `BarkEngine.SelectCrow(paket, tetikleyici, bağlam, geçmiş, bark_seed)`.
UnityEngine, kayan nokta ve cihaz saati yok; Unity yalnızca çağırır ve gösterir.

- **Bağlam:** `CrowAddress` (Karalıktan gelen tek bilgi, sayı yok), olgular (`kat`, `derin`, `reroll_sayisi`,
  `yarali_sayisi`, `olu_sayisi`, `inis_sayisi`) ve sunucu saatiyle şimdi (bekleme süresi için).
- **Sıra:** konuşan ve tetikleyici → satış etiketli satır çıkar (kanon kuralı 16) → hitap (hitapsız satır her hitaba
  uyar) → koşullar → beklemedekiler çıkar → ağırlıklı seçim. Aday yoksa sonuç **sessiz**dir; motor başka hitabın
  satırını ya da uydurma satır vermez.
- **Hitap ve ton:** `er`/`erlik`/`master` üç hitaptır. `MasterLowVoice` (86-100) `master` satırlarını alır, ton
  `Low` olur. İlk kuşağın adı verildikten sonra "Er"e dönmesi (F3-04) için motorun bilmesi gereken yalnızca hitaptır.
- **Bekleme:** `bekleme_tetik` = N ise satır, kendi tetikleyicisinin sonraki N tetiklenmesinde gelmez; `bekleme_sn` =
  S ise gösterildiği andan S saniye geçmeden gelmez.
- **Rastgelelik:** her seçim `XorShift128Plus(H(bark_seed, PICK, tetikleyici_anahtarı, tetiklenme_no))` ile yapılır.
  Tetikleyici anahtarı adın UTF-8 SHA-256'sının ilk 8 baytıdır (büyük uçtan); tetiklenme_no geçmişten gelir.
  Adaylar kimliğe göre sıralanır, tablodaki sıra sonucu değiştirmez. Aynı geçmiş ve aynı seed her platformda aynı
  satırı verir.
- **Geçmiş:** `BarkHistory` değişmezdir: tetikleyici başına tetiklenme sayısı ve satır başına son gösteriliş. Her seçim
  yeni geçmiş döner (sessiz kalınsa da tetiklenme sayılır); istemci önbelleğinde saklanır.
- **Reroll tonu (F3-06, `RerollTones`):** istemci eşyanın reroll sayacını görmez. Sunucu yalnızca bandı verir (`mocking`
  1-9, `waning` 10-20, `uneasy` 21 ve üstü; 21 = kanondaki "20'den fazla"); istemci motora bandın ilk değerini (1, 10, 21)
  `reroll_sayisi` olarak geçer. Core testi gerçek paketle 1-60 arası her sayıda aynı satırların seçildiğini denetler;
  tablonun eşikleri değişirse test kırılır.
- **Testler:** `core/ErlikBorcu.Core.Tests/BarkEngineTests.cs` (kademe → hitap ve ton, hitapsız satır, koşullar,
  bekleme, sessizlik, belirlenimcilik, 10 000 seçimde ağırlık dağılımı, satış satırı, gerçek paket, reroll tonu).

## Unity istemcisi (client/)

Unity Hub'da `client/` klasörünü ekle; editör sürümü `client/ProjectSettings/ProjectVersion.txt`
içindedir (6000.7 LTS). Pixel Perfect Camera, Universal RP paketinin içindedir; ayrı paket gerekmez.

- Karo boyutu 32 px (32 PPU).
- `Assets/Scenes/AncestralYard.unity`: oyunun açılış sahnesi, Ancestral Yard hub'ı (F3-02, aşağıda).
- `Assets/Scenes/TestPortrait.unity`: dikey (mobil), 360×640 referans çözünürlük.
- `Assets/Scenes/TestLandscape.unity`: yatay (PC), 640×360 referans çözünürlük.

Unity, `ErlikBorcu.Core`'u `client/Assets/Plugins/ErlikBorcu/` altındaki DLL'den kullanır ve bu DLL
depoya işlenir. **Core değişince** DLL'i yenileyip aynı PR'a ekle (unutursan CI'daki `core-dll-sync` işi kırılır):

```bash
dotnet build core/ErlikBorcu.Core -c Release -p:SyncUnity=true
```

### Android build'i

Android, **ARM64 + IL2CPP** ile derlenir; en düşük sürüm Android 8.0 (API 26), hedef API 36 (Google Play
şartı). 32 bit telefonlar desteklenmez. Windows build'i Mono kullanır.

Yerelde APK almak için Unity Hub > Installs > 6000.7.1f1 > Add modules:

- Android Build Support
  - OpenJDK
  - Android SDK & NDK Tools

Sonra editörde File > Build Profiles > Android > Build. APK debug anahtarıyla imzalanır; mağazaya
yüklenemez ama telefona kurulabilir: `adb install BlackAnvil.apk`. Açılışta Ancestral Yard açılır (Sefer sekmesi
seçili). "ErlikBorcu.Core: OK" duman testi test sahnelerindedir (TestPortrait, TestLandscape).

Unity testleri editörde Window > General > Test Runner'dan çalışır; CI'da `unity-test` işi koşar.

### Sunucu bağlantısı ve önbellek (F3-01)

İstemci sunucuyla yalnızca HTTP üzerinden konuşur. Sunucu karar verir, istemci niyet gönderir ve yanıtı gösterir. Oyun
kuralı istemcide kopyalanmaz: Core yalnızca boss savaşını yerelde oynatmak ve gösterim için kullanılır.

Katmanlar (alttan üste):

| Katman | Dosya | İş |
|---|---|---|
| Sözleşme | `Scripts/Net/Contracts.cs`, `ErlikJson.cs` | İstek ve yanıt modelleri (snake_case). `PrivacyGuard`: adında kara/black/dark geçen alanı olan yanıt reddedilir. |
| Taşıyıcı ve saat | `Net/Transport.cs`, `Online/UnityWebRequestTransport.cs` | `IHttpTransport` (Unity'de UnityWebRequest). `ServerClock`: sunucu saati + tekdüze süre; cihaz saati hiçbir hesapta yok. |
| Oturum | `Net/AuthSession.cs`, `Online/SecretStores.cs` | Misafir hesap, 15 dk JWT, dönen yenileme jetonu. Aynı anda tek yenileme. |
| HTTP istemcisi | `Net/ApiClient.cs` | 401'de bir kez yenile, bir kez tekrarla. Yanıt sınıflandırma. |
| Oyun istemcisi | `Net/GameClient.cs`, `GameCache.cs`, `BossRunner.cs` | Eylemler (istek kimliği, yeniden deneme), 409 → sync, önbellek, boss. |
| Unity | `Online/OnlineSession.cs`, `ServerEnvironment.cs`, `DebugPanel.cs` | Ortam seçimi, yığının kurulumu, Development build'de geliştirici paneli. |

Ortamlar:

- **Development:** yerel Docker, `http://127.0.0.1:8080`. Yalnızca editörde ve Development build'de görünür. Düz HTTP
  de yalnızca orada açıktır (Player Settings › Allow downloads over HTTP: *Allowed in development builds*).
- **Staging:** adresi repoda yoktur. Build sırasında `ERLIK_STAGING_URL` ortam değişkeninden (ya da
  `-erlikStagingUrl` argümanından) `Assets/Resources/ErlikServer.json`'a yazılır ve build bitince silinir. Bu dosya
  `.gitignore`'dadır; işi `Assets/Editor/ServerConfigBuildStep.cs` yapar. CI bunu `ERLIK_STAGING_URL` secret'ından
  verir; secret yoksa build staging'siz çıkar. Adres yalnızca https olabilir. Editörde aynı ortam değişkeni okunur.

Cihazda saklananlar:

| Ne | Nerede |
|---|---|
| Hesap kimliği, kurulum sırrı, yenileme jetonu | Android: Keystore anahtarıyla AES-GCM, uygulamanın özel SharedPreferences'ı (`Plugins/Android/ErlikSecretStore.java`). Windows (oyuncu ve editör): DPAPI, `persistentDataPath/secure/`. Diğer editörler: yalnızca Development için `persistentDataPath/dev-secrets.json`. Başka yerde yalnızca bellek. |
| Erişim jetonu | Yalnızca bellek |
| Son oyun özeti ve `state_version` | `persistentDataPath/cache/erlik-cache-<ortam>.json` (`format_version` 1). Sır ve jeton içermez. Biçim, ortam ya da hesap tutmazsa silinir. |
| Seçili ortam | PlayerPrefs `erlik.environment` (yalnızca Development build) |

Davranış:

- Açılışta önce önbellek gösterilir (salt okunur), sonra `/sync` yapılır.
- Sunucuya ulaşılamazsa son durum salt okunur kalır ve eylemler kapanır.
- Her eylem son `state_version` ve yeni bir `request_id` ile gider. Yanıt gelmezse aynı gövde aynı kimlikle 1 s ve
  3 s arayla yeniden denenir; sunucu ikinci isteğe ilk yanıtı verir.
- 409 `stale_state_version`'da önce `/sync` yapılır, sonra kullanıcıya söylenir. Eylem tekrarlanmaz.
- Kalan süreler sunucunun döndüğü bitiş zamanından ve sunucu saatinden hesaplanır. Saat kaynağı yanıt gövdesindeki
  `server_time`'dır; özeti olmayan yanıtlarda `Date` başlığı kullanılır.

Yerel Docker'a karşı elle deneme:

1. `docker compose -f ops/docker-compose.yml up --build` (yukarıda, Yerel ortamı çalıştır).
2. Unity'de `client/`'ı aç ve herhangi bir sahneyi Play ile başlat. Sağ üstteki **Ağ** düğmesi geliştirici panelini açar.
3. Ortam *development* olsun. **Hesap aç**: misafir hesap ve ilk sync. Kahramanlar, kor ve `state_version` görünür.
4. **Sefer başlat (120 dk)**, sonra **Sync**. Kalan süre sunucu saatiyle iner. Sunucu saati ilerlemediği için sefer
   gerçek zamanda biter; beklemeden denemek için süre dolmadan **Topla**: 409 `not_finished` gösterilir (istemci saati ileri alamaz).
5. Play'i durdur ve yeniden başlat: önce önbellekteki durum ("önbellekten") görünür, eylemler kapalıdır. Sync'ten
   sonra açılır.
6. Docker'ı durdur (`docker compose -f ops/docker-compose.yml stop api`) ve **Sync**: çevrimdışı, son durum salt okunur,
   eylem düğmeleri kapalı. Yeniden başlat ve **Sync**.
7. **Boss oyna**: kat derinliği %100 değilse sunucu 409 `depth_not_full` döner. Kapı açıksa savaş yerelde oynanır ve sonucu sunucu verir.
8. **Önbelleği temizle**, sonra Play'i yeniden başlat: önbellek yok, doğrudan sync.

Testler: `Assets/Tests/EditMode/Net` sahte HTTP katmanıyla çalışır: tek uçuş yenileme; 401 → yenile → tekrar; yenileme
reddi → oturum sıfırlanır; 409 → sync; ağ hatasında aynı istek kimliği; önbellek biçim sürümü; önbellekte sır yok;
Karalık alanı reddi. `tools/ErlikBorcu.ClientNet.Tests` aynı kaynak dosyaları C# 9 ile derler ve süreç içi sunucuya
karşı koşar (Category=Docker): modeller gerçek yanıtlarla alan alan örtüşüyor mu, aynı anda süresi dolan jetonlar tek
yenileme mi yapıyor (aile iptal edilmiyor), misafirden boss sonucuna kadar akış.

### Ancestral Yard hub'ı (F3-02)

Açılış sahnesi `Assets/Scenes/AncestralYard.unity`. Avlunun yedi yeri ve beş sekme:

| Sekme | Açtığı yer |
|---|---|
| **Sefer** (açılışta seçili) | Kuyu: kuyruklar, derin yuva, kalan süre, bekleyen ölüm kararı, başlatma formu (F3-05) |
| **Kuşam** | Konak: kadro (ad, sınıf, yaşıyor/yaralı); kahraman seçilince kuşamı |
| **Örs** | Black Anvil: eritme, reroll, kor (F3-06) |
| **Kuyu** | Avlunun kendisi: yedi yer buradan açılır. Ayna, Mezarlık ve Kapı yalnızca buradan. |
| **Defter** | Ledger of Debt: Paid sütunu, anı sayfaları (F3-07) |

- **Düzen:** dikeyde (360×640) üst bar, savaş şeridi ve Crow'un satırı üstte; panel altta, sekmeler en altta. Kuyu
  sekmesinde panelin yerini avlu alır. Yatayda (640×360) üst bar ve şerit tam genişlikte, avlu solda, sekmeler ve
  panel sağda. Ekran yönü değişince yalnızca yerleşim değişir; açık yer, seçili kahraman ve kapıdaki değiştirme
  korunur (`YardNavigation`).
- **Katmanlar:** `Scripts/Screens/` Unity'siz ekran modeli (`YardModels.Build`): sunucu yanıtından her metni ve
  düğmenin açık/kapalı halini kurar. Oyun kuralı yoktur; sunucu her eylemi yine kendisi denetler. `Scripts/Yard/`
  yalnızca çizer (`YardHub`, uGUI) ve eylemleri `OnlineSession.Run` üstünden `GameClient`'a verir.
- **Kanon:** Blackening sayısı hiçbir ekranda yok. Ayna yalnızca `mirror_face` kademesini, Crow'un satırı yalnızca
  `crow_address`'i kullanır. Dükkan sekmesi, paket, açılır teklif, kırmızı nokta ve rozet yok. İşi bekleyen yerin
  (kapıda biri var, dönüş bekleyen sefer, ölüm kararı) adının yanında yalnızca sade bir `·` durur.
- **Görseller:** her yer sahnede `YardPlaceArt` bileşeni olan adlı bir nesnedir (Kuyu, Black Anvil, Ledger of Debt, Ayna,
  Konak, Mezarlık, Kapı); aynanın dört yüzü `Mirror Faces` altında `MirrorFaceArt`. Sprite atanmamışsa Endesga 32
  renginde kutu görünür. F3-09'da sprite'lar aynı adlı nesnelerin **Sprite** alanına atanır; koddan görsel yolu yoktur.
- **Çevrimdışı ve önbellek:** durum salt okunur görünür, eylem düğmeleri kapalıdır ve panelin başında nedeni yazar.
- **Paid sayacı:** üst bardaki "Paid N" defterin Paid satır sayısıdır (F3-04, F3-07). F3-02'nin 120
  dakikalık geliştirici seferi F3-05'te kaldırıldı: sefer Sefer sekmesindeki formdan başlar.
- **Crow'un balonu (F3-03):** `Screens/CrowVoice` avluya girişte (`on_hub_enter`, ilk durumda bir kez) Core'un replik
  motoruna satır seçtirir. Seferden dönüşün satırı (`on_expedition_return`) F3-05'ten beri balonda değil, dönüş
  raporunun başındadır (aşağıda, Sefer ekranları). Satır
  yoksa (hitap ya da `bark_seed` okunamadı, aday yok) balon hiç görünmez. Alçak tonda (`master_low_voice`) balon
  sönük ve küçük, metin aynı; bu görsel fark yer tutucudur (F3-09). Geçmiş `Net/BarkCache` ile cihazda
  (`cache/erlik-barks-<ortam>.json`) saklanır.
- **Testler:** `Tests/EditMode/Screens` durumdan modele eşlemeyi (ayna kademesi, kapı düğmeleri, çevrimdışı, kalan süre,
  gezinme, Karalık alanı ve satış metni yok), `Tests/PlayMode/YardHubTests` iki düzende yedi yerin açılıp kapanmasını ve
  yön değişince durumun korunmasını sınar. `tools/ErlikBorcu.ClientNet.Tests/YardScreenTests` modeli gerçek sunucu
  yanıtlarından kurar.
- **Ekran görüntüsü:** CI'daki Linux oyuncusu `-yardShots <klasör>` ile örnek durumu (`YardDemo`) açar, iki düzenin
  PNG'lerini yazar ve çıkar (`yard-screenshots` artifact'ı). Sunucuya bağlanmaz. `portrait-alcak-ses` dördüncü kademenin
  sönük balonunu gösterir.

### Giriş katmanı (F3-04)

Giriş ayrı bir sahne değildir: F3-02 avlusunun üstünde bir katmandır (`Yard/IntroStage`). Sunucu giriş sürüyor
dedikçe avlu gece karanlığına gömülür, tek ışık örsün kızıllığıdır (yer tutucu kutu). Metin kutusu dikeyde altta,
yatayda sağdadır.

- **Beş sahne:** Ölüm, Ad, İlk kahraman, Öğretici sefer, İlk eritme (`Screens/IntroScript`). Anlatı cümleleri
  kanondan birebirdir; bir sahnenin sayfaları birleşince kanon metnini verir (`IntroTests.Narration_IsTheCanonWordForWord`).
  Crow'un sözleri replik motorundandır (`CrowVoice.Speak`, `on_intro_name`, `on_intro_first_melt`).
- **Dokunarak ilerleme:** ekrana dokunmak sayfayı çevirir; sayfa değişince metin kısa bir geçişle (0,25 sn) belirir.
  Son sayfada sahnenin düğmesi niyeti gönderir (`IntroCommand`: niyet, kapıdan alma ya da eritme). Geri dönüş yoktur.
  Okunan sayfa istemcidedir (`IntroFlow`); adım sunucudadır, yeniden açılışta sahne ilk sayfasından başlar.
- **Avlunun eylemleri** giriş sürerken kapalıdır (`Giriş sürüyor: önce hikâye.`); Crow'un avlu balonu susar. Giriş
  bitince (eritme ve son iki sayfa) katman kapanır ve avlu açılır.
- **Hikâye anı kilidi:** `Screens/StoryMomentLock.IsHeld(durum)` sunucunun `intro.story_moment`'ını okur; durum ya
  da giriş bilgisi yoksa kilitli sayar. F8'in vitrini ve bütün bildirim yüzeyleri göstermeden önce buna bakar
  (`YardModel.StoryMoment`).
- **Sürüm:** `IntroScript.For(variant)`; yalnızca `first_generation` açık. Bilinmeyen sürümde katman açılmaz, avlunun
  eylemleri yine sunucu bitirene dek kapalıdır.
- **Yer tutucular:** görseller (renkli kutular, F3-09), Paid sütununun satırları (`[PH]`, F3-11), kahramanın dileği
  (`[PH]`, F4-02).
- **Testler:** `Tests/EditMode/Screens/IntroTests` (kanon metni, sahne ve niyet, öğretici seferin beklemesi, yeniden
  açılış, eritmeden sonrası, kilit, satış metni yok), `Tests/PlayMode/IntroHubTests` (iki düzende uçtan uca, geçiş,
  yön değişimi, kilit), `tools/ErlikBorcu.ClientNet.Tests/IntroScreenTests` (gerçek sunucuya, yeniden açılış dahil).
  Ekran görüntüleri `portrait-giris-*` ve `landscape-giris-*`.

### Sefer ekranları (F3-05)

Ekranlar durumu yalnızca istemci katmanından okur (`YardInput.From(GameClient)`), eylemleri onun üstünden gönderir.
Kalan süre sunucu saatiyle hesaplanır (`ServerClock`); ekranda oyun kuralı yoktur, sunucu her eylemi yine denetler.
Model `Screens/ExpeditionModels.cs`'te (`ExpeditionScreens`), çizim `Yard/YardPanel.cs`'te.

- **Başlatma formu (Sefer sekmesi):** tür (sıradan · 24 saat ya da derin · 2 saat), takım (kadrodan, en çok 4;
  seferde, boss savaşında ya da karar bekleyen kahraman seçilemez, nedeni satırında), kat (üst bardaki kata kadar),
  süre ve günlük bütçeden kalan (gün dönümüne kalan süreyle). Sıradan sefer her zaman 1.440 dk gönderir (kanon,
  F1-12: otomatik yenileme yok). Seçimler gezinme durumundadır (`YardNavigation.Draft`): düzen değişince korunur,
  sefer başlayınca boşalır.
- **Derin sefer:** seçilince risk satırı (düz metin ve Crow'un `on_deep_start_risk` satırı, bir kez sorulur) ve açık
  onay: önce takıma gerçeği ya da yalanı söylemek seçilir, sonra "Onaylıyorum: derin sefere gönder".
- **Başlatılamıyorsa** düğme kapalı ve nedeni düz metindir: bütçe bitti, ölüm kararı bekliyor (derin sefer; sunucunun
  `locked_actions`'ı), takım boş, kuyruk ya da derin yuva dolu, onay yok, bağlantı.
- **İlerleme:** üstteki şerit seferi gösterir: takım, boss kapısına kalan derinlik (seferde dalga yok; derinlik
  10 000'de kapı açılır) ve kalan süre. Uygulama kapalıyken geçen süre açılıştaki `/sync`'ten gelir.
- **Yol Tütsüsü:** yalnızca eldeki tütsü (`incense.held`) varsa ve hikâye anı kilidi kapalıysa görünür. Düğmenin
  önündeki not sunucunun önizlemesidir: 120 dk'dan azsa "Yalnızca X dakika tamamlanır". Kapalıysa düğme kapalı ve
  gerekçesi yazılı (süren sefer yok, bütçe bitti, derin sefer, boss savaşı). Satın alma ekranı, teklif ve rozet yok.
- **Dönüş raporu:** toplama yanıtı gelince `Net/ReturnReports` raporu cihaza yazar (`cache/erlik-reports-<ortam>.json`,
  son 10). Rapor panelde açılır: başta Crow'un "sen yokken" satırı (`on_expedition_return`, `[PH]`, asıl metin F3-11),
  sonra sonuç, kor, ganimet kartları (ad, nadirlik, affix'ler, iz; birleştirme yok), yaralılar ve derin seferde ölüm
  kararı (göm/erit). Crow'un satırı rapor ilk gösterildiğinde seçilir ve raporda kalır. Rapor açıkken avlunun balonu
  susar. **Tamam** deyince görüldü sayılır; kapatılmadan uygulama kapanırsa bir sonraki açılışta yine gelir. Görülen
  rapor Defter ve Kuşam'daki "Son dönüşler" listesinden yeniden açılır. Girişin öğretici seferi rapor değildir.
- **Ölüm kararı:** raporda ve Kuyu'da göm/erit düğmeleri; karar verilmeden derin sefer formu "Ölüm kararı bekliyor"
  der.
- **Yer tutucular:** görseller (renkli kutular ve uGUI düğmeleri, F3-09), Crow'un satırları (`[PH]`, F3-11).
- **Testler:** `Tests/EditMode/Screens/ExpeditionScreensTests` (form, süre ve bütçe sunucu saatiyle, tütsü metni ve
  kapalı nedenleri, hikâye anında gizli tütsü, rapor bir kez ve yeniden açılışta, eşya kartı), `Tests/EditMode/Net/ReturnReportTests`
  (rapor dosyası, kapanışta yeniden gelme), `Tests/PlayMode/ExpeditionHubTests` (iki düzende başlat → tütsü → sahte saat
  → dönüş raporu, sahne yeniden açılınca rapor), `tools/ErlikBorcu.ClientNet.Tests/ExpeditionScreenTests` (gerçek
  sunucuya: sıradan ve derin sefer, tütsü, bütçe bitince ret). Sunucu: `Api.Tests/Sync/IncenseApiTests`.
  Ekran görüntüleri `*-sefer-formu`, `*-sefer-derin`, `*-sefer-tutsu`, `*-donus-raporu`.

### Örs ekranı (F3-06)

Örs sekmesi ve avludaki Black Anvil aynı paneli açar. Model `Screens/AnvilModels.cs`'te (`AnvilScreens`), gezinme durumu
`YardNavigation.Anvil`'de (düzen değişince korunur), çizim `Yard/YardPanel.cs`'te. Fiyatlar ve reroll sonucu sunucudan;
ekranda kural hesaplanmaz.

- **Ekran:** elde kor, envanter listesi, seçili eşyanın kartı (ad, nadirlik, Heirloom, affix'ler, iz), **Erit · +X kor** ve
  **Döv · X kor**. Dövmenin önünde ne değişeceği (kilit yok: bütün affix'ler) ve bedel yazar.
- **Reroll:** onay kutusu (değişecek affix'ler, bedel, elde kor) → sonuç: önce ve sonra yan yana, ödenen kor, Crow'un
  `on_item_reroll` satırı. **Bir daha döv** tek dokunuştur; her dokunuş istemci katmanında yeni bir `request_id`'dir.
  Sonuç sunucu seed'inden gelir, uygulamayı kapatıp açmak değiştirmez.
- **Crow'un tepkisi:** sunucunun `crow_tone` bandıyla (9'a kadar alay, 10-20 alay azalır, 21 ve üstü tedirginlik). Satır
  örsün sonucunda görünür; o sırada avlunun balonu susar. Sayaç ve Karalık hiçbir metinde yok.
- **Eritme:** onay (eşya yok olur, +X kor; izi okunmamışsa söyler). **Heirloom** önce uyarı ("soyun yadigârı"), sonra ayrı
  bir son onay ister; ikisi de pas renkli sert kutudur. Kabul edilince örs bir an parlar (paneldeki kızıl kutu ve avludaki
  Black Anvil, `YardHub.GlowSeconds`), kor ve Crow'un `on_item_melt` satırı görünür. Sunucu sayfa yazdıysa
  (`page_written`) küçük bir "Ledger'a bir sayfa yazıldı" işareti ve **Deftere geç** çıkar (F3-07).
- **Kuşanılmış eşya:** Erit kapalı, önce **kuşamdan çıkar** adımı var; kuşanan seferde ya da boss savaşındaysa o da
  kapalı ve nedeni yazar. Kuşanılmış eşya dövülebilir (kuşanan boştaysa).
- **Ölüm kararı (F3-05'in Erit'i):** Kuyu'da ve dönüş raporunda "Erit" aynı sert onay kutusunu açar; onaylanınca karar
  gider ve örs parlar. Göm onaysızdır.
- **Kapalı durumlar:** kor yetmiyor ("dövmek X kor ister, elde Y"), dövülecek affix yok (Common), kuşanılmış, kuşanan
  seferde, bağlantı/giriş kapısı. Kor satın alma, teklif ya da "kor bitti" ekranı yok.
- **Yer tutucular:** görseller (renkli kutular, F3-09), Crow'un satırları (`[PH]`, F3-11), reroll bedeli ve eritme koru
  (`AnvilBalance`, F1-12).
- **Testler:** `Tests/EditMode/Screens/AnvilScreensTests` (Crow eşikleri 9/10/20/21, kor yetmezken kapalı düğme, Heirloom
  onayı, kuşanılmış eşya, ölüm kararının aynı onayı, 25 reroll'da hiçbir metinde sayaç/Karalık yok),
  `Tests/PlayMode/AnvilHubTests` (iki düzende reroll ve Heirloom eritme, art arda 25 reroll'da alaydan tedirginliğe, rapordan
  erit), `tools/ErlikBorcu.ClientNet.Tests/AnvilScreenTests` (gerçek sunucuya: kapat-aç sonrası aynı sonuç, yeni istek
  kimliği, kaybolan yanıtta aynı kimlik, 25 reroll'da ton ve gizli alan yok, eritme koru). Ekran görüntüleri
  `*-ors-secim`, `*-ors-dov-onay`, `*-ors-dov-sonuc`, `*-ors-heirloom`, `*-ors-eritme`, `*-olum-erit`.

### Defter ekranı: Ledger of Debt (F3-07)

Defter sekmesi ve avludaki Ledger of Debt (rahle) aynı paneli açar. Defter sunucuda tutulur; hangi eritmenin hangi
sayfayı yazdığına sunucu karar verir (Core `LedgerMemories`), istemci yalnızca sayfa kimliklerini alır ve metni içerikten
(`anilar.csv`) okur. Model `Screens/LedgerModels.cs`'te (`LedgerScreens`), açık sayfa `YardNavigation.LedgerPage`'de,
çizim `Yard/YardPanel.cs`'te.

- **Paid sütunu:** Crow tutar, baştan görünür. Her eritme (ilk eritme, eşya, kahraman) bir satırdır ve her satırın başında
  tik (`√`) vardır; satır eritileni ve kuşağını söyler. Sayfa yazan satıra dokunmak o sayfayı açar. Hiçbir metin
  "borç azaldı" demez.
- **Sayfalar:** şimdilik yalnızca ata anısı. İzi Tamu'daki bir ataya çıkan eşya eritilince o atanın sıradaki anısı
  yazılır (sıra `anilar.csv`'de, bir anı bir kez). Anılar bitince eritme yalnızca Paid satırı yazar. Kahramanı eritmek
  sayfa yazmaz. Sayfa atanın Earth'teki gerçek adını gösterir (`bosslar.gercek_ad`); adı oyun için uydurulmuşsa
  (`ad_uydurma: evet`) "Blackblood'un kayıtlarından" yazar. Kat 1'de yalnızca Goldblack'in üç anısı var.
- **Düzen:** yatayda (640×360) Paid solda (kayar), sayfa listesi ve açık sayfa sağda; dikeyde (360×640) Paid üstte,
  sayfalar altta. Açık sayfa seçilen sayfadır, seçilmemişse son sayfa. Düzen değişince korunur.
- **Eritme anı:** örsün sonucunda "Ledger'a bir sayfa yazıldı" ve **Deftere geç** (o sayfayı açar). Crow'un tepkisi
  F3-03'ün var olan `on_item_melt` tetikleyicisinden (girişte `on_intro_first_melt`); yeni tetikleyici yok.
- **Kanon:** Owed (Kat 6) hiçbir ekranda, yanıtta ve istemciye giden içerikte yok: kilitli sekme, boş sütun ya da "?"
  da yok. Başka sayfa türleri (kahraman son sözü, faiz satırı, Molten Ancestor, Ancestor at Rest, Black Maidens) boş
  başlık olarak bile yok; model yeni türlere açık (`kind`, F4-04, F4-08), tanınmayan tür gösterilmez. Blackening ve satış
  yüzeyi (satın alma, rozet, defter kabı seçimi) yok.
- **Veri:** `ledger_pages` (`kind`, `memory_id`, `ancestor`, `generation_id`; hesap başına bir anı bir kez:
  `ux_ledger_pages_memory`) ve `ledger_paid` (`source`, `item_id`, `slot`, `rarity`, `hero_name`, `page_number`,
  `generation_id`). Kuşak değişince hiçbir satır silinmez. Migration `LedgerScreen` var olan hesapların giriş sayfasını
  Goldblack'in ilk anısına (`ani_0001`) bağlar ve ilk eritme satırını 1. sayfaya bağlar; eski satırlarda eşya bilgisi
  olmadığı için satır "İlk eritme" yazar.
- **Yer tutucular:** anı metinleri ve gerçek adlar (`[PH]`, F3-11), defterin görseli (renkli kutular, F3-09).
- **Testler:** `Api.Tests/Sync/LedgerApiTests` (sırayla anılar, sonra yalnızca Paid; kahraman eritme; Succession; aynı
  hesap iki cihaz), F2-07 taraması (`NoResponse_AndNoContentPack_MentionsOwed`), `Core.Tests/LedgerMemoriesTests`,
  `MigrationTests` (var olan hesaplar), `Tests/EditMode/Screens/LedgerScreensTests`, `Tests/PlayMode/LedgerHubTests`
  (iki düzende rahle ve sekme, sütunların yeri, eritmeden deftere), `tools/ErlikBorcu.ClientNet.Tests/LedgerScreenTests`
  (gerçek sunucuya). Ekran görüntüleri `*-defter`, `*-defter-sayfa`; `*-ors-eritme` Deftere geç'i gösterir.

### Kat 1: Golden Pit (F3-08)

Kuyu'da (Sefer sekmesi) boss satırı: kapı açıksa **Goldblack'e in** (takım seçimi, önerilen boştakiler), oturum açıksa
**Savaşa dön**, yenildiyse "Kat 1 · Golden Pit temizlendi." Altında açılmış yüzleşmeler yeniden okunur. Akış
`Screens/BossModels.cs`'te (`BossScreens`, `BossFlow`), gezinme `YardNavigation.Boss`'ta, savaş `Net/BossBattle.cs`'te
(Core `BattleRules`/`AutoPlayer`), çizim `Yard/YardPanel.cs`'te, eylemler `Yard/YardHub.cs`'te.

- **Yüzleşme:** sunucunun verdiği satır kimlikleriyle, savaştan önce. PC'de sahne satır satır (**Devam**), mobilde aynı
  yüzleşmenin özeti bir kerede; Redescent karşılaması iki platformda da. **Savaşa** geçince o oturumda tekrar açılmaz.
  Kuyu'dan yeniden okumada tam sahne ile özet arasında geçilir: hiçbir hikâye parçası tek platforma kilitli değil.
- **Savaş:** PC'de (Windows, Editor) elle ve sıra tabanlı: sırası gelenin **Saldır**, **Savun** ve sınıf becerisi
  (Kam'da hedef başına **Şifa**). Mobilde (Android, iOS) aynı kurallar otomatik oynar ve izlenir; sıra arası sabit
  (`YardHub.BossAutoSeconds`), hızlandırma ve atlama yok. Ayrım platforma göredir (`YardHub.Control`), ekran yönüne göre
  değil. Savaş bitince kayıt Core'da sınanır ve bir kez gönderilir; ağ yoksa **Kaydı yeniden gönder**.
- **Sonuç:** sunucunun kararı. Zaferde kor, ganimet ve "temizlendi"; yenilgide yaralılar ve **Yeniden dene**; retde
  "Sunucu savaşı doğrulamadı", ödül yok, **Yeniden dene**. Crow `on_boss_win`/`on_boss_loss`; retde susar.
- **Şerit:** seferde kormos dalgası ve boss'a kalan dalga ("Gilded Kormos ×2 · boss'a 5 dalga"), ikisi de sunucudan.
- **Kat 2 görünmez:** dalgası olmayan kat üst barda, formda ve Kuyu'da yok; Kat 1 bitince üst bar Kat 1'de kalır.
- **Satış yok:** savaşta, yüzleşmede ve sonuçta hikâye anı (`StoryMoment`): satış yüzeyi, reklam, rozet yok; tütsü
  boss savaşında kapalı ("Boss savaşında tütsü yanmaz.", eldeyse).
- **Yer tutucular:** kormos ve hamle adları, kormos statları, yüzleşmenin ilk satırı dışındaki metinler (`[PH]`, F3-11);
  savaşın görseli (çubuk ve metin, F3-09).
- **Testler:** `Tests/EditMode/Screens/BossScreensTests` (iki yol aynı kayıt, uydurma kayıt, yüzleşme, şerit, Kat 2,
  satış/Blackening taraması), `Tests/PlayMode/BossHubTests` (iki düzende PC elle ve mobil otomatik, ret ve yeniden deneme,
  karşılama, yön değişimi), `tools/ErlikBorcu.ClientNet.Tests/BossScreenTests` (gerçek sunucuya). Ekran görüntüleri
  `*-boss-kapi`, `*-yuzlesme-pc`, `*-yuzlesme-mobil`, `*-karsilama`, `*-boss-pc`, `*-boss-mobil`, `*-boss-zafer`,
  `*-boss-ret`.

## CI ve Unity lisansı

| İş | Ne yapar | Ne zaman |
|---|---|---|
| `core-server` | Core'u, sunucuyu ve araçları derler. PostgreSQL ve Redis ile bütün .NET testlerini (kimlik entegrasyon testleri dahil) koşar. Ardından iki adım daha koşar: Faz 2 kapısı (`play-floor1`, `forge-boss`) ve ErlikCli'nin çalışan API'ye karşı denemesi | Her PR, `main`'e push |
| `core-dll-sync` | Core'u derler, `client/` altındaki DLL'le aynı mı bakar | Her PR, `main`'e push |
| `build-test` | Üstteki ikisi geçtiyse geçer (branch korumasındaki zorunlu kontrol) | Her PR, `main`'e push |
| `unity-gate` | Unity işleri koşsun mu, karar verir | Her PR, `main`'e push |
| `unity-test` | EditMode ve PlayMode testleri | `client/` değişince (PR'da ve `main`'e push'ta); elle `workflow_dispatch` |
| `unity-build` | Android APK, Windows EXE ve Linux IL2CPP oyuncusu (determinizm karşılaştırması); çıktılar 7 gün saklanır | `unity-test` ile aynı |

`core-server` testleri `--blame-hang-timeout 5m` ile koşar. 5 dakikadan uzun asılan test kesilir. Bıraktığı döküm
iş kırılınca `test-hang-dumps` adıyla 7 gün saklanır.

Çıktılar: Actions > ilgili `unity` çalışması > Artifacts (`BlackAnvil-Android`, `BlackAnvil-StandaloneWindows64`,
`BlackAnvil-StandaloneLinux64`, `determinism-il2cpp`).

### Unity lisansını ekle (bir kez)

Secrets eklenene kadar Unity işleri "skipped" görünür ve PR'ı engellemez. Fork'tan gelen PR'larda da
atlanır, çünkü GitHub onlara secrets vermez.

1. Unity Hub'da oturum aç: Preferences > Licenses > Add > **Get a free personal license**.
   Listede lisans görünse bile bu adımı yap; lisans dosyasını bu adım oluşturur.
2. Dosyayı bul: Windows'ta `C:\ProgramData\Unity\Unity_lic.ulf` (`ProgramData` gizli klasördür).
3. GitHub'da Settings > Secrets and variables > Actions > New repository secret ile üç secret ekle:
   - `UNITY_LICENSE`: `.ulf` dosyasının **tüm içeriği**
   - `UNITY_EMAIL`: Unity hesabının e-postası
   - `UNITY_PASSWORD`: Unity hesabının şifresi
4. Dene: Actions > unity > **Run workflow**.

Bu değerleri hiçbir dosyaya, PR'a ya da yoruma yazma: depo herkese açık. CI "lisans/koltuk dolu" hatası
verirse Unity Hub'dan çıkış yap; Personal lisans yerelde böyle geri verilir.
Ayrıntı: [GameCI aktivasyon](https://game.ci/docs/github/activation).

## Çekirdek kuralları (ErlikBorcu.Core)

Determinizm için `ErlikBorcu.Core` içinde şunlar **yasaktır**:

- `float` / `double` / `decimal` — sayılar tamsayı ya da sabit noktalıdır (`Fixed`).
- `DateTime.Now` / `DateTime.UtcNow` — zaman dışarıdan parametre olarak verilir.
- `UnityEngine` — çekirdek Unity'ye bağlı olamaz.

`ErlikBorcu.Core.Tests` bunları iki yoldan denetler: derlenmiş imzalar (yansıma) ve kaynak taraması
(metot gövdeleri dahil; `System.Random`, `Guid.NewGuid` ve `Stopwatch` da yasak).

### Rastgelelik ve seed hiyerarşisi

Bütün rastgelelik `ErlikBorcu.Core.Random.XorShift128Plus` üzerinden gelir: yalnızca tamsayı API'si
(`NextULong`, `NextUInt`, `NextInt`, `NextBool`, `Chance(pay, payda)`), durumu `State` ile alınır ve
`FromState` ile kaldığı yerden sürer.

Seed'ler Teknik Mimari'deki ağacı izler. Her dalın kendi türü vardır ve bir tür yalnızca ağaçtaki
çocuklarını türetebilir; yanlış dalda türetme derlenmez.

```
KolSeed (kök, yalnızca sunucu)
├─ Gen(kuşak_no)                       GenSeed
│  ├─ Descent(iniş_no)                 DescentSeed     0 = ilk iniş, her Yeniden İniş +1
│  │  ├─ Sefer(sefer_id)               SeferSeed
│  │  │  └─ Minute(dakika_no)          MinuteSeed      öldürme, loot, eşya üretimi
│  │  ├─ Deep(derin_sefer_id)          DeepSeed
│  │  │  ├─ CreateDeathRandom()                        ölüm zarı (%6)
│  │  │  ├─ CreateVictimRandom()                       takımdan kim ölür
│  │  │  └─ Minute(dakika_no)          MinuteSeed      loot
│  │  ├─ Boss(kat_no, oturum_no)       BossSeed        savaş; istemciye gider (F2-06)
│  │  └─ BossLoot(kat_no, oturum_no)   BossLootSeed    zafer ganimeti; yalnızca sunucu
│  ├─ Bark(gün_no)                     BarkSeed        replik seçimi; istemciye gider (/sync bark_seed, F3-03)
│  │  └─ H(bark, PICK, tetikleyici_anahtarı, tetiklenme_no)  tek seçimin çekişi (BarkEngine)
│  └─ Intro()                          IntroSeed       öğretici seferin eşyası (F3-04); yalnızca sunucu
├─ Reroll(item_id, reroll_sayısı)      RerollSeed
└─ Door(gün_no)                        DoorSeed        o günün şablon kahramanı (F2-08)
   └─ Roster(dönüş_no)                 RosterSeed      kadro alt sınırı kahramanı (F2-08)

SeasonSeed (sezon başına sunucu sabiti, yalnızca sunucu)
├─ Raid(hafta_no, ocak_id)             RaidSeed
└─ Pvp(maç_id)                         PvpSeed
```

```csharp
var rng = kol.Gen(kusak).Descent(inis).Sefer(seferId).Minute(dakika).CreateRandom();
```

Her dal tek bir fonksiyonla türetilir: `SeedHash.H(üst, SeedTag, params ulong[])`. Önce etiket, sonra
parametre sayısı, sonra parametreler sırayla SplitMix64 ile karıştırılır; bu yüzden hem parametrelerin
sırası hem sayısı sonucu değiştirir. Etiketin değeri adının ASCII baytlarıdır (`GEN` = `0x47454E`).

**`KolSeed` istemciye asla gitmez.** Hesap açılınca sunucuda CSPRNG ile üretilir. İstemci kökü bilseydi
bütün loot'u ve reroll'ları önceden görebilirdi. Bunu kod da zorlar: `KolSeed` ile `SeasonSeed` sınıftır,
kurucuları ve `Value` alanları `internal`'dır. `InternalsVisibleTo` yalnızca sunucudaki `ErlikBorcu.Domain`'e
(ve Core testlerine) açıktır. Kökleri yalnızca `ErlikBorcu.Domain.Seeds.RootSeeds` üretir, saklanan
değerden geri kurar ve saklamak için okur. Unity tarafı kök oluşturamaz. `InternalsVisibleTo` imzasız bir
adı eşlediği için CI'daki core-dll-sync işi bu listeyi Core kaynağından okur ve `client/` altında aynı adı
(büyük/küçük harf gözetmeden) taşıyan bir asmdef bulursa kırılır
(`python3 .github/scripts/check_internals_visible_to.py`). Kökün altındaki seed'ler (örneğin
`BossSeed`) sunucu gönderirse istemcide `new BossSeed(değer)` ile kurulabilir.

Testlerdeki sabit değerler (test vektörleri) bağımsız bir Python referansından üretildi ve bilerek kodda
yazılıdır: üreteç, `H` ya da etiketler değişirse kırılırlar, çünkü o zaman kayıtlı oyunlar ve yeniden
oynatmalar da bozulur.

### Sayılar ve statlar

Kesirli her değer `ErlikBorcu.Core.Numerics.Fixed` ile tutulur: `long` tabanlı, ondalık ölçekli sabit nokta.
Ölçek `Fixed.Scale = 1_000_000` (1.0 = 1 000 000 ham değer); tek tanım yeri orasıdır.

| Konu | Kural |
|---|---|
| Yuvarlama | Tek kural: en yakına, yarımda sıfırdan uzağa (2.5 → 3, −2.5 → −3). Çarpma, bölme, oran ve `RoundToLong` kullanır; toplama ve çıkarma kesindir. |
| Taşma | Sessiz değil: sığmayan sonuç `OverflowException`, sıfıra bölme `DivideByZeroException`. Çarpma ve bölmenin ara sonucu 128 bittir; yalnızca sonuç sığmazsa taşar. |
| Dönüşüm | `FromInt`, `FromRaw`, `FromRatio(pay, payda)`, `FromPermille` (binde bir), `FromPercent` (yüzde puanı). float, double ve decimal'den dönüşüm yoktur. |

Statlar `ErlikBorcu.Core.Stats.StatCalculator.Compute(stat, taban, değiştiriciler)` ile hesaplanır.
Sıra sabittir: önce bütün `Flat`'ler eklenir, sonra `Percent`'ler toplanıp bir kez uygulanır
(`× (1 + toplam)`), sonra `Multiplier`'lar tek tek çarpılır. Her adım aynı kuralla yuvarlanır.
Değiştiricilerin geliş sırası sonucu değiştirmez: her grup ham değere göre sıralanıp uygulanır
(yuvarlama yüzünden çarpanların sırası yoksa sonucu değiştirebilirdi).

Test vektörleri `tools/reference/fixed_point_ref.py`'den gelir (`python3 tools/reference/fixed_point_ref.py`):
tekil işlemler, iki 10 000 adımlık rastgele zincirin özeti (biri tam 64 bit aralığında, taşmalar dahil) ve
stat örnekleri.

### Eşyalar (ErlikBorcu.Core.Items)

`new ItemGenerator(paket).Generate(kat, rng)` bir değişmez `ItemInstance` üretir. Üretici seed türetmez: RNG
çağıran taraftan gelir. Sefer dakikası için `SeferSeed.Minute(d).CreateRandom()`, derin sefer loot'u için
`DeepSeed.Minute(d).CreateRandom()` kullanılır. Çekiş sırası sabittir ve Python referansı
(`tools/reference/item_generation_ref.py`) aynı sırayı izler:

1. Kimlik: `NextULong()`. Aynı RNG durumu aynı kimliği verir; F1-05'teki `reroll_seed` bu kimliği kullanır.
2. Nadirlik: katın sırasına göre ağırlık tablosundan (`ItemBalance`) seçilir.
3. Ancestral ise katın atasının set parçalarından biri seçilir. İçerikte o setin parçası yoksa sonuç Epic olur
   ve bu adımda çekiş yapılmaz.
4. Epic ise ve içerikte katın atasına ait elle yazılmış Epic eşya varsa onlardan biri seçilir; yoksa genel bir Epic
   üretilir.
5. Yuva: taban eşyanın yuvası; taban eşya yoksa üç yuvadan biri eşit olasılıkla.
6. Affix'ler: nadirliğe göre adet kadar, yuvaya izinli ve ağırlığı 0'dan büyük havuzdan `nadirlik_agirligi`
   ile, tekrarsız. Değer `NextLongInclusive(min.Raw, max.Raw)` ile çekilir; aralık iki uçta da kapalıdır.

Affix'ler stat'a `Percent` değiştiricisi olarak katılır (`ToModifiers()`), ardından
`StatCalculator.Compute`'a verilir.

- **İz:** Tamu'dan yeni düşen eşyanın izi, düştüğü katın atasıdır ve okunmamış başlar.
  - Her eşya tek bir iz taşır (`Trace`). `WithHeroTrace(kahraman)` izi yalnızca eşyanın hiç izi yoksa yazar: ata izi
    ya da önceki bir kahramanın izi ezilmez, ikinci iz eklenmez. `WithTraceRead()` izi okunmuş yapar.
  - `AsHeirloom()` eşyayı Heirloom işaretler (Redescent). `ForSuccession(kuşak)` eşyayı Heirloom yapar ve izini
    önceki Erlik ile değiştirir.
  - Sayı sınırları (3 ve 1) F2'de sunucudadır.
  - `JourneymanMayMelt(nadirlik)`, Örs Kalfası'nın bir eşyayı eritip eritemeyeceğini söyler. Kalfa set parçasına,
    Heirloom'a, Epic'e ve okunmamış izli eşyaya dokunmaz.
- **Set:** `SetCatalog` içerikten kurulur.
  - Her boss'un `set_id`'si katının Ata setidir; `esyalar`'da o `set_id`'yi taşıyan eşyalar setin parçalarıdır ve
    Ancestral olmalıdır.
  - `SetCollection` düşmüş parçaları tutan değişmez bir koleksiyondur. `IsComplete(set)` Black Maiden koşulunu sorar.
  - `ItemInstance.IsSetPiece` eşyanın set parçası olup olmadığını söyler. Setin +5 Blackening etkisi burada değil,
    F1-10'dadır.

`ItemBalance`'taki nadirlik ağırlıkları ve affix sayıları yer tutucudur (denge değeri, F1-12'de ayarlanacak).
Testler, gerçek içerikten bağımsız olarak `core/ErlikBorcu.Core.Tests/TestData/item-pack.json` ile kurulur.

### Kara Örs (ErlikBorcu.Core.Anvil)

`new BlackAnvil(paket)` eritme ve reroll yapar. İşlemler saftır: girdi eşya değişmez. Örs kor bakiyesine ve
Karalığa dokunmaz; sonucu döner, uygulamak sunucunun işidir (F2-05). Ak Örs aynı kuralları kullanır.

- **Eritme:** `Melt(eşya)` bir `MeltResult` döner: verilen kor (`Embers`) ve eşyanın yok olduğu bilgisi.
  - Kor miktarı eşyanın düştüğü kata ve nadirliğine göre `AnvilBalance`'tan gelir.
  - Her eşya eritilebilir: Heirloom, set parçası ve okunmamış izli eşya dahil. Örs Kalfası'nın sınırları ayrıdır
    (`JourneymanMayMelt`).
  - Eşya eritmek Karalığı değiştirmez, bu yüzden olay üretilmez. Ölen kahramanı eritmek F1-10 ve F2-04'te.
- **Reroll ("kaderi dövmek"):** `Reroll(eşya, rng, kilitliAffixler)` bir `RerollResult` döner: yeni eşya, kor bedeli
  ve olaylar.
  - Affix'ler ve değerleri, eşya üretimindeki çekişle (F1-04) yeniden çekilir. Nadirlik, taban eşya, yuva, kimlik,
    iz ve Heirloom işareti aynı kalır.
  - `ItemInstance.RerollCount` her reroll'da +1 olur.
  - RNG seed türetilmeden verilir; sunucuda `kol.Reroll(eşya.Id.Value, (ulong)eşya.RerollCount).CreateRandom()`.
    Sayaç ilerlemedikçe aynı yaprak aynı sonucu verir, yani uygulamayı kapatıp açmak sonucu değiştirmez.
  - Kilitli affix (ileride Kırık Kalıp) değeriyle ve yerinde kalır ve havuza girmez. Şimdilik liste hep boş gelir.
  - Common eşyanın affix'i yoktur, reroll edilemez (`CanReroll`).
- **Karalık olayı:** Bir eşyanın 21. reroll'u bir kez `ExcessiveReroll` olayı üretir (kanon: 20'den fazla reroll,
  eşya başına bir kez). Delta (+1) F1-10'da. `BlackeningOccurrence.ExcessiveReroll` eşyanın kendisini
  (`ItemInstanceId`, 16 haneli onaltılık) konu alır, taban eşya tipini değil: aynı taban eşyadan iki ayrı eşya ayrı
  sayılır (F2-05'te düzeltildi).
- **Kuşak sayacı:** `GenerationRerolls` kuşak boyunca yapılan toplam reroll'u sayar. `ExceedsFatesmithThreshold`
  500'ü aşınca doğru olur (kanon: o kuşağın eski Erlik'i Kat 4'e iner).

- **Tam set:** `AncestorSet.IsWornBy(kuşam)` ve `SetCatalog.WornBy(kuşam)` bir kahramanın kuşamının setin bütün
  parçalarını taşıyıp taşımadığını söyler. Parçası olmayan set giyilmiş sayılmaz. Karalık (+5, set başına kuşakta bir
  kez) `FullAncestorSet` olayıyla.

`AnvilBalance`'taki eritme koru ve reroll bedeli yer tutucudur (denge değeri, F1-12'de ayarlanacak). Test vektörleri
`tools/reference/anvil_ref.py`'den gelir.

### Sıradan sefer (ErlikBorcu.Core.Expeditions)

`new ExpeditionPlan(paket, kat, takım, süre, başlangıçDerinliği, seferSeed, korÇarpanı)` sunucunun sakladığı anlık
görüntüdür. Takımın her üyesi bir `ExpeditionMember`'dır: kahraman, sınıf, kuşam (yuva başına en fazla bir eşya) ve
yaralı olup olmadığı.

- **Takım gücü** planda bir kez hesaplanır ve sefer boyunca değişmez. Her kahramanın Damage, Toughness ve Speed
  statları `StatCalculator`'dan geçer: sınıf tabanı, kuşamın affix'leri ve yaralıysa her stata `Multiplier 0.8`.
  Takım gücü bu statların toplamıdır.
- **Dakika:** her dakika yalnızca kendi yaprağını kullanır: `seferSeed.Minute(dakika).CreateRandom()`.
  - Önce öldürülen kormos sayısı çekilir.
  - Sonra her öldürme için loot şansı çekilir; tutarsa aynı RNG ile `ItemGenerator.Generate` çağrılır.
  - Kor ve derinlik artışı RNG kullanmaz.
- **Durum:** `plan.Start().Advance(n)` ya da `plan.Run()`. Dakika dakika ilerletmek ile tek seferde N dakika
  hesaplamak aynı durumu verir; F2-03'teki `/sync` buna dayanır.
- **Derinlik:** onbinde bir tamsayıyla tutulur (`Depth`, 10000 = %100). Yalnızca geçen süreyle artar; enerji yoktur.
  - %100'de `BossGateOpen` açılır ve derinlik %100'ü geçmez.
  - Kapı açılınca sefer sürer. Boss savaşı F1-09'da.
- **Yenilgi:** güç katın zorluğunun altındaysa takım ⌊10 × güç / zorluk⌋ dakika (en az 1, en fazla süre) savaşır, sonra
  sefer yenilgiyle biter.
  - O dakikalarda kazanılanlar kalır.
  - `ReturningTeam()` takımın tamamını döndürür, kimse ölmez. Yenilgide herkes yaralıdır; yenilgi yoksa yaralılar
    iyileşir. Dönen kuşamda izsiz eşyalara kahraman izi yazılır; izli eşyanın izi değişmez.
- **Kor çarpanı:** dakika başı kor bu çarpanla çarpılıp yuvarlanır. Şimdilik 1.0; Örs ısısı ve Kat 3 reddi sonraki
  görevlerde hesaplanacak.

`ExpeditionBalance`'taki değerler yer tutucudur (denge değeri, F1-12'de ayarlanacak); %20 yaralanma kanondur. Test
vektörleri `tools/reference/expedition_ref.py`'den gelir.

### Günlük yol bütçesi ve çevrimdışı sınır (ErlikBorcu.Core.Expeditions.DailyBudget)

Zaman her zaman sunucu saatinden gelir: Unix UTC saniye, cihaz saati hiç kullanılmaz.

- **Gün:** `GameDay.FromUtcSeconds(utc)` gün numarasını UTC'den hesaplayan tek fonksiyondur.
  - Gün dönümü Türkiye saatiyle 04:00, yani UTC 01:00. Türkiye UTC+3 sabittir, yaz/kış saati yoktur.
  - door_seed ve bark_seed'deki gün_no `gün.SeedValue`'dur.
  - `DailyCounter` aynı güne bağlı günlük sayaçtır: kuyruk bütçesi, ileride reklam (günde 3), Kandil'in günlük tütsüsü
    ve kapıya gelen şablon kahraman.
- **Kuyruk:** `ExpeditionQueue` bir sıradan sefer kuyruğudur ve değişmezdir.
  - `Advance(utc, kandil)` geçen zamanı işler; `Visit` oyuncunun dönüşüdür. `Start` ve `Collect` sefer başlatıp toplar,
    `UseIncense` tütsü kullanır.
  - Sefer, şu üç sınırın en küçüğü kadar ilerler:
    1. geçen gerçek zaman: son dönüşten en fazla 12 saat, Kuyu Kandili ile 24 saat;
    2. o günün kalan bütçesi (kuyruk başına 1 440 dakika);
    3. seferin kalan süresi.
  - Bütçe dolunca kuyruk 04:00'e kadar bekler. Çevrimdışı sınır yüzünden geçmeyen dakikalar bütçede kullanılmadan durur.
- **Yol Tütsüsü:** süren seferin 120 dakikasını anında tamamlar ve bugünkü bütçeden düşer, yani günlük toplamı artırmaz.
  - Kalan bütçe ya da seferin kalanı 120 dakikadan azsa kalanı tamamlar (`Partial`).
  - Bütçe doluysa, süren sefer yoksa ya da derin seferde kapalıdır (`Closed`); kapalı sonuçta tütsü harcanmaz.
  - Derin sefer kontrolünün tek yeri `RoadIncense.ClosedReasonFor`.

Test vektörü `tools/reference/daily_budget_ref.py`'den gelir.

### Derin sefer (ErlikBorcu.Core.Expeditions.Deep)

Kanon değerleri `DeepRules`'tadır: 120 dakika, %6 ölüm (binde 60), 3 kat ganimet.

- **Plan:** `DeepExpeditionPlan` sıradan seferin simülasyonunu kullanır.
  - Dakika yaprağı `H(deep_seed, MINUTE, dakika)`.
  - Öldürme sayısı aynı yapraklı sıradan seferle aynıdır. Öldürme başına loot şansı (binde 25 → 75) ve kor 3 kattır.
  - Derinlik normal hızla artar.
- **Ölüm zarı:** sefer başına bir kez, `H(deep_seed, DEATH, 0)` ile binde 60.
  - Dakikalara, takım büyüklüğüne, güce, yaralılığa ve yenilgiye bağlı değildir.
  - Ölüm varsa kurban `H(deep_seed, VICTIM, 0)` ile, kahraman kimliğine göre sıralı takımdan seçilir; giriş sırası
    kurbanı değiştirmez.
- **Sonuç:** `DeepExpeditionResult` şunları içerir:
  - sefer durumu (öldürme, loot, kor, derinlik);
  - ölen kahraman ve envantere dönen kuşamı;
  - sağ dönenler (yenilgide yaralı, değilse iyileşmiş);
  - ölüm varsa `PendingDecision = BuryOrMelt`. Karar F2-04'te, Karalık F1-10'da.
- **Yenilgi:** sıradan seferdeki gibi; takım ⌊10 × güç / zorluk⌋ dakika savaşır ve yaralı döner. Yuva yine de 120 gerçek
  dakika dolu kalır.
- **Yuva:** `DeepSlot` tek yuvadır ve değişmezdir.
  - Sefer başladıktan 120 gerçek dakika sonra biter. Çevrimdışı sınır ve günlük bütçe yoktur.
  - Bitmiş ama toplanmamış sefer yuvayı tutar. Toplamak yeni sefer başlatmaz; her sefer elle başlatılır.
  - Yol Tütsüsü kapalıdır (`RoadIncense.ClosedReasonFor(Deep)`).
- **Pano:** `ExpeditionBoard` kuyrukları ve derin yuvayı birlikte tutar. Yuva kurallarının tek yeri burasıdır.
  - Reddedilen başlatma panoyu değiştirmez. Sebepler: `DeepSlotOccupied`, `PendingDeathDecision`, `HeroOnDeepExpedition`,
    `HeroOnOrdinaryExpedition`, `HeroAwaitingDeathDecision`, `QueueBusy`.
  - Kahraman, seferi toplanana kadar o sefere aittir.
  - Derin yuva kuyruk sayısına girmez, sıradan kuyruklarla aynı anda yürür.
- **Toplama:** `CollectDeep` yuvayı ve sağ dönenleri serbest bırakır. Ganimet, kor ve ölenin kuşamı `Inventory`'ye
  geçer; `CollectOrdinary` de sıradan seferin ganimetini ve korunu envantere geçirir.
- **Göm/erit kilidi:** ölen kahraman `PendingDeaths`'e girer ve kararı bekler.
  - Kadroda görünür ama hiçbir sefere konamaz (`HeroAwaitingDeathDecision`).
  - Bekleyen karar varken yeni derin sefer başlatılamaz (`PendingDeathDecision`). Sıradan seferler etkilenmez.
  - Toplama kararı vermez (kanon: Kuyu Kandili ganimeti toplar ama gömme kararını vermez). Kararın kendisi F2-04'te.

Test vektörü `tools/reference/deep_ref.py`'den gelir.

### Boss savaşı (ErlikBorcu.Core.Combat)

Sıra tabanlıdır. PC'de oyuncu elle, mobilde otomatik oyuncu oynar; ikisi de aynı iki fonksiyondan geçer.

- **Rastgelelik:** yalnızca `boss_seed = H(descent_seed, BOSS, kat_no, oturum_no)`. Savaşın bütün çekişleri bu
  yapraktan kurulan tek akıştan (`BossSeed.CreateRandom()`) sırayla gelir.
- **Durum:** `BattleState` değişmezdir: takım (stat, can, savunma, beceri bekleme), boss (stat, can, güç yığını, tuzak),
  tur sayacı ve sıra.
  - Kahraman statları `ExpeditionMember.StatValue` ile F1-02 sırasıyla hesaplanır; yaralı kahraman %20 zayıftır.
  - Tur başında ayaktaki herkes hıza göre sıralanır. Eşitlikte kahraman boss'tan önce gelir, kahramanlar kimliğe göre.
- **Girdi:** `TurnInput` (kahraman, eylem, hedef). Eylemler `Attack`, `Defend` ve `Skill`.
  - Beceriler: Alp Siper, Avcı Nişan, Kam Şifa, Kurt Tuzak.
  - `BattleLog` kaydı metne çevirir (`hero_0001 Attack boss`); F2-06 ağdan bu biçimde gönderir.
- **Tur çözümü:** `BattleRules.Resolve(durum, girdi, rng)` yeni durumu ve olayları döndürür. Sonra sıra bir kahramana
  gelene kadar boss oynar. Hasar Fixed ile hesaplanır.
- **Otomatik oyuncu:** `AutoPlayer.Choose` yalnızca girdi seçer, savaşı çözmez; RNG kullanmaz. `AutoPlayer.Play` bir
  girdi kaydı üretir.
- **Yeniden oynatıcı:** `BattleReplay.Run(boss_seed, başlangıç, kayıt)` sonucu ve SHA-256 hash'ini verir.
  - Geçersiz girdi açık bir hatayla ve kayıttaki sırasıyla reddedilir: sıra dışı, yerdeki kahraman, bilinmeyen
    kahraman, yanlış hedef, hazır olmayan beceri, eksik ya da fazla kayıt, okunamayan satır.
  - Hash Core'daki SHA-256 ile hesaplanır (`ErlikBorcu.Core.Hashing`), platform kriptografisine bağlı değildir.
- **Sonuç:** kazandı/kaybetti, tur sayısı ve ayakta kalanlar.
  - Kimse ölmez; canı biten kahraman yere serilir.
  - Yenilen takımın tamamı yaralı döner; zaferde yalnızca yere serilenler yaralıdır.
- **Zorluk değiştiricisi:** Kat 3'ü reddeden için "kurbansız ve daha zor"; şimdilik 1.0
  (`BattleBalance.Difficulty(kat_sırası, kat3_reddi)`; sunucu oturum açarken bunu çağırır). Boss'un canı, hasarı ve
  dayanıklılığı bununla çarpılır.
- Yol Tütsüsü boss savaşında kapalıdır (`RoadIncense.ClosedReasonFor(BossBattle)`).

- **Zafer ödülü:** `BossReward.Victory(paket, kat, boss_loot_seed, kor_çarpanı)`: kor ve ganimet (F2-06 sunucusu yazar).

`BattleBalance`'taki bütün değerler yer tutucudur (denge değeri, F1-12'de ayarlanacak). Şimdilik yalnızca Goldblack
(boss_0001) tanımlı. Test vektörü `tools/reference/boss_ref.py`'den gelir.

### Karalık ve güven (ErlikBorcu.Core.Lineage, ErlikBorcu.Core.Trust)

- **Karalık (`Blackening`):** 0-100 gizli tamsayı, kuşak başına. İlk kuşak 20'den başlar, değer 0-100'e sıkıştırılır.
  - `Apply(olay)` kanon tablosundaki deltayı uygular. "Bir kez" kuralına takılan olay `AlreadyApplied` döner, deltası
    0'dır.
  - Her değişiklik günlüğe girer: olay, delta, önceki ve sonraki değer. Sunucunun karalik günlüğü buna dayanacak.
  - Kuşak değişiminde (`NextGeneration`) mektuba göre 30 ya da 10'dan başlar. Yazılan adlar ve soy boyunca kalan
    kurallar geçer.
- **Gizlilik:** Karalık sayısı ve günlüğü `internal`'dır; yalnızca sunucu (ErlikBorcu.Domain) okur. Dışarıya yalnızca
  kademe çıkar: `Tier`, `CrowAddress` (Karga'nın hitabı), `MirrorFace` (aynadaki yüz).
  - Eşikler 25 / 60 / 85'tir ve geri dönülebilir.
  - Hitap ve ayna yalnızca enum'dur; metinler içerik paketinin işi.
- **Ysolde'nin güveni (`YsoldeTrust`):** 0-5, kuşak başına. Ysolde gelince 0'dan başlar.
  - Kat 7'de dinlemek +2; Crow'u dinleyen almaz.
  - Sorusuna cevap +1, kuşakta en fazla 2 kez.
  - Geldikten sonraki her 5 gömme +1.
  - Bir kahramanı eritmek −1; güven 0'ın altına düşmez.
- **Kahraman güveni (`HeroTrust`):** 0-5, kahraman başına.
  - Olay tablosu ve savaş çarpanı yer tutucudur (`HeroTrustBalance`, F1-12).
  - `ExpeditionMember` güveni taşır. Güven 0'dan büyükse her stata çarpan ekler; bu hem sıradan, derin seferi hem
    boss savaşını etkiler. Güven 0'da hiçbir şey değişmez.

Test vektörü `tools/reference/lineage_ref.py`'den gelir (`TestData/lineage-vector.txt`).

### Determinizm testi (ErlikBorcu.Core.Determinism)

`DeterminismSuite` sabit kök seed'den 1 000 simülasyon koşar: sıradan ve derin sefer, boss savaşı (otomatik oyuncu ve
yeniden oynatıcı), eşya üretimi, reroll ve eritme, günlük bütçe ve tütsü, Karalık ve güven olay dizileri. İçerik,
Core'a gömülü test paketidir; oyunun gerçek içeriği değişince hash değişmez.

- **Kanonik kayıt:** `NNNN|Tür|yük`, UTF-8. Tamsayılar ondalık, mantıksal değerler 0/1, yok değer `-`.
  - Set hash'i, her kaydın sonuna `\n` eklenip birleştirilmesinin Core SHA-256'sıdır.
- **Altın dosya:** `core/determinism/golden.txt`; set hash'i ve senaryo başına 16 haneli özet.
  - .NET testi (`DeterminismSuiteTests`) farkta ilk farklı senaryonun numarasını ve türünü yazar.
  - Kurallar ya da set bilinçli değişirse dosya yeniden üretilir:
    `ERLIK_WRITE_GOLDEN=1 dotnet test core/ErlikBorcu.Core.Tests --filter DeterminismSuiteTests`.
    Neden değiştiği PR açıklamasına yazılır.
- **IL2CPP (CI):** `unity-build`'in Linux işi IL2CPP oyuncusunu derler ve
  `-batchmode -nographics -determinism` ile koşar; hash altın hash'ten farklıysa iş kırılır.
- **Python:** `tools/reference/determinism_ref.py` 150 senaryoluk alt kümenin hash'ini bağımsız hesaplar; CI karşılaştırır.

**Telefonda doğrulama (Android, elle):**

1. `unity-build`'in `BlackAnvil-Android` APK'sını kur ve oyunu aç.
2. Ekranın altındaki **Determinizm testi (1000 senaryo)** düğmesine bas. Birkaç saniye sonra ekrana
   `Determinizm: 1000 senaryo, … ms, hash <64 hane>` satırı düşer.
3. Aynı hash logcat'te de görünür: `adb logcat -s Unity | grep DETERMINISM_HASH=`.
4. Hash'i `core/determinism/golden.txt`'teki `suite` satırıyla karşılaştır. Aynıysa telefon da sunucuyla aynı sonucu
   üretiyor demektir; farklıysa PR'a hash'i ve cihaz modelini yaz.

## Komut satırı test istemcisi (tools/ErlikCli, F2-09)

Sunucunun uçlarını komut satırından oynar. Sunucuya yalnızca HTTP üzerinden bağlanır. Boss savaşını Unity istemcisi gibi
yerelde Core'la oynatır ve girdi kaydını gönderir. Kurulum, bütün komutlar, zaman ve staging'de elle deneme:
[tools/ErlikCli/README.md](tools/ErlikCli/README.md).

```bash
dotnet run --project tools/ErlikCli -- guest --server local
dotnet run --project tools/ErlikCli -- play-floor1 --server local    # gerçek zamanda yaklaşık 2 saat sürer
```

**Faz 2 kapısı:** "Kat 1 sonuna kadar oynanıyor; boss sonucu sahtelenmeye çalışıldığında sunucu reddediyor." Bu kapı
`tools/ErlikCli.Tests` içindeki `Category=Gate` testleridir:

- `play-floor1` misafir hesaptan Goldblack zaferine kadar oynar.
- `forge-boss` üç sahte deneme yapar. Üçü de `rejected` dönmeli; kor, ganimet ve kat ilerlemesi değişmemeli.
- `play-intro` (F3-04) girişin beş adımını ve girişi izleyen ilk dönüşü oynar: "İlk 10 dakika oynanıyor; metinler
  kanondaki gibi." Atlama, geri alma ve tekrar 409 dönmeli; Crow'un iki satırı kanon metni olmalı.

İkisi süreç içi sunucuya karşı koşar. Sunucu gerçek PostgreSQL kullanır. Saat sahtedir ve CLI'nin beklemesi bu saati
ilerletir. Kol_seed test host'unda sabitlenir. Bu yüzden her koşu aynı seferleri ve aynı savaşı oynar. Sunucuda saati
değiştiren bir uç yoktur.

```bash
ERLIK_TEST_POSTGRES="Host=…;Username=…;Password=…" dotnet test tools/ErlikCli.Tests --filter Category=Gate
```

## Denge simülatörü (tools/BalanceSim)

Bir oyuncuyu gün gün simüle eder; kuralların hepsi Core'dan gelir. Kuyruk, bütçe, çevrimdışı sınır, tütsü, derin
sefer, ölüm zarı ve Karalık burada yeniden yazılmaz. Simülatörün kendisi yalnızca oyuncunun ne zaman döndüğünü ve
döndüğünde ne yaptığını belirler (`Player.cs`).

```bash
dotnet run --project tools/BalanceSim -- --profile five_a_day --days 30 --seed 1 --incense on --out rapor.csv
dotnet run --project tools/BalanceSim -- --profile all --incense off            # üç profil
dotnet run --project tools/BalanceSim -- --profile five_a_day --runs 200        # Monte Carlo: medyan, p10, p90
```

| Argüman | Değer |
|---|---|
| `--profile` | `continuous`, `five_a_day`, `two_a_day` ya da `all` (varsayılan) |
| `--days` | Gün sayısı (varsayılan 30) |
| `--seed` | Seed (varsayılan 1) |
| `--incense` | `on` (varsayılan) ya da `off` |
| `--maiden-stories` | Bitirilen Karakız hikâyesi, 0-9 (varsayılan 0); gereken ölümü azaltır |
| `--runs` | Monte Carlo koşu sayısı; koşu i'nin seed'i `seed + i` |
| `--out` | Dosya; `.json` ise JSON, değilse CSV |
| `--content` | İçerik paketi (varsayılan `client/Assets/Resources/Content/content.json`) |

**Her dönüşte sıra:**

1. Sıradan kuyruğu ve derin seferi topla.
2. Ölü varsa göm. Bu, simülatörün kararıdır (gizli son yolu); oyundaki karar F2-04'te.
3. Derin yuva boşsa yeni derin sefer başlat.
4. Kuyruk boşsa 24 saatlik sıradan sefer başlat.
5. `--incense on` ise günün tütsüsünü kalan bütçeye harca.

**Günlük satır:**

- dönüş, derin sefer, ölüm, gömülen;
- sıradan dakika;
- loot ve kor: zamanla, tütsüyle ve derin seferden ayrı;
- tütsü adedi ve dakikası;
- çevrimdışı sınır yüzünden boşa geçen dakika;
- bitmiş seferin oyuncuyu beklediği dakika;
- Karalık kademesi (sayı değil).

**Özet:**

- gizli sona kalan derin sefer tahmini;
- gizli son koşulunun, yani 9 − hikâye gömülü ölümün, sağlandığı gün (sağlanmadıysa tahmini gün);
- günlük ortalamalar.

Günde 4-6 dönüşlü profilin (`five_a_day`) günü kanonun 25-38 aralığının dışına çıkarsa özet
`KANON ARALIĞI DIŞINDA` yazar; test kırılmaz. Aynı seed ve aynı girdi bayt bayt aynı raporu verir. Determinizm F1-11'den
gelir, çünkü simülatör yalnızca Core'u çağırır.

## Çalışma akışı

- `main` korumalıdır: doğrudan push yoktur; her değişiklik PR ile ve CI kontrolü geçtikten sonra girer.
- Branch adı görev kimliğiyle başlar: `f0-02-dotnet-solution`, `f1-04-combat-resolver` …
- Commit mesajı görev kimliğini taşır: `F0-02: .NET çözümünü kur`.

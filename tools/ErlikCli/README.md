# ErlikCli: komut satırı test istemcisi (F2-09)

Sunucuyla yalnızca HTTP üzerinden konuşur. Api, Application, Domain ve Infrastructure'a referans vermez, yalnızca Core'a
bağlıdır: boss savaşını Unity istemcisi gibi yerelde, Core'un otomatik oyuncusuyla oynatır. Her komut sunucunun
yanıtını okunur biçimde basar; `--json` ham yanıtı basar.

## Kurulum

```bash
dotnet build tools/ErlikCli -c Release
alias erlik="dotnet $(pwd)/tools/ErlikCli/bin/Release/net8.0/ErlikCli.dll"   # ya da: dotnet run --project tools/ErlikCli --
erlik --help
```

Sunucu seçimi `--server` ile yapılır:

| Değer | Hedef |
|---|---|
| `local` (varsayılan) | Yerel Docker: `ops/docker-compose.yml`, http://127.0.0.1:8080 |
| `staging` | Adres `ERLIK_STAGING_URL` ortam değişkeninden okunur. Staging adresi depoya yazılmaz. |
| `http(s)://…` | Doğrudan adres |

`--server` verilmezse `ERLIK_SERVER`, o da yoksa `local` kullanılır.

Kimlik dosyası `./.erlikcli/<hedef>/<profil>.json` yoluna yazılır; klasörü `ERLIK_CLI_HOME` değiştirir. Dosyada kurulum
sırrı (yeniden giriş için), refresh jetonu ve JWT durur. Bu dosyanın depoya girmemesi için `.erlikcli/` klasörü
`.gitignore`'dadır. Dosyayı paylaşma; CLI de içeriğini ekrana basmaz.

Aynı sunucuda birden fazla hesap için `--profile <ad>` kullan (varsayılan `default`). `play-floor1` ve `forge-boss` kendi
adlarındaki profilde her seferinde yeni bir misafir açar. `default` hesabına dokunmazlar.

## Komutlar

```
guest [--heir <ad>] [--replace]                 misafir hesap + ilk sync (mirasçı adı)
sync                                            oyun özeti
expedition start [--queue 0] [--heroes all|a,b] [--layer kat_0001] [--minutes 60]
expedition collect [--queue 0]
deep start --truth|--lie [--heroes all|a,b] [--layer kat_0001]
deep collect
death bury|melt <kahraman>
inventory list
inventory equip <eşya> <kahraman> [--slot weapon|armor|ring]
inventory unequip|melt|reroll <eşya>
door accept|decline <kapıdaki>
door replace <kapıdaki> <kahraman>
intro witness_death|accept_name|start_tutorial|collect_tutorial   girişin niyeti (F3-04)
boss start [--heroes all|a,b] [--layer kat_0001]
boss submit [--claim victory|defeat] [--hash <hex>]
boss abandon
play-floor1 [--heir <ad>] [--minutes 60]
forge-boss [--heir <ad>]
play-intro [--heir <ad>] [--no-return]
```

Kahraman, eşya ya da kapıdaki kahraman üç yolla gösterilir:

- listedeki sıra numarasıyla (1'den başlar; liste sunucunun verdiği sıradadır: envanter kazanılma sırası, kadro giriş
  sırası. CLI kendisi sıralamaz),
- kimliğin ilk 4 ya da daha fazla hanesiyle,
- tam kimlikle.

Kahraman adıyla da gösterilebilir. `--heroes all`, görevde olmayan ve karar beklemeyen en fazla 4 kahramanı seçer; önce
sağlamlar, sonra yaralılar gelir.

`boss submit` açık oturumu `/sync`'ten okur. Yanıttaki `boss_seed` ve dondurulan takımla savaşı Core'da kurar. Yerelde
hesaplanan statlar sunucunun gönderdiği statlarla aynı değilse hiçbir şey göndermez. Aynıysa otomatik oyuncunun girdi
kaydını, sonucunu ve hash'ini gönderir. `--claim` ve `--hash` gönderilen sonucu ve hash'i değiştirir; bu elle sahte
deneme yapmak içindir ve sunucu reddeder.

Çıkış kodları:

| Kod | Anlamı |
|---|---|
| 0 | başarılı |
| 1 | sunucu reddetti ya da senaryo tutmadı |
| 2 | kullanım ya da bağlantı hatası |

## Senaryolar

- `play-floor1`: misafir hesapla başlar ve Goldblack'i yenene kadar oynar. Sıra şöyle:
  1. kapıdaki kahraman alınır;
  2. sıradan sefer, sonra dönüş;
  3. kapı;
  4. kuşanma;
  5. gerekirse eritme ve reroll;
  6. derinlik %100 olana kadar yeni seferler;
  7. boss.

  Her adımı ve sonunda kat ilerlemesini basar.
- `forge-boss`: misafir hesapla başlar ve Kat 1'in boss kapısını açar. Sonra üç sahte deneme yapar:
  - (a) tek girdisi değiştirilmiş kayıt;
  - (b) uydurma hash'le "kazandım";
  - (c) başka bir oturumun kaydı.

  Üçünün de `rejected` döndüğünü, kor, envanter ve kat ilerlemesinin değişmediğini doğrular.

- `play-intro` (F3-04): misafir hesapla girişin beş adımını oynar (`death → name → first_hero → tutorial_expedition
  → first_melt → done`). Her adımda bir atlama, geri alma ya da tekrar dener ve 409 bekler. Crow'un iki satırını
  istemci gibi Core'un replik motoruyla seçer ve kanon metniyle karşılaştırır. Öğretici seferin günlük bütçeden
  düşmediğini, eritmenin defterin ilk sayfasını ve bir Paid satırını yazdığını denetler. Sonra (`--no-return` yoksa)
  girişi izleyen ilk dönüşü oynar: kadro kapıdan temel sayıya dolar, hikâye anı sürer.
- **Giriş açık sunucuda** (`Intro:Enabled`, varsayılan açık; staging) yeni hesap girişle başlar ve avlunun eylemleri
  giriş bitene kadar 409 `intro_in_progress` döner. `play-floor1` ve `forge-boss` bu durumda önce girişi kısa yoldan,
  denetimsiz oynar (öğretici sefer 60 sn bekler). Kadroda yalnızca girişin kahramanı kalır; kalanı ilk dönüşte kapıdan
  gelir ve senaryonun kapı adımı onları alır.

CI'da bu üç senaryo süreç içi sunucuya karşı kapı testi olarak koşar (`tools/ErlikCli.Tests`, `Category=Gate`).
Orada sahte saat kullanılır ve kol_seed sabittir. `play-floor1` ve `forge-boss` girişi kapalı sunucuya karşı koşar
(F3-04'ten önceki hesaplar gibi: tam kadro); `play-intro` girişi açık sunucuya.

## Zaman

Sunucu kendi saatini kullanır ve istemci bu saati ileri alamaz. Saati değiştiren bir uç yoktur: ne staging'de, ne
üretimde, ne Development'ta. Sefer süresi gerçek zamanda geçer.

- `expedition collect` süre dolmadan 409 `not_finished` döner.
- Senaryolar bekleme gerektiğinde sunucunun bildirdiği kalan süre kadar uyur.
- Testte aynı bekleme süreç içi sunucunun sahte saatini ilerletir.

**Staging'de her şey gerçek zaman ister.**

- 24 saatlik bir sefer 24 saat sürer.
- `play-floor1` iki 60 dakikalık seferle boss kapısını açtığı için staging'de yaklaşık iki saat çalışır. Süreç bu
  arada uyur; kapatılırsa senaryo yarıda kalır. Hesap profilde kalır ve tek tek komutlarla sürdürülebilir.
- `--minutes 60` bir test kısaltmasıdır (F3-05): içerikte sıradan sefer süresi yoktur, süre istemciden gelir ve sunucu
  30-1.440 dakikayı kabul eder. Kanonda sıradan sefer 24 saattir; oyun ekranı her zaman 1.440 dakika gönderir.
- Derin sefer 120 dakikadır.
- JWT 15 dakikada dolar. CLI refresh jetonuyla, o da geçmezse kurulum sırrıyla yeniden girer.

## Staging'de elle deneme

```bash
export ERLIK_STAGING_URL=https://<staging adresi>        # adres depoda yok
erlik guest --server staging --heir Er
erlik intro witness_death --server staging               # F3-04: yeni hesap girişle başlar
erlik intro accept_name --server staging
erlik door accept 1 --server staging                     # girişin hikâyeli kahramanı
erlik intro start_tutorial --server staging              # 60 sn sonra:
erlik intro collect_tutorial --server staging
erlik inventory melt 1 --server staging                  # ilk eritme: defterin ilk sayfası, giriş biter
erlik expedition start --server staging --minutes 120    # 120 dk sonra Kat 1 derinliği %100
# ... 120 dakika sonra:
erlik expedition collect --server staging
erlik inventory list --server staging
erlik door accept 1 --server staging                     # ilk dönüşte kadro eksiği kapıya gelir
erlik inventory equip 1 Maren --server staging
erlik boss start --server staging
erlik boss submit --server staging --claim victory --hash 00   # sahte sonuç: rejected, ödül yok (yenilgi sayılır)
erlik boss start --server staging
erlik boss submit --server staging                       # savaş yerelde oynatılır, gerçek kayıt gönderilir
erlik sync --server staging --json                       # ham yanıt
```

Staging'in misafir hesap açma hızında sınır vardır (IP başına). Senaryoları art arda çok kez çalıştırma.

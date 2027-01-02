# İçerik tabloları (content/sheets)

Oyunun metinleri ve içerik verileri kodda değil, bu tablolarda durur. Böylece metin yazmak kodu beklemez.
Tabloların kaynağı Google Sheets'teki **Erlik Borcu — İçerik** dosyasıdır. Her sekme buraya
`<sekme>.csv` adıyla UTF-8 CSV olarak dışa aktarılır. ContentBuilder bu CSV'leri doğrular ve
tek bir JSON paketine çevirir (ana README › İçerik paketi).

> **Repo herkese açıktır (public).** Bu tablolara gizli ekonomi değeri (Blackening değişimleri, mağaza
> fiyatları, sunucu oranları), anahtar, parola ya da jeton konmaz. İçerik paketi istemciye de gittiği
> için buradaki her şey oyuncu tarafından okunabilir kabul edilir. Sayılar her zaman tamsayıdır.

## Genel kurallar

- **İlk satır sütun başlıklarıdır.** Başlıklar ASCII ve `snake_case` yazılır (kod bunları okur).
- **Her satırın sabit bir `id`'si vardır** ve id bir kez verildikten sonra **hiç değişmez**, silinen
  satırın id'si yeniden kullanılmaz. Tablolar birbirine yalnızca id ile bağlanır. Replik id'si aynı
  zamanda çeviri anahtarıdır.
- **Liste değerleri** `|` ile ayrılır: `silah|yuzuk`.
- **Enum değerleri** küçük harf ve ASCII yazılır: `hikayeli`, `avci`, `destan`.
- **Metin kuralları** (F0-07 doğrulayıcısı denetler): bir replik en fazla 90 karakter; metinlerde
  sözlükte olmayan özel ad ya da terim yok; her tetikleyici için en az 5 replik (F3-11'e kadar yalnızca
  uyarı verir). Crow'un her tetikleyicisinde her hitap için en az bir satır şimdiden zorunludur.

| Önek | Tablo |
|---|---|
| `item_` | eşyalar |
| `affix_` | affixler |
| `kat_` | katlar |
| `boss_` | boss'lar |
| `hero_` | kahramanlar |
| `rep_` | replikler |
| `soz_` | sözlük |
| `set_`, `dhv_`, `ghv_` | set, düşman havuzu ve ganimet havuzu; tabloları F1'de açılacak |

## Tablolar

### esyalar.csv — eşyalar

Elle yazılmış eşyalar ve lore'ları. Rastgele üretilen sıradan eşyalar burada tek tek tutulmaz.

| Sütun | Anlamı |
|---|---|
| `id` | `item_0001` |
| `ad` | Oyunda görünen ad |
| `yuva` | Kuşanıldığı yer: `silah`, `zirh`, `yuzuk` (öneri; kesin liste F1-04'te) |
| `nadirlik` | Beş basamak: `siradan`, `islenmis`, `nadir`, `destan`, `ata` |
| `iz_turu` | `ata`, `kahraman` ya da boş (izsiz) |
| `iz_sahibi` | İzin sahibi: atalar için sözlük id'si (`soz_…`), kahramanlar için `hero_…` |
| `set_id` | Ata setinin id'si; set parçası değilse boş |
| `lore_metni` | Eşya detayında görünen metin |

### affixler.csv — affixler

Eşyalara rastgele gelen özellikler. Reroll ("kaderi dövmek") bunları yeniden döver.

| Sütun | Anlamı |
|---|---|
| `id` | `affix_0001` |
| `ad` | Oyunda görünen ad |
| `rol` | Ne işe yaradığı: `hasar`, `dayaniklilik`, `hiz`… (öneri; kesin liste F1-04'te) |
| `deger_min`, `deger_max` | Değer aralığı, tamsayı (yüzde değerlerinde tam yüzde puanı) |
| `izin_verilen_yuvalar` | Gelebileceği yuvalar, `|` ile ayrılmış |
| `nadirlik_agirligi` | Diğer affixlere göre çıkma ağırlığı (göreli tamsayı) |

Örnek satırlardaki sayılar yer tutucudur; denge testinde değişir.

### katlar.csv — katlar

| Sütun | Anlamı |
|---|---|
| `id` | `kat_0001` |
| `sira` | 1-9; kat günaha göre dizilir, Kat 9 her zaman aynı kattır |
| `ad` | Mekân adı (Golden Pit…) |
| `bolge` | `tamu` (ileride `saray_kapisi` gibi bölgeler için açık bırakıldı) |
| `dusman_havuzu` | Katta çıkan kormos havuzunun id'si (`dhv_…`) |
| `boss_id` | Katın efendisi (`boss_…`) |

### bosslar.csv — boss'lar

| Sütun | Anlamı |
|---|---|
| `id` | `boss_0001` |
| `ad` | Atanın Tamu unvanı |
| `kat_id` | Oturduğu kat (`kat_…`) |
| `sozluk_id` | Sözlükteki kaydı; repliklerde konuşan olarak bu id kullanılır |
| `set_id` | Düşürdüğü ata seti |
| `mekanik_notu` | Boss mekaniğinin tasarım notu (atanın günahını oyuna çevirir) |
| `ganimet_havuzu` | Ganimet havuzunun id'si (`ghv_…`) |
| `gercek_ad` | Atanın Earth'teki gerçek adı; defterin anı sayfasında görünür (F3-07). Boş olabilir |
| `ad_uydurma` | `evet`: gerçek ad oyun için uydurulmuş; defter onu "Blackblood'un kayıtlarından" diye yazar. Boş: gerçek kişi |
| `hasar`, `dayaniklilik`, `hiz`, `can` | Savaş statları (F3-08): hasar, dayanıklılık ve hız yüzde (100 = 1.0), can tamsayı. Dördü birlikte dolu ya da birlikte boş; dolu olan boss'un `boss_hamleleri` satırları olmalı. Boşsa boss'un savaşı henüz yok (`boss_not_available`). Şimdilik yalnızca Goldblack dolu (F1-09 değerleri) |

### boss_hamleleri.csv — boss hamleleri (F3-08)

Boss'un savaştaki hamleleri. Hangi hamlenin ne zaman geldiğini Core seçer (ağırlıkla, boss seed'inden).

| Sütun | Anlamı |
|---|---|
| `id` | `bhm_0001` |
| `boss_id` | Hamlenin sahibi (`boss_…`); savaş statları dolu olmalı |
| `sira` | Boss'un hamleleri içindeki sıra: 1'den başlar, boşluksuz artar |
| `kod` | Hamlenin kayıttaki adı (`golden_claw`); boss içinde tekil. Savaş olay satırına ve sonuç hash'ine girer |
| `sozluk_id` | Hamlenin ekranda görünen adı (`soz_…`) |
| `tur` | `vurus` (tek hedef), `dalga` (bütün takım) ya da `guclenme` (yığın) |
| `agirlik` | Seçilme ağırlığı (≥ 1) |
| `guc` | Vuruş ve dalgada hasarın yüzdesi, güçlenmede yığın başına yüzde |

### kormoslar.csv — kormoslar (F3-08)

Katların sıradan düşmanları. Şimdilik yalnızca gösterim: seferin kuralı (derinlik, kor, ganimet) kormos statlarını
kullanmaz. Statlar yer tutucudur.

| Sütun | Anlamı |
|---|---|
| `id` | `krm_0001` |
| `sozluk_id` | Kormosun adı (`soz_…`, sözlük türü `dusman`) |
| `kat_id` | Yaşadığı kat (`kat_…`) |
| `hasar`, `dayaniklilik`, `hiz`, `can` | Yer tutucu statlar (tamsayı, ≥ 1) |

### dalgalar.csv — kormos dalgaları (F3-08)

Katın düşman havuzundaki dalgalar. Sefer derinliği dalgalara eşit bölünür; seferin şeridi takımın savaştığı dalgayı ve
boss'a kalan dalga sayısını gösterir (ikisini de sunucu verir). Dalgası olmayan kat ekranda görünmez.

| Sütun | Anlamı |
|---|---|
| `id` | `dlg_0001` |
| `dusman_havuzu` | Katın düşman havuzu (`katlar.dusman_havuzu`, `dhv_…`) |
| `sira` | Havuzdaki sıra: 1'den başlar, boşluksuz artar |
| `kormoslar` | Dalgadaki kormoslar, `|` ile (`krm_0001|krm_0002`); hepsi o katın kormosu |

### yuzlesmeler.csv — ata yüzleşmeleri (F3-08)

Boss savaşından önce ataya varış. Kuşakta ilk inişte **sahne** (PC'de tam, 6-10 satır) ve aynı yüzleşmenin **özeti**
(mobilde, 1-2 satır) açılır; Redescent'te sahne tekrar oynamaz, yerine **karşılama** gelir. Hangisinin açılacağını sunucu
seçer (Core `ConfrontationRules`) ve istemciye yalnızca satır kimlikleri gider; metin buradan okunur.

| Sütun | Anlamı |
|---|---|
| `id` | `yzl_0001` |
| `ata` | Yüzleşmenin sahibi (`soz_…`); bir boss'un `sozluk_id`'si olmalı |
| `bolum` | `sahne` (6-10 satır), `ozet` (1-2 satır) ya da `karsilama` |
| `durum` | Yalnızca karşılamada: `ikinci_inis` (kuşakta 2. iniş), `sonraki_inis` (3. ve sonrası) ya da `benzer` (yüksek Blackening, 2. inişten itibaren önce gelir). Üçü de olmalı; karşılama başına 1-2 satır |
| `sira` | Bölüm (karşılamada durum) içindeki sıra: 1'den başlar, boşluksuz artar |
| `konusan` | Satırı söyleyen (`soz_…`); boşsa anlatı |
| `metin` | Satırın metni. Kat 1'de sahnenin ve özetin ilk satırı kanondur; geri kalanı `[PH]` (F3-11) |

### anilar.csv — ata anıları (Ledger of Debt)

İzi bir ataya çıkan eşya eritilince defter o atanın sıradaki anısını yazar (F3-07). Anılar bitince eritme yalnızca
Paid satırı yazar. Hangi anının açılacağına sunucu karar verir (Core, `LedgerMemories`); istemci metni buradan okur.

| Sütun | Anlamı |
|---|---|
| `id` | `ani_0001` |
| `ata` | Anının sahibi (`soz_…`); bir boss'un `sozluk_id`'si olmalı |
| `sira` | Atanın anıları içindeki sıra: 1'den başlar, boşluksuz artar |
| `metin` | Sayfanın metni |

### kahramanlar.csv — kahramanlar

| Sütun | Anlamı |
|---|---|
| `id` | `hero_0001` |
| `ad` | Hikâyeli kahramanda elle yazılır; şablonda boş, ad havuzdan üretilir |
| `tur` | `hikayeli` (12 kahraman, elle yazılmış) ya da `sablon` |
| `sinif` | `alp` (ön saf), `avci` (uzaktan), `kam` (büyü ve iyileştirme), `kurt` (hız ve tuzak) |
| `meslek` | Kapıya gelmeden önceki mesleği |
| `dilek` | Kapıya getirdiği dilek; şablonda `{dilek_havuzu}` |
| `koken_metni` | Kısa geçmişi |

Güven satırları (0-5) ve çocuk sürümleri ayrı bir tabloda tutulacak.

### replikler.csv — replikler

Replik motorunun satırları (Teknik Mimari › Anlatı sistemi; motor Core'da, `ErlikBorcu.Core.Barks.BarkEngine`,
F3-03). Bir tetikleyici geldiğinde motor sırayla:

1. konuşanı ve tetikleyiciyi eşleştirir (`satis` etiketli satır hiç verilmez);
2. hitabı eşleştirir (`hitap` yazılmamış satır her hitaba uyar);
3. koşulun bütün parçalarına bakar;
4. beklemedeki satırları çıkarır (`bekleme_tetik` ve `bekleme_sn`);
5. kalanlar arasından ağırlıklı seçim yapar. Aday yoksa **sessiz** kalır: başka hitabın satırı ya da uydurma
   satır verilmez.

| Sütun | Anlamı |
|---|---|
| `id` | `rep_0001`; aynı zamanda çeviri anahtarı |
| `konusan` | Sözlükteki karakterin id'si (`soz_0003` = the Black Crow) |
| `tetikleyici` | Kodun yayınladığı olay: `on_item_melt`, `pre_boss`, `on_expedition_return`… |
| `kosul` | `&` ile bağlanan parçalar: `hitap==er&reroll_sayisi>=10`; boşsa her zaman (aşağıda) |
| `agirlik` | Seçilme ağırlığı (göreli tamsayı) |
| `bekleme_sn` | Aynı replik yeniden gelmeden önce geçmesi gereken süre, saniye (sunucu saati); `0` = beklemesiz |
| `bekleme_tetik` | Aynı replik, kendi tetikleyicisinin en az bu kadar tetiklenmesi boyunca yeniden gelmez; boş ya da `0` = beklemesiz |
| `metin` | Türkçe metin, **en fazla 90 karakter** |
| `kanon_etiketleri` | Dayandığı kanon kuralları: `kural6|kural8` |

**Koşul sözdizimi.** Her parça `anahtar işlem tamsayı`; işlemler `==`, `!=`, `>=`, `<=`, `>`, `<`. Anahtarlar:

| Anahtar | Anlamı |
|---|---|
| `hitap` | Crow’un hitabı: `er`, `erlik`, `master`. Yalnızca `==`, bir kez. Yazılmamışsa satır her hitaba uyar |
| `kat` | Üst bardaki katın sırası (1…) |
| `derin` | Dönen sefer derin mi (`1`) değil mi (`0`) |
| `reroll_sayisi` | Eşyanın reroll sayısı |
| `yarali_sayisi` | Yaralı kahraman sayısı (dönüşte: yaralı dönenler) |
| `olu_sayisi` | Düşen kahraman sayısı |
| `inis_sayisi` | İniş sayısı (ilk iniş 1) |

Olgu verilmemişse ona bakan parça tutmaz. Bilinmeyen anahtar ya da bozuk ifade doğrulamada hatadır (`kosul`).

Crow’un dört kademesi üç hitaba düşer: 0-25 `er`, 26-60 `erlik`, 61-100 `master`. 86-100’de Crow yine
"Master" der, daha alçak sesle: metin aynıdır, balon sönük gösterilir (ton, sunucunun `master_low_voice`’undan).
Blackening sayısı koşullarda kullanılmaz ve motora girmez; istemciye yalnızca hitap ve ayna kademesi gider.

**Crow’un tetikleyicileri** (dilim, F3-03): `on_hub_enter`, `on_expedition_return`, `on_item_melt`,
`on_item_reroll`, `on_deep_start_risk`, `on_hero_death`, `on_boss_win`, `on_boss_loss`, `on_door_arrival`. Her biri
için her hitapta en az bir satır olmalı (`eksik-hitap`, hata); yazım bütçesi hitap başına 5 satırdır. `[PH]` ile
başlayan satırlar yer tutucudur (`ph` etiketi); gerçek metinler F3-11’de gelir.

**Hikâye anının satırları** (F3-04): `on_intro_` ile başlayan tetikleyiciler (`on_intro_name`, `on_intro_first_melt`)
girişin tek seferlik sahnelerinde söylenir. Metni kanondan birebirdir ve yalnızca girişin hitabı için yazılır
(`hitap==er`). Bu tetikleyiciler replik sayısı uyarısından (`replik-sayisi`) ve her hitapta bir satır kuralından
(`eksik-hitap`) muaftır. Önek başka bir tetikleyiciye kapı açmaz: `on_introduction` gibi bir ad yine iki kurala da
tabidir. 90 karakteri aşan kanon cümlesi satırın içinde satır sonuyla bölünür (ekran satırı aynen gösterir).

**Satış (kanon kuralı 16).** Satış içeren satır `kanon_etiketleri`’nde `satis` taşır. Motor bu satırı hiçbir
zaman vermez. Konuşanı hikâye karakteri (`karakter` ya da `ata`) olan satırda `satis` etiketi doğrulamada
hatadır (`satis`).

### sozluk.csv — sözlük

Oyundaki her özel ad ve terimin tek kaynağı. Diğer tablolardaki metinler yalnızca buradaki terimleri
kullanabilir; İngilizce sürüm (F10-03) terimleri bu sabit karşılıklardan çevirir.

| Sütun | Anlamı |
|---|---|
| `id` | `soz_0001` |
| `terim` | Metinde geçtiği biçimiyle terim (özel adlar İngilizce, genel sözcükler Türkçe) |
| `tur` | `karakter`, `ata`, `yer`, `nesne`, `kavram`, `kaynak`, `dusman`, `sinif`, `nadirlik` |
| `tanim` | Kısa tanım (yazarlar için) |
| `ingilizce_karsilik` | Sabit İngilizce karşılık; boşsa henüz karara bağlanmadı |

Sözlük diğer tablolardaki her özel terimi kapsamak zorunda olduğu için örnek satır sayısı diğer
tablolardan fazladır.

## Google Sheets'ten dışa aktarma

1. Google Sheets'te **Erlik Borcu — İçerik** dosyasını aç. Sekme adları CSV adlarıyla aynıdır:
   `esyalar`, `affixler`, `katlar`, `bosslar`, `boss_hamleleri`, `kormoslar`, `dalgalar`, `yuzlesmeler`, `kahramanlar`,
   `replikler`, `sozluk`, `anilar`.
2. Dışa aktaracağın sekmeyi seç → **Dosya › İndir › Virgülle ayrılmış değerler (.csv)**.
   Sheets yalnızca açık sekmeyi indirir; her sekme için tekrarla.
3. İnen dosyanın adını `<sekme>.csv` yap (Sheets `Erlik Borcu — İçerik - esyalar.csv` gibi adlandırır)
   ve bu klasördeki dosyanın üzerine yaz.
4. Değişikliği bir branch'te commit et (`f3-11-kat1-metinleri` gibi, görev kimliğiyle) ve PR aç.
   `git diff` ile yalnızca değiştirmek istediğin satırların değiştiğini kontrol et.

Sheets'te ilk kez kurulum: yeni bir dosya aç, yedi sekme oluştur, her sekmede **Dosya › İçe aktar ›
Yükle** ile bu klasördeki CSV'yi seç ve **Geçerli sayfayı değiştir** de. CSV'yi Excel'de açıp
kaydetme; Excel kodlamayı ve ayraçları bozabilir.

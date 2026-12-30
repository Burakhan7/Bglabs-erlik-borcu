# Staging'e dağıtım

Adres: `https://erlik-staging.sonoyun.space`. Sunucu başka projelerle paylaşılıyor: aşağıdaki komutlar
yalnızca `erlik-borcu-staging` projesine dokunur. Tek istisna, 4. adımda Caddy'ye eklenen bloktur.

Sunucunun IP adresini, kullanıcı adını ya da şifreleri depoya yazma; depo herkese açık.

## İlk kurulum

Gereken: VPS'te Docker ve Docker Compose v2, `erlik-staging.sonoyun.space` için VPS'i gösteren A kaydı.

### 1. Depoyu al

```bash
git clone https://github.com/Burakhan7/Bglabs-erlik-borcu.git
cd Bglabs-erlik-borcu
```

Sonraki bütün komutlar bu klasörde çalıştırılır.

### 2. Caddy ağının adını bul

```bash
docker ps --format '{{.Names}}\t{{.Image}}' | grep -i caddy     # Caddy konteynerinin adı
docker network ls                                               # bütün ağlar
docker inspect -f '{{range $ad, $_ := .NetworkSettings.Networks}}{{println $ad}}{{end}}' CADDY_KONTEYNERI
```

Son komut Caddy'nin bağlı olduğu ağları yazar. Birden fazlaysa Caddy'nin sitelere ulaştığı ağı seç
(`bridge` olmaz: orada konteynerler birbirini adıyla bulamaz).

### 3. Ayarları oluştur ve başlat

```bash
cp ops/.env.staging.example ops/.env.staging
chmod 600 ops/.env.staging
sed -i "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 24)/" ops/.env.staging
sed -i "s|^JWT_SIGNING_KEY=.*|JWT_SIGNING_KEY=$(openssl rand -base64 48)|" ops/.env.staging
nano ops/.env.staging          # CADDY_NETWORK değerini yaz
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging up -d --build
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging ps
```

Üç servis de "Up" olmalı. Bellek sınırları çalışan konteynerler içindir; imaj derlenirken sınır yoktur.
İlk derlemeden önce `free -h` ile boş belleğe bak, azsa sakin bir saati seç.

PostgreSQL şifresi yalnızca ilk açılışta okunur. Sonradan `.env.staging`'de değiştirmek veritabanındaki
şifreyi değiştirmez ve API bağlanamaz.

### 4. Caddy'ye bloğu ekle

`ops/caddy/erlik-staging.caddy` içeriğini mevcut Caddyfile'ın sonuna ekle; diğer blokları değiştirme.
Önce yedek al, sonra doğrula, sonra yükle:

```bash
cp CADDYFILE_YOLU CADDYFILE_YOLU.yedek
(echo; cat ops/caddy/erlik-staging.caddy) >> CADDYFILE_YOLU
docker exec CADDY_KONTEYNERI caddy validate --config /etc/caddy/Caddyfile
docker exec CADDY_KONTEYNERI caddy reload --config /etc/caddy/Caddyfile
```

- `validate` hata verirse `reload` yapma; yedeği `cat CADDYFILE_YOLU.yedek > CADDYFILE_YOLU` ile geri yaz.
- Konteynerdeki yol farklıysa `docker inspect -f '{{json .Mounts}}' CADDY_KONTEYNERI` ile bul.
- Değişiklik konteynerde görünmüyorsa neden, dosyayı yenisiyle değiştiren bir düzenleyici olabilir (tek dosya
  bağlanmışsa). `docker exec CADDY_KONTEYNERI cat /etc/caddy/Caddyfile` ile bak. Yukarıdaki `>>` ile ekleme bu
  soruna yol açmaz.

### 5. Kontrol et

```bash
curl -i https://erlik-staging.sonoyun.space/health
```

`200` ve `"status":"Healthy"` beklenir. İlk istek, sertifika alınırken birkaç saniye sürebilir.

| Belirti | Bak |
|---|---|
| Sertifika / TLS hatası | A kaydı VPS'i gösteriyor mu; `docker logs --tail 50 CADDY_KONTEYNERI` |
| 502 | API ayakta mı; `CADDY_NETWORK` Caddy'nin ağı mı |
| 503 | PostgreSQL veya Redis düşük; yanıttaki `checks` hangisi olduğunu söyler |

## Güncelleme

```bash
git pull
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging up -d --build
```

API yeniden başlarken birkaç saniye 502 dönebilir. Veri korunur. Veritabanı migration'ları API açılırken
uygulanır.

**F2-01'den önce kurulmuş bir staging'i güncelliyorsan** `.env.staging`'de `JWT_SIGNING_KEY` yoktur ve compose
durur. Bir kez ekle:

```bash
grep -q '^JWT_SIGNING_KEY=.' ops/.env.staging || echo "JWT_SIGNING_KEY=$(openssl rand -base64 48)" >> ops/.env.staging
```

Anahtarı değiştirmek bütün erişim jetonlarını geçersiz kılar (en çok 15 dakika); oyuncular yenileme jetonuyla
yeni jeton alır, veri kaybolmaz.

## Kayıtlar ve durum

```bash
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging ps
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging logs -f --tail 100 erlik-api
docker stats --no-stream       # bellek kullanımı
```

## Durdurma

```bash
docker compose -f ops/docker-compose.staging.yml --env-file ops/.env.staging down
```

Veri `erlik-borcu-staging_postgres-data` volume'unda kalır. `down -v` **veriyi kalıcı olarak siler**;
yedekleme henüz yok (F9-04). `docker system prune` ve `docker volume prune` bütün projeleri etkiler,
bu sunucuda kullanma.

# Instalare pe ZimaOS — Faza 3

> **Status (24 nov. 2026):** infrastructura **și codul Fazei 3** au fost
> construite și rulate pe ZimaOS cu PostgreSQL 18 real. Migrarea
> `20261124160507_Phase3Sync` este aplicată, pairing-ul, sync-ul, download-ul,
> conflictele, revocarea, backup/restore și rotațiile TLS au fost testate pe
> Xiaomi 14 prin HTTPS cu pin. Rezultatele exacte sunt în
> [`reports/PHASE_03_FINAL_REPORT.md`](../reports/PHASE_03_FINAL_REPORT.md).
>
> Pentru inventarul de rețea, porturile și istoricul deployment-ului, vezi
> [`ZIMAOS_DEPLOYMENT.md`](ZIMAOS_DEPLOYMENT.md). Acest document este
> quickstart-ul operațional.

## 1. Cerințe

- ZimaOS cu Docker funcțional și `docker compose` (pluginul există în
  `/usr/lib/docker/cli-plugins`; rulează cu `HOME` writable, vezi
  `ZIMAOS_DEPLOYMENT.md` §1.3).
- Un director izolat, de exemplu `/DATA/AppData/lecturecompanion/app`.
- Portul HTTPS liber (implicit `18443`); PostgreSQL și API **nu** se publică.
- Acces la un client Android în aceeași rețea (sau prin VPN).
- Fără port-forwarding, fără DMZ, fără ZimaOS Remote Access.

## 2. Configurare `.env`

Configurația Fazei 8 ascultă implicit pe `127.0.0.1`. Pentru acces din LAN, setează `LC_BIND_ADDRESS` la adresa LAN locală a serverului ZimaOS. Configurează `LC_TLS_HOST` cu adresa sau numele pe care îl folosesc clienții, iar `LC_PUBLIC_URL` cu URL-ul HTTPS corespunzător. La actualizarea unui stack existent, adaugă `LC_BIND_ADDRESS` înainte de a recrea containerul Caddy.

```bash
cd /DATA/AppData/lecturecompanion/app
cp .env.example .env
```

Editează `.env`:

```dotenv
LC_ADMIN_TOKEN=<64 hex; ex. head -c 32 /dev/urandom | od -An -tx1 | tr -d ' \n'>
LC_PUBLIC_URL=https://<IP-sau-host>:18443
LC_TLS_HOST=<IP-sau-host>
LC_HTTPS_PORT=18443
POSTGRES_PASSWORD=<parolă aleatoare lungă>

Storage__BlobRoot=/data/blobs
Storage__QuotaBytes=0
LC_TLS_CA_SPKI_SHA256=<pin intermediate, hex>
Database__AutoMigrate=true
```

Reguli:

- `LC_ADMIN_TOKEN` este obligatoriu în `Production` și are minim 24 de
  caractere. Nu există parolă implicită.
- `LC_PUBLIC_URL` și `LC_TLS_HOST` trebuie să folosească **aceeași** adresă;
  clienții se conectează exact la ea.
- Nu comite `.env`; nu pune tokenul în cod, în URL-uri sau în loguri.
- `LC_TLS_CA_SPKI_SHA256` este opțional și se completează **în hex** (vezi §5).

## 3. Validare și pornire

```bash
export HOME=/DATA/AppData/lecturecompanion/home
cd /DATA/AppData/lecturecompanion/app
docker compose config -q
docker compose build api
docker compose up -d
docker compose ps
```

> `HOME` trebuie să fie un director writable; altfel Docker încearcă
> `/DATA/.docker/config.json` și pluginul Compose nu este descoperit.
> Rotația `LC_ADMIN_TOKEN`: schimbă `.env`, apoi
> `env -u LC_ADMIN_TOKEN docker compose up -d --force-recreate api` (altfel
> valoarea exportată în shell are prioritate).

Verificări:

```bash
curl --cacert root.crt https://<IP-sau-host>:18443/healthz
curl --cacert root.crt https://<IP-sau-host>:18443/readyz
curl --cacert root.crt https://<IP-sau-host>:18443/api/v1/version
```

`readyz` verifică DB + directorul de blob-uri. Nu expune căi sau credențe.

## 4. Migrare

Implicit, `Database__AutoMigrate=true`, iar API-ul aplică migrările la startup
(`Database.MigrateAsync` pentru PostgreSQL). Pentru control explicit:

```dotenv
Database__AutoMigrate=false
```

Apoi rulează migrarea dintr-un container SDK efemer, ca în
`ZIMAOS_DEPLOYMENT.md` §8:

```bash
dotnet ef database update \
  --project src/LectureCompanion.Server/LectureCompanion.Server.csproj
```

Migrarea Fazei 3 este `20261124160507_Phase3Sync`. **A fost aplicată pe
PostgreSQL 18 real** la deployment-ul din 24 nov. 2026; `__EFMigrationsHistory`
conține `InitialCreate` și `Phase3Sync`. Pe SQLite testele creează schema cu
`EnsureCreated`.

## 5. TLS, CA intern și pinning

1. Lasă Caddy să emită certificatul leaf pentru `LC_TLS_HOST` (SAN).
2. Exportă **root** (pentru `curl --cacert`) și **intermediate** (pentru pin):

   ```bash
   docker run --rm -v lecturecompanion_lc_caddy_data:/data alpine:3.20 \
     cat /data/caddy/pki/authorities/local/root.crt > root.crt
   docker run --rm -v lecturecompanion_lc_caddy_data:/data alpine:3.20 \
     cat /data/caddy/pki/authorities/local/intermediate.crt > intermediate.crt
   ```

3. Calculează pin-ul pe **intermediate**:

   ```bash
   py scripts/spki_pin.py intermediate.crt
   ```

   Folosește linia **`SPKI SHA-256 (hex)`** pentru Android. Root-ul nu este
   trimis în handshake, deci un pin pe root nu se potrivește.
4. Completează `LC_TLS_CA_SPKI_SHA256=<hex>` dacă vrei ca QR-ul de pairing să
   includă pin-ul. Altfel, utilizatorul îl introduce manual în setări.
5. Nu folosi pin-ul leaf: Caddy îl reînnoiește și îi schimbă cheia. Pin-ul
   intermediate rămâne stabil la reînnoirea leaf-ului.
6. `docker compose down -v` sau ștergerea volumului `lc_caddy_data` schimbă CA-ul:
   recalculează pin-ul și actualizează-l în aplicație. **Tokenurile rămân
   valide; nu este nevoie de re-pairing.**

Android acceptă pin-ul dacă SHA-256(SPKI) al oricărui certificat din lanțul
prezentat corespunde. Sunt verificate și valabilitatea, semnăturile lanțului și
hostname-ul. Fără pin, se folosește trust store-ul Android.

## 6. Asociere dispozitiv

```bash
# Creează un cod (TTL 10 min)
curl -k -X POST https://<host>:18443/api/v1/admin/pairing-codes \
  -H "Authorization: Bearer $LC_ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"label":"Xiaomi 14","expires_in_seconds":600}'
```

Răspunsul conține `code` și `qr_payload`. Codul este afișat o singură dată.

1. În Android: Setări → Sincronizare → introdu adresa serverului, portul și
   codul.
2. Dispozitivul apare `pending_approval`.
3. Aprobă explicit:

   ```bash
   curl -k -X POST https://<host>:18443/api/v1/admin/pairing-codes/<pairing_id>/approve \
     -H "Authorization: Bearer $LC_ADMIN_TOKEN" \
     -H "Content-Type: application/json" \
     -d '{"scopes":["sync:read","sync:write","blob:read","blob:write"]}'
   ```

4. Apasă „Verifică aprobarea” în Android. Tokenul este emis o singură dată și
   salvat criptat în Keystore.
5. Verifică starea:

   ```bash
   curl -k https://<host>:18443/api/v1/admin/devices \
     -H "Authorization: Bearer $LC_ADMIN_TOKEN"
   ```

6. Revocare:

   ```bash
   curl -k -X POST https://<host>:18443/api/v1/admin/devices/<device_id>/revoke \
     -H "Authorization: Bearer $LC_ADMIN_TOKEN"
   ```

   Dispozitivul primește imediat `401 auth.revoked`; datele locale rămân.

## 7. Prima sincronizare

1. Înregistrează o lecție pe Android (serverul poate fi oprit; captura continuă).
2. Pornește sync-ul manual sau așteaptă worker-ul de 15 minute.
3. Verifică pe server:

   ```bash
   curl -k "https://<host>:18443/api/v1/sync/changes?since=0&limit=500" \
     -H "Authorization: Bearer <device-token>"
   ```

4. Blob-urile sunt în volumul `lc_blobs`; nu se șterg automat.
5. Dacă serverul este oprit, Android afișează `OFFLINE` și păstrează coada;
   la revenire, sync-ul reia upload-ul de la offset-ul confirmat.

Testul echivalent pe ZimaOS este `ZimaOsDeviceTest` (Xiaomi 14 ↔ `https://<host>:18443`), vezi
[`PHASE_03_FINAL_REPORT.md`](../reports/PHASE_03_FINAL_REPORT.md).

## 8. Acces extern

- **Implicit dezactivat.** Nu configura port-forwarding, UPnP, DMZ sau
  expunere directă a API-ului.
- Recomandat: WireGuard pe router sau Tailscale cu ACL-uri restrictive.
- Permite doar trafic către rețeaua LAN și portul `18443`; nu expune
  PostgreSQL (5432) sau API-ul intern (8080).
- ZimaOS Remote Access (relay prin terț) nu se folosește.

## 9. Backup, upgrade, rollback

1. Backup criptat: `/DATA/AppData/lecturecompanion/bin/backup.sh` (restic).
   Include `pg_dump`, volumul `lc_blobs` și configurațiile; cheia stă în
   `backups/restic.key` (mod 600) și într-o copie offline.
2. Verifică: `restic check`; restaurează periodic într-un stack izolat și
   compară count-urile + SHA-urile (procedura din `ZIMAOS_DEPLOYMENT.md` §11).
3. Upgrade: `docker compose build api` + `up -d`; migrările sunt forward-only.
4. Rollback: restore din backup + imaginea anterioară; nu migra invers.
5. `docker compose down -v` șterge datele și CA-ul; folosește-l doar conștient.

## 10. Verificat pe hardware (24 nov. 2026)

- ✅ Build imagine API 0.3.0 pe ZimaOS și `docker compose config -q`.
- ✅ Migrarea `Phase3Sync` pe PostgreSQL 18 real, 9 tabele.
- ✅ Pairing cu aprobare externă, token în Keystore, sync de notă și audio.
- ✅ Offline + retry, conflict real + „păstrează local”.
- ✅ Download audio cu `Range`, SHA-256, redare și gardă de spațiu.
- ✅ Revocare self și admin → `401`.
- ✅ Backup restic + restaurare izolată (count-uri și SHA identice).
- ✅ Rotație leaf fără re-pin; rotație CA cu pin nou.
- ✅ Token admin: 256 biți, rotație, fără apariții în loguri, separat de tokenurile de dispozitiv.

Rămân operaționale: copia offsite a backup-ului, programarea zilnică,
dashboard-ul admin și testul cu telefonul plin fizic.

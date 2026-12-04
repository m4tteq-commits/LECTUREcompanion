# ZimaOS — deployment, adresă stabilă și acces securizat

> **Statut:** deployment-ul infrastructurii a fost executat în **Faza 1**, iar **codul Fazei 3** a fost construit, migrat și testat pe ZimaOS în **24 noiembrie 2026**: PostgreSQL 18, API 0.3.0, Caddy, TLS 1.2/1.3, CA internă, pairing, sync, download, backup/restore, rotații TLS. Migrarea `20261124160507_Phase3Sync` este aplicată. Quickstart-ul operațional este în [`SETUP_ZIMAOS.md`](SETUP_ZIMAOS.md); dovezile complete în [`reports/PHASE_03_FINAL_REPORT.md`](../reports/PHASE_03_FINAL_REPORT.md).
> **Regulă:** nu se modifică serviciile existente. Toate comenzile de modificare se rulează numai după inventar și backup.

## 1. Starea rețelei

### 1.1 Verificarea corectă (24 noiembrie 2026)

Adresa corectă a serverului este **`192.168.1.134`**, în aceeași subrețea cu laptopul (`192.168.1.135/24`). Verificare read-only, fără nicio modificare pe server:

| Element | Rezultat |
|---|---|
| Ping către `192.168.1.134` | ✅ răspunde |
| Port 22 (SSH) | ✅ deschis |
| Port 80 (HTTP) | ✅ deschis — răspunde „ZimaOS” |
| Port 443 (HTTPS) | ✅ deschis — certificat self-signed (clientul refuză TLS) |
| Port 8443 | ✅ deschis |
| Port 18443 | ❌ închis (portul candidat pentru Caddy este liber) |
| Port 5432 (PostgreSQL) | ❌ închis — bine: DB nu este expusă în LAN |
| Autentificare SSH | ✅ funcțională cu utilizatorul `m4tteq` (parolă); cheia locală `codex_zima_ed25519` **nu** este autorizată |
| Hardware/containere ZimaOS | ✅ **inventariate** read-only — vezi §1.3 |

**Concluzie:** conectivitatea și autentificarea sunt confirmate. Inventarul read-only s-a efectuat fără nicio modificare pe server (fără instalări, fără opriri, fără schimbări de configurație).

> Portul `8443` este deja ocupat de un serviciu existent (probabil dashboard-ul ZimaOS sau un reverse proxy al acestuia). Portul public propus pentru Caddy, `18443`, este liber.

### 1.2 Istoric — runda PHASE_00_REVIEW (adresă greșită)

| Element | Rezultat |
|---|---|
| IP server folosit atunci | `192.168.11.34` — **adresă incorectă** |
| IP laptop în mediul agentului | `192.168.1.135/24` |
| Ping către server | request timed out (adresa nu exista în LAN) |
| Porturi 22/80/443/3000/5000/8080/8443/9000 | closed/filtered |
| Acces SSH | indisponibil |

Verificarea din Faza 0 a eșuat din cauza adresei, nu a rețelei. Rezultatele acelei runde rămân valabile ca istoric, dar **nu** mai descriu starea actuală.

### 1.3 Inventar hardware și containere (24 noiembrie 2026)

Comenzi read-only prin SSH (`m4tteq`), fără modificări pe server.

| Element | Valoare |
|---|---|
| Hostname | `M4tteqServer` |
| Model / OS | **ZimaCube**, ZimaOS **v1.8.0** |
| Kernel / arhitectură | Linux 6.18.9, **x86_64** |
| CPU | **4 nuclee** |
| RAM | **11 GiB** total, ~9,5 GiB disponibili; swap 3,9 GiB |
| Stocare | `/DATA` 222 GB (**171 GB liberi**); disc extern 1,8 TB (**642 GB liberi**) |
| Docker | **27.5.1**, driver `overlay2`, root `/var/lib/docker` |
| Docker Compose | ✅ plugin **2.32.4** în `/usr/lib/docker/cli-plugins/docker-compose`; se invocă `docker compose` cu `HOME` într-un director writable |
| Tailscale | ✅ instalat (`100.98.52.79`) |
| AppData | `/DATA/AppData` — 26 de aplicații existente |

Containere active (14): `caddy` (custom, publică `8443->443`), `ingrijire-personala-*` (Caddy pe `192.168.1.134:443`, API, backup, Ollama), `camara-*` (API pe `8088`, Ollama), `campus-budget` (`4173`), `jellyfin` (`8097`, `1901`, `8921`), `transmission` (`9091`, `51413`), `qbittorrent` (`8181`), `portainer` (`8000`, `9000`, `9443`), `duckdns`, `tailscale`.

Porturi deja ocupate: 443, 8000, 4173, 7359, 7681, 8097, 8181, 8443, 9000, 9091, 9443, 51413.
Porturi libere relevante: **18443** (verificat cu `ss -ltn`).

Observații:

1. **Compose — corectat în Faza 3:** pluginul `docker-compose` **2.32.4** există în `/usr/lib/docker/cli-plugins`. Comenzile eșuau din cauza `DOCKER_CONFIG`/`HOME` = `/DATA/.docker` (fără permisiune pentru `m4tteq`), nu din lipsa pluginului. Soluția: `export HOME=/DATA/AppData/lecturecompanion/home` înainte de `docker compose`. `config -q`, `build api` și `up -d` au trecut pe configurația reală. Binarul standalone din Faza 1 nu mai este necesar.
2. **Portul 18443 este liber**, dar 443 și 8443 sunt deja folosite de reverse-proxy-urile existente. Caddy-ul nostru nu trebuie să atingă aceste porturi.
3. Pe server rulează deja **două instanțe Ollama** aparținând altor aplicații. Ele nu se folosesc și nu se modifică; AI-ul proiectului rămâne pe ASUS A15. Consumul lor de RAM contează la limita de resurse.
4. `root` (`/`) apare 100% ocupat — este sistemul squashfs ZimaOS, nu spațiul de date. Datele merg în `/DATA` (171 GB liberi).
5. Avertismentul `Error loading config file: /DATA/.docker/config.json: permission denied` este cosmetic; comenzile Docker funcționează (utilizatorul este în grupul `docker`).

## 2. Inventar obligatoriu înainte de instalare

> **Stare:** ✅ efectuat la 24 noiembrie 2026 — rezultatele sunt în §1.3. Lista de mai jos rămâne ca referință pentru re-verificare în Faza 3.

Rulează pe ZimaOS (SSH sau terminal web), **read-only**:

```bash
uname -a
uname -m                  # amd64 sau arm64
nproc
free -h
df -h
lsblk
cat /etc/os-release
docker version
docker compose version
docker ps --format 'table {{.Names}}\t{{.Image}}\t{{.Ports}}'
docker network ls
docker volume ls
ss -ltnp
```

Se notează:

- arhitectura CPU (pentru imagini multi-arch);
- RAM liberă și swap;
- spațiu liber pe volumul care va găzdui DB/blob-uri/backup;
- porturile ocupate (în special 80/443/8080/8443/18443);
- containerele și rețelele existente;
- versiunea Docker Compose;
- dacă există ZFS/RAID și dacă snapshots sunt disponibile.

## 3. Adresă stabilă

### Opțiunea recomandată — DHCP reservation

1. Identifică MAC-ul interfeței ZimaOS (`ip link`).
2. În router, rezervă `192.168.1.134` pentru acel MAC.
3. Repornește interfața sau serverul și verifică `ip addr`.
4. Documentează rezervarea în acest fișier.

### Fallback — IP static în ZimaOS

1. **Settings → Network → interfață → Manual**.
2. Completează IP `192.168.1.134`, masca (`255.255.255.0`), gateway-ul routerului și DNS.
3. Salvează; sesiunea dashboard se poate deconecta dacă subnetul se schimbă.
4. Reconnectează-te la noua adresă.

**Important:** IP-ul este doar valoare de configurare în aplicații. Nu se hardcodează în cod, în contracte sau în teste.

### Nume local opțional

- DNS pe router: `lecturecompanion.lan` → `192.168.1.134`.
- sau mDNS, dacă ZimaOS/routerul îl suportă.
- Aplicațiile acceptă hostname sau IP; QR-ul de pairing conține URL-ul real și amprenta certificatului.

## 4. Porturi propuse

| Serviciu | Port intern | Port public | Note |
|---|---|---|---|
| Caddy HTTPS | 8443 | **18443** (candidat) | ✅ liber; 443 și 8443 sunt ocupate de servicii existente |
| Caddy HTTP (opțional) | 8080 | 18080 | doar redirect/dev |
| API ASP.NET Core | 8080 | — | doar în rețeaua Docker |
| PostgreSQL | 5432 | **—** | fără `ports:`, fără acces LAN |
| Admin dashboard | 8080 | prin Caddy | autentificare separată |

Dacă `18443` este ocupat, se alege alt port în `.env` și se actualizează URL-ul din aplicații. Nu se folosește `network_mode: host`.

### 4.1 Interfețe de ascultare (verificat 24 nov. 2026)

Mapping-ul Compose `"${LC_HTTPS_PORT:-18443}:8443"` publică portul pe **toate interfețele**:

```text
LISTEN 0.0.0.0:18443   (IPv4, toate interfețele)
LISTEN [::]:18443      (IPv6, toate interfețele)
```

Consecințe:

- accesibil pe LAN la `https://192.168.1.134:18443` și prin Tailscale (`100.98.52.79`);
- accesibil pe loopback pentru verificări locale;
- **nu** este expus în internet atâta timp cât routerul nu face port-forwarding;
- `api` (`8080/tcp`) și `db` (`5432/tcp`) au doar porturi interne Docker (`"8080/tcp": null`, `"5432/tcp": null`).

Dacă se dorește restrângerea la o singură interfață, se poate adăuga ulterior `LC_BIND_IP` în mapping; implicit rămâne accesul LAN + VPN, conform arhitecturii.

## 5. Izolare Docker Compose

```yaml
# schelet conceptual — fișierul real se creează în Faza 1/3
name: lecturecompanion

services:
  api:
    build: .
    env_file: .env
    expose: ["8080"]
    networks: [lc_internal]
    mem_limit: 512m
    cpus: 1.0
    restart: unless-stopped

  db:
    image: postgres:18-alpine   # tag + digest se fixează în Faza 3
    env_file: .env
    volumes:
      - lc_pgdata:/var/lib/postgresql   # PostgreSQL 18+, nu .../data
    networks: [lc_internal]
    mem_limit: 1g
    cpus: 1.0
    restart: unless-stopped

  caddy:
    image: caddy:2-alpine
    ports:
      - "${LC_HTTPS_PORT:-18443}:8443"
    environment:
      LC_TLS_HOST: ${LC_TLS_HOST:-localhost}
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - lc_caddy_data:/data
      - lc_caddy_config:/config
    networks: [lc_internal]
    depends_on: [api]
    restart: unless-stopped

volumes:
  lc_pgdata:
  lc_caddy_data:
  lc_caddy_config:

networks:
  lc_internal:
    driver: bridge
```

**Reguli:**

- fără `network_mode: host`, `privileged: true`, `pid: host` sau device-uri GPU;
- fără volume care acoperă directoare ale altor aplicații;
- fără `container_name` care poate intra în conflict;
- fără `ports:` pe `db`;
- limite de memorie/CPU pentru a nu afecta serviciile existente;
- backup-ul atinge doar volumele `lecturecompanion`.

## 6. TLS și pinning

Caddy folosește `auto_https disable_redirects` (**nu** `off`), `tls internal`, un site explicit `https://{$LC_TLS_HOST}:8443` și `default_sni {$LC_TLS_HOST}`. `auto_https off` dezactivează și emiterea certificatului, iar clienții care se conectează la un IP nu trimit SNI.

1. În `.env`: `LC_TLS_HOST=192.168.1.134` (sau hostname-ul DNS). Valoarea intră în SAN-ul certificatului; clienții trebuie să folosească exact aceeași valoare.
2. Caddy emite certificatul leaf la primul handshake, semnat de CA internă (root → intermediate).
3. Se exportă **root** (pentru `curl --cacert` și verificarea lanțului) și **intermediate** (pentru pin):
   ```bash
   docker run --rm -v lecturecompanion_lc_caddy_data:/data alpine:3.20 \
     cat /data/caddy/pki/authorities/local/root.crt > root.crt
   docker run --rm -v lecturecompanion_lc_caddy_data:/data alpine:3.20 \
     cat /data/caddy/pki/authorities/local/intermediate.crt > intermediate.crt
   ```
4. Se calculează pin-ul pe **intermediate** (este certificatul CA prezentat efectiv în lanțul TLS; root-ul nu este trimis de server):
   ```powershell
   py scripts\spki_pin.py intermediate.crt
   ```
   Rezultatul **hex** se pune în setările Android și, opțional, în `.env` ca `LC_TLS_CA_SPKI_SHA256` (apare în QR).
5. Leaf-ul se reînnoiește automat (~12 h) și primește o **cheie nouă**; pin-ul pe intermediate rămâne valid, fără nicio modificare pe client.
6. Rotația CA (ștergerea volumului `lc_caddy_data`, compromitere) schimbă intermediate-ul: clienții resping conexiunea până când pin-ul este actualizat. **Tokenurile de dispozitiv rămân valide** — nu este necesar re-pairing, doar noul pin în setări.
7. Nu se acceptă certificat neverificat la eroare de pinning.

> `docker compose down -v` șterge volumele, deci și CA-ul: la următorul deployment se generează un CA nou, cu pin nou. `down` fără `-v` păstrează CA-ul și datele.

**Verificat pe ZimaOS (24 nov. 2026):**

| Verificare | Rezultat |
|---|---|
| TLS 1.3 / 1.2 | ✅ `TLS_AES_128_GCM_SHA256` / `ECDHE-ECDSA-AES128-GCM-SHA256` |
| SAN | ✅ `IP Address: 192.168.1.134` |
| Lanț verificat cu root | ✅ handshake cu `--cacert root.crt` |
| Pin leaf la reemitere | ⚠️ se schimbă (`0D:FA:…` → `5D:7C:…`) |
| Pin intermediate | ✅ stabil la rotația leaf: `a4cc61d7…1b97ea` |
| Pin după rotația CA | ✅ nou: `98806733…2c82`; vechiul pin respins pe telefon |
| Android cu pin corect | ✅ full sync pe Xiaomi 14 |
| Android cu pin greșit | ✅ `Certificate pin mismatch` |

Pinning-ul Android este implementat în `TlsPinning` (SPKI SHA-256 hex, orice certificat din lanț) și a fost testat pe Xiaomi 14 împotriva ZimaOS. Pinning-ul Windows rămâne pentru Faza 4. Detalii: [`SECURITY.md`](SECURITY.md) §4.

## 7. VPN și acces remote

### WireGuard (recomandat)

- WireGuard pe router (dacă este suportat) sau container dedicat pe ZimaOS.
- Chei per dispozitiv; se revocă individual.
- Se permite doar traficul către `192.168.1.0/24` și portul `18443`; nu se expune DB.
- Nu se configurează port-forwarding către PostgreSQL sau API.

### Tailscale (alternativă)

- Se instalează pe ZimaOS și pe dispozitive; ACL-uri restrictive.
- Se dezactivează exit node și subnet routes nefolosite.
- Tailscale vede metadate de conectare; traficul este criptat end-to-end.

### Interzis

- ZimaOS **Remote Access** (relay prin terț) pentru acest proiect.
- UPnP, DMZ, port-forwarding către 5432/8080.
- Expunerea dashboard-ului admin fără VPN.

## 8. Instalare și verificare (executat 24 noiembrie 2026)

Sursele `server/` au fost copiate în `/DATA/AppData/lecturecompanion/app`, iar `.env` a fost generat pe server (parolă aleatoare, `LC_TLS_HOST=192.168.1.134`, `LC_HTTPS_PORT=18443`, `LC_PUBLIC_URL=https://192.168.1.134:18443`; nu se comite). Înainte de actualizare, directorul a fost salvat ca `app.bak-20261124-200907`.

```bash
export HOME=/DATA/AppData/lecturecompanion/home   # altfel docker încearcă /DATA/.docker
cd /DATA/AppData/lecturecompanion/app
docker compose config -q
docker compose build api
docker compose up -d
docker compose ps
```

`LC_ADMIN_TOKEN` a fost generat pe server cu CSPRNG (`/dev/urandom` → 32 bytes → 64 hex), scris doar în `.env` (mod 600). `openssl` nu există pe host; s-a folosit `od`. `LC_TLS_CA_SPKI_SHA256` conține pin-ul **intermediate** curent.

> **Capcană verificată:** dacă `LC_ADMIN_TOKEN` este exportat în shell (`set -a; . ./.env`), `${LC_ADMIN_TOKEN}` din compose folosește valoarea din shell, nu din `.env`. La rotație se rulează `env -u LC_ADMIN_TOKEN docker compose up -d --force-recreate api`.

**Migrarea:** `Database:AutoMigrate=true` aplică migrările la startup. Logul a confirmat `Applying migration '20261124160507_Phase3Sync'`.

**Verificări executate:**

| Verificare | Rezultat |
|---|---|
| containere `lecturecompanion-*` | ✅ `db`, `api` (healthy), `caddy` |
| alte containere | ✅ aceleași 14 containere, niciunul oprit/modificat |
| `config -q` | ✅ exit 0 |
| imagine API | ✅ `lecturecompanion-api`, versiune **0.3.0** |
| `/healthz`, `/readyz`, `/api/v1/version` | ✅ 200 / 200 / `0.3.0` |
| migrări PostgreSQL 18 | ✅ `InitialCreate`, `Phase3Sync` |
| tabele | ✅ 9: `blobs`, `blob_uploads`, `devices`, `pairing_codes`, `sync_entities`, `sync_changes`, `processed_operations`, `idempotency_records`, `__EFMigrationsHistory` |
| PostgreSQL expus în LAN | ❌ **nu** (`5432` închis; doar rețeaua internă Compose) |
| API expus în LAN | ❌ **nu** (`8080` închis) |
| HTTPS public | ✅ doar `18443` (Caddy) |
| admin fără token / cu token | ✅ `401` / `200` |
| token admin în loguri | ✅ **0** apariții |
| rotație admin | ✅ vechi `401`, nou `200` |
| token dispozitiv pe admin / token admin pe sync | ✅ `401` / `401` |
| date după restart DB | ✅ volumul `lc_pgdata` păstrat |

La prima rulare, `docker compose up -d` a recreat și `db` (configurația `.env` s-a schimbat), dar datele au rămas în volum. Stack-ul se oprește cu `docker compose stop` și se repornește cu `docker compose start`.

## 11. Backup criptat și restaurare (executat 24 noiembrie 2026)

Scriptul operațional este [`server/scripts/backup.sh`](../server/scripts/backup.sh), instalat la `/DATA/AppData/lecturecompanion/bin/backup.sh`. Folosește **restic 0.20.0** într-un container efemer:

- `db.dump` — `pg_dump -Fc` din containerul PostgreSQL;
- `blobs.tar.gz` — volumul `lecturecompanion_lc_blobs`;
- `config.tar.gz` — `.env`, `docker-compose.yml`, `Caddyfile`, `.env.example`;
- `manifest.txt` — timestamp, SHA-256 pentru fiecare artefact, count-uri.

Cheia restic este în `/DATA/AppData/lecturecompanion/backups/restic.key` (mod 600) și în copie locală `%USERPROFILE%\.lecturecompanion\backup.key`. **Fără cheie, snapshot-urile sunt irecuperabile.**

```bash
/DATA/AppData/lecturecompanion/bin/backup.sh
# snapshot 30896512; restic check: no errors were found
```

**Restaurare izolată** (rulată real, nu doar „fișierele există”):

1. `restic restore latest` într-un director temporar; `sha256sum -c` pe manifest → toate `OK`.
2. PostgreSQL separat (`postgres:18-alpine`, volum propriu `lc_restore_test_pg`), `pg_restore --clean --if-exists`.
3. Comparație count-uri producție vs. restaurare: `devices=1`, `courses=1`, `lectures=1`, `notes=2`, `blobs=1`, `blob_bytes=17657` — identice.
4. Blob-ul restaurat are SHA-256 `c0d7ca08…b60be15`, identic cu rândul din DB.
5. API temporar pe `127.0.0.1:18080` cu baza și blob-urile restaurate: `/readyz` → `ready`, `/api/v1/version` → `0.3.0`, `/api/v1/admin/status` → `database: ok`, `blob_storage: ok`, iar lista de dispozitive conține dispozitivul revocat.
6. Containerele și volumul temporar au fost șterse după test.

Limitare: repo-ul restic este pe același disc; copia offsite și retenția (`restic forget --prune`) rămân operaționale, neexecutate aici.

## 12. Rotația certificatului (executat 24 noiembrie 2026)

| Scenariu | Procedură | Rezultat |
|---|---|---|
| Reînnoire leaf | ștergerea `certificates/local/<host>` + restart Caddy | ✅ leaf `0D:FA…` → `5D:7C…`; pin intermediate neschimbat; full sync pe telefon OK |
| Rotație CA | `docker rm -f lecturecompanion-caddy-1`, `docker volume rm lecturecompanion_lc_caddy_data`, `docker compose up -d caddy` | ✅ pin nou `98806733…2c82`; telefonul cu pin vechi a refuzat conexiunea; cu pin nou a trecut full sync |
| Re-asociere după rotația CA | se actualizează doar pin-ul în setări | ✅ nu a fost nevoie de pairing nou; tokenurile existente rămân valide |

După rotația CA, `.env` a fost actualizat cu noul pin și API-ul a fost recreat. Vechiul pin nu mai este acceptat.

## 9. Upgrade și rollback

1. Backup înainte de upgrade.
2. `docker compose pull` doar pentru imagini pin-uite.
3. `docker compose up -d` cu migrări forward-only.
4. Verificare health + smoke test.
5. Rollback din backup și imaginea anterioară, nu prin migrare inversă.

## 10. Coexistență cu serviciile existente

- Nu se oprește niciun container existent.
- Nu se șterg volume/rețele existente.
- Nu se schimbă porturile altor aplicații.
- Se folosește un proiect Compose separat și un nume unic.
- Backup-ul și restaurarea se limitează la datele `lecturecompanion`.
- Orice conflict de port se rezolvă prin configurare, nu prin oprirea serviciului existent.
- **Verificat 24 nov. 2026:** cele 15 containere existente aveau aceleași ID-uri înainte și după deployment; au apărut doar `lecturecompanion-db-1`, `lecturecompanion-api-1`, `lecturecompanion-caddy-1`. Portul 8443 al Caddy-ului existent a rămas neschimbat; al nostru folosește 18443.

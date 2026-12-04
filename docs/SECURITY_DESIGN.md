# Design de securitate și confidențialitate

> **Statut:** proiect pentru Faza 0. Controalele se implementează în fazele 1–8 și se testează în Faza 8.
> **Principiu:** rețeaua locală **nu** este considerată de încredere. Serverul este trusted pentru datele stocate în v1, dar accesul este autentificat și criptat în tranzit.

## 1. Active protejate

| Activ | Sensibilitate | Unde trăiește |
|---|---|---|
| Înregistrări audio de curs | ridicată | Android, server, Windows |
| Transcripturi și notițe | ridicată | Android, server, Windows |
| Materiale generate (lecții, quiz-uri, PDF) | ridicată | Windows, server, Android |
| Documente importate (PDF, DOCX, imagini) | ridicată | Windows, server |
| Token-uri de dispozitiv | critică | Android Keystore, Windows DPAPI, server hash |
| Parolă admin | critică | hash Argon2id în configurație server |
| Cheie engine AI | critică | DPAPI pe Windows |
| Backup-uri | ridicată | volum server / destinație aleasă |
| Metadate (dispozitive, sync) | medie | server, clienți |

## 2. Actori și suprafețe de atac

| Actor | Capabilitate | Interes |
|---|---|---|
| Atacator în LAN | interceptare, scanare, requests neautentificate | furt de date, injectare |
| Dispozitiv compromis | token furat, requests valide | citire/scriere date |
| Aplicație malițioasă pe telefon | acces la fișiere publice, microfon dacă permisiunea e acordată | exfiltrare |
| Server compromis | acces la DB + blob-uri | citire totală (v1, fără E2EE) |
| Utilizator rău-intenționat local | acces fizic la laptop | furt de fișiere/token |
| Internet | niciun port expus implicit | — |

### 2.1 Granițe de încredere

```mermaid
flowchart LR
    subgraph T1["Trusted: dispozitiv deținut"]
        A["Android app + Keystore"]
        W["Windows app + DPAPI"]
        E["Local AI Engine"]
    end
    subgraph T2["Trusted cu condiții: server personal"]
        S["API + DB + blob"]
        ADM["Admin dashboard"]
    end
    subgraph T3["Untrusted: LAN / internet"]
        N["Rețea"]
    end
    A -->|"TLS + token"| N
    W -->|"TLS + token"| N
    N -->|"TLS + token"| S
    ADM --> S
    W -->|"loopback + engine key"| E
```

**Consecință:** fără E2EE, un server compromis vede tot conținutul. Acceptarea acestui risc este explicită în v1; alternativele sunt documentate la secțiunea 9.

### 2.2 Ce poate citi serverul în absența E2EE

| Categorie | Serverul poate citi? | Detalii |
|---|---|---|
| Fișiere audio originale/derivate | **Da** | blob-uri pe volum, identificate prin SHA-256 |
| Transcript `raw` și `edited` | **Da** | text complet + timestamp-uri + încredere |
| Notițe, bookmarks, descrieri | **Da** | text integral |
| Rezumate, lecții, definiții, formule, glosar | **Da** | conținut generat + surse |
| Flashcards, quiz-uri, răspunsuri, statistici | **Da** | inclusiv răspunsurile utilizatorului |
| Atașamente PDF/DOCX/imagini | **Da** | fișiere + metadate + text extras |
| Exporturi PDF | **Da** | fișiere și setări |
| Nume de fișiere, căi relative, dimensiuni, hash-uri | **Da** | metadate tehnice |
| Dispozitive, sesiuni, audit, stare sync | **Da** | `device_id`, nume dispozitiv, IP-uri în loguri |
| Token de dispozitiv | **Nu** în clar | doar SHA-256 și prefix |
| Parolă admin | **Nu** | doar hash Argon2id |
| Cheie engine AI / cheie backup offline | **Nu** | DPAPI / offline |
| Index de căutare local Windows | **Nu** | nu se sincronizează |
| Cache-ul AI local (intermediar) | **Nu** | rămâne pe laptop |

**Regulă de transparență:** UI-ul explică „serverul este al tău și vede datele necesare sincronizării; nu există E2EE în v1”. Nu se promite confidențialitate față de administratorul serverului.

## 3. Model de amenințări (STRIDE)

| Amenințare | Exemplu | Control |
|---|---|---|
| **Spoofing** | cineva se dă drept dispozitiv asociat | token 256-bit, pairing cu aprobare, revocare |
| **Tampering** | modificarea unui upload/metadata | SHA-256, `rev`/`base_rev`, TLS, validare schema |
| **Repudiation** | „nu eu am șters” | audit local/server cu `device_id`, `request_id` |
| **Information disclosure** | sniffing LAN, loguri cu text | TLS, pinning, loguri fără conținut, token hashed |
| **Denial of service** | upload-uri mari, requests repetate | limite dimensiune, rate limit, timeouts, quota |
| **Elevation of privilege** | device token folosit pentru admin | scopes separate, admin auth separat |
| **Path traversal** | nume fișier `../../...` | stocare doar după hash, fără nume în cale |
| **Malicious file** | PDF/DOCX/imagini | validare MIME + semnătură + dimensiune, fără execuție |
| **Token theft** | backup de telefon, malware | Keystore/DPAPI, fără loguri, rotație, revocare |
| **CSRF/XSS admin** | dashboard | cookie HttpOnly/SameSite, CSRF token, CSP, escapare |
| **Supply chain** | dependență compromisă | versiuni fixe, lockfiles, licențe, audit |

## 4. Asocierea dispozitivelor

### 4.1 Reguli

1. Adminul creează un cod de 8 caractere, cu expirare 10 minute, o singură folosire.
2. Codul este afișat o singură dată; serverul stochează doar hash-ul.
3. Dispozitivul trimite codul + metadate; primește un `pairing_secret` scurt.
4. Adminul **aprobă explicit** dispozitivul; fără aprobare nu se emite token.
5. Tokenul este returnat o singură dată, peste TLS.
6. Tokenul are scopes minime: `sync:read`, `sync:write`, `blob:read`, `blob:write`.
7. Revocarea este imediată; dispozitivul primește `401 auth.revoked`.
8. Rotația tokenului este posibilă; tokenul vechi moare imediat.

### 4.2 Stocare token

| Platformă | Mecanism | Detalii |
|---|---|---|
| Android | Android Keystore + AES-GCM | cheie non-exportabilă; token criptat în fișier privat |
| Windows | DPAPI `CurrentUser` | `ProtectedData.Protect`; fallback Credential Locker |
| Server | SHA-256(token) | tokenul în clar nu este stocat niciodată |

**Interzis:** token în `SharedPreferences` în clar, `localStorage`, fișiere `.txt`, query string, loguri.

### 4.3 Detalii de implementare

**Android:**

- Cheie AES generată în **AndroidKeyStore** cu alias `lecturecompanion_device_credentials`, non-exportabilă, `AES/GCM/NoPadding`.
- Tokenul este criptat cu IV aleator per scriere; se stochează doar ciphertext + IV în fișier privat.
- `android:allowBackup="false"` sau excludere explicită; tokenul nu ajunge în backup-ul Android.
- La ștergerea datelor aplicației, cheia și tokenul se pierd; este necesar re-pairing.
- **Implementat în Faza 3** (`DeviceTokenStore`); testat pe emulator, nu pe un dispozitiv fizic cu CA-ul ZimaOS.

**Windows:**

- Tokenul este protejat cu **DPAPI `CurrentUser`** (`ProtectedData.Protect`) și entropy suplimentară specifică aplicației.
- Blob-ul criptat este în `%LOCALAPPDATA%\LectureCompanion\`, cu ACL-uri de utilizator.
- Alternativă acceptabilă: Credential Locker; nu fișier text, nu registry în clar.
- La migrarea pe alt cont Windows, tokenul nu poate fi decriptat; se face re-pairing.

## 5. Transport și certificat

- HTTPS obligatoriu pentru pairing și sync în afara development-ului.
- TLS 1.2 minim; țintă 1.3. Pe ZimaOS s-au verificat ambele (1.2 și 1.3).
- Certificat emis de Caddy cu CA internă (sau certificat local montat).
- Aplicațiile fac **pinning pe SPKI SHA-256 al CA-ului intermediate** — certificatul CA efectiv prezentat în lanț — nu pe leaf și nu pe root. Certificatul leaf emis de Caddy are viață scurtă (~12 h) și **primește o cheie nouă la fiecare reemitere**; pinning-ul pe leaf ar cere re-pairing de mai multe ori pe zi. Root-ul nu este trimis în handshake, deci un pin pe root nu se potrivește.
- Amprenta se obține la deployment cu `py scripts/spki_pin.py intermediate.crt` (hex) și se transmite în QR-ul de pairing.
- Development: HTTP permis doar pe `localhost`/emulator host, cu avertisment vizibil; niciodată implicit pe LAN.
- **Android Faza 3:** pin-ul este comparat cu SHA-256(SPKI) al oricărui certificat din lanțul prezentat, în format **hex**; lanțul, valabilitatea și hostname-ul sunt verificate. Detalii operaționale: [`SECURITY.md`](SECURITY.md) §4.
- **Verificat pe hardware (24 nov. 2026):** pin corect → sync complet; pin greșit → `Certificate pin mismatch`; leaf rotit fără re-pin; CA rotită → pin vechi respins.
- Nu se configurează port-forwarding, UPnP sau expunere publică. ZimaOS „Remote Access” (relay) nu se folosește.
- Acces extern: VPN privat (WireGuard/Tailscale), documentat, dezactivat implicit.

### 5.1 Rotația certificatului și efectul asupra pinning-ului

| Scenariu | Procedură | Efect pe dispozitive |
|---|---|---|
| **Reînnoire leaf** (Caddy internal, ~12 h) | Caddy emite certificat nou, cu **cheie nouă**; intermediate-ul rămâne același | pin-ul rămâne valid; **nu** este nevoie de nicio operație |
| **Rotație planificată de CA** | se șterge volumul `lc_caddy_data`; se recalculează pin-ul pe noul intermediate și se actualizează în setări | tokenurile rămân valide; este necesar **doar noul pin**; fără el, conexiunea este refuzată |
| **Compromitere de cheie CA** | rotație CA + revocarea explicită a tuturor tokenurilor din admin | toate dispozitivele primesc pin nou și token nou |
| **Expirare CA** | CA internă Caddy are valabilitate lungă; monitorizare și rotație planificată | ca la rotația planificată |

**Regulă:** aplicațiile păstrează un singur pin activ în v1; lista „curent + următor” este proiectată, dar **nu implementată**. Pin-ul de leaf poate fi afișat pentru diagnostic, dar nu se folosește ca singur criteriu. Nu se acceptă „orice certificat” la eroare de pinning; se afișează o eroare clară și se cere noul pin.

**Verificat pe ZimaOS (24 nov. 2026):** leaf-ul s-a schimbat `0D:FA:50:86…` → `5D:7C:3D:9C…` fără nicio modificare pe client, iar pin-ul intermediate a rămas `a4cc61d7…1b97ea`. După ștergerea volumului CA, pin-ul a devenit `98806733…2c82`; telefonul cu pinul vechi a refuzat conexiunea, iar cu pinul nou a trecut sync-ul complet. Nu a fost nevoie de re-pairing.

## 6. API și server

### 6.1 Controale

- Autentificare pe fiecare rută, în afară de `/healthz`, `/readyz`, `/version`, `/pairing/redeem`.
- Scopes verificate per rută.
- Rate limit per IP + per device: login, pairing, push, upload.
- Limită de body, chunk și fișier; timeout de request.
- Validare strictă a schemei JSON; câmpuri necunoscute respinse în operațiile de scriere.
- `Idempotency-Key` + `op_id` pentru push; deduplicare 30 zile.
- Erori fără stack trace, căi sau detalii DB.
- Headers: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, CSP pentru admin.
- Fără CORS pentru API-ul de dispozitiv.

### 6.2 Admin

**Faza 3 — implementat (deviere asumată):**

- `LC_ADMIN_TOKEN` obligatoriu în `Production`, minim 24 de caractere; serverul refuză pornirea dacă lipsește.
- Toate rutele `/api/v1/admin/*` cer `Authorization: Bearer <token>`; comparație în timp constant.
- Nu există dashboard, sesiune cookie, CSRF sau login în Faza 3.
- Rate limit-ul de login nu se aplică (nu există login); pairing-ul are rate limit separat.
- Auditul admin, backup-ul și dashboard-ul rămân neimplementate.

**Țintă ulterioară (neimplementat):**

- Parolă `LC_ADMIN_PASSWORD_HASH` (Argon2id), sesiune cookie `lc_admin` HttpOnly/Secure/SameSite=Strict, CSRF, rate limit 5 login/10 min/IP, audit.

### 6.3 Baza de date

- PostgreSQL nu este expus în afara rețelei Docker; **fără `ports:` pentru 5432**, fără acces din LAN/internet.
- Credențiale din `.env`, niciodată în cod; `.env.example` fără valori reale.
- Conexiune cu utilizator dedicat, minim privilegii; migrări cu rol separat, dacă este fezabil.
- `pg_hba.conf` limitează accesul la rețeaua Docker internă; nu `0.0.0.0/0`.
- Backup criptat și restaurare testată; detalii în secțiunea 10.

## 7. Fișiere și upload

1. Numele original este păstrat doar ca metadată; pe disc se folosește `sha256`.
2. Calea este construită din hash, nu din input.
3. Se verifică `Content-Length`, SHA-256 și dimensiunea la final.
4. MIME allowlist: `audio/mp4`, `audio/aac`, `application/pdf`, `image/jpeg`, `image/png`, `text/plain`, `text/markdown`, plus DOCX/PPTX în Faza 4.
5. Se verifică semnătura fișierului (magic bytes) pentru tipurile suportate.
6. Fișierele importate sunt copiate în bibliotecă; originalul nu este modificat.
7. Un upload incomplet nu devine referențiat; sesiunea expiră și fișierul parțial este șters.
8. Limite implicite: 8 MiB/chunk, 4 GiB/fișier, 2 GiB/atașament; configurabile.

### 7.1 Descărcarea modelelor AI

1. Catalog **allowlisted**, livrat cu aplicația, cu `url`, `sha256`, `size_bytes`, `license`, `source`, `language`.
2. Numai HTTPS către surse oficiale (Hugging Face oficial, GitHub Releases oficial); nu se acceptă URL introdus de utilizator.
3. Se afișează dimensiunea, licența, limba și spațiul necesar înainte de confirmare.
4. Descărcarea începe doar după confirmare explicită; fișierul merge în `.part`.
5. La final se verifică **dimensiunea și SHA-256**; numai apoi se mută atomic în `models/`.
6. Un hash sau o dimensiune greșită șterge fișierul parțial și afișează eroarea; nu se „repară” silent.
7. Se păstrează un manifest local cu modelul instalat și versiunea; ștergerea este controlată de utilizator.
8. Nu se descarcă modele la instalare, în fundal sau fără consimțământ.

## 8. Loguri, audit și telemetrie

### 8.1 Permis în loguri

- `request_id`, `device_id` (pseudonim), `entity_type`, `entity_id`, `error_code`, `duration_ms`, `status`, `bytes`, `job_id`, `model_id`.
- Evenimente de securitate: pairing, aprobare, revocare, login eșuat, rate limit, checksum mismatch.

### 8.2 Interzis

- Audio, text de curs, transcript, notițe, prompturi, răspunsuri AI.
- Token-uri, parole, chei, cookie-uri.
- Căi care conțin nume de fișiere personale.
- Conținut de documente sau embedding-uri.

### 8.3 Retenție

- Loguri aplicație: 14 zile, rotație.
- Audit securitate: 180 zile, doar metadate.
- Fără telemetrie, analytics, crash reporting extern.

## 9. Criptare end-to-end (E2EE)

### 9.1 Decizia v1

**E2EE nu este implementat în v1.** Serverul vede blob-urile și metadatele în clar (protejate de TLS în tranzit și de accesul la volum). Lista exactă a datelor citibile este în secțiunea 2.2. Acest lucru este declarat explicit în UI și documentație.

### 9.2 De ce

- Recuperarea cheilor pierdute este un risc major pentru utilizatorul personal.
- Căutarea/RAG pe server și backup-ul simplu devin imposibile fără chei.
- Complexitatea și riscul de a implementa greșit E2EE sunt mari.
- Cerința principală este ca datele să nu plece în cloud; serverul este al utilizatorului.

### 9.3 Dacă se adoptă ulterior

- Cheie per bibliotecă, generată pe dispozitiv, backup controlat de utilizator (fraza de recuperare).
- Criptare client-side a blob-urilor și câmpurilor sensibile; serverul primește doar ciphertext + metadate minime.
- Documentație clară: pierderea cheii = pierderea datelor; serverul nu poate recupera.
- Rotația cheilor și migrarea datelor existente.
- Teste de restaurare cu cheie și fără cheie.

**Regulă:** nu se afirmă „E2EE” dacă doar transportul este criptat.

## 10. Backup și recuperare

### 10.1 Politica

| Element | Politică |
|---|---|
| Unealtă | **restic 0.20.0** (BSD-2-Clause) pentru snapshot-uri criptate |
| Frecvență | manual în Faza 3; programare zilnică la 03:00 recomandată pentru Faza 8 |
| Implementare | ✅ `server/scripts/backup.sh` (restic 0.20.0, container efemer), testat pe ZimaOS |
| Conținut | `pg_dump -Fc` + arhivă volume blob + manifest cu SHA-256 |
| Criptare | restic: criptare autentificată AES-256; parola nu este în repository |
| Parolă | generată 32+ caractere, în password manager + fișier root-only `chmod 600` pentru jobul automat |
| Retenție | 7 zilnice + 4 săptămânale, `restic forget --prune` |
| Locație primară | volum `backups` pe ZimaOS (protecție la defect de disc, nu la compromiterea serverului) |
| Copie offline | `restic copy` pe disc USB extern, ținut deconectat; parolă separată, păstrată offline |
| Verificare | `restic check --read-data` periodic + restaurare într-un mediu curat |
| Restaurare | script documentat, teste pe o instalare goală |

**Limitare de threat model:** dacă atacatorul are root pe ZimaOS în timp ce parola backup-ului este montată, poate citi și backup-ul local. Copia offline, cu parolă ținută în afara serverului, este controlul pentru acest scenariu. Backup-ul local nu este considerat suficient singur.

**Export manual:** pentru un export cerut de utilizator se poate folosi `age` (BSD-3-Clause) cu cheie publică pe server și cheie privată offline; nu se folosește cloud.

**Regulă:** backup-ul nu este considerat valid până nu a fost restaurat cu succes măcar o dată. Restaurarea se testează în Faza 3 și se repetă în Faza 8.

### 10.2 Procedură executată pe ZimaOS (24 nov. 2026)

```bash
cd /DATA/AppData/lecturecompanion/app
export HOME=/DATA/AppData/lecturecompanion/home
set -a; . ./.env; set +a

# 1. dump DB (custom format) + volume blob + config într-un staging
docker exec lecturecompanion-db-1 pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc > "$STAGE/db.dump"
docker run --rm -v lecturecompanion_lc_blobs:/data:ro alpine:3.20 tar -C /data -czf - . > "$STAGE/blobs.tar.gz"
tar -czf "$STAGE/config.tar.gz" -C "$APP" .env docker-compose.yml Caddyfile .env.example
(cd "$STAGE" && sha256sum db.dump blobs.tar.gz config.tar.gz)

# 2. snapshot criptat + verificare
docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp \
  -v "$REPO":/repo -v "$STAGE":/stage:ro -v "$KEY":/key:ro \
  restic/restic -r /repo --password-file /key backup /stage --tag phase3
restic -r /repo --password-file /key check

# 3. restaurare izolată
restic restore latest --target /restore
pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists < /restore/stage/db.dump
```

Rezultat: snapshot `30896512`; `restic check` fără erori; `sha256sum -c` pe manifest `OK`; count-uri identice producție/restaurare (`devices=1`, `courses=1`, `lectures=1`, `notes=2`, `blobs=1`, `blob_bytes=17657`); SHA-ul blob-ului restaurat identic; API temporar pe baza restaurată: `/readyz` → `ready`, `/api/v1/admin/status` → `database: ok`, `blob_storage: ok`.

Programarea zilnică și `restic forget --prune` rămân pentru Faza 8; scriptul există și este idempotent.

## 11. Ștergere, export și controlul utilizatorului

- Export complet: arhivă cu DB (JSON/SQLite), blob-uri, manifest și README.
- Ștergerea unei entități: soft delete + coș 30 zile; restaurare posibilă.
- Ștergerea definitivă: confirmare explicită (text introdus), apoi purge.
- Ștergerea contului/bibliotecii: șterge DB + blob-uri + backup-uri viitoare; backup-urile existente se șterg conform politicii.
- Serverul nu șterge fișiere fără o operație explicită sau GC aprobat.
- Utilizatorul poate opri sincronizarea oricând; datele locale rămân.

## 12. Securitatea dispozitivelor

### Android

- Permisiuni minime: microfon, notificări, eventual cameră pentru atașamente (la cerere).
- Foreground service vizibil; fără înregistrare ascunsă.
- Fișiere în storage privat; backup Android dezactivat pentru token-uri.
- `android:allowBackup="false"` sau excludere explicită pentru date sensibile.
- Keystore pentru token; fără logare de token.
- Ecrane sensibile: fără screenshot în recents? Opțional, nu blochează funcția.

### Windows

- DPAPI pentru token și cheia engine.
- Fișiere în `%LOCALAPPDATA%` cu ACL-uri implicite ale utilizatorului.
- Fără servicii care ascultă pe `0.0.0.0` implicit.
- MSIX semnat pentru release; build-urile nesemnate sunt marcate development.
- Actualizări controlate; fără auto-update silențios către servere externe.

## 13. Răspuns la incidente

1. **Token compromis:** revocare din dashboard, rotire, verificare audit, re-pairing.
2. **Server compromis:** oprire, izolare rețea, rotire credențiale, restaurare din backup verificat, inspectare loguri.
3. **Fișier corupt:** checksum mismatch → re-upload; nu se suprascrie originalul.
4. **Ștergere accidentală:** tombstone + coș local; restaurare explicită. Faza 3 nu șterge automat după 30 zile.
5. **Certificat compromis:** rotație keypair, revocarea tuturor token-urilor, re-pairing; pinning-ul vechi respinge conexiunea până la actualizarea pin-ului. Reînnoirea leaf-ului Caddy schimbă cheia, deci pin-ul de leaf se rupe; folosește pin-ul CA.
6. **Model AI compromis:** ștergere, verificare hash, reinstalare din sursă allowlisted.

## 14. Checklist de securitate pe faze

| Fază | Verificări obligatorii |
|---|---|
| 1 | fără secrete în repo; `.env.example`; token storage definit; logging fără conținut |
| 2 | permisiuni minime; foreground service vizibil; fișiere private; backup exclus |
| 3 | pairing cu aprobare; token hashed; TLS/pinning; rate limit; path traversal; checksum; PostgreSQL fără port public; backup criptat; VPN |
| 4 | import validat; fără execuție; DPAPI; player nu expune căi |
| 5 | fără apeluri externe; modele allowlisted cu hash/licență; loguri fără conținut; OOM controlat |
| 6 | PDF fără resurse externe; fonturi licențiate; ștergere/restaurare |
| 7 | RAG local; citări corecte; microfon explicit; comenzi confirmate |
| 8 | audit complet; backup/restore; scanare dependențe; test end-to-end |

## 15. Limitări cunoscute

1. Fără E2EE în v1: serverul este trusted.
2. Fără autentificare hardware (passkey) în v1; tokenul este protected de OS.
3. Fără protecție anti-malware pentru fișierele importate; validarea este structurală, nu antivirus.
4. Fără protecție la acces fizic cu dispozitiv deblocat.
5. Fără audit centralizat; audit-ul este local/server, fără SIEM.
6. Pinning-ul certificatului cere actualizarea pin-ului la rotația **cheii**; reînnoirea leaf-ului Caddy schimbă cheia, deci pin-ul de leaf nu este recomandat.
7. Adminul folosește bearer `LC_ADMIN_TOKEN`, nu sesiune/Argon2id; dashboard-ul nu există încă.
8. Nu există GC pentru blob-uri orfane și nici ștergere permanentă automată a coșului.
9. Codul Fazei 3 a fost rulat pe PostgreSQL 18 real și testat pe Xiaomi 14 ↔ ZimaOS; limitările rămase sunt în §11 din [`SECURITY.md`](SECURITY.md).
10. Pinning-ul Android acceptă pin-ul pe orice certificat din lanț; recomandarea este pin-ul CA în hex.

Aceste limitări sunt afișate în documentația utilizatorului, nu ascunse.

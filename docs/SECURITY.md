# Securitate — Faza 3 (operațional)

## Actualizare Faza 8

- Candidatul remediat actualizează pachetele Alpine vulnerabile în imaginile Caddy și PostgreSQL. Păstrează PostgreSQL 18.7 și reconstruiește helperul gosu 1.20 din sursa upstream verificată prin SHA-256, cu Go 1.27.3. Rescanarea a raportat 0 critice și 0 ridicate în imaginea PostgreSQL, inclusiv dispariția CVE-2025-68121. Caddy are două alerte ridicate în binarul upstream. Justificările de accesibilitate se aplică numai configurației documentate. [Inventar per alertă](../reports/phase8/remediation/SECURITY_ADVISORIES.md)
- APK-ul Release folosește o cheie separată de Debug, păstrată în afara repository-ului. Installerul Windows remediat este nesemnat și destinat distribuirii personale. Verifică proveniența și manifestul candidatului înainte de instalare. [Ghidul de actualizare](USER_GUIDE.md#verificarea-pachetelor-și-actualizarea)
- Transcrierile, materialele de studiu și PDF-urile publicate pentru sincronizare devin lizibile serverului și dispozitivelor asociate cu permisiunile de citire. Clientul verifică lungimea și SHA-256 înainte să expună un fișier descărcat. Datele rămân pe dispozitive și pe serverul configurat.

- Portul Caddy este legat implicit de loopback. `LC_BIND_ADDRESS` permite accesul pe interfața LAN aleasă. API-ul și PostgreSQL nu au porturi publicate, iar verificarea Caddy pe `8081` ascultă doar în container.
- PostgreSQL primește numai variabilele bazei de date. Contextul imaginii API exclude `.env`, fișierele de build, logurile și directoarele de date din afara surselor.
- Testele automatizate includ autentificarea, asocierea și revocarea, reluarea transferurilor, verificarea checksum și un client Windows real conectat la API-ul Kestrel. Restaurarea unui snapshot restic cu date sintetice a fost verificată pe ZimaOS. [Backup și restaurare](BACKUP_RESTORE.md)
- Transportul client–server folosește TLS. Serverul poate citi metadatele și audio sincronizate. Inferența AI rulează local pe Windows, cu API loopback autentificat. Descărcările de modele folosesc sursele din catalog și cer confirmare.

> Acest document descrie **ce este implementat și verificat** în Faza 3.
> Modelul de amenințare complet, politica de backup și checklist-ul pe faze
> rămân în [`SECURITY_DESIGN.md`](SECURITY_DESIGN.md). Nu există E2EE în v1.

## 1. Rezumat

| Control | Stare Faza 3 |
|---|---|
| Asociere cu cod temporar + aprobare explicită | ✅ implementat |
| Token opac, stocat ca SHA-256 pe server | ✅ implementat |
| Token criptat în Android Keystore (AES-GCM) | ✅ implementat |
| Scopes + revocare + rotație | ✅ implementat |
| TLS 1.2/1.3 prin Caddy + CA intern | ✅ verificat pe ZimaOS |
| Pinning CA intermediate în Android | ✅ verificat pe Xiaomi 14 (hex; §4) |
| Admin cu parolă Argon2id + sesiune cookie | ❌ **nu** este implementat; bearer `LC_ADMIN_TOKEN` |
| Backup criptat + restaurare | ✅ restic; restaurare izolată verificată |
| E2EE | ❌ nu există; serverul poate citi metadata + audio |
| Expunere publică implicită | ❌ nu; doar LAN/VPN |
| Ștergere ireversibilă automată | ❌ nu; tombstone + coș local |

## 2. Asociere și token-uri de dispozitiv

1. Adminul creează un cod de 8 caractere, TTL 10 minute, o singură folosire.
   Serverul păstrează doar `SHA-256(cod normalizat)`.
2. Dispozitivul trimite codul + nume/platformă/versiune și primește un
   `pairing_secret` de scurtă durată.
3. Adminul aprobă explicit. Fără aprobare nu se emite token.
4. Tokenul de dispozitiv este returnat o singură dată, peste TLS.
5. Serverul stochează doar `SHA-256(token)` + un prefix de 8 caractere pentru
   afișare. Tokenul în clar nu este logat și nu este scris în DB.
6. Scopes: `sync:read`, `sync:write`, `blob:read`, `blob:write`.
7. Revocarea (admin sau self-revoke) este imediată: `401 auth.revoked`.
8. Rotația invalidează tokenul vechi imediat; Android salvează noul token în
   Keystore.

Rate limit:

- redeem: 5 cereri / 10 minute / IP (`Pairing:RedeemRateLimitPerTenMinutes`);
- push: 60 / minut / dispozitiv (`Sync:PushRateLimitPerMinute`);
- codurile expiră și nu pot fi refolosite.

## 3. Stocarea pe Android

- Alias Keystore: `lecturecompanion_device_credentials`.
- Cheie AES-256 non-exportabilă, `AES/GCM/NoPadding`; IV aleator per scriere.
- `SharedPreferences` conține doar ciphertext + IV, în spațiul privat al
  aplicației.
- `android:allowBackup="false"`; tokenul nu intră în backup.
- La ștergerea datelor aplicației, cheia și tokenul se pierd → re-pairing.

## 4. Transport și pinning

- HTTPS obligatoriu în afara development-ului; Caddy termină TLS.
- Certificat leaf emis de CA internă Caddy; leaf-ul se reînnoiește și își
  schimbă cheia, deci **pin-ul se pune pe certificatul intermediate** — este
  CA-ul efectiv trimis în lanț. Root-ul nu este trimis de server, deci un pin
  pe root nu se potrivește niciodată.
- Android folosește un `X509TrustManager` care:
  1. respinge lanțul gol;
  2. verifică valabilitatea fiecărui certificat;
  3. verifică semnăturile dintre certificatele lanțului;
  4. acceptă pin-ul dacă SHA-256(SPKI) al **oricărui** certificat prezentat
     corespunde valorii configurate.
- `HttpsURLConnection` face verificarea hostname-ului după handshake; codul nu
  dezactivează `HostnameVerifier`.
- Formatul pin-ului este **hex** (opțional prefix `SHA256:`); scriptul
  `scripts/spki_pin.py` afișează și linia hex. Pin-ul base64 nu este acceptat
  direct de cod.
- Fără pin configurat, se folosește trust store-ul Android.
- **Verificat pe Xiaomi 14 ↔ ZimaOS (24 nov. 2026):** pin corect → sync complet;
  pin greșit → `Certificate pin mismatch`; leaf rotit (`0D:FA…` → `5D:7C…`) fără
  re-pin; CA rotită → pin vechi respins, pin nou acceptat.
- **Limitare:** acceptarea pin-ului pe orice certificat din lanț permite și un
  pin de leaf; acesta se rupe la reînnoire. Nu se acceptă „orice certificat”
  la eroare de pin: conexiunea este refuzată.
- Development: cleartext doar pentru `10.0.2.2`, `localhost`, `127.0.0.1` în
  build-ul `debug`. Build-ul `release` nu permite cleartext.

## 5. Admin — deviere conștientă

Contractul țintă prevede parolă Argon2id, sesiune cookie `lc_admin`
HttpOnly/Secure/SameSite=Strict, CSRF și dashboard. **Faza 3 nu implementează
dashboard-ul.** Rutele `/api/v1/admin/*` cer:

```http
Authorization: Bearer <LC_ADMIN_TOKEN>
```

- Tokenul vine din mediu, nu din cod și nu din `.env.example` real.
- Comparație în timp constant (`Secrets.FixedEquals`).
- `Production` refuză pornirea dacă lipsește sau are sub 24 de caractere.
- Nu există cont implicit, parolă implicită sau token generat automat.
- Tokenul admin nu trebuie folosit în aplicația Android; ea folosește tokenul
  de dispozitiv.

**Verificat pe ZimaOS (24 nov. 2026):**

| Verificare | Rezultat |
|---|---|
| Entropie | ✅ 32 bytes CSPRNG → **64 hex** (256 biți), generat pe server |
| În repository | ✅ absent; `.env` este în `.gitignore` |
| În loguri | ✅ **0** apariții |
| Fără token / cu token | ✅ `401` / `200` |
| Rotație | ✅ vechi `401`, nou `200`; se face cu `env -u LC_ADMIN_TOKEN docker compose up -d --force-recreate api` |
| Acces | ✅ doar prin Caddy HTTPS (`18443`); API-ul nu publică `8080` |
| Separare | ✅ token de dispozitiv pe `/admin/*` → `401`; token admin pe `/sync/*` → `401` |

Această deviere este documentată și asumată; dashboard-ul se va adăuga doar cu
autentificare completă, nu ca UI peste un bearer token.

## 6. API și date

- Fiecare rută de dispozitiv verifică tokenul, scopes și `X-Protocol-Version`.
- `op_id` + `Idempotency-Key` previn dublarea la retry.
- Body-ul este limitat de Kestrel la 32 MiB; chunk-ul la 8 MiB; blob-ul la
  4 GiB (configurabil).
- Numele de fișier este doar metadată; calea pe disc este derivată din SHA-256.
- SHA-256 + dimensiunea sunt verificate la finalul upload-ului.
- Erorile nu conțin stack trace, căi sau detalii DB.
- `Cache-Control: no-store` pe răspunsuri.
- Fără CORS pentru API-ul de dispozitiv.
- Logurile aplicației nu includ tokenuri sau body-uri; `appsettings.json`
  ridică nivelul pentru ASP.NET la `Warning`.

## 7. Ștergere și recuperare

- Ștergerea este logică pe server (`DeletedAt` + tombstone) și local
  (`deleted_at`).
- Audio lecției este mutat în `filesDir/trash/`, nu șters.
- Restaurarea este explicită și readuce fișierele + `rev`.
- Nu există ștergere permanentă automată; curățarea coșului/GC-ul de blob-uri
  rămân manuale/viitoare.

## 8. E2EE

Nu există E2EE în v1. Serverul self-hosted poate citi metadata și fișierele
audio sincronizate. Aceasta este o decizie asumată, nu o omisiune ascunsă.
Android afișează un avertisment explicit în ecranul de sync.

Dacă se adoptă ulterior:

- chei per dispozitiv, schimb de chei la pairing;
- criptare payload + blob înainte de upload;
- serverul nu mai poate valida semantic payload-ul, doar integritatea;
- backup-ul și recuperarea cheilor devin critice.

## 9. Rețea

- Fără port-forwarding, UPnP, DMZ sau expunere publică implicită.
- PostgreSQL (5432) și API-ul intern (8080) nu publică porturi.
- Doar Caddy publică `LC_HTTPS_PORT` (implicit 18443).
- Acces extern recomandat: WireGuard sau Tailscale, cu ACL-uri; ZimaOS Remote
  Access nu se folosește.

## 10. Backup criptat

- `server/scripts/backup.sh` creează un snapshot restic cu `pg_dump -Fc`, volumul
  de blob-uri, configurațiile (inclusiv `.env`) și un manifest cu SHA-256 și
  count-uri.
- Repo-ul este criptat (restic AES-256 + Poly1305). Cheia
  (`backups/restic.key`, mod 600) este păstrată și în afara serverului.
- `restic check` după fiecare backup; restaurarea a fost testată într-o bază
  PostgreSQL separată și un API temporar (count-uri, SHA-uri și `/readyz` identice).
- Cheia și parolele nu apar în loguri, în repo sau în comenzile documentate.
- Limitare: snapshot-ul este pe același disc; copia offsite și retenția
  automată rămân de configurat operațional.

## 11. Limitări cunoscute Faza 3

- Nu există certificate rotation automation sau pin „next”; rotația este
  manuală și documentată.
- Nu există audit log admin, dashboard sau backup programat automat.
- Nu există E2EE.
- Nu există GC pentru blob-uri orfane.
- Garda de spațiu liber a fost testată cu un blob peste capacitatea liberă, nu
  prin umplerea fizică a telefonului.
- Tokenurile de dispozitiv sunt valide până la revocare; nu expiră automat.

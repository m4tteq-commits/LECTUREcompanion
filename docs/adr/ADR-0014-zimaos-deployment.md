# ADR-0014 — Deployment ZimaOS, adresă stabilă și acces securizat

- **Status:** Propus — necesită verificarea pe server înainte de Faza 3
- **Data:** 2026-11-24
- **Context:** Serverul ZimaOS este disponibil la `192.168.1.134` în LAN-ul utilizatorului, dar are deja servicii instalate. Adresa este în aceeași subrețea cu laptopul (`192.168.1.135/24`) și răspunde pe porturile 22, 80, 443 și 8443; portul 5432 este închis. Autentificarea SSH este însă respinsă fără credențiale, deci resursele și containerele **nu au putut fi inspectate** în această rundă.

## Decizie

1. **Adresă stabilă:** DHCP reservation pe router pentru MAC-ul interfeței ZimaOS, pentru a păstra `192.168.1.134`. Dacă routerul nu permite, se setează IP static din **ZimaOS → Settings → Network**. IP-ul rămâne configurabil în aplicații și **nu** se hardcodează.
2. **Porturi:** Caddy publică HTTPS pe `18443` (candidat, verificat liber) și, opțional, HTTP intern pe `18080`; API-ul intern ascultă pe `8080` în rețeaua Docker. `8443` este deja ocupat de un serviciu existent al serverului și **nu** se folosește. PostgreSQL **nu** are `ports:` și nu este accesibil din LAN/internet. Porturile se verifică cu `ss -ltnp`/`docker ps` înainte de fixare.
3. **Izolare:** proiect Compose separat, cu nume `lecturecompanion`, rețea bridge proprie, volume proprii, fără `network_mode: host`, fără `privileged`, fără device-uri GPU. Nu se modifică, nu se opresc și nu se reconfigurează containerele existente.
4. **Resurse:** se aplică limite `cpus` și `mem_limit` pentru API/DB/Caddy, pentru a nu afecta serviciile existente. Se verifică întâi `uname -m`, `nproc`, `free -h`, `df -h`, `docker ps`, `ss -ltnp`, `docker compose version`.
5. **Acces de la distanță:** doar prin **WireGuard** (router sau container dedicat) sau **Tailscale** cu ACL-uri. Nu se activează ZimaOS Remote Access (relay prin terț) și nu se expune PostgreSQL/API direct pe internet.
6. **TLS:** Caddy cu CA internă; pinning SPKI în aplicații. Certificatul poate fi reînnoit cu aceeași cheie fără re-pairing.
7. **Backup:** restic pe volum local + copie offline; vezi ADR-0015.

## Motive

- DHCP reservation este mai puțin fragilă decât un IP static setat manual pe server și păstrează un singur punct de administrare.
- Izolarea Compose și limitele de resurse reduc riscul de a afecta serviciile existente.
- PostgreSQL nu trebuie să fie accesibil din LAN; accesul se face doar prin API-ul autentificat.
- VPN-ul propriu oferă acces remote fără port-forwarding și fără relay terț.

## Consecințe

- Configurația finală este **condiționată** de inventarul real al serverului; dacă arhitectura este ARM, imaginile trebuie să fie multi-arch sau build-uri ARM.
- Dacă portul `18443` este ocupat, se alege alt port și se actualizează `.env` + QR-ul de pairing.
- Dacă routerul schimbă subnetul, adresa se actualizează în aplicații; nu se face rebuild.
- Backup-ul local nu protejează împotriva compromiterii serverului; copia offline este obligatorie.

## Alternative

1. **IP static direct pe ZimaOS** — acceptabil ca fallback, dar mai riscant la schimbări de rețea.
2. **Docker `network_mode: host`** — respins: izolare slabă și conflicte de porturi.
3. **ZimaOS App Store packaging** — amânat: util pentru distribuție, dar nu necesar pentru instalarea personală; poate fi adăugat fără a schimba arhitectura.
4. **ZimaOS Remote Access** — respins: relay prin terț.
5. **Expunere PostgreSQL în LAN** — interzisă.

## Verificare (pe ZimaOS, read-only)

```bash
uname -m
nproc
free -h
df -h
cat /etc/os-release
docker version
docker compose version
docker ps --format 'table {{.Names}}\t{{.Image}}\t{{.Ports}}'
ss -ltnp
```

Rezultatele se atașează raportului Fazei 3. Fără ele, configurația rămâne „propusă”, nu „finală”.

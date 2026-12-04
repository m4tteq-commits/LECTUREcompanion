# ADR-0004 — Server: ASP.NET Core 10 + PostgreSQL + blob volume

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** ZimaOS găzduiește un server personal pentru sync/stocare, fără GPU și fără inferență AI. Trebuie instalare simplă prin Docker Compose, backup și resurse modeste.

## Decizie

- **ASP.NET Core 10** minimal API, OpenAPI versionat.
- **PostgreSQL 18** în container, volum persistent `pgdata`.
- **Blob-uri** pe volum `blobs`, content-addressed după SHA-256.
- **Caddy** opțional pentru TLS, profil separat.
- Admin dashboard minimal server-rendered.
- Fără Redis, fără message broker, fără Kubernetes.
- Backup criptat cu restic + manifest SHA-256; copie offline.
- Proiect Docker Compose **separat** (`lecturecompanion`), cu rețea și volume proprii; nu modifică serviciile existente.
- PostgreSQL **fără port public**; API expus doar prin Caddy pe un port configurabil (candidat `18443`).
- Adresă stabilă prin **DHCP reservation** pe router pentru `192.168.1.134`; IP static doar dacă rezervarea nu este posibilă.
- Acces extern doar prin **VPN** (WireGuard/Tailscale); ZimaOS Remote Access nu se folosește.

## Motive

- Un singur limbaj cu aplicația Windows reduce duplicarea și erorile de contract.
- PostgreSQL oferă tranzacții, indici, JSONB și backup matur.
- Compose este suportat de ZimaOS și ușor de administrat.
- Fără componente suplimentare, suprafața de atac și consumul rămân mici.

## Consecințe

- Necesită .NET SDK local pentru build; validarea Compose se poate face pe ZimaOS dacă Docker Desktop lipsește local.
- Serverul este single-owner; multi-user ar cere redesign.
- PostgreSQL trebuie întreținut (backup, upgrade major cu pg_upgrade).
- Blob-urile nu sunt în DB; backup-ul trebuie să includă ambele.
- Configurația finală depinde de verificarea resurselor ZimaOS (CPU, RAM, disc, porturi, containere existente), care nu a putut fi făcută din rețeaua curentă.
- Portul public poate intra în conflict cu servicii existente; se verifică înainte de instalare.

## Alternative

1. **FastAPI + SQLite** — respins: al doilea limbaj, migrări/backup mai slabe pe termen lung.
2. **Ktor + PostgreSQL** — respins: ecosistem mai mic, fără partajare C#.
3. **SQLite pe server** — respins: concurență și backup mai fragile pentru sync.
4. **MinIO/S3 self-hosted** — amânat: complexitate inutilă pentru o singură bibliotecă.

## Verificare

- Inventar ZimaOS: `uname -m`, `nproc`, `free -h`, `df -h`, `docker ps`, `ss -ltnp` — înainte de configurarea finală.
- `docker compose config` local sau pe ZimaOS.
- `docker compose up` pe ZimaOS, restart, date persistente.
- Confirmarea că PostgreSQL nu are port public și că serviciile existente nu sunt afectate.
- Backup/restore în Faza 3 și Faza 8.

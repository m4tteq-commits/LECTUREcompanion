# ADR-0011 — Stocare locală: SQLite/Room/EF Core + FTS5

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Ambele aplicații trebuie să funcționeze offline, cu date structurate, căutare și migrări. Serverul are PostgreSQL, dar clienții nu pot depinde de rețea.

## Decizie

- Android: Room peste SQLite, migrări versionate, DAO-uri și repository-uri.
- Windows: EF Core 10 + SQLite (`Microsoft.Data.Sqlite`), migrări versionate.
- Fișiere audio/atașamente pe disc, nu în DB.
- Căutare full-text locală cu **FTS5** (Android și Windows).
- Un singur writer per bază; tranzacții scurte; WAL acolo unde este suportat.
- Backup local prin export/DB copy controlat, nu prin copiere la cald.

## Motive

- SQLite este matur, fără server, ușor de backupat.
- Room și EF Core oferă migrări și testabilitate.
- FTS5 este suficient pentru căutare locală și nu cere serviciu extern.
- Separarea fișierelor evită baze de date uriașe și coruperi.

## Consecințe

- Schemele Android și Windows trebuie ținute sincron cu contractele.
- Migrările trebuie testate pe date existente.
- FTS5 cere rebuild la schimbarea schemei de indexare.
- Concurrency limitat; operațiile lungi se fac în background.

## Alternative

1. **Realm** — licență și ecosistem diferite; respins.
2. **PostgreSQL local pe Windows** — overhead inutil.
3. **Fișiere JSON** — fără tranzacții/index; respins.
4. **Doar memorie/cache** — nu satisface offline.

## Verificare

- Teste de migrare pe bază goală și cu fixture.
- Test persistență după restart.
- Test căutare FTS5 cu diacritice.
- Test concurență minim (sync + UI).

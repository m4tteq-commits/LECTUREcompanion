# ADR-0015 — Backup criptat și restaurare

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Datele de curs sunt personale și pot fi voluminoase. Backup-ul trebuie să fie criptat, să poată fi restaurat și să nu depindă de un serviciu cloud.

## Decizie

- **restic 0.20.0** (BSD-2-Clause) pentru snapshot-uri criptate și deduplicate.
- Conținut: `pg_dump -Fc`, arhivă volume blob și manifest SHA-256.
- Repository primar pe volumul `backups` de pe ZimaOS; **copie offline** pe disc USB extern, deconectat după backup.
- Parolă generată de 32+ caractere: în password manager + fișier root-only `chmod 600` pentru jobul automat. Parola pentru copia offline este separată și păstrată offline.
- Retenție: 7 zilnice + 4 săptămânale, `restic forget --prune`.
- `restic check --read-data` periodic; restaurare de test într-un mediu curat în Faza 3 și Faza 8.
- Export manual opțional cu **age** (BSD-3-Clause): cheie publică pe server, cheie privată offline. Fără cloud.

## Motive

- restic oferă criptare autentificată, deduplicare, snapshot-uri și retention mature.
- Copia offline protejează împotriva compromiterii serverului și a ransomware-ului.
- `pg_dump` + blob-uri acoperă tot ce este necesar pentru restaurare.
- age este simplu pentru exporturi manuale, fără a stoca cheia privată pe server.

## Consecințe

- Dacă atacatorul are root pe server cât timp parola este disponibilă, poate citi backup-ul local; copia offline este controlul suplimentar.
- Restaurarea cere parola corectă; pierderea parolei = pierderea backup-ului.
- Backup-ul nu include serviciile altor aplicații de pe ZimaOS.
- Discul offline trebuie rotit și verificat periodic.

## Alternative

1. **`pg_dump` simplu** — respins: fără criptare, fără deduplicare, fără retention.
2. **Backup prin cloud** — interzis pentru conținutul cursurilor.
3. **Snapshot ZFS only** — util local, dar nu protejează la furt/compromitere; poate fi complementar.
4. **BorgBackup** — bun, dar restic este ales pentru maturitate și suport Windows/Linux.

## Verificare

- `restic init`, `backup`, `forget --prune`, `check --read-data`.
- Restaurare `pg_restore` + blob-uri într-un mediu curat.
- Verificare checksum manifest.
- Test că backup-ul nu conține token-uri, parole sau chei private.
- Test că backup-ul altor servicii nu este atins.

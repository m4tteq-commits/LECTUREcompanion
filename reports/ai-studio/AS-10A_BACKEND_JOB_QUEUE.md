# AS-10A — Backend Job Queue

**Verdict · PASS**
**Statut academic · BLOCKED**
**Data · 16 decembrie 2026**

## Arhitectură

ASP.NET Core gestionează cererile, accesul, stările și referințele către rezultate. PostgreSQL persistă coada și granturile per curs. Procesarea AI aparține laptopului ASUS TUF A15. Migrarea adaugă numai tabelele `ai_jobs` și `ai_course_grants` și indexurile lor. Cheia unică `(RequesterId, RequestId)` asigură idempotenta în baza de date. O retransmitere echivalentă primește jobul existent. Reutilizarea aceluiași ID cu alt conținut întoarce `409`. Ordinea distinctă a surselor se normalizează la înregistrare.

Cererea păstrează cursul, lecția și revizia lecției, identificatorii și reviziile surselor, hash-urile surselor cu blob și opțiunile permise. Sunt referențiate entitățile deja sincronizate `lecture` pentru audio, `note`, `bookmark`, `recording_segment` și `study_material` pentru transcrieri sau PDF-uri. Backendul verifică existența cursului, legătura lecției cu acesta, apartenența surselor la lecție, reviziile, ștergerile și hash-urile publicate. Identitatea apelantului vine din pairing și din tokenul de dispozitiv.

### Autorizare și configurare

`AiQueue__HostDeviceId` identifică profilul Windows împerecheat al laptopului. Fără o valoare configurată, cererile eligibile rămân în coadă și niciun dispozitiv nu le poate prelua. Identitatea configurată trebuie să fie Windows, împerecheată și activă. Permisiunile AI se acordă explicit prin pairing. Configurația implicită de pairing păstrează scope-urile existente.

| Endpoint | Identitate și scope |
| --- | --- |
| `PUT /api/v1/admin/ai/courses/{courseId}/devices/{deviceId}` | Administrator. Acordă acces la coada AI pentru curs. |
| `DELETE /api/v1/admin/ai/courses/{courseId}/devices/{deviceId}` | Administrator. Revocă grantul cozii. |
| `POST /api/v1/ai/jobs` | Android împerecheat, grant pentru curs, `ai:submit`. |
| `GET /api/v1/ai/jobs/{id}` | Dispozitivul solicitant, grant pentru curs, `ai:read`. |
| `POST /api/v1/ai/jobs/{id}/cancel` | Dispozitivul solicitant, grant pentru curs, `ai:cancel`. |
| `POST /api/v1/ai/host/lease` | AI Host configurat, `ai:lease`. |
| `POST /api/v1/ai/host/jobs/{id}/heartbeat` | AI Host configurat, `ai:heartbeat`, generație activă. |
| `POST /api/v1/ai/host/jobs/{id}/progress` și `/fail` | AI Host configurat, `ai:report`, generație activă. |
| `POST /api/v1/ai/host/jobs/{id}/complete` | AI Host configurat, `ai:complete`, generație activă. |

Rutele de dispozitiv cer `X-Protocol-Version: 1`. Granturile sunt specifice cozii AI. Sincronizarea existentă continuă să funcționeze cu modelul său de acces partajat. Un job poate fi citit și anulat doar de dispozitivul solicitant eligibil. Cursul și sursele se reverifică la preluare și înaintea tranzițiilor active.

### Rezervare, recuperare și finalizare

`queued → leased → running → uploading → completed`. `failed` și `cancelled` închid jobul. Un singur slot este rezervat pe AI Host, prin tranzacții și blocaje PostgreSQL la nivel de rând. Rezervarea durează 90 de secunde și se poate reînnoi cu heartbeat. Fiecare rezervare primește un UUID nou ca token de generație. Tranziția verifică identitatea gazdei, generația și termenul sub blocaj. Anularea invalidează generația. O rezervare expirată lasă jobul disponibil la următoarea citire sau preluare, dacă mai există încercări. Eșecurile tranzitorii declarate de gazdă permit maximum trei încercări în total, cu întârzieri de 5 și 10 secunde. Progresul rămâne monoton pe durata unei rezervări și atinge 100 doar după finalizare.

Finalizarea cere starea `uploading` și un blob rezultat asociat AI Host-ului, de cel mult 32 MiB. Folosește mecanismul de blob existent, reverifică dimensiunea și recalculează SHA-256 înainte să înregistreze `completed`. Termenul rezervării se verifică din nou după citirea blobului. `completed` descrie transportul rezultatului. Contractul documentului v2 și decizia de aprobare academică aparțin checkpoint-ului lor.

## Fișiere

- Contracte și rute · `Contracts/AiQueueContracts.cs`, `Endpoints/AiQueueEndpoints.cs`.
- Tranziții și validare · `Infrastructure/AiJobQueue.cs`, `Infrastructure/ServerOptions.cs`, `Program.cs`.
- Persistență · `Data/AiQueueEntities.cs`, `Data/ServerDbContext.cs`, migrarea `20261216192050_As10aBackendAiQueue`, fișierul Designer și snapshot-ul EF.
- Teste · `server/tests/LectureCompanion.Server.Tests/AiQueueApiTests.cs`.
- Raport · `reports/ai-studio/AS-10A_BACKEND_JOB_QUEUE.md`.

## Rezultate și securitate

- **Windows, SQLite.** `dotnet build server/LectureCompanion.Server.slnx --no-restore` exit 0, fără avertismente sau erori. `dotnet test server/tests/LectureCompanion.Server.Tests/LectureCompanion.Server.Tests.csproj --no-build --logger 'trx;LogFileName=windows-final.trx' --results-directory $r` exit 0, 22 trecute și un test PostgreSQL marcat explicit skipped. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/windows-build-final.log), [teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/windows-final.trx)
- **Linux/ZimaOS, PostgreSQL 18.7.** Build SDK .NET 10 exit 0, fără avertismente sau erori. Aceeași suită a raportat 23/23, inclusiv migrarea de la `Phase3Sync` cu un dispozitiv, un curs și un blob deja persistate și cererile HTTP concurente. Suita a rulat pe o rețea Docker internă, cu o bază nouă și fără port publicat. [Comenzi](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/linux.sh), [build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/linux/linux-build.log), [teste](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/linux/linux.trx), [versiunea PostgreSQL](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/linux/postgres-version.log)
- **Schema EF.** `dotnet ef migrations has-pending-model-changes --project server/src/LectureCompanion.Server --no-build` a confirmat concordanța modelului cu ultima migrare. Prima împachetare Linux a omis schema v2 deja încorporată de Core. Includerea resursei în pachet a rezolvat build-ul. [Verificarea EF](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/migration-check-final.log), [build-ul intermediar](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/linux-stage-first-build.log)

Cazurile acoperă trimiterea concurentă cu același ID, preluarea concurentă, identitatea configurată, scope-urile distincte, grantul de curs, apartenența și revizia sursei, schimbarea reviziei și revocarea grantului, validarea payloadului, heartbeat, expirarea, progresul, restartul, retry-ul, anularea și refuzul finalizării întârziate. Testul de upload a trecut prin endpoint-urile blob reale și a verificat că un fișier cu același număr de octeți și alt SHA-256 nu finalizează jobul. [Teste de integrare](C:/Users/matte/.codex/worktrees/lc-ai-studio-recovery/LECTUREcompanion/server/tests/LectureCompanion.Server.Tests/AiQueueApiTests.cs)

## Integritate și probleme rămase

- SHA-256 a corespuns pentru 49 de perechi original–backup și 56 de artefacte arhivate. Manifestul pachetului independent are 163 de intrări valide. Cele 158 de căi necomise de la intrare au fost conservate. [Dovezi de integritate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/integrity.json), [original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/protection-after.json)
- Workerul Windows, verificarea locală a snapshot-ului, sincronizarea editabilă v2 și interfața Android așteaptă checkpoint-urile lor. O cerere care pierde răspunsul de preluare așteaptă expirarea rezervării înainte de a redeveni disponibilă. Recuperarea folosește cererile către API și coada persistentă, fără un proces periodic pe server.
- Limita de 32 MiB se aplică blobului depus în această fază. Contractul de publicare a versiunilor, permisiunile de descărcare pentru materialele v2 și atașamentele care încă nu sunt sincronizate rămân parte din integrarea următoare. Aprobarea academică rămâne explicit umană.
- [Starea serverului și copiile istorice](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-10A-20261216-211724/final-server-state.log)

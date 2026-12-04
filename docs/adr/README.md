# ADR-uri — index

Deciziile arhitecturale sunt numerotate și au status **Propus** până la aprobarea utilizatorului. O decizie acceptată se marchează **Acceptat** și nu se schimbă fără un ADR nou care o înlocuiește.

| ADR | Decizie | Status |
|---|---|---|
| [ADR-0001](ADR-0001-repository-layout.md) | Layout monorepo și granițe de module | Propus |
| [ADR-0002](ADR-0002-android-stack.md) | Android: AGP 9.3.1 + Gradle 9.5.0 + built-in Kotlin 2.4.21 + KSP 2.3.12; compileSdk 37, minSdk 34 | Propus — revizuit |
| [ADR-0003](ADR-0003-windows-stack.md) | Windows: .NET 10 LTS + WinUI 3 | Propus |
| [ADR-0004](ADR-0004-server-stack.md) | Server: ASP.NET Core 10 + PostgreSQL 18 + blob volume | Propus — revizuit |
| [ADR-0005](ADR-0005-sync-protocol.md) | Sincronizare offline-first cu revizii și copii de conflict | Propus |
| [ADR-0006](ADR-0006-audio-capture.md) | Captură AAC ADTS segmentată + remux lossless M4A | Propus |
| [ADR-0007](ADR-0007-local-ai-engine.md) | Engine AI separat, Whisper.net/LLamaSharp/Piper/Silero | Propus |
| [ADR-0008](ADR-0008-contracts.md) | OpenAPI 3.1 + JSON Schema ca sursă de adevăr | Propus |
| [ADR-0009](ADR-0009-pdf-engine.md) | QuestPDF Community 3.0 pentru PDF (condiționat de licență) | Propus — necesită acord |
| [ADR-0010](ADR-0010-auth-and-tls.md) | Pairing cu aprobare, token opac, TLS + pinning, fără E2EE v1 | Propus |
| [ADR-0011](ADR-0011-local-storage.md) | SQLite/Room/EF Core + FTS5 | Propus |
| [ADR-0012](ADR-0012-rag-search.md) | RAG local: FTS5 + embeddings, fără vector DB extern | Acceptat cu limitări (embedding lexical) |
| [ADR-0013](ADR-0013-testing-and-hardware.md) | Testare pe straturi + hardware real obligatoriu pentru acceptare | Propus |
| [ADR-0014](ADR-0014-zimaos-deployment.md) | ZimaOS: adresă stabilă, porturi, izolare, VPN | Propus — verificare pe server |
| [ADR-0015](ADR-0015-encrypted-backups.md) | Backup criptat cu restic + copie offline | Propus |
| [ADR-0016](ADR-0016-voice-assistant-and-scheduler.md) | Asistent vocal local push-to-talk + scheduler de resurse | Acceptat cu limitări de mediu |

## Convenție

Fiecare ADR conține: context, decizie, consecințe, alternative, verificare. Dacă o decizie este schimbată, se creează un ADR nou cu referință la cel vechi, iar cel vechi primește status **Înlocuit**.

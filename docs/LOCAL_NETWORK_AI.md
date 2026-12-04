# AI local în rețeaua locală — stare și limită

> Faza 7. Această secțiune era marcată opțional în scopul fazei. **Nu a fost
> implementată și nu este activată.** Motorul AI rămâne strict pe loopback.

## 1. Starea actuală

- `LectureCompanion.LocalAI` ascultă pe `127.0.0.1` (port implicit `8765`).
- Middleware-ul respinge orice request al cărui `RemoteIpAddress` nu este
  loopback cu `403 Forbidden`.
- Toate rutele, cu excepția `GET /v1/health`, cer headerul `X-Engine-Key`.
- Cheia este generată aleator și protejată cu DPAPI pentru utilizatorul Windows
  curent (`engine.key`).
- Aplicația WinUI pornește engine-ul ca proces separat și îl oprește la
  închidere. Nu există un server AI expus în LAN.

## 2. De ce nu este expus în LAN

Expunerea modelului și a cheii pe interfața de rețea ar schimba modelul de
securitate:

- orice dispozitiv din LAN ar putea încerca să consume CPU/GPU și să blocheze
  asistentul local;
- cheia ar trebui distribuită și rotită între clienți;
- ar apărea nevoia de TLS, pairing și revocare pentru un al doilea plan de
  control, separat de sincronizarea Fazelor 3–4;
- datele trimise ar include fragmente din cursuri, note și întrebări.

Scopul autorizat al Fazei 7 nu include un API LAN pentru AI. Orice extindere
viitoare trebuie să fie explicit autorizată și însoțită de:

1. binding pe o interfață explicită, niciodată `0.0.0.0` implicit;
2. TLS și pinning, ca la sincronizare;
3. pairing/revocare și tokenuri separate;
4. limitare de concurență și resurse;
5. audit și documentație de securitate.

## 3. Ce funcționează local

- aplicația WinUI și engine-ul comunică exclusiv prin loopback;
- RAG, chat, ASR și TTS rulează pe stația Windows;
- conversațiile, indexul și modelele rămân pe disc local;
- sync-ul Android ↔ Windows ↔ ZimaOS este independent și neschimbat.

## 4. Verificare

- `Phase7VoiceTests.Engine_process_starts_responds_to_health_and_shuts_down`
  pornește engine-ul pe un port liber, verifică `/v1/health` și îl oprește prin
  `/v1/shutdown` cu cheia DPAPI.
- Middleware-ul de loopback și verificarea cheii sunt aceleași din Faza 5; nu au
  fost slăbite în Faza 7.
- Nu există teste care să deschidă engine-ul în LAN, pentru că funcția nu este
  implementată.

## 5. Concluzie

Secțiunea E din plan rămâne **neimplementată intenționat**. Motorul este local,
loopback-only și protejat cu cheie; orice acces la distanță rămâne o decizie
viitoare, cu propriul ADR și cu acceptarea explicită a riscurilor.

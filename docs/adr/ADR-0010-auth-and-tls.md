# ADR-0010 — Autentificare, pairing, TLS, rotația certificatelor și E2EE

- **Status:** Propus — revizuit în runda PHASE_00_REVIEW
- **Data:** 2026-11-24
- **Context:** Serverul rulează în LAN, dar LAN-ul nu este de încredere. Dispozitivele trebuie asociate explicit, token-urile trebuie protejate, iar accesul trebuie revocabil. Cerința menționează evaluarea E2EE, fără a o impune.

## Decizie

- Pairing prin **cod temporar + aprobare explicită** pe server.
- Token opac de 32 bytes, stocat doar ca SHA-256 pe server.
- Scopes: `sync:read`, `sync:write`, `blob:read`, `blob:write`, `ai:ask`.
- Token în **Android Keystore** (AES-GCM, cheie non-exportabilă) și **Windows DPAPI CurrentUser** (entropy aplicație).
- Revocare imediată și rotație.
- TLS 1.2+ (țintă 1.3) cu certificat emis de Caddy cu CA internă; **pinning SPKI pe CA**, nu pe leaf.
- Fără port-forwarding, fără expunere publică; acces extern doar prin VPN (WireGuard/Tailscale). ZimaOS Remote Access (relay) nu se folosește.
- **E2EE nu se implementează în v1**; se declară explicit că serverul este trusted pentru datele sincronizate.
- Dacă se adoptă ulterior: cheie per bibliotecă, backup al cheii, documentarea pierderii.

## Ce vede serverul fără E2EE

Serverul poate citi: audio, transcripturi raw/edited, notițe, bookmarks, rezumate, lecții, flashcards, quiz-uri, atașamente, exporturi, nume de fișiere, hash-uri, metadate, dispozitive și audit. Nu vede: tokenul în clar (doar hash), parola admin (doar hash), cheia engine AI, cheia privată de backup offline, indexul local Windows. Lista completă este în `docs/SECURITY_DESIGN.md`, secțiunea 2.2.

## Rotația certificatului

| Scenariu | Efect pinning |
|---|---|
| Reînnoire **leaf** (Caddy internal, ~12 h) | Caddy emite certificat nou cu **cheie nouă**; pin-ul de CA rămâne același; **nu** cere re-pairing |
| Rotație planificată de **CA nouă** | se publică din timp amprenta „next”; dispozitivele trebuie actualizate; fără actualizare, conexiunea este refuzată |
| Compromitere de cheie CA | se revocă toate token-urile, se rotește CA și se face re-pairing |
| Expirare CA | monitorizare; CA internă Caddy are ~10 ani; leaf-urile se reînnoiesc automat |

Aplicațiile acceptă o listă mică de pin-uri **de CA** (curent + următor) și elimină pin-ul vechi după rotație. Pin-ul de leaf este doar diagnostic. Nu se acceptă „orice certificat” la eroare de pinning.

**Dovadă (ZimaOS, 24 nov. 2026):** la reemiterea forțată a leaf-ului, pin-ul SPKI s-a schimbat (`WJCM…` → `KPiu…` → `d1hc…`), deci pinning-ul pe leaf ar fi cerut re-pairing la fiecare reînnoire. Pin-ul CA a rămas `0QACz7SdbxtO/l7h3S5+txoGlnGw95Fs8abhyda41t8=`.

## Motive

- Pairing-ul cu aprobare previne asocierea accidentală sau automată.
- Tokenul opac este simplu, revocabil și nu expune drepturi în clar.
- Pinning-ul reduce riscul de interceptare în LAN, iar pinning-ul pe CA supraviețuiește reînnoirii automate a leaf-ului.
- E2EE crește riscul de pierdere definitivă a datelor pentru un utilizator personal; se tratează separat, cu design dedicat.

## Consecințe

- Rotația de **CA** cere actualizarea pin-ului; reînnoirea leaf-ului nu.
- Fără E2EE, un server compromis vede conținutul; risc acceptat și documentat.
- Tokenul trebuie reinserat după ștergerea datelor aplicației sau după migrarea pe alt cont Windows.
- Adminul are parolă separată, cu hash Argon2id obligatoriu.
- Backup-urile sunt criptate separat (restic), independent de TLS.

## Alternative

1. **JWT cu cheie simetrică** — respins: revocare mai grea, token mai mare, fără beneficiu.
2. **mTLS cu certificate per dispozitiv** — bun, dar complex pentru Android; amânat.
3. **E2EE imediat** — respins pentru v1: risc de pierdere a cheilor și complexitate.
4. **Fără TLS în LAN** — respins: LAN-ul nu este trusted.
5. **ZimaOS Remote Access** — respins: relay prin terț, în afara modelului de amenințare.

## Verificare

- Test pairing complet, aprobare, refuz, expirare, revocare.
- Test token furat → 401 după revocare.
- Test pinning: CA schimbat → conexiune refuzată; reînnoire leaf cu CA neschimbat → conexiune acceptată.
- Test rotație token: token vechi invalid imediat.
- Audit log fără token/conținut.

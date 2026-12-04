# FAZA 3 — Server ZimaOS și sincronizare securizată

## Instrucțiune de execuție

Implementează serviciul self-hosted și sincronizarea de bază dintre Android, server și pregătirea endpoint-urilor pentru Windows. Nu începe încă procesarea AI sau funcțiile complete ale workspace-ului Windows.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, `docs/ARCHITECTURE.md`, `docs/API_CONTRACT.md`, `docs/DATA_MODEL.md`, ADR-urile și implementarea din fazele anterioare. Păstrează compatibilitatea cu datele capturate pe Android.

## Obiective server ZimaOS

1. Construiește serviciul self-hosted conform stack-ului aprobat în Faza 0.
2. Oferă instalare prin Docker Compose, `.env.example`, volume persistente, healthcheck și loguri fără conținut sensibil.
3. Configurează adresa inițială `192.168.1.134` doar ca valoare de configurare exemplificativă. Host, port și URL trebuie să poată fi schimbate din aplicații.
4. Implementează health/status endpoint, autentificare și management de dispozitive.
5. Asociază un dispozitiv prin cod temporar/QR, cu confirmare explicită și expirare. Permite revocarea unui dispozitiv.
6. Folosește token-uri scoped/revocabile, stocate în mecanisme sigure pe client. Nu utiliza parole hardcodate.
7. Implementează manifest de sincronizare, versionare, upload/download, checksum și metadata.
8. Upload-ul audio trebuie să fie reluabil/chunked, cu retry sigur și verificarea integrității la final.
9. Implementează coada locală de operații pe Android, cu retry exponential backoff și stare vizibilă.
10. Sincronizează materii, cursuri, fișiere audio, notițe, bookmarks și metadate.
11. Gestionează conflictele de metadata prin versiuni și reguli explicite; nu aplica last-write-wins fără să documentezi riscul. Păstrează copii/versiuni unde este necesar.
12. Implementează ștergere logică (soft delete), coș de recuperare și confirmare; nu șterge ireversibil automat.
13. Adaugă setare „doar Wi-Fi” și sincronizare manuală/automată.
14. Nu expune porturi către internet, nu configura port-forwarding și nu presupune că LAN este de încredere.
15. HTTPS/TLS dacă arhitectura de rețea permite. Documentează configurația pentru LAN și recomandarea VPN pentru acces extern; accesul extern rămâne dezactivat implicit.
16. Evaluează criptarea end-to-end. Dacă implementarea completă nu este sigură sau fezabilă în această fază, documentează opțiunile și nu pretinde că există E2EE.

## Obiective client Android

- Ecran de stare sincronizare și configurare server.
- Test conexiune și asociere dispozitiv.
- Transfer în fundal al înregistrărilor și metadatelor, cu progres.
- Reluarea transferului după offline/oprirea aplicației.
- Detectarea checksum invalid și retry fără duplicarea datelor.
- Nu bloca înregistrarea dacă serverul nu este disponibil.

## Livrabile

- Serviciu server și Docker Compose funcționale.
- Documentație de instalare pe ZimaOS și actualizare/backup.
- Contracte API implementate și teste de integrare.
- Asociere/revocare dispozitive.
- Sincronizare reală Android → server pentru cursuri, audio și bookmarks.
- Test de întrerupere/reluare transfer.
- `docs/SYNC_PROTOCOL.md`, `docs/SETUP_ZIMAOS.md`, `docs/SECURITY.md` actualizate.

## Criterii de acceptare

- `docker compose config` validează configurația.
- Serviciul pornește și datele persistă după restart.
- Un dispozitiv poate fi asociat și revocat.
- Un fișier audio de test se transferă integral, checksum-ul corespunde și nu apare duplicat după retry.
- Când serverul este oprit, Android păstrează înregistrarea local și afișează sincronizarea în așteptare.
- Nu există acces public configurat implicit, secrete în cod sau trafic AI cloud.

## Raport și oprire

Actualizează trackerul și raportează testele efectuate local. Nu începe Faza 4.

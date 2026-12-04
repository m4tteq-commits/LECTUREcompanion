# FAZA 0 — Audit, arhitectură și plan de implementare

## Instrucțiune de execuție

Execută exclusiv Faza 0. Nu implementa încă funcționalitățile produsului și nu începe Faza 1. Scopul acestei faze este să transformi specificația într-un plan tehnic coerent, fezabil și verificabil.

## Context

Citește integral `MASTER_SPEC.md` și aplică `EXECUTION_RULES.md`. Produsul este o aplicație nativă Android (Xiaomi 14/HyperOS) + Windows 11, cu AI local pe laptop și sincronizare/stocare prin ZimaOS. Laptopul disponibil pentru ținta inițială are Ryzen 7 4800H, RTX 2060 6 GB VRAM și aproximativ 16 GB RAM. Serverul are IP LAN inițial `192.168.11.34`, dar acesta trebuie să fie configurabil și nu hardcodat.

## Obiectivele fazei

1. Inspectează mediul de dezvoltare disponibil: OS, SDK Android, JDK, .NET SDK, workload-uri WinUI, Docker, Git, Python/runtime-uri relevante și posibilitatea de a construi/testa fiecare componentă.
2. Dacă există deja un repository, inspectează-l fără să suprascrii fișiere. Notează structura și starea Git.
3. Definește o arhitectură finală care separă clar:
   - aplicația Android Kotlin + Jetpack Compose;
   - aplicația Windows C#/.NET + WinUI 3;
   - serviciul self-hosted pentru ZimaOS;
   - engine-ul AI local Windows;
   - contractele partajate, schemele și documentația.
4. Evaluează tehnologiile actuale și stabile pentru fiecare componentă. Verifică compatibilitatea și licențele înainte să recomanzi o dependență. Nu alege tehnologii doar pentru că sunt familiare.
5. Proiectează fluxurile offline-first, identificarea dispozitivelor, sincronizarea incrementală, upload-ul reluabil, conflictele și integritatea datelor.
6. Definește modelul de date de bază și un contract API versionat.
7. Definește strategia AI locală realistă pentru 6 GB VRAM/16 GB RAM: separarea ASR/LLM/TTS/VAD, managementul modelelor, cuantizare, procesare CPU fallback și limite de memorie. Nu presupune că un model anume va rula bine fără test.
8. Identifică riscurile specifice Android/HyperOS pentru înregistrare în fundal și permisiuni. Specifică ce poate fi testat doar pe Xiaomi 14 real.
9. Definește arhitectura securității, protecția token-urilor, transportul local securizat, backup-ul și recuperarea cheilor dacă se va adopta criptare end-to-end.
10. Împarte implementarea în fazele 1–8 și definește dependențele și criteriile de acceptare pentru fiecare.

## Livrabile obligatorii

Creează/actualizează în repository:

- `docs/ARCHITECTURE.md` — diagrame Mermaid pentru componente, date și fluxurile principale.
- `docs/TECH_STACK.md` — alegeri tehnologice, versiuni recomandate, alternative și motive.
- `docs/DATA_MODEL.md` — entități, relații, ID-uri, timestamp-uri, ștergere/recuperare și versiuni.
- `docs/API_CONTRACT.md` — rute/API, autentificare, payload-uri și coduri de eroare preliminare.
- `docs/AI_DESIGN.md` — pipeline local ASR/LLM/TTS/RAG și profiluri hardware.
- `docs/SECURITY_DESIGN.md` — model de amenințări și controale de securitate.
- `docs/IMPLEMENTATION_PLAN.md` — pașii concreți ai fazelor 1–8 și criterii de acceptare.
- `docs/adr/` cu ADR-uri pentru deciziile majore.
- Actualizează `PHASE_TRACKER.md` și creează un raport de fază conform șablonului.

## Cerințe de calitate

- Folosește diagrame Mermaid unde clarifică arhitectura.
- Evidențiază ce este verificat, ce este recomandare și ce trebuie confirmat ulterior.
- Nu implementa încă aplicațiile, serverul sau modelele AI.
- Dacă o versiune SDK sau o dependență nu poate fi verificată în mediul curent, declară explicit.
- Nu face promisiuni de performanță pentru ASR/LLM fără benchmark pe hardware real.

## Criterii de acceptare

- Arhitectura acoperă toate funcțiile majore din `MASTER_SPEC.md`.
- Contractele și modelul de date sunt suficient de clare pentru implementarea fazei 1.
- Sunt documentate limitele mediului de dezvoltare și testele ce necesită hardware real.
- Există plan pentru fiecare fază următoare, fără contradicții între componente.
- `PHASE_TRACKER.md` arată Faza 0 ca finalizată tehnic, dar neacceptată până la revizia utilizatorului.

## Raport și oprire

Prezintă raportul complet, inclusiv deciziile care necesită aprobarea utilizatorului. Nu începe Faza 1. Oprește-te și așteaptă instrucțiunea explicită.

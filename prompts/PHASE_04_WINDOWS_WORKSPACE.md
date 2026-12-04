# FAZA 4 — Aplicația Windows: biblioteca, importul, playerul și sincronizarea

## Instrucțiune de execuție

Construiește exclusiv workspace-ul principal Windows și integrarea sa cu serverul ZimaOS. Nu integra încă ASR/LLM/TTS, generatorul PDF avansat sau chat-ul vocal. Playerul și gestionarea bibliotecii trebuie să fie funcționale fără AI.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, arhitectura, modelul de date, API contract, ADR-urile și raportul Fazei 3. Verifică versiunea .NET/WinUI aprobată și compatibilitatea pachetelor folosite.

## Obiective UI

1. Construiește shell-ul Windows premium și lizibil, cu navigare laterală și layout redimensionabil.
2. Implementează Dashboard cu ultimele cursuri, status de sincronizare, înregistrări noi, spațiu local și status AI placeholder numai dacă este etichetat clar „neconfigurat” (nu simula status live).
3. Implementează CRUD pentru semestre, materii, lecții și etichete.
4. Implementează Biblioteca cu căutare, filtre, sortare, arhivare și restaurare.
5. Implementează detalii de curs/lecție cu notițe, bookmarks, atașamente și istoricul stării sincronizării.
6. Implementează import local audio (formate suportate explicit), documente și imagini; validează extensia, dimensiunea și tipul fișierului. Nu modifica originalul.
7. Construiește player audio cu play/pause, seek, viteză, timeline, bookmarks și notițe plasate pe timeline.
8. Construiește transcript viewer placeholder numai ca componentă reutilizabilă; nu afișa transcrieri fabricate.
9. Implementează clientul de sincronizare pentru Windows: asociere, listarea manifestului, download/upload unde este necesar, reluare și verificare checksum.
10. Gestionează duplicările/conflictele vizual și fără pierderi de date.
11. Implementează căutare full-text locală în materii, titluri, notițe și metadate disponibile.
12. Implementează preferințe și setări: server, directoare media, sincronizare, temă, limbă și stocare.
13. Suportă scurtături de tastatură pentru acțiunile comune.

## Arhitectură și UX

- Respectă MVVM și separă ViewModels, domeniul, persistența și serviciile.
- Operațiile lungi nu blochează UI.
- Folosește Empty/Loading/Error states reale.
- Toate acțiunile de creare/editare/ștergere persistă în SQLite.
- Include confirmări pentru ștergere și posibilitate de restaurare.
- Nu importa automat toate fișierele din directoarele utilizatorului.

## Livrabile

- Aplicație Windows utilizabilă cu Dashboard, Bibliotecă, detalii curs și setări.
- Player audio sincronizat cu bookmarks/notițe.
- Import de audio și atașamente cu validare.
- Integrare reală cu serverul ZimaOS.
- Teste unitare pentru servicii, date și stări de sincronizare; teste de integrare pentru API și playback metadata.
- `docs/WINDOWS_APP.md` și instrucțiuni de build actualizate.

## Criterii de acceptare

- Build Windows verificat.
- Materii/lecții create și editate rămân după restart.
- Audio importat se redă și timeline-ul funcționează.
- Înregistrările Android sincronizate prin ZimaOS apar în Biblioteca Windows cu fișiere intacte.
- Notițele și bookmarks apar corect pe Windows.
- Server offline nu blochează biblioteca locală.
- Funcțiile inexistente nu sunt prezentate ca fiind active.

## Raport și oprire

Actualizează `PHASE_TRACKER.md` și raportul. Nu începe Faza 5.

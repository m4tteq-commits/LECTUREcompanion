# FAZA 2 — Aplicația Android: înregistrare, notițe și bookmarks

## Instrucțiune de execuție

Implementează exclusiv experiența de captură Android. Nu începe integrarea completă cu serverul, AI-ul sau aplicația Windows. Aplicația trebuie să poată înregistra și organiza local cursurile chiar fără internet.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, arhitectura, modelul de date, contractele API și rezultatele Fazei 1. Verifică target SDK și cerințele Android curente pentru foreground service de tip microphone, notificări și permisiuni. Respectă limitările reale ale HyperOS; nu ocoli protecțiile sistemului.

## Obiective

1. Implementează Home cu buton dominant „Înregistrează cursul”, selectarea rapidă a materiei și acces la cursurile recente.
2. Implementează CRUD local pentru materii și cursuri/lecții, cu Room și migrații.
3. Implementează motorul real de înregistrare audio prin API-urile Android native.
4. Înregistrarea trebuie să funcționeze în foreground service, cu ecran blocat, în limitele permisiunilor și politicilor Android aplicabile.
5. Oferă pornire, pauză, reluare și oprire, cronometru, stare vizibilă și notificare persistentă cu acțiuni.
6. Salvează segmentele audio în siguranță, cu metadate și checksum. Păstrează originalul. Alege formatul audio în urma unei decizii tehnice documentate.
7. Suportă recuperarea după închiderea neașteptată a procesului/restart, fără să pretinzi că poți recupera audio nescris pe disc.
8. Detectează lipsa spațiului, permisiunile revocate, microfonul ocupat și întreruperile de sistem. Afișează mesaje clare.
9. Implementează notițe rapide text și, dacă este fezabil fără cloud, dictare locală opțională. Notițele nu trebuie să oprească înregistrarea.
10. Implementează bookmarks cu tipuri: important, întrebare, neclar, examen, temă și notă liberă. Fiecare bookmark/notiță primește timestamp relativ la înregistrare.
11. Permite atașarea unei fotografii la curs, fără a solicita permisiuni excesive.
12. Implementează biblioteca mobilă offline pentru cursuri, înregistrări și notițe deja salvate.
13. Creează ecranul „După curs” cu metadate, stare locală și acțiuni clare.
14. Adaugă instrucțiuni HyperOS pentru permisiuni și setări de baterie/autostart; utilizatorul trebuie să le activeze manual unde este necesar.

## UX și protecția utilizatorului

- Un singur tap pentru a porni înregistrarea după alegerea/confirmarea materiei.
- Înregistrarea trebuie să fie clar indicată vizual și prin notificare.
- Include un memento pentru respectarea regulilor instituției și obținerea acordului necesar.
- Oferă oprire imediată și ștergere controlată.
- Nu înregistra pe ascuns și nu ascunde indicatorul microfonului.

## Livrabile

- Captură audio reală, nu mock.
- Persistență Room cu migrații și repository-uri.
- Notițe/bookmarks asociate cu cursul și înregistrarea.
- UI Android pentru fluxul complet de înregistrare.
- Teste unitare pentru modelul de date și stările recorder-ului; teste de integrare pentru persistare.
- Test plan pentru Xiaomi 14/HyperOS: ecran blocat, 30+ minute, permisiuni, notificări, apel/întrerupere, baterie și restart.
- `docs/ANDROID_RECORDING.md` cu explicații și limitări reale.

## Criterii de acceptare

- Înregistrarea se poate porni/opri și fișierul rezultat este redabil.
- Notițele și bookmarks se păstrează cu timestamp-uri corecte.
- Datele salvate supraviețuiesc închiderii aplicației.
- Pauza/relua și erorile sunt gestionate corect.
- Înregistrarea locală nu depinde de ZimaOS, Windows sau internet.
- Build Android verificat; test pe Xiaomi 14 real documentat separat dacă dispozitivul nu este disponibil în mediul agentului.

## Raport și oprire

Actualizează trackerul și raportul de fază. Spune exact ce test s-a făcut pe emulator și ce necesită telefon real. Nu începe Faza 3.

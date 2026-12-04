# FAZA 8 — Stabilizare, securitate, testare end-to-end și livrare

## Instrucțiune de execuție

Aceasta este faza de stabilizare și pregătire pentru utilizare reală. Nu adăuga funcții majore noi fără justificare. Prioritatea este să verifici și să repari întregul sistem pe baza cerințelor din `MASTER_SPEC.md`.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, toate documentele din `docs/`, ADR-urile, testele și rapoartele fazelor 0–7. Inspectează `git status`, istoricul și `PHASE_TRACKER.md`. Nu șterge funcții pentru a reduce numărul de erori.

## A. Audit funcțional

Verifică fiecare flux din specificația principală:

1. Înregistrare pe Android, inclusiv ecran blocat, pauză/relua, întreruperi și recuperare.
2. Notițe și bookmarks cu timestamp.
3. Salvare locală și sincronizare întârziată.
4. Asociere/revocare dispozitive și ZimaOS persistent.
5. Transfer reluabil și verificare checksum.
6. Biblioteca Windows, import și player audio.
7. ASR local în română și transcript cu timestamp.
8. Generare locală a lecției, cu separarea sursei de explicațiile AI.
9. Editor, versionare, flashcards și quiz-uri.
10. Export PDF cu diacritice și layout corect.
11. RAG cu surse și răspuns „nu este în material” când lipsește informația.
12. Conversație vocală locală ASR/LLM/TTS și confirmări pentru comenzi.
13. Acces offline pe ambele dispozitive și recuperare după restabilirea conexiunii.

## B. Teste complete

- Rulează toate testele unitare, de integrare, UI și contracte disponibile.
- Adaugă teste end-to-end automatizabile pentru server și aplicația Windows.
- Documentează testele care necesită Xiaomi 14 real sau laptopul RTX 2060.
- Testează înregistrări de 2–3 ore, fișiere mari și spațiu redus.
- Testează restart server, pierderea LAN, revenirea conexiunii și transfer întrerupt.
- Testează migrații din versiunea anterioară și backup/restore.
- Testează PDF-uri lungi cu diacritice, formule și tabele.
- Testează lipsa modelului, lipsa VRAM, anularea și restartarea joburilor AI.

## C. Securitate și confidențialitate

1. Revizuiește autentificarea, token-urile, revocarea, CORS/origin, rate limits și validarea inputurilor.
2. Verifică protecția împotriva path traversal, fișiere invalide, upload-uri supradimensionate și acces neautorizat.
3. Verifică logurile pentru a elimina audio, transcripturi, prompturi, token-uri și date personale.
4. Verifică traficul de rețea în timpul ASR/LLM/TTS și confirmă că datele nu pleacă către servicii externe.
5. Verifică dependențele și licențele. Elimină componente nefolosite și vulnerabilități critice remediabile.
6. Asigură că serverul nu este expus public implicit și că nicio regulă de port-forwarding nu este creată automat.
7. Testează exportul complet al datelor, ștergerea confirmată și restaurarea din backup.
8. Dacă există E2EE, testează rotirea/recuperarea cheilor și documentează ce se întâmplă dacă cheia se pierde. Nu afirma E2EE dacă doar transportul este criptat.

## D. Performanță și experiență

- Măsoară CPU/RAM/VRAM, timpul ASR, timpul de generare și spațiul folosit.
- Optimizează streaming/segmentare, cache și procesarea în fundal fără să compromiți integritatea.
- Verifică UI fără blocaje și cu stări de progres/eroare.
- Verifică pornirea, închiderea și actualizarea fără coruperea bazelor de date.
- Confirmă că profilurile AI respectă limitele reale hardware și că utilizatorul este avertizat înaintea joburilor care nu încap.

## E. Instalare și livrare

1. Creează build Android instalabil pentru testare (APK) și AAB dacă este cerut de fluxul de distribuție.
2. Creează pachet Windows instalabil cu instrucțiuni de instalare/dezinstalare/actualizare.
3. Finalizează Docker Compose pentru ZimaOS cu volume, healthchecks și `.env.example`.
4. Nu include modele AI mari în pachetele aplicației; oferă descărcare la cererea utilizatorului.
5. Documentează backup/restore, migrații, troubleshooting și pașii de asociere.
6. Include licențe/atribuiri pentru dependențe și modele.
7. Marchează clar funcțiile experimentale sau limitate.

## Test end-to-end obligatoriu

Execută și raportează acest scenariu integral, în măsura în care hardware-ul real este disponibil:

1. Creează o materie de test pe Android.
2. Înregistrează un sample audio de curs în limba română.
3. Adaugă două notițe și trei bookmarks.
4. Oprește înregistrarea și verifică salvarea locală.
5. Sincronizează prin ZimaOS către Windows.
6. Verifică checksum și redă audio în playerul Windows.
7. Transcrie local cu timestamp-uri.
8. Revizuiește transcriptul și generează lecția.
9. Generează flashcards și quiz.
10. Pune o întrebare în chat și verifică sursa/timestamp-ul.
11. Folosește asistentul vocal local și verifică răspunsul TTS.
12. Editează lecția și exportă PDF.
13. Confirmă sincronizarea materialelor pe telefon.
14. Oprește temporar serverul și verifică salvarea offline, apoi restabilește conexiunea.
15. Verifică backup-ul și restaurarea într-un mediu de test.

Dacă nu ai acces la Xiaomi 14 sau RTX 2060 în mediul de execuție, nu pretinde că testul fizic a trecut. Pregătește un checklist exact pentru utilizator.

## Livrabile finale

- Build Android instalabil și instrucțiuni.
- Installer Windows și instrucțiuni.
- Docker Compose final pentru ZimaOS.
- `docs/USER_GUIDE.md`, `docs/TROUBLESHOOTING.md`, `docs/BACKUP_RESTORE.md`, `docs/SECURITY.md`, `docs/RELEASE_NOTES.md`.
- Rapoarte de test și rezultate de benchmark.
- Inventar de dependențe și licențe.
- Checklist de acceptanță finală.

## Criterii de acceptare

- Fluxul cap-coadă funcționează sau sunt raportate transparent blocajele ce necesită hardware real.
- Build-urile instalabile sunt create și verificate în mediile suportate.
- Testele critice trec; testele eșuate sunt listate și nu sunt ascunse.
- Backup/restore este demonstrat.
- Nu există transmitere AI cloud, secrete în repository sau acces public accidental la server.
- Documentația permite utilizatorului să instaleze și să opereze sistemul.
- `PHASE_TRACKER.md` reflectă exact starea finală.

## Raport și oprire

Prezintă un raport final cu rezultate verificabile, defecte rămase, limitări hardware și instrucțiuni de instalare. Nu declara proiectul complet dacă există criterii obligatorii netestate. Oprește-te și așteaptă revizia utilizatorului.

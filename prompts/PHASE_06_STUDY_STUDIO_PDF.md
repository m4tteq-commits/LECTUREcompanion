# FAZA 6 — Studio de învățare, editor și export PDF

## Instrucțiune de execuție

Construiește experiența de studiu pe baza lecțiilor reale produse în Faza 5. Nu începe RAG sau conversația vocală. PDF-ul trebuie să fie generat local și să aibă calitate editorială.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, modelul de date, arhitectura și documentația AI. Verifică modul în care transcripturile și lecțiile generate sunt stocate și versionate.

## Obiective editor lecții

1. Creează editor de lecții în care utilizatorul poate modifica text, titluri, ordinea secțiunilor și notele personale.
2. Păstrează separat conținutul generat de AI și editările utilizatorului; oferă istoric/versionare și revenire.
3. Permite regenerarea selectivă a unei secțiuni cu prompt/context controlat, fără să suprascrie restul lecției.
4. Permite inserarea imaginilor, formulelor, tabelelor, listelor, definițiilor și casetelor cu idei-cheie.
5. Link direct dintr-un fragment către timestamp-ul relevant din audio și transcript.
6. Include capitole, rezumat, obiective, definiții, formule și explicații, exemple, glosar, concluzii și întrebări.
7. Oferă marcaje pentru conținut din curs, explicație AI și aspecte de verificat.

## Funcții de învățare

1. Flashcards generate local, cu editare manuală și asociere la lecție/capitol.
2. Repetare spațiată cu algoritm documentat și program local.
3. Quiz-uri: grilă, adevărat/fals, răspuns scurt și explicație.
4. Explicații pentru răspunsuri greșite, bazate pe conținutul lecției.
5. Statistici locale de învățare: progres, acuratețe, subiecte dificile.
6. Task-uri/teme asociate materiilor, cu prioritate, deadline și notificări locale.
7. Transformă notițele/bookmarks în întrebări, task-uri sau carduri fără pierderea sursei.

## Generator PDF

1. Implementează export complet offline.
2. Formatează A4, margini coerente, copertă, cuprins, antet/subsol, paginare și metadate.
3. Folosește fonturi care suportă complet diacriticele românești și simboluri matematice.
4. Asigură paginare corectă pentru tabele, definiții, formule, imagini și casete.
5. Afișează previzualizare înainte de export.
6. Permite selectarea secțiunilor incluse și opțiunea separată pentru transcript complet.
7. Implementează trei șabloane:
   - Notițe de curs — compact și ușor de adnotat.
   - Material de învățare — explicații detaliate și exemple.
   - Fișă de examen — formule, idei-cheie și întrebări.
8. Permite export într-o locație aleasă și păstrează istoric/versiune.
9. PDF-ul trebuie generat din conținutul curent al editorului, nu dintr-un text vechi cached.
10. Nu include automat transcriptul integral.

## Testare

- Testează PDF-uri scurte și lungi, inclusiv lecții de multe pagini.
- Verifică diacriticele: ă â î ș ț și majuscule.
- Verifică formule, simboluri, tabele, imagini, linkuri/timestamp-uri și page breaks.
- Confirmă că exportul offline nu contactează servicii externe.
- Testează istoricul versiunilor și regenerarea selectivă.

## Livrabile

- Editor de lecții complet funcțional.
- Modul flashcards și repetare spațiată.
- Modul quiz și statistici.
- Task-uri/teme locale.
- Generator PDF offline cu trei șabloane și preview.
- Teste automate/unitare și set de PDF-uri de verificare.
- `docs/STUDY_STUDIO.md` și `docs/PDF_EXPORT.md`.

## Criterii de acceptare

- O lecție generată anterior poate fi editată și editările persistă.
- Regenerarea unei secțiuni nu suprascrie editările din alte secțiuni.
- Flashcards și quiz-urile sunt salvate și pot fi studiate.
- PDF-ul include diacritice și paginare corectă.
- PDF-ul reflectă ultima versiune salvată a lecției și poate fi generat fără internet.

## Raport și oprire

Actualizează trackerul, atașează exemple/rezultate de test și oprește-te. Nu începe Faza 7.

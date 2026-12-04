# PROMPT PENTRU AGENTUL AI DE CODING
## Aplicație nativă Android + Windows 11 pentru înregistrarea, organizarea și învățarea din cursuri, cu AI 100% local și sincronizare prin ZimaOS

> **Rolul tău:** Acționează ca o echipă senior de product design, arhitectură software, Android, Windows, AI/ML, DevOps și QA. Proiectează și construiește o aplicație reală, stabilă și utilizabilă, nu doar un prototip vizual. Ia decizii tehnice argumentate, documentează-le și implementează incremental. Nu lăsa funcționalități principale sub formă de butoane demonstrative sau mock-uri.

---

# 1. Viziunea produsului

Construiește o aplicație personală de tip **AI Lecture Companion**, disponibilă ca două aplicații native:

1. **Android – Xiaomi 14:** dispozitivul folosit în principal la facultate pentru înregistrarea cursurilor, adăugarea rapidă de idei, marcarea momentelor importante și consultarea rapidă a materialelor.
2. **Windows 11 – laptop:** stația principală de lucru, unde utilizatorul gestionează cursurile, procesează înregistrările cu modele AI locale, discută vocal cu asistentul, editează notițele și generează materiale de învățare și PDF-uri profesionale.

Cele două aplicații trebuie să funcționeze independent și offline, dar să se sincronizeze automat printr-un server personal găzduit pe **ZimaOS**.

## Obiectivul principal

Utilizatorul apasă un singur buton pe telefon pentru a înregistra un curs. După terminarea cursului, aplicația transferă înregistrarea și notițele către ecosistemul personal. Pe laptop, AI-ul local transcrie cursul, îl structurează și generează o lecție completă, cu:

- rezumat general;
- puncte-cheie și idei importante;
- structură pe capitole și subiecte;
- explicații pentru conceptele dificile;
- definiții, formule, unități de măsură și exemple;
- întrebări și răspunsuri pentru recapitulare;
- flashcards;
- quiz/test de verificare;
- glosar de termeni;
- concluzii și lucruri de reținut;
- marcaje temporale care trimit la momentul relevant din înregistrare;
- PDF final, bine formatat, gata de citit sau imprimat.

Aplicația trebuie să transforme înregistrările brute în **materiale de studiu organizate**, fără să piardă legătura cu ceea ce s-a spus efectiv la curs.

---

# 2. Contextul hardware și constrângerile reale

Optimizează prima versiune pentru următoarea configurație:

## Telefon
- Model: **Xiaomi 14**.
- Sistem: Android, cu HyperOS.
- Rol: înregistrare audio de durată, notițe rapide, marcaje temporale, consultare și sincronizare.
- Aplicația trebuie să gestioneze corect înregistrarea în fundal, blocarea ecranului, întreruperile și optimizările de baterie specifice Xiaomi/HyperOS.

## Laptop
- Sistem: **Windows 11**.
- Laptop principal: **ASUS TUF Gaming A15 FA506IV**.
- CPU: AMD Ryzen 7 4800H.
- GPU: NVIDIA GeForce RTX 2060, 6 GB VRAM.
- RAM: aproximativ 16 GB.
- Rol: procesare AI locală, administrarea bibliotecii, editare, conversație vocală și export PDF.

## Server personal
- Sistem: **ZimaOS**.
- IP local cunoscut: **192.168.1.134**.
- Rol: sincronizare, stocare centralizată, backup și coordonarea transferurilor dintre dispozitive.
- Adresa IP trebuie să fie configurabilă din setări. Nu o hardcoda în cod și nu presupune că va rămâne permanent aceeași.

## Constrângeri obligatorii
- Fără servicii AI cloud pentru transcriere, sumarizare, chat sau voce.
- Fără trimiterea înregistrărilor, transcrierilor ori notițelor către API-uri externe.
- Aplicația trebuie să poată fi folosită fără internet.
- Serverul ZimaOS nu trebuie presupus capabil să ruleze modele AI. Inferența principală se execută pe laptopul Windows.
- AI-ul de pe laptop trebuie optimizat pentru 6 GB VRAM și 16 GB RAM, cu posibilitate de procesare pe CPU când memoria GPU nu este suficientă.
- Funcțiile de bază trebuie să rămână disponibile dacă serverul sau celălalt dispozitiv sunt offline.

---

# 3. Arhitectura recomandată

Construiește două aplicații native și servicii locale separate, conectate prin API-uri bine definite.

## 3.1 Android

- Limbaj: **Kotlin**.
- UI: **Jetpack Compose**.
- Arhitectură: MVVM / Clean Architecture, cu separarea UI, domain și data.
- Persistență locală: Room/SQLite.
- Lucrări în fundal și sincronizare: WorkManager.
- Înregistrare: Android AudioRecord sau o soluție nativă echivalentă, cu un foreground service de tip microphone.
- Fișiere audio: format eficient și compatibil, de exemplu M4A/AAC sau Opus, cu setări potrivite pentru voce.
- Notificare persistentă clară în timpul înregistrării.
- Gestionarea lifecycle-ului, permisiunilor, apelurilor telefonice, întreruperilor și recuperării după oprirea accidentală a procesului.

Nu folosi o soluție cross-platform doar pentru a reduce efortul dacă aceasta compromite experiența nativă sau fiabilitatea înregistrării.

## 3.2 Windows 11

- Limbaj: **C# / .NET**, folosind versiunea stabilă și suportată la momentul implementării.
- UI nativ: **WinUI 3** (sau o alternativă Windows nativă justificată tehnic).
- Arhitectură: MVVM, servicii injectabile și separare clară între interfață, logică, date și inferență AI.
- Bază de date locală: SQLite.
- Procesare asincronă: coadă de joburi persistentă, cu progres, retry și anulare.
- Export PDF printr-o bibliotecă locală, fără serviciu web extern.
- Suport pentru instalare și actualizare controlată, cu pachet Windows distribuibil.

Interfața Windows trebuie să fie mult mai complexă decât cea Android și să ofere un workspace complet de studiu.

## 3.3 AI local pe Windows

Creează un **Local AI Engine** separat de interfața aplicației, expus printr-un API local securizat. Motorul trebuie să permită schimbarea modelelor și a backend-urilor fără rescrierea aplicației.

Folosește adaptoare independente pentru:

- ASR (Automatic Speech Recognition) – audio în text;
- LLM – sumarizare, structurare, întrebări, explicații și conversație;
- TTS (Text-to-Speech) – voce generată local;
- VAD (Voice Activity Detection) – detectarea segmentelor de vorbire;
- opțional diarizare – separarea vorbitorilor, numai dacă funcționează rezonabil pe hardware-ul disponibil.

Evaluează implementări locale precum `whisper.cpp` sau `faster-whisper` pentru ASR și un runtime local compatibil cu modele GGUF/llama.cpp pentru LLM. Pentru TTS evaluează o soluție locală precum Piper sau o alternativă offline de calitate. Acestea sunt opțiuni de evaluat, nu dependențe care trebuie acceptate fără testare.

### Profiluri AI pentru laptop

Oferă cel puțin trei profiluri:

1. **Eficient:** modele compacte, consum redus, răspuns rapid.
2. **Echilibrat:** calitate bună pentru rezumate și chat, potrivit pentru utilizarea zilnică.
3. **Calitate:** modele mai mari sau procesare CPU/GPU hibridă, acceptând un timp mai lung de procesare.

Ține cont de RTX 2060 cu 6 GB VRAM. Nu încărca automat un model care nu încape în memoria disponibilă. Detectează memoria liberă, oferă estimări și folosește cuantizare adecvată. Lasă utilizatorul să configureze modelul, contextul, numărul de thread-uri, GPU layers și limitele de memorie.

La prima pornire, oferă un wizard care verifică hardware-ul, instalează sau indică descărcarea modelelor permise de licență și rulează un test local. Nu descărca modele fără acordul explicit al utilizatorului. Afișează clar dimensiunea, licența, limba, memoria estimată și locația fișierelor.

### Politica de confidențialitate AI

- AI local este implicit și obligatoriu pentru funcțiile principale.
- Nu integra fallback cloud automat.
- Dacă un model local lipsește sau nu poate porni, afișează eroarea și propune remedii locale.
- Nu trimite telemetrie, audio, transcrieri sau prompturi în afara rețelei locale.
- Include un indicator vizibil: **„Procesare locală – datele nu părăsesc dispozitivul”**.
- Înregistrează în loguri doar metadate tehnice utile; nu scrie conținutul cursurilor în loguri.

## 3.4 Serverul ZimaOS

Creează un serviciu self-hosted, ușor de instalat și administrat prin Docker Compose.

Componente recomandate:

- API de sincronizare;
- PostgreSQL sau o soluție de persistență justificată;
- stocare de fișiere pe volume persistente;
- mecanism de autentificare și asociere a dispozitivelor;
- endpoint-uri pentru upload/download, manifest, status și verificarea integrității;
- interfață minimă de administrare sau dashboard pentru starea serviciului.

Serverul trebuie să poată rula cu resurse modeste. Nu îl transforma într-un serviciu AI obligatoriu.

### Configurare de rețea

- Adresa inițială propusă: `http://192.168.1.134:<PORT_CONFIGURABIL>` în rețeaua locală.
- Portul trebuie documentat și configurabil.
- Suportă descoperirea sau introducerea manuală a adresei serverului.
- Nu expune automat serviciul pe internet și nu configura port-forwarding în router.
- Pentru acces din afara locuinței, documentează o opțiune VPN privată (de exemplu Tailscale sau WireGuard), fără a o face obligatorie.
- Folosește HTTPS/TLS atunci când este posibil și autentificare obligatorie chiar și în LAN.
- Nu considera rețeaua locală un mediu de încredere implicit.

### Sincronizare

Implementează sincronizare robustă, nu simplu transfer manual:

- fiecare dispozitiv are un ID unic și o identitate proprie;
- asociere prin cod temporar/QR și confirmare pe ambele dispozitive;
- upload reluabil pentru înregistrări mari;
- checksum pentru verificarea fișierelor;
- sincronizare incrementală pentru modificări;
- coadă locală când serverul este offline;
- retry cu backoff;
- indicator de progres și stare;
- detectarea conflictelor și reguli explicite de rezolvare;
- ștergerea propagată între dispozitive numai printr-un mecanism sigur, cu coș de gunoi și posibilitate de recuperare;
- sincronizarea notițelor, marcajelor, metadatelor, transcrierilor, rezumatelor și exporturilor;
- setare pentru sincronizare doar pe Wi-Fi;
- opțiune pentru sincronizarea automată după terminarea cursului sau manuală.

Proiectează sistemul astfel încât utilizatorul să poată înregistra cursul pe telefon chiar dacă serverul și laptopul sunt oprite. Datele se sincronizează ulterior.

### Securizarea datelor

- Autentificare cu token-uri revocabile și asociere explicită a dispozitivelor.
- Criptare în tranzit.
- Evaluează criptarea end-to-end a fișierelor și datelor private pe dispozitiv înainte de upload, cu chei gestionate local. Dacă implementezi E2EE, documentează clar recuperarea cheilor și consecințele pierderii lor.
- Nu stoca parole în clar.
- Protejează endpoint-urile împotriva accesului neautorizat.
- Oferă export complet și ștergere definitivă controlată de utilizator.
- Creează backup și procedură verificabilă de restaurare.

---

# 4. Modelul de date și organizarea informației

Organizează informațiile ierarhic:

`Facultate → Semestru → Materie → Curs/Lecție → Înregistrare și materiale`

Utilizatorul trebuie să poată modifica această structură și să creeze categorii proprii.

Entități principale:

- `Course`: materie, profesor (opțional), semestru, culoare, descriere și etichete.
- `Lecture`: titlu, curs asociat, dată, sală (opțional), durată, stare de procesare și descriere.
- `Recording`: fișier original, format, durată, dimensiune, checksum și segmente.
- `Transcript`: text, limbă, segmente, timestamp-uri și scoruri de încredere când sunt disponibile.
- `Speaker`: identificator local și etichetă editabilă; nu presupune identitatea reală a vorbitorului.
- `Bookmark`: timestamp, titlu, culoare și notă.
- `QuickNote`: text sau dictare, timestamp, etichete și atașamente.
- `Summary`: rezumat, puncte-cheie și structură pe capitole.
- `StudyMaterial`: definiții, formule, exemple, glosar, întrebări, răspunsuri, flashcards și quiz-uri.
- `Attachment`: PDF-uri, prezentări, imagini, documente și alte materiale de curs.
- `Task`: temă, termen-limită, prioritate și stare.
- `Export`: PDF/document generat, versiune, dată și setări de export.
- `SyncState`: ultima sincronizare, versiune, hash, erori și coadă de transfer.

Fiecare element trebuie să aibă ID stabil, dată de creare/modificare și proveniență. Păstrează separat conținutul original și conținutul generat de AI.

---

# 5. Funcționalitățile aplicației Android – Xiaomi 14

Telefonul trebuie să fie rapid, clar și ușor de folosit în timpul unui curs. Evită meniurile complicate și interacțiunile care distrag atenția.

## 5.1 Ecran principal

Afișează:

- buton mare **„Înregistrează cursul”**;
- materia selectată;
- cursurile recente;
- starea sincronizării;
- notițe rapide;
- acces la ideile și marcajele recente;
- spațiul local disponibil pentru înregistrări.

## 5.2 Înregistrare audio

Cerințe:

- pornire/oprire cu un singur gest;
- pauză și reluare;
- cronometru, waveform și indicator vizibil de înregistrare;
- selectarea materiei și introducerea titlului înainte sau după înregistrare;
- salvare automată și recuperare după oprirea neașteptată a aplicației;
- înregistrare în fundal și cu ecranul blocat, folosind mecanismele Android permise;
- notificare persistentă cu acțiuni pentru pauză și oprire;
- segmentarea înregistrărilor lungi pentru reducerea riscului de pierdere a datelor;
- gestionarea spațiului insuficient;
- opțiuni de calitate audio și consum de baterie;
- păstrarea fișierului audio original.

Nu promite înregistrare dacă sistemul a revocat permisiunea sau dacă o limitare hardware/software o împiedică. Detectează și explică situația.

La configurare, oferă instrucțiuni explicite pentru permisiunile de microfon, notificări, rulare în fundal și setările de baterie/autostart HyperOS, fără a încerca să ocolești protecțiile sistemului.

## 5.3 Notițe rapide și idei

În timpul cursului, utilizatorul trebuie să poată:

- scrie o idee fără să oprească înregistrarea;
- dicta o notiță;
- crea un bookmark cu un singur tap;
- marca „important”, „de întrebat”, „nu am înțeles”, „examen” sau „temă”;
- atașa o fotografie a tablei sau a unui slide;
- adăuga automat timestamp-ul curent la notiță;
- înregistra o întrebare pentru profesor sau o idee personală.

Notițele trebuie să fie asociate automat cu înregistrarea și materia corectă.

## 5.4 După curs

La oprirea înregistrării, arată un ecran scurt de finalizare:

- titlul cursului;
- materia;
- data și durata;
- notițele și marcajele adăugate;
- starea salvării locale;
- starea sincronizării;
- buton pentru adăugarea unei observații finale.

Procesarea AI principală se face pe laptop. Telefonul poate afișa progresul procesării și poate consulta rezultatul sincronizat.

## 5.5 Bibliotecă mobilă

Permite căutarea și vizualizarea rapidă a:

- cursurilor și lecțiilor;
- rezumatelor;
- punctelor-cheie;
- notițelor personale;
- bookmark-urilor;
- flashcard-urilor;
- PDF-urilor;
- fișierelor atașate.

Oferă acces offline la materialele deja descărcate.

---

# 6. Funcționalitățile aplicației Windows 11

Windows este centrul de administrare și studiu. Construiește o interfață premium, modernă, rapidă, cu aspect profesionist.

## 6.1 Dashboard

Afișează:

- materiile active;
- ultimele cursuri înregistrate;
- înregistrări care așteaptă transcrierea;
- procesări AI în desfășurare;
- cursuri fără rezumat;
- activități și teme;
- progresul de învățare;
- starea serverului ZimaOS și a telefonului;
- starea modelelor AI și resursele CPU/RAM/VRAM.

## 6.2 Biblioteca de cursuri

- creare și editare materii;
- semestre și organizare personalizată;
- listă de cursuri cu filtre și căutare;
- calendar cronologic;
- etichete și culori;
- atașarea fișierelor de curs;
- căutare globală în titluri, notițe, transcrieri și rezumate;
- sortare după dată, materie, durată și stare;
- arhivare și restaurare.

## 6.3 Procesarea unei înregistrări

Fluxul standard:

1. Importă sau sincronizează înregistrarea.
2. Verifică integritatea audio și durata.
3. Detectează automat limba sau permite alegerea manuală.
4. Rulează VAD și împarte audio în segmente.
5. Transcrie local cu ASR.
6. Păstrează timestamp-urile pe segmente și, când este posibil, pe propoziții.
7. Permite corectarea manuală a transcrierii.
8. Generează capitole și subiecte.
9. Generează rezumatul și materialele de studiu.
10. Leagă fiecare concluzie importantă de pasajul relevant din transcript.
11. Salvează rezultatele local și pornește sincronizarea.

Utilizatorul trebuie să poată opri, relua, reîncerca sau anula procesarea. Nu pierde progresul dacă aplicația se închide.

## 6.4 Generator inteligent de lecții

Generează o lecție cu următoarea structură editabilă:

1. Titlul lecției și metadate.
2. Rezumat executiv – aproximativ 5–10 idei.
3. Obiective de învățare.
4. Cuprins/capitole.
5. Explicația detaliată a fiecărui capitol.
6. Puncte-cheie.
7. Definiții și termeni de specialitate.
8. Formule, simboluri, unități de măsură și explicația variabilelor.
9. Exemple oferite la curs.
10. Exemple suplimentare generate de AI, marcate clar ca explicații suplimentare.
11. Întrebări puse în timpul cursului și răspunsurile disponibile.
12. Aspecte neclare sau informații care trebuie verificate.
13. Concluzii.
14. Ce trebuie memorat pentru examen.
15. Întrebări de recapitulare și răspunsuri.
16. Glosar.
17. Surse interne: timestamp-uri către transcript și înregistrare.

### Reguli de corectitudine

- Nu inventa afirmații și nu completa golurile din curs ca și cum ar fi fost spuse de profesor.
- Separă explicit **„Conținut din curs”**, **„Explicație AI”** și **„De verificat”**.
- Când transcriptul este neclar, marchează pasajul și solicită verificare.
- Nu inventa formule, valori numerice, nume sau referințe.
- Păstrează unitățile și simbolurile matematice corect.
- Permite regenerarea unei singure secțiuni fără regenerarea întregii lecții.
- Oferă niveluri de detaliu: scurt, echilibrat și aprofundat.
- Oferă stiluri: notițe de curs, manual explicativ, fișă de examen și recapitulare rapidă.

## 6.5 Editor de lecții

Construiește un editor în care utilizatorul poate:

- modifica textul generat;
- muta sau reordona secțiuni;
- adăuga propriile explicații;
- marca idei importante;
- adăuga imagini și formule;
- comenta și eticheta pasaje;
- compara versiunea AI cu versiunea editată;
- reveni la versiuni anterioare;
- regenera secțiuni selectate;
- deschide timestamp-ul sursă direct în player.

## 6.6 Player audio inteligent

- redare, pauză, salt înainte/înapoi;
- viteză variabilă;
- waveform și timeline;
- bookmarks și notițe pe timeline;
- evidențierea segmentului de transcript redat;
- click pe un paragraf din transcript pentru a sări la timestamp;
- căutare într-o înregistrare;
- filtre pentru vorbitori, dacă diarizarea este activată;
- suport pentru înregistrări lungi și fișiere segmentate.

## 6.7 Chat AI despre cursuri

Creează un asistent conversațional local care poate răspunde folosind:

- o singură lecție;
- o materie întreagă;
- mai multe cursuri selectate;
- materialele atașate de utilizator;
- biblioteca personală, prin căutare semantică locală (RAG).

Exemple de întrebări:

- „Explică-mi această lecție ca pentru cineva care o învață prima dată.”
- „Care sunt cele mai importante 10 idei?”
- „Ce formule trebuie să știu?”
- „Compară conceptele din ultimele trei cursuri.”
- „Ce a spus profesorul despre subiectul X?”
- „Generează un test cu 20 de întrebări.”
- „Explică-mi de ce răspunsul meu este greșit.”

### RAG și surse

- Indexare locală a transcripturilor, PDF-urilor, notițelor și lecțiilor.
- Căutare full-text și semantică.
- Răspunsurile trebuie să indice sursa și, unde este posibil, pagina sau timestamp-ul.
- Dacă informația nu există în materialele selectate, asistentul trebuie să spună acest lucru.
- Oferă un mod „Răspunde doar din curs” și un mod „Folosește și cunoștințe generale”, cu diferențiere vizibilă.

## 6.8 Asistent vocal local – conversație cu AI-ul

Aceasta este o funcționalitate centrală, nu un accesoriu.

Utilizatorul trebuie să poată conversa natural cu AI-ul prin microfon și difuzoare/căști, fără servicii cloud:

- activare/dezactivare microfon;
- push-to-talk și, opțional, mod conversațional hands-free;
- ASR local;
- răspuns generat de LLM local;
- TTS local;
- întreruperea vocii AI când utilizatorul începe să vorbească (barge-in), dacă este posibil;
- istoric text al conversației;
- selectarea contextului: lecția curentă, o materie sau biblioteca personală;
- comenzi pentru căutare, rezumare, creare de notițe și deschidere a unei lecții;
- afișarea textului recunoscut înainte sau în paralel cu răspunsul.

Exemple:
- „Deschide ultimul curs de la Energetică.”
- „Explică-mi diferența dintre aceste două concepte.”
- „Adaugă o notiță la minutul curent.”
- „Fă-mi un rezumat de două minute al lecției.”
- „Testează-mă din capitolul doi.”

Toate comenzile care modifică sau șterg date trebuie confirmate. Nu permite acțiuni distructive doar pe baza unei interpretări incerte a vocii.

### Extindere către telefon

Telefonul poate folosi laptopul drept motor AI local în rețeaua LAN, printr-un API autentificat, pentru întrebări rapide sau dictare. Acest lucru trebuie să fie opțional. Dacă laptopul nu este disponibil, aplicația Android trebuie să păstreze notițele și înregistrarea local, fără să blocheze fluxul.

---

# 7. Funcții suplimentare pentru învățare

Implementează funcțiile ca module integrate în cursuri, nu ca pagini izolate fără legătură cu materialele.

## 7.1 Flashcards și repetare spațiată

- generare automată din lecție;
- creare și editare manuală;
- mod de studiu cu întrebarea pe față și răspunsul pe verso;
- evaluare „Nu știu / Greu / Bine / Ușor”;
- repetare spațiată cu algoritm configurabil;
- statistici de progres.

## 7.2 Quiz și simulări

- întrebări grilă;
- răspuns scurt;
- adevărat/fals;
- întrebări de explicație;
- test pe o lecție, o materie sau un capitol;
- explicația răspunsului corect;
- identificarea subiectelor la care utilizatorul greșește frecvent.

## 7.3 Planificare și sarcini

- teme și proiecte asociate unei materii;
- termene-limită și priorități;
- reminder local;
- transformarea unei notițe în task;
- listă „De clarificat la următorul curs”;
- listă „De învățat pentru examen”.

## 7.4 Materiale externe

Permite import local de:

- PDF;
- DOCX;
- PPTX;
- TXT și Markdown;
- imagini/fotografii ale tablei;
- înregistrări audio existente.

Evaluează OCR local pentru textul din imagini și extragerea locală a textului din documente. Păstrează referința la fișierul original și nu modifica fișierul sursă.

---

# 8. Generatorul PDF

PDF-ul este unul dintre rezultatele principale ale produsului. Trebuie să arate ca un suport de curs profesionist, nu ca un simplu dump de text.

## Cerințe

- generare complet offline;
- format A4, margini și spațiere coerente;
- copertă cu materia, titlul lecției, data și durata;
- cuprins, capitole și numerotarea paginilor;
- antet/subsol discret;
- fonturi care suportă diacritice românești;
- titluri și subtitluri ierarhizate;
- casete pentru definiții, formule, atenționări și idei-cheie;
- tabele și liste care nu se rup necorespunzător între pagini;
- formule și simboluri randate corect;
- imagini și diagrame, când există;
- timestamp-uri și referințe către sursa audio;
- dată și versiunea materialului;
- metadate PDF;
- selectarea secțiunilor incluse;
- alegerea stilului și a nivelului de detaliu;
- previzualizare înainte de export;
- salvare într-o locație aleasă de utilizator;
- posibilitatea regenerării PDF-ului după editarea lecției.

Oferă cel puțin trei șabloane:

1. **Notițe de curs:** compact, ușor de adnotat și imprimat.
2. **Material de învățare:** explicații detaliate, exemple și definiții.
3. **Fișă de examen:** formule, idei-cheie, întrebări și recapitulare rapidă.

Nu include automat transcriptul integral în PDF. Oferă o opțiune separată pentru includerea lui.

---

# 9. Experiență vizuală și UX

## Direcție vizuală

- design modern, premium, minimalist și matur;
- temă întunecată de calitate, cu suprafețe în nuanțe de negru/grafit și accent discret;
- temă luminoasă completă;
- contrast accesibil și text lizibil;
- animații discrete și rapide;
- iconografie consecventă;
- fără efecte vizuale inutile sau interfață aglomerată.

Nu sacrifica lizibilitatea pentru un aspect „luxury”. Interfața trebuie să fie excelentă și la scalări Windows diferite.

## UX Android

Prioritizează înregistrarea și notițele rapide. Butoanele importante trebuie să poată fi folosite cu o singură mână. Nu cere completarea multor câmpuri înainte de pornirea unei înregistrări.

## UX Windows

Folosește navigare laterală, workspace central și panouri contextuale. Asigură suport pentru tastatură, mouse, redimensionarea ferestrei și ecrane cu rezoluții diferite. Oferă shortcut-uri pentru acțiuni frecvente.

## Accesibilitate și localizare

- limba implicită: română;
- diacritice corecte peste tot;
- suport ulterior pentru engleză;
- formate locale pentru dată și oră;
- text redimensionabil;
- contrast și navigare accesibilă.

---

# 10. Fluxuri principale de utilizare

## Flux A – Înregistrarea unui curs

1. Utilizatorul deschide aplicația Android.
2. Selectează materia sau folosește materia implicită.
3. Apasă „Înregistrează”.
4. Telefonul înregistrează în fundal și afișează timpul.
5. Utilizatorul adaugă idei și bookmark-uri fără să oprească înregistrarea.
6. Apasă „Oprește”.
7. Înregistrarea este salvată local și verificată.
8. Aplicația sincronizează automat când serverul este disponibil.
9. Laptopul detectează cursul nou și îl afișează în coada de procesare.
10. Utilizatorul pornește sau permite procesarea AI locală.
11. Transcriptul, rezumatul și materialele sunt salvate și sincronizate.
12. Utilizatorul consultă lecția pe telefon sau laptop.

## Flux B – Generarea unei lecții și a PDF-ului

1. Utilizatorul deschide o înregistrare.
2. Aplicația execută transcrierea locală.
3. Utilizatorul revizuiește pasajele incerte.
4. AI-ul generează structura lecției și materialele de recapitulare.
5. Utilizatorul editează rezultatul.
6. Alege șablonul PDF și secțiunile incluse.
7. Previzualizează și exportă PDF-ul.

## Flux C – Învățare vocală

1. Utilizatorul selectează o lecție pe Windows.
2. Activează asistentul vocal.
3. Pune o întrebare prin microfon.
4. ASR și LLM procesează local.
5. AI-ul răspunde vocal prin TTS local.
6. Răspunsul afișează sursele din curs și timestamp-urile relevante.
7. Utilizatorul poate cere întrebări suplimentare sau poate crea o notiță.

## Flux D – Sincronizare întârziată

1. Telefonul nu are acces la ZimaOS.
2. Înregistrarea și notițele rămân salvate local.
3. Aplicația marchează elementele ca „În așteptarea sincronizării”.
4. Când conexiunea revine, transferul se reia automat de unde a rămas.
5. Verificarea checksum confirmă integritatea fișierului.

---

# 11. Securitate, confidențialitate și utilizare responsabilă

Înregistrările de curs pot conține vocea profesorilor și a altor persoane. Include un flux de utilizare responsabilă:

- amintește utilizatorului să respecte regulile facultății și să obțină acordul necesar înainte de înregistrare;
- afișează clar când microfonul înregistrează;
- nu înregistrează pe ascuns;
- oferă oprire imediată și ștergere;
- nu partaja automat înregistrările cu alte persoane;
- nu activa acces la distanță fără configurare explicită;
- păstrează datele private și controlul asupra lor la utilizator.

Alte cerințe:

- permisiuni minime necesare;
- protejarea token-urilor și secretelor în storage securizat al sistemului;
- validarea fișierelor importate;
- protecție împotriva path traversal și upload-urilor invalide;
- backup și restaurare testate;
- audit local al operațiunilor importante;
- ștergerea datelor la cererea utilizatorului, inclusiv din sincronizare, după confirmare.

---

# 12. Fiabilitate și performanță

- Nu pierde o înregistrare dacă aplicația se închide sau telefonul repornește.
- Salvează progresul procesării pe Windows.
- Folosește cozi persistente pentru transcriere și generare.
- Oferă anulare, retry și mesaje de eroare utile.
- Nu bloca UI-ul în timpul inferenței sau sincronizării.
- Limitează consumul de RAM/VRAM și oferă estimări înaintea joburilor mari.
- Permite procesarea pe segmente a înregistrărilor lungi.
- Testează înregistrări de cel puțin 2–3 ore.
- Verifică comportamentul la lipsă de spațiu, baterie redusă și conexiune instabilă.
- Nu șterge automat fișierul original după procesare.
- Păstrează copii de siguranță înaintea operațiunilor distructive.

---

# 13. Testare și criterii de acceptanță

Nu considera aplicația finalizată doar pentru că proiectul compilează. Creează teste unitare, de integrare și teste manuale documentate.

## Android

- Înregistrarea pornește și se oprește corect.
- Înregistrarea continuă cu ecranul blocat, în condițiile permise de Android/HyperOS.
- Notițele și bookmarks au timestamp corect.
- O întrerupere sau restart nu distruge segmentele deja salvate.
- Sincronizarea se reia după pierderea conexiunii.
- Interfața rămâne utilizabilă în timpul înregistrării.

## Windows

- Importul și sincronizarea audio funcționează.
- ASR rulează fără internet.
- LLM generează rezumat fără API extern.
- Chat-ul vocal funcționează offline după instalarea modelelor.
- Playerul sincronizează transcriptul cu audio.
- Editarea lecției persistă după repornire.
- PDF-ul conține diacritice și are paginare corectă.
- Căutarea găsește conținut în transcripturi și PDF-uri indexate.

## ZimaOS

- Instalare prin Docker Compose documentată.
- Volumele persistă după restart.
- Dispozitivele se pot asocia și revoca.
- Upload-ul reluabil funcționează.
- Checksum-ul detectează transferuri incomplete/corupte.
- Backup-ul poate fi restaurat într-o instalare curată.

## Test end-to-end obligatoriu

Demonstrează următorul scenariu complet:

1. Înregistrează un fișier audio de test pe Android.
2. Adaugă două notițe și trei bookmarks.
3. Oprește înregistrarea și sincronizează cu ZimaOS.
4. Deschide înregistrarea în Windows.
5. Transcrie local în limba română.
6. Generează o lecție, întrebări și flashcards.
7. Pune o întrebare vocală și primește răspuns prin TTS local.
8. Generează PDF-ul.
9. Verifică dacă lecția, notițele și PDF-ul sunt vizibile și pe telefon după sincronizare.
10. Repetă o parte a testului cu serverul indisponibil și verifică sincronizarea ulterioară.

---

# 14. Livrabile obligatorii

Livrează un repository organizat, cu structură clară, de exemplu:

```text
LectureCompanion/
├── android/
│   ├── app/
│   └── ...
├── windows/
│   ├── app/
│   ├── LocalAI/
│   └── ...
├── server/
│   ├── api/
│   ├── docker-compose.yml
│   └── ...
├── shared/
│   ├── api-contracts/
│   └── schemas/
├── docs/
│   ├── ARCHITECTURE.md
│   ├── SETUP_ANDROID.md
│   ├── SETUP_WINDOWS.md
│   ├── SETUP_ZIMAOS.md
│   ├── AI_MODELS.md
│   ├── SECURITY.md
│   ├── USER_GUIDE.md
│   └── TROUBLESHOOTING.md
├── scripts/
└── README.md
```

Structura poate fi adaptată dacă există o justificare tehnică.

Livrabile:

- codul sursă pentru aplicația Android;
- codul sursă pentru aplicația Windows;
- serviciul self-hosted pentru ZimaOS;
- Docker Compose și fișier `.env.example` fără secrete;
- documentația arhitecturii și a API-urilor;
- ghid complet de instalare și configurare;
- ghid de instalare și administrare a modelelor AI;
- instrucțiuni de backup și restaurare;
- teste automate și scenarii de test manual;
- build Android instalabil (APK pentru testare; AAB dacă este necesar pentru distribuție);
- pachet Windows instalabil;
- exemple de date fictive pentru testare;
- licențele și atribuțiile pentru dependențele și modelele incluse.

Nu include modele AI mari în repository. Oferă un mecanism clar și sigur pentru descărcarea lor la cererea utilizatorului.

---

# 15. Plan de implementare – construiește în etape

Nu încerca să construiești toate modulele simultan. Livrează incrementat, dar păstrează arhitectura finală în vedere.

## Etapa 0 – Analiză și arhitectură

- Inspectează mediul de dezvoltare și versiunile SDK disponibile.
- Verifică ce poate fi construit și testat în mediul actual.
- Definește arhitectura, contractele API, modelul de date și deciziile tehnologice.
- Identifică riscurile specifice Android/HyperOS și RTX 2060.
- Creează `ARCHITECTURE.md` și un plan concret de implementare.

## Etapa 1 – MVP funcțional

Priorități:

- Android: materii, înregistrare fiabilă, bookmarks, notițe rapide și salvare locală.
- Windows: bibliotecă, import audio, player și bază de date locală.
- ZimaOS: autentificare, asociere dispozitive și sincronizare de bază.
- Test end-to-end de transfer Android → ZimaOS → Windows.

## Etapa 2 – AI local

- integrare ASR local;
- transcript cu timestamp-uri;
- corectare manuală;
- sumarizare și structurare;
- profiluri AI și verificarea resurselor;
- coadă de procesare persistentă.

## Etapa 3 – Studio de învățare și PDF

- editor de lecții;
- capitole, formule, glosar și concluzii;
- quiz și flashcards;
- player sincronizat cu transcriptul;
- export PDF cu șabloane.

## Etapa 4 – Asistent vocal și RAG

- indexare locală;
- chat contextual cu surse;
- ASR + LLM + TTS local;
- comenzi vocale sigure;
- acces opțional de pe Android la motorul AI al laptopului.

## Etapa 5 – Stabilizare și finisare

- testare de performanță și fiabilitate;
- optimizare pentru baterie, CPU, RAM și VRAM;
- securitate și backup;
- polish UI/UX;
- build-uri instalabile;
- documentație completă.

La finalul fiecărei etape, livrează o versiune funcțională, indică ce este implementat, ce este incomplet și ce teste au trecut. Nu declara o funcție finalizată până nu există implementare și test demonstrabil.

---

# 16. Reguli de lucru pentru agentul AI de coding

1. **Începe prin a inspecta proiectul existent.** Dacă repository-ul este gol, inițializează structura propusă. Dacă există deja cod, nu îl șterge și nu rescrie arbitrar componente funcționale.
2. Nu genera doar machete UI. Butoanele și comenzile trebuie să execute acțiuni reale.
3. Nu folosi servicii cloud pentru funcții AI și nu adăuga chei API externe.
4. Nu hardcoda IP-ul serverului, porturile, căile de fișiere sau secretele.
5. Nu presupune că serverul ZimaOS poate face inferență AI.
6. Nu pierde și nu suprascrie fișierul audio original.
7. Nu amesteca textul spus la curs cu explicațiile inventate sau completările AI.
8. Toate operațiunile lungi trebuie să aibă progres, anulare și recuperare.
9. Folosește loguri utile, dar nu înregistra conținut personal în loguri.
10. Scrie teste pentru logica critică: înregistrare, sincronizare, integritate, procesare și export.
11. Păstrează codul modular și documentează motivele deciziilor arhitecturale.
12. Preferă dependențe mature, active și cu licențe compatibile. Verifică licențele modelelor AI înainte de a le recomanda sau integra.
13. Nu instala sau descărca modele și componente mari fără acordul utilizatorului.
14. Când întâmpini o limitare reală, explic-o și implementează cea mai bună alternativă locală; nu simula succesul.
15. Prioritizează un MVP solid, apoi adaugă funcționalitățile avansate.
16. Nu cere utilizatorului să decidă detalii tehnice care pot fi stabilite rezonabil de tine. Documentează presupunerile și oferă configurare unde este relevant.
17. Înainte de a încheia, rulează build-urile și testele disponibile și prezintă exact rezultatele.

---

# 17. Definiția succesului

Aplicația este considerată reușită când utilizatorul poate:

- să înregistreze fără probleme un curs de câteva ore de pe Xiaomi 14;
- să adauge idei și marcaje în timpul cursului;
- să sincronizeze automat materialele prin serverul ZimaOS;
- să transcrie și să proceseze cursul integral pe laptop, fără internet;
- să obțină o lecție structurată și corectă, cu puncte-cheie și timestamp-uri;
- să discute vocal cu un AI local și să primească răspunsuri rostite;
- să genereze un PDF profesionist în limba română;
- să consulte cursurile și notițele de pe ambele dispozitive;
- să nu piardă date atunci când un dispozitiv sau serverul este offline;
- să păstreze controlul complet asupra înregistrărilor și datelor personale.

**Începe cu Etapa 0. Prezintă arhitectura și riscurile identificate, apoi implementează MVP-ul în pași mici, verificabili. Scopul nu este doar o aplicație care arată bine, ci un sistem personal de învățare local, privat, fiabil și utilizabil zi de zi.**

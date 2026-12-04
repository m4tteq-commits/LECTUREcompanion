# FAZA 7 — RAG local, chat contextual și asistent vocal

## Instrucțiune de execuție

Implementează căutarea contextuală, chat-ul AI cu surse și conversația vocală locală. Nu începe lansarea finală și nu modifica arbitrar sincronizarea sau sistemul de date existent.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, `docs/AI_DESIGN.md`, `docs/LOCAL_AI_ENGINE.md`, `docs/DATA_MODEL.md` și rezultatele testelor din fazele anterioare. Verifică dacă modelele/runtime-urile ASR, LLM și TTS disponibile sunt într-adevăr locale și funcționale.

## A. Indexare locală și RAG

1. Implementează pipeline de extragere și indexare locală pentru transcripturi, lecții, notițe și documentele suportate.
2. Pentru PDF/DOCX/PPTX/TXT/Markdown, extrage textul local și păstrează sursa, pagina/slide-ul și metadatele.
3. Indexul trebuie actualizat incremental când un document se schimbă și trebuie să poată fi reconstruit.
4. Combină căutarea full-text cu căutarea semantică locală, dacă hardware-ul și stack-ul o permit.
5. Păstrează referințele către fragment, document, lecție și timestamp.
6. Implementează filtre de context: lecția curentă, materia selectată, mai multe cursuri sau biblioteca permisă.
7. Oferă modurile explicite „Răspunde doar din curs” și „Folosește și cunoștințe generale”.
8. În modul „doar din curs”, dacă sursele nu conțin răspunsul, asistentul trebuie să spună clar că nu găsește informația.
9. Afișează citări interne cu titlu, pagină/timestamp și fragment suficient pentru verificare.
10. Nu transmite documente, embedding-uri sau întrebări către endpoint-uri externe.

## B. Chat contextual

1. Creează interfață conversațională locală cu istoric și conversații separate.
2. Permite selectarea contextului înainte de a trimite întrebarea.
3. Afișează sursele folosite și diferențiază cunoștințele din curs de informația generală.
4. Permite comenzi utile: explicare, comparație, recapitulare, generare întrebări și căutare în curs.
5. Nu permite chat-ului să inventeze timestamp-uri sau surse.
6. Nu executa comenzi distructive sau modificări fără confirmare explicită.

## C. ASR + LLM + TTS vocal local pe Windows

1. Integrează ASR local pentru recunoașterea vocii utilizatorului.
2. Integrează TTS local pentru răspunsuri rostite.
3. Construiește ecran de conversație vocală cu push-to-talk ca mod sigur implicit.
4. Oferă mod hands-free doar opțional, cu indicator clar de microfon activ și comutator imediat de oprire.
5. Afișează textul recunoscut și răspunsul AI în paralel cu redarea vocală.
6. Permite întreruperea redării TTS.
7. Evaluează barge-in (oprirea vocii AI când utilizatorul începe să vorbească); implementează numai dacă poate fi făcut fiabil.
8. Permite alegerea contextului vocal: lecție curentă, materie sau bibliotecă.
9. Oferă feedback clar când modelele lipsesc, runtime-ul nu pornește sau resursele sunt insuficiente.
10. Nu porni microfonul automat la lansarea aplicației și nu asculta în fundal fără acțiune explicită.

## D. Comenzi vocale și siguranță

Exemple de comenzi suportate:
- „Deschide ultimul curs de la materia selectată.”
- „Explică-mi această formulă.”
- „Creează o notiță la timestamp-ul curent.”
- „Fă-mi un rezumat al lecției.”
- „Testează-mă din capitolul doi.”

Pentru comenzi ce modifică sau șterg date, solicită confirmare vizibilă. Pentru transcriere incertă, cere reformulare. Nu executa acțiuni sensibile doar pe baza unui rezultat ASR ambiguu.

## E. Acces opțional din Android către AI-ul laptopului

1. Definește endpoint-uri locale autentificate pentru întrebări/notițe rapide și rezultate.
2. Activează conexiunea numai după asocierea dispozitivului și activarea explicită a opțiunii.
3. Nu transmite audio brut decât dacă utilizatorul alege clar o funcție care îl necesită și este informat ce se transferă.
4. Dacă laptopul este oprit/offline, aplicația Android trebuie să continue să salveze local și să nu blocheze înregistrarea.
5. Respectă TLS/autentificare și verifică dispozitivul asociat.

## Livrabile

- Indexer și căutare locală.
- RAG cu referințe de pagină/timestamp.
- Chat contextual local cu istoric.
- Asistent vocal push-to-talk ASR + LLM + TTS local.
- Comenzi vocale cu confirmare pentru acțiuni sensibile.
- API local opțional Android → AI Windows.
- Teste pentru retrieval, citări, mod „doar din curs”, offline și conversație vocală.
- `docs/RAG_AND_SEARCH.md`, `docs/VOICE_ASSISTANT.md`, `docs/LOCAL_NETWORK_AI.md`.

## Criterii de acceptare

- Căutarea returnează fragmente relevante din sursele selectate.
- Un răspuns din curs are citări verificabile; când nu există suport, asistentul declară acest lucru.
- Chat-ul și vocea funcționează după instalarea modelelor, fără internet.
- Microfonul nu este pornit automat și există indicator/oprire imediată.
- Comenzile cu efect asupra datelor cer confirmare.
- Android continuă să funcționeze când laptopul nu este disponibil.
- Nu există fallback AI cloud sau transmitere externă a datelor.

## Raport și oprire

Raportează modelele și runtime-urile folosite, timpii măsurați și limitările reale. Actualizează trackerul și oprește-te. Nu începe Faza 8.

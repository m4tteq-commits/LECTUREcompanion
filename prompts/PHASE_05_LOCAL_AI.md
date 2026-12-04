# FAZA 5 — Engine AI local: ASR, transcriere și generarea lecțiilor

## Instrucțiune de execuție

Implementează pipeline-ul AI local de bază pentru transcriere și structurarea cursurilor. Nu începe încă RAG complet, conversația vocală în timp real sau generatorul PDF final. Nicio funcție AI nu trebuie să utilizeze cloud.

## Înainte de implementare

Citește `MASTER_SPEC.md`, `EXECUTION_RULES.md`, `docs/AI_DESIGN.md`, modelul de date, contractele și implementarea Windows existentă. Confirmă hardware-ul detectat în mediul de execuție când este disponibil. Nu presupune performanțe doar din specificațiile teoretice.

## Obiective engine AI

1. Creează un Local AI Engine decuplat de UI, cu API local securizat și interfață internă versionată.
2. Implementează managerul de modele: listare, metadate, locație, licență, limbă, dimensiune, status, descărcare numai la confirmare, verificare hash și ștergere controlată.
3. La prima configurare, detectează CPU, RAM, GPU, VRAM și drivere disponibile; prezintă profiluri Eficient/Echilibrat/Calitate cu estimări prudente.
4. Integrează un backend ASR local ales în urma evaluării (de exemplu whisper.cpp/faster-whisper sau o alternativă compatibilă). Documentează licența, modelele și runtime-ul.
5. Oferă limbă automată și selectare manuală, inclusiv română. Testează separat diacriticele și vocabularul tehnic românesc.
6. Împarte audio lung în segmente și păstrează timestamp-uri coerente, ordinea și legătura cu fișierul original.
7. Salvează transcriptul segmentat și scorurile de încredere dacă backend-ul le oferă.
8. Construiește coadă persistentă de joburi: queued/running/paused/failed/completed, progres, retry, anulare și reluare după restart.
9. Permite corectarea manuală a transcriptului fără pierderea versiunii brute ASR.
10. Implementează LLM local pentru sumarizare și structurarea unei lecții, folosind modele/runtime-uri compatibile cu 6 GB VRAM și 16 GB RAM. Evaluează cuantizarea și CPU fallback.
11. Nu încărca automat modele. Cere acordul pentru descărcare și arată dimensiunea, licența, limba, proveniența și locația.
12. Generează: rezumat, 5–10 idei centrale, capitole, obiective, definiții, formule detectate, exemple din curs, concluzii, întrebări de recapitulare și glosar.
13. Separă în date și UI „Conținut din curs”, „Explicație AI” și „De verificat”.
14. Leagă capitolele/afirmațiile importante de segmente/timestamp-uri. Nu inventa legături dacă nu există sursă.
15. Oferă niveluri de detaliu scurt/echilibrat/aprofundat și regenerarea unei singure secțiuni.
16. Afișează consumul aproximativ CPU/RAM/VRAM și erorile de memorie fără să blochezi Windows.
17. Verifică faptul că niciun request, audio, transcript sau prompt nu este trimis către endpoint-uri externe.

## Calitatea rezultatelor

- Pentru transcript neclar, marchează incertitudinea și cere revizie.
- Nu atribui vorbitorilor identități reale.
- Nu inventa formule, numere, citate sau afirmații ale profesorului.
- Exemplele create de AI trebuie etichetate ca atare.
- Păstrează audio original și transcript raw.

## Livrabile

- Local AI Engine separat de UI.
- Model manager și wizard de configurare.
- ASR local funcțional pentru fișiere audio.
- Transcript editor/viewer legat de player.
- Coada de procesare persistentă.
- Generare locală de rezumat și structură de lecție.
- Teste pe fișiere sample română/engleză, test de segmentare și teste de întrerupere/reluare.
- `docs/AI_MODELS.md`, `docs/LOCAL_AI_ENGINE.md` și benchmark-uri reale, dacă hardware-ul este disponibil.

## Criterii de acceptare

- Un fișier audio de test este transcris fără internet.
- Timestamp-urile sunt coerente cu playerul.
- Procesarea poate fi oprită și reluată fără duplicarea rezultatului.
- Lecția produsă distinge conținutul cursului de completările AI.
- Modelul nu este descărcat fără acord.
- Nu există fallback cloud, API extern sau telemetrie de conținut.
- Performanțele raportate provin din măsurători efective și sunt documentate ca atare.

## Raport și oprire

Raportează modelele/runtime-urile testate, licențele, dimensiunile și performanța pe hardware-ul disponibil. Nu începe Faza 6.

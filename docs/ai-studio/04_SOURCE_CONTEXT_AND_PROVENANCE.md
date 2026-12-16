# AS-04 — Selectarea surselor, context builder și RAG

## Prompt pentru agent

Construiește stratul de pregătire a surselor pentru AI Studio. Nu schimba algoritmul global al chat-ului RAG. Selectarea surselor trebuie să fie limitată la lecția și materialele aprobate de utilizator.

## 1. Surse acceptate

În ordinea implicită:

1. transcrierea curentă, preferând versiunea editată de utilizator;
2. PDF-uri și prezentări atașate explicit lecției;
3. notițe și bookmarks ale lecției;
4. opțional, materiale din aceeași materie, numai când utilizatorul activează explicit acel scope.

Nu adăuga rezultate web, Wikipedia, pagini online sau cunoștințe externe în sursele suportului.

Dacă o sursă lipsește, suportul trebuie să continue cu sursele disponibile și să avertizeze utilizatorul. Un curs doar cu transcript trebuie să funcționeze complet.

## 2. Componentă recomandată

În `LectureCompanion.Services`, adaugă sau extinde:

- `StudyGuideContextBuilder` — obține sursele selectate și construiește pachetul;
- `SourceAliasRegistry` — maparea temporară între aliasuri și referințe canonice;
- `StudyGuideSourceSnapshot` — lista surselor, hash-uri, revizii și data snapshot-ului.

Înainte să adaugi clase, verifică dacă `RagIndexService`, `TranscriptService`, `ILibraryService` și extragerea documentelor au deja metode echivalente.

## 3. Metadate obligatorii

Pentru fiecare fragment păstrează:

- ID-ul real al sursei și tipul: transcript segment, PDF page, slide/page, note sau bookmark;
- titlu/nume afișat;
- index pagină/slide sau `startMs`/`endMs`;
- ID-ul lecției/materiei;
- hash-ul conținutului și revizia, dacă există;
- textul efectiv dat modelului.

Aliasurile trimise modelului sunt temporare:

- `S1..S9999` — transcript segments;
- `P1..P9999` — pagini PDF sau pagini/slide-uri extrase;
- `N1..N9999` — notițe/bookmarks.

Schema nu permite alte aliasuri; actualizează versiunea ei separat dacă apare o nevoie reală.

## 4. Retrieval și context selection

- Refolosește indexul SQLite existent: `rag_documents`, `rag_chunks`, `rag_chunks_fts`.
- Refolosește retrieval hibrid BM25 + cosine + RRF numai în scope-ul surselor alese.
- `HashedTextEmbedder` este fallback lexical determinist, nu embedding semantic neuronal. Nu îl descrie drept semantic neural și nu presupune că găsește toate parafrazele.
- Nu modifica pragurile chat-ului fără teste de evaluare pentru chat; poți introduce ranking/filtre separate pentru Study Guide.
- Deduplicatează chunk-urile identice și fragmentele cu suprapunere excesivă.
- Construiește un set de dovezi per capitol/temă, nu transmite tot corpusul într-un prompt gigant.
- Dacă nu există dovezi relevante, marchează subiectul ca incert; nu umple paginile cu generalități.

## 5. Snapshot și alias-uri

- `sourceSnapshotHash` se calculează determinist din ID, content hash, tip și poziția sursei sortate stabil.
- Alias registry este valabil doar pentru un singur job și se salvează în checkpoint, astfel încât Resume să folosească aceleași mapări.
- Modelul returnează aliasuri; backend-ul rezolvă aliasurile și atașează metadatele reale.
- Un alias necunoscut este eliminat și raportat; dacă elementul era `origin=course` și rămâne fără sursă, nu se păstrează ca fapt.
- Referințele în PDF pot deveni `[1]`, `[2]`; maparea numerică se creează doar după normalizare.

## 6. Navigare în aplicație

Asigură un contract navigabil:

- transcript → deschide viewer-ul și seek la `startMs`;
- PDF/slide → deschide atașamentul la pagina/slide-ul relevant, dacă viewer-ul suportă;
- note/bookmark → deschide notița sau timeline-ul lecției.

Dacă viewer-ul nu suportă încă deep link la pagină, păstrează citarea textuală și identificatorul intern; documentează limitarea, fără să inventezi un comportament.

## 7. Teste

- transcript-only;
- transcript editat preferat peste raw când există;
- PDF cu pagini și DOCX/PPTX cu poziție extrasă;
- surse mixte, duplicate și chunk-uri goale;
- retrieval nu trece în altă lecție fără scope permis;
- snapshot se schimbă la schimbarea hash-ului sursei;
- aliasurile rămân identice după pause/resume;
- citările false/inexistente nu supraviețuiesc normalizării.

## 8. Livrabil

Creează `reports/ai-studio/AS-04_SOURCE_CONTEXT.md`, descrie ranking-ul efectiv și sursele acceptate. Nu modifica indexul în masă și nu adăuga un vector database separat.

# RAG și căutare locală

> Faza 7. Indexul și conversațiile rămân în același fișier SQLite local
> (`%LOCALAPPDATA%\LectureCompanion\lecturecompanion.db`). Nu există apeluri
> cloud, telemetrie sau un vector DB separat.

## 1. Ce se indexează

| Sursă | Tabel origine | Proveniență | Metadate păstrate |
|---|---|---|---|
| Transcriere ASR | `ai_transcripts` + segmente | `course` | timestamp start/end, ID segmente |
| Lecție AI | `ai_lesson_generations` | `course` / `ai` / `verify` | capitol, definiții, formule, surse |
| Notiță | `notes` | `course` | timestamp, tip |
| Atașament PDF/DOCX/PPTX/TXT/MD | `attachments` | `course` | pagină, nume fișier |
| Materiale de studiu | flashcards + quiz | `course` / `ai` | întrebare, răspuns, explicație |

Extragerea textului este locală: PdfPig pentru PDF, `System.IO.Compression` +
XML pentru DOCX/PPTX, citire directă pentru TXT/MD. Fișierele originale nu sunt
modificate.

## 2. Model de date

- `rag_documents` — un rând per sursă, cu `source_type`, `source_id`,
  `lecture_id`, `course_id`, `content_hash`, `metadata_json`.
- `rag_chunks` — fragmente de până la ~900 caractere, cu `section`, `start_ms`,
  `end_ms`, `page`, `origin`, `embedding` (BLOB float32), `source_segment_ids_json`.
- `rag_chunks_fts` — tabel FTS5 standalone (`chunk_id UNINDEXED`, `document_id`,
  `text`) cu triggere insert/update/delete. Este ținut separat ca să nu dubleze
  textul în tabelul principal.

ID-ul documentului este determinist (`transcript:<id>`, `lesson:<id>`,
`note:<id>`, `attachment:<id>`, `study:<lectureId>`), deci reindexarea este
idempotentă și editarea înlocuiește fragmentele vechi în loc să le dubleze.

## 3. Embedding local

Nu există în mediu un model neural de embeddings (bge/e5/ONNX) și stiva trebuie
să rămână offline. `HashedTextEmbedder` produce un vector de 384 dimensiuni prin
feature hashing peste cuvinte normalizate și trigrame de caractere, apoi
normalizează L2. Este un **fallback lexical-semantic determinist**, nu un model
semantic neuronal:

- rulează instant, fără RAM/VRAM suplimentar și fără descărcări;
- rezolvă variații de diacritice, formă și ordine locală a cuvintelor;
- nu înțelege sinonime sau parafraze la fel de bine ca un model antrenat.

Când se va instala un model de embeddings, `RagIndexService` poate fi schimbat
printr-un ADR nou; indexul trebuie reconstruit pentru că dimensiunea vectorului
se schimbă.

## 4. Căutare hibridă

1. Se încarcă doar candidații care respectă filtrele (`lecture_id`, `course_id`,
   `source_type`).
2. FTS5 produce un clasament BM25 pentru interogarea normalizată.
3. Vectorul interogării este comparat prin cosine cu candidații; candidații cu
   scor sub `0.10` sunt eliminați.
4. Cele două clasamente sunt fuzionate cu Reciprocal Rank Fusion
   (`1 / (60 + rank)`), plus un mic bonus pentru potrivirea literală.
5. Se returnează `RagHit` cu `score`, `vector_score`, `fts_match`, proveniență,
   timestamp și ID-urile segmentelor sursă.

Chat-ul cere dovezi reale: un hit este acceptat dacă are potrivire FTS sau un
cosine de cel puțin `0.18`. Altfel serviciul refuză explicit în loc să răspundă
din memorie.

## 5. Incrementare și reconstrucție

- `RebuildAsync()` golește indexul și reindexează toate lecțiile, notițele și
  atașamentele. Este disponibil din pagina **Asistent**.
- `IndexLectureAsync`, `IndexNoteAsync`, `IndexAttachmentAsync` fac actualizări
  incrementale.
- Notițele create/editate/șterse din `LibraryService` declanșează indexarea
  imediată (best effort; un eșec nu blochează salvarea notiței).
- După importul unei transcrieri, al unei lecții AI sau al materialelor de
  studiu, `LocalAiWorkflow` reindexează lecția respectivă.
- Un `content_hash` neschimbat sare peste rescriere.

## 6. API intern

```csharp
IRagService.RebuildAsync()
IRagService.IndexLectureAsync(lectureId)
IRagService.IndexNoteAsync(noteId)
IRagService.IndexAttachmentAsync(attachmentId)
IRagService.SearchAsync(new RagQuery(text, lectureId, courseId, sourceTypes, limit))
IRagService.GetStatsAsync()
IRagService.DeleteSourceAsync(sourceType, sourceId)
```

Chat-ul folosește `IChatService`, care combină `IRagService` cu engine-ul local
(`/v1/chat/answer`) și persistă conversația în `chat_conversations` /
`chat_messages`. Dacă engine-ul lipsește sau răspunsul este invalid, se folosește
un răspuns pur extractiv din fragmentele găsite; niciodată o afirmație inventată
atribuită profesorului.

## 7. Confidențialitate

- Indexul, embeddings și conversațiile sunt locale, în SQLite.
- Motorul AI ascultă doar pe `127.0.0.1` și cere cheia DPAPI.
- Nu se trimit întrebări, fragmente sau rezultate către niciun serviciu extern.
- Ștergerea unei conversații șterge mesajele ei; ștergerea indexului nu atinge
  materialele originale.

## 8. Limitări cunoscute

- Embedding-ul este lexical, nu neural; sinonimele pot rata.
- PDF-urile scanate (imagini) nu sunt OCR-uite.
- Tabelele și imaginile din PDF nu sunt indexate ca structură.
- Corpusul de benchmark este sintetic; rezultatele reale depind de calitatea
  transcrierilor și de lungimea lecțiilor.
- Indexul este reconstruit la schimbarea modelului de embeddings.

## 9. Benchmark (Windows 11, CPU)

Vezi `docs/BUILD_AND_TEST.md` §3.6 și `reports/phase7/benchmark_raw.txt`:
150 lecții / 450 fragmente, rebuild 3,9 s, căutare mediană 24,0 ms.

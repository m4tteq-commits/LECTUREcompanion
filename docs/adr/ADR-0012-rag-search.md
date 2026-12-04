# ADR-0012 — RAG local: FTS5 + embeddings, fără vector DB extern

- **Status:** Acceptat cu limitări (embedding lexical determinist)
- **Data:** 2026-11-24 (revizuit 2026-12-03)
- **Context:** Faza 7 cere căutare semantică, chat cu surse și funcționare offline pe un laptop cu 16 GB RAM. Un vector DB separat (Qdrant, Weaviate) ar adăuga un serviciu și resurse suplimentare.

## Decizie

- Index local în SQLite: **FTS5** pentru full-text + tabelă de embeddings în
  același fișier (`rag_documents`, `rag_chunks`, `rag_chunks_fts`).
- Embeddings generate local. În lipsa unui model neural instalat, Faza 7 folosește
  `HashedTextEmbedder` (384 dimensiuni, feature hashing peste cuvinte + trigrame,
  L2 normalizat) ca **fallback lexical-semantic determinist**, nu ca model
  semantic antrenat.
- Căutare hibridă: BM25 + cosine, fuziune Reciprocal Rank Fusion; chat-ul cere
  potrivire FTS sau cosine ≥ 0,18 ca dovadă.
- Chunk-uri legate de `source_type`, `source_id`, `page` sau `start_ms`, cu
  `content_hash` pentru actualizare idempotentă.
- Reconstrucție completă a indexului dintr-un buton; actualizare incrementală la
  editarea notițelor și după importul transcrierilor/lecțiilor/materialelor.
- Fără vector DB extern, fără serviciu de embeddings cloud.
- Mod implicit „doar din curs”; refuz explicit fără sursă.

## Motive

- Un singur fișier SQLite, backup simplu, fără serviciu suplimentar.
- FTS5 este rapid pentru corpusul personal (mii de fragmente).
- Cosine în proces este suficient pentru dimensiunea proiectului.
- Citările rămân verificabile prin referințe la segmente/pagini.

## Consecințe

- Embedding-ul lexical este rapid și offline, dar poate rata sinonime/parafraze;
  un model neural cere ADR nou și rebuild complet.
- Corpusul personal (mii de fragmente) încape confortabil în SQLite; un index ANN
  devine necesar doar la scară mult mai mare.
- Chunking-ul influențează calitatea; se evaluează pe eșantioane.
- Indexul este derivat: ștergerea/refacerea lui nu atinge materialele originale.

## Alternative

1. **Qdrant/Weaviate** — respins: serviciu suplimentar, backup și resurse.
2. **FAISS** — bun, dar dependență nativă și index separat; amânat.
3. **Doar FTS5** — insuficient pentru întrebări semantice.
4. **Embeddings cloud** — interzis.

## Verificare

- Test retrieval cu întrebări cunoscute pe corpus fixture.
- Test citări: fiecare răspuns indică sursa corectă.
- Test „nu există sursă” → refuz.
- Test rebuild index după ștergerea unui document.

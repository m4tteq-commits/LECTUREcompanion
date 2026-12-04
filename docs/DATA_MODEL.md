# Modelul de date

> **Statut:** proiect Faza 0; schema Room v1 implementată în Faza 1, extinsă aditiv la **v2** în Faza 2. Schema SQL exactă a aplicației Android este în `android/core/data/schemas/.../2.json`.
> **Regulă:** originalul și conținutul generat nu se amestecă. Fiecare rând are proveniență, versiune și timp.

## 1. Convenții

| Element | Convenție |
|---|---|
| ID | UUIDv7, string lowercase cu cratime, generat pe client |
| Timestamp | UTC ISO-8601 cu milisecunde, ex. `2026-11-24T12:00:00.000Z` |
| Durată | milisecunde, întreg semnat |
| Bani / scoruri | nu se folosesc în v1; scorurile AI sunt `REAL` 0..1 |
| Ștergere | `deleted_at` (soft delete) + `purge_after`; fără delete fizic automat |
| Versiune | `rev` întreg, incrementat de server; clientul trimite `base_rev` |
| Proveniență | `origin`: `user`, `ai`, `import`, `system`; `created_by_device_id`, `updated_by_device_id` |
| Schema | `schema_version` = 1 pentru toate entitățile |
| Tag-uri | array JSON de string-uri normalizate (lowercase, fără duplicate) |
| Text | UTF-8; Markdown pentru conținut generat/editabil |
| Fișiere | referințe prin `sha256` + `blob_id`; numele original este doar metadată |

### 1.1 Câmpuri comune

Toate entitățile sincronizabile au:

```json
{
  "id": "0193a5c2-7f10-7c3a-9d2e-1a2b3c4d5e6f",
  "schema_version": 1,
  "created_at": "2026-11-24T10:15:00.000Z",
  "updated_at": "2026-11-24T10:15:00.000Z",
  "deleted_at": null,
  "rev": 0,
  "origin": "user",
  "created_by_device_id": "0193a5c2-...",
  "updated_by_device_id": "0193a5c2-...",
  "tags": []
}
```

`rev = 0` înseamnă „creat local, neacceptat încă de server”. Serverul setează `rev = 1` la prima acceptare.

## 2. Ierarhia de organizare

```text
Facultate (opțional) → Semestru (opțional) → Materie → Curs/Lecție → Înregistrare / materiale
```

- `faculty_id` și `semester_id` sunt **nullable**; utilizatorul poate lucra doar cu materii.
- Categoriile proprii se exprimă prin `tags` și prin denumirile libere ale facultăților/semestrelor.
- Un curs poate fi mutat între semestre fără pierderea lecțiilor.

## 3. Diagrama entităților principale

```mermaid
erDiagram
    FACULTY ||--o{ SEMESTER : "conține"
    SEMESTER ||--o{ COURSE : "conține"
    COURSE ||--o{ LECTURE : "are"
    LECTURE ||--o{ RECORDING : "are"
    RECORDING ||--o{ RECORDING_SEGMENT : "segmente"
    RECORDING ||--o{ TRANSCRIPT : "produce"
    TRANSCRIPT ||--o{ TRANSCRIPT_SEGMENT : "segmente"
    LECTURE ||--o{ BOOKMARK : "are"
    LECTURE ||--o{ QUICK_NOTE : "are"
    LECTURE ||--o{ SUMMARY : "are"
    LECTURE ||--o{ STUDY_MATERIAL : "are"
    LECTURE ||--o{ FLASHCARD : "are"
    LECTURE ||--o{ QUIZ_QUESTION : "are"
    LECTURE ||--o{ ATTACHMENT : "are"
    LECTURE ||--o{ EXPORT : "are"
    COURSE ||--o{ TASK : "are"
    LECTURE ||--o{ TASK : "poate avea"
    TRANSCRIPT_SEGMENT }o--o| SPEAKER : "atribuit"
```

## 4. Entități de organizare

### 4.1 `faculty`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `id` | UUIDv7 | da | |
| `name` | text(200) | da | unic case-insensitive per bibliotecă |
| `description` | text | nu | |
| `color` | text(7) | nu | `#RRGGBB` |
| `archived_at` | timestamp | nu | arhivare, nu ștergere |
| comune | — | da | |

### 4.2 `semester`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `faculty_id` | UUIDv7 | nu | FK `faculty` |
| `name` | text(120) | da | ex. „Semestrul 1 2026–2027” |
| `starts_on` | date | nu | |
| `ends_on` | date | nu | |
| `archived_at` | timestamp | nu | |
| comune | — | da | |

### 4.3 `course`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `semester_id` | UUIDv7 | nu | FK `semester` |
| `name` | text(200) | da | ex. „Energetică” |
| `professor` | text(200) | nu | text liber |
| `description` | text | nu | |
| `color` | text(7) | nu | |
| `sort_order` | int | nu | ordine manuală |
| `archived_at` | timestamp | nu | |
| comune | — | da | |

### 4.4 `lecture`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `course_id` | UUIDv7 | da | FK `course` |
| `title` | text(300) | da | |
| `held_at` | timestamp | da | data cursului |
| `room` | text(100) | nu | |
| `duration_ms` | int64 | nu | suma înregistrărilor |
| `processing_state` | enum | da | `draft`, `captured`, `queued`, `transcribing`, `summarizing`, `ready`, `failed` |
| `description` | text | nu | |
| `archived_at` | timestamp | nu | |
| comune | — | da | |

**Regulă:** `processing_state` este derivat din joburi, dar este persistat pentru afișare rapidă. UI-ul nu inventează progres.

## 5. Captură audio

### 5.1 `recording`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | FK `lecture` |
| `state` | enum | da | `recording`, `finalizing`, `ready`, `failed`, `missing` |
| `format` | enum | da | `aac_adts` (original), `m4a` (derivat) |
| `sample_rate_hz` | int | da | 48.000 |
| `channels` | int | da | 1 |
| `bitrate_bps` | int | da | 96.000 |
| `duration_ms` | int64 | da | suma segmentelor finalizate |
| `size_bytes` | int64 | da | suma fișierelor |
| `original_filename` | text(255) | nu | nume afișat, nu cale |
| `segment_count` | int | da | |
| `captured_at` | timestamp | da | |
| `checksum_state` | enum | da | `pending`, `verified`, `mismatch` |
| `manifest_sha256` | text(64) | nu | hash peste lista de segmente |
| comune | — | da | |

### 5.2 `recording_segment`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `recording_id` | UUIDv7 | da | FK `recording` |
| `idx` | int | da | 0..n, unic per înregistrare |
| `start_ms` | int64 | da | offset în înregistrare |
| `end_ms` | int64 | da | |
| `format` | enum | da | `aac_adts`, `m4a` |
| `size_bytes` | int64 | da | |
| `sha256` | text(64) | da | hash fișier |
| `blob_id` | text(64) | nu | setat după upload |
| `state` | enum | da | `writing`, `finalized`, `uploaded`, `verified`, `failed` |
| `finalized_at` | timestamp | nu | |
| comune | — | da | |

**Invariant:** `sha256` se calculează pe fișierul finalizat. Un segment `writing` nu se șterge; la recuperare se trunchiază doar la ultimul frame ADTS complet.

### 5.3 Maparea Room v2 (implementat)

Modelul de mai sus este contractul logic. Aplicația Android stochează local, în Room v2:

| Model logic | Tabel / coloană Room | Observație |
|---|---|---|
| `lecture` + `recording` | `lectures` | o singură înregistrare per lecție în v1; `duration_ms`, `playback_path`, `interrupted` |
| `recording_segment.recording_id` | `recording_segments.lecture_id` | FK către lecție |
| `recording_segment.idx` | `recording_segments.segment_index` | unic per lecție |
| `bookmark.kind` | `bookmarks.type` | `IMPORTANT`, `QUESTION`, `UNCLEAR`, `EXAM`, `HOMEWORK`, `FREE_NOTE` |
| `quick_note` | `notes` | `kind = QUICK`; `timestamp_ms` relativ la înregistrare |
| `bookmark.title` + `note` | `bookmarks.label` | o singură etichetă în v1 |
| Fotografie | `lectures.photo_path` | copie în spațiul privat, fără blob separat |

Migrarea `MIGRATION_1_2` este aditivă: toate coloanele noi au valori implicite SQL, iar notițele existente rămân intacte. Tabelul `recording_segments` este nou.

## 6. Transcript și vorbitori

### 6.1 `transcript`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `recording_id` | UUIDv7 | da | FK `recording` |
| `kind` | enum | da | `raw` (ASR) sau `edited` (corectat de utilizator) |
| `language` | text(16) | da | BCP-47 sau `auto` |
| `model_name` | text(120) | nu | ex. `whisper-large-v3` |
| `model_version` | text(64) | nu | |
| `engine_version` | text(64) | nu | |
| `is_current` | bool | da | un singur `edited` current per recording |
| `text_full` | text | nu | opțional, derivat pentru căutare |
| `word_count` | int | nu | |
| comune | — | da | |

**Regulă:** `raw` este imutabil după creare. Corectările creează un transcript `edited` nou sau o nouă versiune; nu suprascriu `raw`.

### 6.2 `transcript_segment`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `transcript_id` | UUIDv7 | da | FK `transcript` |
| `idx` | int | da | ordine stabilă |
| `start_ms` | int64 | da | |
| `end_ms` | int64 | da | |
| `text` | text | da | |
| `confidence` | real | nu | 0..1, dacă backend-ul oferă |
| `speaker_id` | UUIDv7 | nu | FK `speaker` |
| `uncertain` | bool | da | marcat de ASR sau de utilizator |
| `words_json` | text | nu | timestamp-uri pe cuvânt, opțional |
| comune | — | da | |

### 6.3 `speaker`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | FK `lecture` |
| `label` | text(80) | da | etichetă editabilă, ex. „Profesor” |
| `color` | text(7) | nu | |
| `note` | text | nu | |
| comune | — | da | |

**Regulă:** nu se stochează identitatea reală și nu se deduce automat. Diarizarea este opțională și doar etichetează clustere.

## 7. Notițe, bookmarks și sarcini

### 7.1 `bookmark`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | FK `lecture` |
| `recording_id` | UUIDv7 | nu | dacă există o înregistrare țintă |
| `timestamp_ms` | int64 | da | relativ la înregistrare |
| `kind` | enum | da | `important`, `question`, `unclear`, `exam`, `homework`, `note` |
| `title` | text(200) | da | |
| `note` | text | nu | |
| `color` | text(7) | nu | |
| comune | — | da | |

### 7.2 `quick_note`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | FK `lecture` |
| `recording_id` | UUIDv7 | nu | |
| `timestamp_ms` | int64 | nu | null dacă nota e adăugată după curs |
| `text` | text | da | |
| `input_mode` | enum | da | `text`, `dictation` |
| `attachment_ids` | JSON array | nu | atașamente locale |
| comune | — | da | |

**Regulă:** notițele sunt entități independente; nu sunt îngropate într-un blob de lecție. Asta permite sync incremental și conflicte granulare.

### 7.3 `task`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `course_id` | UUIDv7 | nu | |
| `lecture_id` | UUIDv7 | nu | |
| `title` | text(300) | da | |
| `description` | text | nu | |
| `due_at` | timestamp | nu | |
| `priority` | enum | da | `low`, `normal`, `high` |
| `status` | enum | da | `open`, `done`, `cancelled` |
| `source_ref` | JSON | nu | legătură la notiță/bookmark |
| comune | — | da | |

## 8. Conținut generat

### 8.1 `summary`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `transcript_id` | UUIDv7 | da | sursa |
| `detail_level` | enum | da | `short`, `balanced`, `deep` |
| `style` | enum | da | `lecture_notes`, `study_guide`, `exam_sheet` |
| `content_md` | text | da | Markdown |
| `key_points_json` | JSON | nu | listă de puncte cu `source_ref` |
| `chapter_map_json` | JSON | nu | capitole cu interval de timp |
| `model_name` | text(120) | da | |
| `model_version` | text(64) | nu | |
| `prompt_version` | text(32) | da | |
| `is_current` | bool | da | |
| `user_edited` | bool | da | |
| `ai_generated` | bool | da | întotdeauna true pentru `summary` |
| comune | — | da | |

### 8.2 `study_material`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `type` | enum | da | `definition`, `formula`, `example`, `additional_example`, `glossary_term`, `question_answer`, `conclusion` |
| `content_json` | JSON | da | structură specifică tipului |
| `source_refs` | JSON | nu | timestamp/pagină/fragment |
| `ai_generated` | bool | da | |
| `model_name` | text(120) | nu | |
| `version` | int | da | |
| comune | — | da | |

**Regulă:** `additional_example` este marcat vizual ca explicație AI, nu ca material spus la curs.

### 8.3 `flashcard`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `front` | text | da | |
| `back` | text | da | |
| `source_ref` | JSON | nu | |
| `ai_generated` | bool | da | |
| `srs_json` | JSON | da | `ease`, `interval_days`, `repetitions`, `due_at`, `last_review_at` |
| `state` | enum | da | `new`, `learning`, `review`, `suspended` |
| comune | — | da | |

### 8.4 `quiz_question`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `kind` | enum | da | `mcq`, `true_false`, `short_answer`, `explanation` |
| `prompt` | text | da | |
| `options_json` | JSON | nu | pentru grilă |
| `answer_json` | JSON | da | |
| `explanation` | text | nu | |
| `source_refs` | JSON | nu | |
| `difficulty` | enum | nu | `easy`, `medium`, `hard` |
| `ai_generated` | bool | da | |
| comune | — | da | |

### 8.5 `quiz_attempt`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `quiz_question_id` | UUIDv7 | da | |
| `answered_at` | timestamp | da | |
| `answer_json` | JSON | da | |
| `is_correct` | bool | nu | null pentru întrebări deschise |
| `score` | real | nu | 0..1 |
| `feedback` | text | nu | |
| comune | — | da | |

## 9. Fișiere și export

### 9.1 `attachment`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `kind` | enum | da | `pdf`, `docx`, `pptx`, `txt`, `markdown`, `image`, `audio` |
| `original_filename` | text(255) | da | |
| `mime_type` | text(150) | da | |
| `size_bytes` | int64 | da | |
| `sha256` | text(64) | da | |
| `blob_id` | text(64) | nu | |
| `page_count` | int | nu | |
| `extracted_text` | text | nu | OCR/extracție locală, dacă există |
| comune | — | da | |

### 9.2 `export`

| Câmp | Tip | Obligatoriu | Note |
|---|---|---|---|
| `lecture_id` | UUIDv7 | da | |
| `template` | enum | da | `lecture_notes`, `study_guide`, `exam_sheet` |
| `format` | enum | da | `pdf` (v1) |
| `settings_json` | JSON | da | secțiuni incluse, nivel detaliu, transcript |
| `lesson_revision` | int | da | versiunea lecției la export |
| `sha256` | text(64) | da | |
| `blob_id` | text(64) | nu | |
| `generated_at` | timestamp | da | |
| comune | — | da | |

## 10. Entități de sincronizare (server)

### 10.1 `device`

| Câmp | Tip | Note |
|---|---|---|
| `id` | UUIDv7 | |
| `name` | text(120) | ex. „Xiaomi 14” |
| `platform` | enum | `android`, `windows` |
| `app_version` | text(32) | |
| `public_key` | text | opțional, pentru semnare/verificare |
| `token_hash` | text(64) | SHA-256 al token-ului; tokenul în clar nu se stochează |
| `token_prefix` | text(8) | pentru afișare/identificare |
| `scopes` | JSON array | `sync:read`, `sync:write`, `blob:read`, `blob:write`, `ai:ask` |
| `status` | enum | `pending`, `active`, `revoked` |
| `paired_at` | timestamp | |
| `last_seen_at` | timestamp | |
| `revoked_at` | timestamp | |

### 10.2 `pairing_code`

| Câmp | Tip | Note |
|---|---|---|
| `id` | UUIDv7 | |
| `code_hash` | text(64) | codul de 8 caractere, hash |
| `status` | enum | `active`, `redeemed`, `approved`, `expired`, `revoked` |
| `redeem_secret_hash` | text(64) | secretul scurt returnat la redeem |
| `device_id` | UUIDv7 | după redeem |
| `expires_at` | timestamp | implicit 10 minute |
| `created_at` | timestamp | |
| `approved_at` | timestamp | |

### 10.3 `blob`

| Câmp | Tip | Note |
|---|---|---|
| `sha256` | text(64) | PK |
| `size_bytes` | int64 | |
| `mime_type` | text(150) | |
| `storage_path` | text(255) | derivat din hash, nu din numele utilizatorului |
| `ref_count` | int | crește la referențiere |
| `created_at` | timestamp | |

### 10.4 `change_log` (server)

| Câmp | Tip | Note |
|---|---|---|
| `change_seq` | bigserial | cursor global |
| `entity_type` | text | |
| `entity_id` | UUIDv7 | |
| `op` | enum | `upsert`, `delete` |
| `rev` | int | |
| `device_id` | UUIDv7 | autor |
| `created_at` | timestamp | |
| `payload` | JSONB | starea completă după aplicare |

`change_log` este sursa feed-ului de sincronizare. Se poate compacta după 90 de zile, păstrând ultima stare per entitate.

## 11. Tabele locale (nu se sincronizează direct)

### Android (Room)

| Tabel | Scop |
|---|---|
| `outbox_op` | operații pending: `op_id`, `entity_type`, `entity_id`, `op`, `base_rev`, `payload_json`, `state`, `attempts`, `next_attempt_at`, `last_error` |
| `sync_cursor` | `last_change_seq`, `last_sync_at`, `last_error` |
| `pending_upload` | `blob_sha256`, `recording_segment_id`, `offset`, `upload_id`, `state` |
| `app_setting` | preferințe locale |
| `device_identity` | `device_id`, token criptat (referință Keystore) |

### Windows (SQLite)

| Tabel | Scop |
|---|---|
| `outbox_op` | identic conceptual cu Android |
| `sync_cursor` | cursor + stare |
| `ai_job` | proiectat conceptual; **implementat în engine** ca `jobs.db` (SQLite), nu în baza aplicației |
| `model_registry` | proiectat conceptual; **implementat în engine** ca `models/<id>/model.json` + catalog compilat |
| `ai_transcripts` | Faza 5: transcript principal per lecție, `job_id` unic, limbă, model, audio SHA-256, status, runtime, RTF |
| `ai_transcript_segments` | Faza 5: segmente cu `start_ms`, `end_ms`, `text_raw`, `text_edited`, încredere, `uncertain`, limbă |
| `ai_lesson_generations` | Faza 5: generare lecție per transcript, nivel, stil, prompt, document JSON, metrici, erori |
| `ai_lesson_section_versions` | Faza 5: istoric pentru regenerarea unei singure secțiuni |
| `ai_study_generations` | Faza 6: job flashcards/quiz, model, focus, dificultate, număr cerut/produs, erori, legătură la lecție |
| `study_flashcards` | Faza 6: carduri, categorie, dificultate, origine, sursă JSON, scheduling SM-2 simplificat |
| `study_flashcard_reviews` | Faza 6: fiecare evaluare, interval anterior/noi, ease, scadență |
| `study_quizzes` | Faza 6: quiz per lecție/generare, categorie, număr întrebări |
| `study_quiz_questions` | Faza 6: tip, prompt, opțiuni, răspuns, variante acceptate, explicație, sursă, puncte |
| `study_quiz_attempts` | Faza 6: încercare, scor, maxim, corecte, timp |
| `study_quiz_answers` | Faza 6: răspuns, feedback, punctaj, corectitudine |
| `pdf_exports` | Faza 6: istoric exporturi PDF, șablon, pagini, dimensiune, SHA-256, cale |
| `rag_documents` | Faza 7: sursă indexată (transcript/lecție/notiță/atașament/studiu), hash de conținut, materie/lecție |
| `rag_chunks` | Faza 7: fragmente cu secțiune, timestamp/pagină, origine, embedding float32, ID-uri segmente sursă |
| `rag_chunks_fts` | Faza 7: FTS5 standalone pentru fragmente, cu triggere insert/update/delete |
| `chat_conversations` | Faza 7: conversații locale, titlu automat, arhivare, scop implicit |
| `chat_messages` | Faza 7: mesaje user/asistent, citări JSON, segmente de proveniență, refuz explicit |
| `search_index` | FTS5 pentru cursuri, lecții, notițe, transcripturi |
| `app_setting` | preferințe |

## 12. Indexuri recomandate

| Tabel | Index | Motiv |
|---|---|---|
| `lecture` | `(course_id, held_at desc)` | lista cronologică |
| `lecture` | `(processing_state)` | dashboard |
| `bookmark` | `(lecture_id, timestamp_ms)` | timeline |
| `quick_note` | `(lecture_id, timestamp_ms)` | timeline + căutare |
| `transcript_segment` | `(transcript_id, idx)` | ordine |
| `transcript_segment` | `(transcript_id, start_ms)` | seek |
| `recording_segment` | `(recording_id, idx) unique` | integritate |
| `task` | `(status, due_at)` | reminder |
| `flashcard` | `(state, due_at)` | repetare |
| `study_flashcards` | `(lecture_id, due_at)` | coadă de recapitulare |
| `study_quiz_attempts` | `(quiz_id, started_at desc)` | istoric quiz |
| `ai_study_generations` | `(lecture_id, kind, status)` | reluare job / stare |
| `pdf_exports` | `(lecture_id, created_at desc)` | istoric exporturi |
| `rag_documents` | `(source_type, source_id)` unique | idempotență |
| `rag_chunks` | `(document_id, chunk_index)` | ordine fragmente |
| `chat_messages` | `(conversation_id, created_at)` | istoric conversație |
| `change_log` | `(change_seq)` | cursor |
| `change_log` | `(entity_type, entity_id, change_seq desc)` | istoric |
| FTS5 | `search_fts(entity_type, entity_id, title, body)` | căutare full-text |

## 13. Reguli de validare

1. `name`/`title` nu pot fi goale după trim.
2. `start_ms < end_ms`; segmentele nu se suprapun în aceeași înregistrare.
3. `timestamp_ms` este în intervalul `[0, duration_ms]` când durata este cunoscută.
4. `sha256` este 64 caractere hex lowercase.
5. `color` respectă `^#[0-9A-Fa-f]{6}$`.
6. `language` este BCP-47 valid sau `auto`.
7. `rev` este monoton crescător pe server; clientul nu îl inventează.
8. Un `export` referă o `lesson_revision` existentă.
9. `attachment` nu poate avea `size_bytes` peste limita configurată (implicit 2 GiB).
10. Un `transcript` `raw` nu poate fi editat; se creează alt rând.

## 14. Ștergere, recuperare și retenție

| Obiect | Ștergere | Recuperare | Purge |
|---|---|---|---|
| Entități metadata | `deleted_at` + tombstone | coș 30 zile | după 30 zile, job controlat |
| Audio/atașamente | blob rămâne până la 0 referințe | coș 30 zile | GC după 30 zile |
| Tombstones server | păstrate 90 zile | — | compactare |
| Outbox | șters după confirmare | — | 30 zile pentru idempotență |
| Exporturi | ștergere logică | coș 30 zile | la cerere |
| Backup | conform politicii server | restaurare testată | 7 zilnice + 4 săptămânale |

**Regulă:** nicio ștergere fizică automată a audio-ului original nu are loc fără confirmare explicită și fără politică de retenție afișată.

## 15. Migrații

- Fiecare aplicație are migrări versionate: Room (`Migration`), EF Core (`Migrations`), PostgreSQL (EF Core migrations).
- Migrările sunt **forward-only** în producție; rollback doar din backup.
- Fiecare migrare are test pe o bază goală și pe un fixture cu date.
- Se păstrează un `schema_version` în DB și în contracte.
- Datele demo pentru teste sunt marcate `origin: system` și nu se amestecă cu date reale.

## 16. Exemplu de payload sincronizat

```json
{
  "entity_type": "quick_note",
  "entity_id": "0193a5c2-7f10-7c3a-9d2e-1a2b3c4d5e6f",
  "op": "upsert",
  "base_rev": 0,
  "payload": {
    "id": "0193a5c2-7f10-7c3a-9d2e-1a2b3c4d5e6f",
    "lecture_id": "0193a5c2-1111-7c3a-9d2e-1a2b3c4d5e6f",
    "recording_id": "0193a5c2-2222-7c3a-9d2e-1a2b3c4d5e6f",
    "timestamp_ms": 734500,
    "text": "De verificat formula pentru randament.",
    "input_mode": "text",
    "attachment_ids": [],
    "schema_version": 1,
    "created_at": "2026-11-24T10:15:00.000Z",
    "updated_at": "2026-11-24T10:15:00.000Z",
    "deleted_at": null,
    "origin": "user",
    "created_by_device_id": "0193a5c2-3333-7c3a-9d2e-1a2b3c4d5e6f",
    "updated_by_device_id": "0193a5c2-3333-7c3a-9d2e-1a2b3c4d5e6f",
    "tags": ["de-verificat"]
  }
}
```

## 17. Întrebări deschise pentru Faza 1

1. Se adoptă `lecture.held_at` ca dată locală sau UTC? **Decizie:** UTC în DB, afișare în fusul local.
2. Tag-urile rămân array JSON sau devin tabelă `tag` + join? **Decizie v1:** array JSON; migrare la tabelă doar dacă apare nevoia de rename global.
3. `quiz_attempt` se sincronizează? **Decizie:** da, pentru progres pe ambele dispozitive.
4. Se păstrează `text_full` în `transcript`? **Decizie:** da, derivat, pentru FTS; se recalculează din segmente.

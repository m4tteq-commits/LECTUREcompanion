# AI Studio v2 document sync

The synchronization envelope uses `contractVersion = 1`. Its `document` embeds the existing AI Studio v2 envelope. A completed remote job supplies the document UUID, authorized course, lecture, and requesting Android device. A document created in WinUI uses its existing local UUID. The paired Windows host registers an explicit recipient through `PUT /api/v1/ai/documents/{id}/share`. The server validates the course grant and lecture membership before binding the document to that recipient.

| Field | Meaning |
| --- | --- |
| `documentId`, `jobId`, `courseId`, `lectureId` | Stable identifiers checked against the queue and course grant |
| `documentVersion` | Local editor version, independent of the server revision |
| `snapshotSha256`, `snapshot`, `materials`, `plan` | Original SHA-256, source fragments and their exact text, locators, material revisions and hashes, generation coverage plan |
| `document`, `fields` | Existing v2 wire document with citation aliases and editor fields |
| `assessment`, `warnings`, `generationWarnings` | Local validator findings, claim classifications and provenance warnings |
| `academicStatus`, `canPrint` | Draft, review, blocked, or approved status and the local export decision |
| `pdf` | Optional name, size, page count, and SHA-256 for an eligible exported PDF |

A version packet carries `version_id`, `parent_id` for subsequent versions, the exact UTF-8 envelope as `payload`, and its `sha256`. Optional PDF bytes and their SHA-256 are committed atomically with the version. Current clients register the packet length and SHA-256 on `PUT .../{host|edit}/transfers/{version_id}`. The server returns the persisted offset and the maximum fragment size of 256 KiB. Clients upload to `PUT .../chunks/{offset}` and call `POST .../complete` after the last confirmed byte.

The server checks access on every operation. A duplicate fragment must match its stored bytes. Partial data remains outside the version history. Finalization checks the packet and payload hashes and the PDF's eligibility and hash, then returns an immutable revision. A repeated finalization returns the existing revision. The server clears completed staging bytes and retains the receipt metadata for two days. The AS-10C PUT routes remain available to older clients. PDF downloads use the protected version route and support ranges on the server.

Android sends a smaller version envelope with the same stable identifiers and an `edits` list of field keys and new text. The server verifies that each key exists in the underlying host document. The original source and validator records remain available in the ancestor revision. An edited Android version needs review. Windows imports it explicitly and runs the existing v2 validation and provenance invalidation rules before staging its own version.

The server orders revisions monotonically within each job. `GET .../versions?after=N` returns the next page. A late write is saved as a conflict and leaves the current revision in place. Android can explicitly select a branch by submitting a version whose `resolveAgainst` matches the current head. All parent links remain available.

The paired Windows AI Host publishes and reads through its existing completion permission. The paired Android owner reads through `ai:read` and edits through `ai:submit`. Both require an active course grant. PDF bytes stay in the document store and use the same access checks. The host supplies the academic assessment and approval. The server verifies transport and authorization.


## QA checkpoint

The validation record for the WinUI recipient dialog is in [AS-10C-H](../../reports/ai-studio/AS-10C-H_MANUAL_WINUI_DIALOG_ACCEPTANCE.md). The user reported a successful manual run. The matching publication is pending verification against the QA backend. The academic status remains `BLOCKED`.

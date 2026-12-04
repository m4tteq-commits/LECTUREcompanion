# ADR-0005 — Sincronizare offline-first cu revizii și copii de conflict

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Android și Windows trebuie să funcționeze independent, să creeze date offline și să sincronizeze prin ZimaOS fără pierderi. Un simplu „last write wins” poate ascunde conflicte și poate suprascrie notițe.

## Decizie

- ID-uri **UUIDv7** generate pe client.
- Fiecare entitate are `rev` incrementat de server și `updated_at`.
- Clientul păstrează `base_rev`; serverul respinge dacă nu corespunde.
- Feed global `change_seq`; clientul păstrează cursorul.
- `op_id` idempotent pentru fiecare operație (retenție 30 zile).
- Conflictul produce o **copie de conflict** explicită; serverul nu suprascrie silent.
- Ștergere logică + tombstone + coș 30 zile + purge controlat.
- Blob-uri imuabile, content-addressed, upload reluabil chunked.

## Motive

- Permite creare offline și sincronizare incrementală.
- Conflictul este vizibil și reversibil.
- Idempotența face retry-ul sigur.
- Tombstone-urile permit ștergerea propagată fără a pierde recuperarea.

## Consecințe

- Mai complex decât LWW; necesită teste de concurență.
- Copiile de conflict pot crea duplicate temporare; UI-ul trebuie să le explice.
- Feed-ul crește; necesită compactare după 90 zile.
- Ceasurile dispozitivelor nu sunt sursă de adevăr; `change_seq` este ordinea serverului.

## Alternative

1. **Last-write-wins** — respins: pierde modificări fără să spună.
2. **CRDT pentru toate entitățile** — respins: complexitate mare, beneficii limitate pentru texte simple.
3. **Sync prin fișiere/rsync** — respins: fără rezolvare de conflicte, fără tombstones.
4. **Firebase/Supabase** — interzis: cloud.

## Verificare

- Teste cu două clienți care modifică aceeași entitate.
- Test upload întrerupt + retry fără duplicate.
- Test ștergere + restaurare din coș.
- Test sync de la cursor 0 pe o bază goală.

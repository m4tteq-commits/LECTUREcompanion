# ADR-0008 — Contracte OpenAPI 3.1 + JSON Schema

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Android (Kotlin), Windows (C#) și serverul (C#) trebuie să folosească aceleași entități și rute. Fără o sursă unică, apar drift-uri greu de depistat.

## Decizie

- `shared/contracts/openapi/lecture-companion.v1.yaml` este sursa de adevăr pentru API.
- Schemele entităților sunt **JSON Schema 2020-12**, referite din OpenAPI.
- Exemplele din `shared/contracts/examples/` sunt validate în CI/local.
- Erorile urmează RFC 9457.
- Versionare `/api/v1` + `X-Protocol-Version`.
- Teste de contract compară modelele C#/Kotlin cu schemele (generate sau validate).
- Nu se editează manual documentația generată din OpenAPI.

## Motive

- Validare independentă de limbaj.
- Poate fi consumat de Android, Windows și server.
- Exemplele prind regresii de payload.
- Generarea de clienți este posibilă ulterior fără a schimba sursa.

## Consecințe

- Necesită un validator (Python `openapi-spec-validator` / `jsonschema` sau echivalent .NET).
- Schemele trebuie menținute sincron cu migrările.
- Generarea completă de clienți poate fi amânată; contract tests sunt obligatorii.
- Un câmp nou trebuie să fie opțional pentru compatibilitate.

## Alternative

1. **Modele partajate C#/Kotlin generate din cod** — respins: cuplare la un limbaj.
2. **Protobuf/gRPC** — respins: overhead pentru API simplu, debugging mai greu în LAN.
3. **Markdown manual** — respins: drift garantat.

## Verificare

- `py scripts/validate_contracts.py` în Faza 1.
- Test care respinge un exemplu invalid.
- Test care verifică toate rutele implementate față de OpenAPI.

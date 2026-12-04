# ADR-0006 — Captură audio: AAC ADTS segmentat + remux lossless M4A

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Înregistrările de curs pot dura 2–3 ore. O cădere a aplicației sau un `MediaRecorder` oprit brusc poate lăsa un MP4 fără `moov` și implicit un fișier nereprodus. Trebuie echilibru între fiabilitate, dimensiune și compatibilitate Windows.

## Decizie

- `AudioRecord` PCM 16-bit, mono, 48 kHz.
- `MediaCodec` AAC-LC, 96 kbps.
- Scriere în fișiere **ADTS AAC** segmentate, implicit 10 minute.
- Fiecare segment este finalizat independent; metadatele și SHA-256 se scriu în Room.
- La oprire, segmentele sunt remuxate **lossless** în M4A cu `MediaExtractor` + `MediaMuxer` pentru redare pe Windows.
- Originalul ADTS este păstrat; M4A este derivat.
- Recuperarea la pornire scanează segmentele și păstrează ultimul frame complet.

## Motive

- ADTS nu are nevoie de un atom final; fișierul parțial rămâne decodabil.
- Segmentarea limitează pierderea la cel mult segmentul curent.
- Remux-ul este lossless și rapid, fără re-encode.
- M4A/AAC este redat nativ pe Windows, fără codec suplimentar.
- Formatul este eficient pentru voce (96 kbps mono).

## Consecințe

- Trebuie implementat un writer ADTS (header de 7 bytes per frame) și numărarea frame-urilor.
- Playerul Android și Windows folosesc derivatele M4A; ADTS rămâne arhivă.
- Segmentarea introduce mici discontinuități la graniță; se documentează și se testează.
- Nu se poate garanta recuperarea audio-ului nescris pe disc (limitare fizică).

## Alternative

1. **MediaRecorder MP4 single-file** — respins: risc de fișier corupt la crash.
2. **WAV/PCM** — respins: 300+ MB/oră, sync și stocare costisitoare.
3. **Ogg/Opus** — bun pentru dimensiune, dar playback Windows necesită codec suplimentar.
4. **fMP4** — complex de implementat corect cu MediaMuxer; câștig mic față de ADTS.

## Verificare

- Test 2 h și 3 h pe telefon real.
- `kill -9` în timpul înregistrării → segmentul anterior este redabil; `.part` recuperat.
- Remux M4A redat pe Windows și Android.
- Checksum-uri corecte după copiere.
- Continuitate: fără gap > 50 ms la graniță; durata totală coerentă.
- Remux lossless: PCM hash identic între ADTS și M4A.
- Detalii complete: [ANDROID_RECORDING.md](../ANDROID_RECORDING.md).

# ADR-0016 — Asistent vocal local și scheduler de resurse

- **Status:** Acceptat cu limitări de mediu
- **Data:** 2026-12-03
- **Context:** Faza 7 cere voce locală (Whisper + VAD + Qwen + Piper), fără cloud,
  pe un laptop cu RTX 2060 6 GB și 16 GB RAM. Engine-ul existent are un singur
  worker pentru joburi lungi și nu avea o politică pentru cereri interactive
  concurente.

## Decizie

1. **Push-to-talk implicit.** Microfonul este deschis doar pentru un tur, la o
   acțiune explicită. Hands-free este opțional și oprește turul după liniște.
   Nu există ascultare permanentă și nici wake-word obligatoriu.
2. **Un singur pipeline vocal.** ASR refolosește `WhisperTranscriber` prin
   `VoiceAsr`; LLM refolosește `ChatGenerator` și `ChatService`. Nu se creează
   un al doilea motor ASR/LLM.
3. **TTS opțional.** `PiperSpeechSynthesizer` rulează un binar local și o voce
   românească. Dacă lipsesc, răspunsul rămâne în text și UI-ul spune explicit;
   nu se simulează vorbirea.
4. **`ModelScheduler` serialiează munca grea.** Worker-ul de joburi, chat-ul
   interactiv și ASR-ul vocal achiziționează același semafor. Un al doilea model
   nu este încărcat peste primul; cererile așteaptă în loc să concureze pentru
   VRAM/RAM.
5. **Întreruperea redării.** `StopSpeakingAsync` anulează tokenul de sinteză și
   redare, oprește dispozitivul și readuce starea la `Idle`. Textul răspunsului
   rămâne în conversație.
6. **Fără LAN.** Engine-ul rămâne pe `127.0.0.1`, cu cheie DPAPI. Un API AI
   pentru rețea nu este implementat.

## Motive

- Un singur model în memorie este limita reală pe 6 GB VRAM / 16 GB RAM.
- Refolosirea engine-ului evită duplicate și păstrează contractele Fazelor 5–6.
- Textul răspunsului este sursa de adevăr; TTS este doar o ieșire opțională.
- Push-to-talk este varianta cu cel mai mic risc de confidențialitate.

## Consecințe

- Cererile interactive pot aștepta un job de transcriere; UI-ul afișează starea.
- Fără Piper/VAD real, integrarea completă nu poate fi validată pe voce naturală.
- `IMicrophoneCapture` permite înlocuirea detectorului de energie cu Silero VAD
  fără a schimba `VoiceAssistantService`.
- Barge-in prin voce rămâne dezactivat implicit; oprirea explicită este testată.

## Alternative respinse

1. **Al doilea proces ASR/TTS** — dublează modelele și memoria.
2. **Cloud STT/TTS** — interzis de cerințele de confidențialitate.
3. **Ascultare permanentă + wake-word** — risc și consum inutil.
4. **TTS obligatoriu** — ar bloca asistentul când Piper nu este instalat.
5. **Expunere LAN** — schimbă modelul de securitate; necesită ADR separat.

## Verificare

- `Phase7VoiceTests`: conversație vocală, întreruperea redării, microfon ocupat,
  lipsa pornirii automate, transcriere incertă, TTS absent, serializarea
  scheduler-ului și pornirea/oprirea reală a engine-ului.
- `reports/PHASE_07_REPORT.md` documentează ce a fost măsurat real și ce nu.

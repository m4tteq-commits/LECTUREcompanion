# Asistent vocal local

> Faza 7. Vocea folosește numai componente locale: Whisper (ASR), Qwen2.5 (LLM)
> prin engine-ul existent și, opțional, Piper (TTS). Nu există cloud, wake-word
> obligatoriu și nicio ascultare permanentă.

## 1. Flux

1. Utilizatorul apasă și ține butonul **Ține apăsat pentru a vorbi**
   (push-to-talk).
2. Microfonul este deschis doar pentru acea înregistrare. Nivelul audio este
   afișat, iar starea „Ascult…” este vizibilă.
3. La eliberare, clipul WAV (16 kHz mono) este trimis la
   `POST /v1/asr/voice`; engine-ul folosește `WhisperTranscriber` și șterge
   fișierul temporar după procesare.
4. Textul recunoscut este afișat. Dacă încrederea este sub prag sau Whisper
   marchează segmentul incert, asistentul cere reformularea și nu inventează o
   comandă.
5. Întrebarea trece prin `ChatService` (RAG + LLM local) și primește răspuns cu
   citări, sau refuz explicit dacă nu există dovezi.
6. Dacă Piper este disponibil, răspunsul este sintetizat și redat. Altfel textul
   rămâne vizibil, cu mesajul „Piper nu este instalat”.

## 2. Hands-free

- Modul hands-free este opțional (`VoiceHandsFree`).
- Microfonul este tot deschis doar pentru un tur: un control local de energie
  oprește înregistrarea după ~1,6 s de liniște și trimite clipul automat.
- Indicatorul de microfon și starea sunt afișate în pagină.
- Butonul de oprire a redării este întotdeauna disponibil cât timp vorbește
  asistentul; `StopSpeakingAsync` anulează tokenul, oprește dispozitivul și
  readuce starea la `Idle`.

## 3. Componente

| Rol | Interfață | Implementare Windows | Observații |
|---|---|---|---|
| Captură | `IMicrophoneCapture` | `WaveInMicrophoneCapture` (NAudio) | deschis doar în timpul turului |
| ASR | `ILocalAiClient.TranscribeVoiceAsync` | engine `/v1/asr/voice` | refolosește Whisper existent |
| LLM | `IChatService` | `ChatService` + `/v1/chat/answer` | RAG + citări |
| TTS | `ISpeechSynthesizer` | `PiperSpeechSynthesizer` | opțional; binar + voce |
| Redare | `IAudioPlayback` | `WaveOutPlayback` (NAudio) | întreruptibilă |
| Orchestrare | `IVoiceAssistantService` | `VoiceAssistantService` | stare, TTS, erori |

## 4. Piper (TTS)

Piper nu este inclus în repository. Pentru voce română:

1. instalați `piper.exe` (sau indicați calea în **Setări → voce**);
2. descărcați o voce românească `.onnx` + `.onnx.json`;
3. puneți fișierele în `%LOCALAPPDATA%\LectureCompanion\voices\ro_RO\...`.

Pentru vocea `ro_RO/mihai/medium`, folosește o versiune Piper compatibilă cu configurația modelului. În verificarea Fazei 8, binarul nativ vechi a respins un fonem din configurație. Executabilul din pachetul Python `piper-tts`, configurat explicit ca `PiperExecutablePath`, a sintetizat text românesc trimis în UTF-8.

`PiperSpeechSynthesizer` caută:

- calea explicită din `PiperExecutablePath`;
- `piper.exe` lângă aplicație sau în rădăcina AI;
- `piper.exe` în `PATH`;
- modelul `.onnx` în directorul vocii sau oriunde sub `voices/`.

Dacă oricare lipsește, `TtsAvailable` este `false`, iar asistentul nu pretinde că
a vorbit. Nu se descarcă nimic automat.

## 5. Setări

- `VoiceHandsFree` — oprire automată la liniște.
- `VoiceVolume` — volum 0..1 pentru redare.
- `VoiceBargeIn` — rezervat pentru întreruperea prin voce; fluxul sigur este
  butonul explicit de oprire.
- `TtsVoice` — numele vocii, ex. `ro_RO/mihai/medium`.
- `PiperExecutablePath` — cale opțională către `piper.exe`.

Setările sunt salvate local în `settings.json`; nu conțin chei sau tokenuri.

## 6. Gestionarea erorilor

| Situație | Comportament |
|---|---|
| Microfon ocupat | `VoiceBusyException`, mesaj clar, fără înregistrare |
| Microfon indisponibil | `VoiceUnavailableException`, stare `Error` |
| Nimic înregistrat | tur gol, textul rămâne în istoric |
| ASR incert | cere reformularea, nu execută comenzi |
| Engine oprit | eroare explicită; se poate porni din pagina AI |
| Piper absent | răspunsul rămâne în text, `TtsPlayed=false` |
| Redare întreruptă | `OperationCanceledException` tratat, stare `Idle` |
| Comandă ambiguă | cere reformulare (ROMÂNĂ) |
| Acțiune care schimbă date | dialog de confirmare obligatoriu |

## 7. Comenzi contextuale

`AppCommandService` recunoaște intenții românești simple:

- deschide lecția / caută în materie;
- mergi la minutul `2:30` / capitolul 3;
- explică secțiunea / rezumă documentul;
- compară între cursuri;
- creează o notiță (cu confirmare);
- șterge o notiță (cu confirmare și țintă explicită);
- pornește un quiz (cu confirmare).

Comenzile care modifică date nu se execută niciodată fără confirmare. O comandă
nerecunoscută nu este ghicită: utilizatorul primește un mesaj de reformulare.

## 8. Confidențialitate

- Microfonul este deschis doar la cerere explicită.
- Clipul audio este șters după ASR (`DeleteAfter=true`).
- Conversațiile vocale sunt salvate în aceeași bază locală ca textul.
- Nu există wake-word, ascultare în fundal sau telemetrie.
- Engine-ul rămâne pe loopback; vezi `docs/LOCAL_NETWORK_AI.md`.

## 9. Limitări și stare reală

- **Nu s-au putut valida cu asset-uri reale** Silero VAD, Piper și o voce
  românească: în mediu nu există binarul Piper, vocea `.onnx` și modelul VAD.
  Testele folosesc implementări false pentru microfon/TTS/redare și verifică
  orchestrarea, întreruperea, microfonul ocupat și lipsa TTS.
- Detecția de liniște implementată este pe energie (NAudio), nu Silero VAD.
  Silero rămâne o îmbunătățire viitoare; interfața `IMicrophoneCapture` permite
  înlocuirea fără a schimba serviciul.
- ASR real folosește Whisper small (instalat); calitatea pe voce naturală depinde
  de microfon și limbă.
- Barge-in prin voce nu este activat implicit; oprirea explicită este testată.
- Total voice response (ASR + LLM + TTS) nu poate fi măsurat fără Piper; vezi
  benchmark-ul parțial din `reports/PHASE_07_REPORT.md`.

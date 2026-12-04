# ADR-0007 — Engine AI local separat, pe ASUS A15

- **Status:** Propus — revizuit în runda PHASE_00_REVIEW
- **Data:** 2026-11-24
- **Context:** Inferența ASR/LLM/TTS trebuie să ruleze pe laptopul Windows, cu 6 GB VRAM, fără cloud. Un proces UI care încarcă modele este fragil și greu de testat. Xiaomi 14 este dispozitivul de captură, iar ZimaOS este server de sync/stocare, fără GPU.

## Decizie

- **ASUS TUF Gaming A15 FA506IV** (Ryzen 7 4800H, RTX 2060 6 GB, 16 GB RAM) este **stația principală de inferență AI**.
- **Xiaomi 14** este dispozitiv de captură, notițe și consultare; nu rulează LLM/ASR greu.
- **ZimaOS** nu rulează modele AI; doar sync, stocare și backup.
- Proces separat `LectureCompanion.LocalAI`, host .NET 10, API loopback `127.0.0.1:8765`.
- Autentificare cu `X-Engine-Key`, stocată prin DPAPI.
- Adaptere independente:
  - ASR: Whisper.net / whisper.cpp (MIT);
  - LLM: LLamaSharp / llama.cpp (MIT);
  - TTS: Piper (MIT) + voce `ro_RO/mihai/medium` (date CC0);
  - VAD: Silero ONNX (MIT);
  - embeddings: bge-m3 (Echilibrat/Calitate) sau multilingual-e5-small (Eficient) (MIT).
- Profile:
  - **Eficient:** whisper-small + Qwen2.5-3B Q4_K_M + e5-small;
  - **Echilibrat:** whisper-large-v3-turbo + Qwen2.5-7B Q4_K_M + bge-m3;
  - **Calitate:** whisper-large-v3 + Qwen2.5-14B Q4_K_M (fallback 7B Q6_K) + bge-m3.
- Coadă persistentă SQLite, joburi reluabile, un model greu încărcat odată.
- Catalog de modele allowlisted, cu hash, licență, dimensiune; instalare doar cu consimțământ.
- Fără expunere LAN implicit; Android poate accesa opțional după activare explicită (Faza 7).
- Fără API-uri AI cloud, fără telemetrie, fără fallback extern.

## Motive

- Izolează crash-urile și memoria modelelor de UI.
- Permite testarea pipeline-ului independent.
- Schimbarea modelului/runtime-ului nu cere rebuild UI.
- .NET evită un al doilea runtime (Python) în producție.
- 6 GB VRAM impun un singur model greu încărcat și fallback CPU.

## Consecințe

- Necesită comunicare HTTP locală și versionare a API-ului engine-ului.
- Binarele native (CUDA/CPU) trebuie livrate/testate separat; driverul 621.24 / CUDA 13.5 cere verificare.
- Modelele mari nu intră în repo; descărcarea este un flux separat.
- Engine-ul trebuie să valideze căile primite; nu acceptă URL-uri externe.
- Performanța nu este promisă; se măsoară în Faza 5. Profilul Calitate poate fi marcat „experimental” dacă 14B nu este fezabil.

## Alternative

1. **Python sidecar (faster-whisper + llama-cpp-python)** — respins pentru v1: packaging și actualizări fragile; rămâne alternativă de benchmark.
2. **Ollama** — respins: serviciu extern, control limitat al licențelor și memoriei.
3. **Inferență în UI** — respins: fragil.
4. **AI pe ZimaOS** — interzis: serverul nu are GPU și nu este proiectat pentru inferență.
5. **AI pe Xiaomi 14** — respins pentru funcțiile principale: consum, memorie, lipsă de modele locale adecvate; captura rămâne prioritatea.

## Verificare

- Faza 5: `GET /v1/health`, job ASR cu fixture, job LLM, reluare după restart.
- Benchmark RAM/VRAM și fallback CPU; raportare reală, fără promisiuni.
- Test că engine-ul nu face request-uri externe.
- Test că Android nu blochează captura când laptopul este offline.

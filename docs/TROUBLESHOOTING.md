# Depanare

| Simptom | Ce verifici |
|---|---|
| Captura se oprește când se blochează ecranul | Permisiunea de microfon, notificarea serviciului, setările HyperOS, bateria și spațiul liber. Verifică mai întâi dacă lecția este marcată ca întreruptă și dacă segmentele au fost recuperate. [Checklist Xiaomi](XIAOMI14_HYPEROS_CHECKLIST.md) |
| APK-ul de test este refuzat la actualizare | Verifică versiunea Android, cheia folosită de instalarea precedentă și permisiunea pentru sursa APK. Păstrează aplicația existentă dacă mai are înregistrări nesincronizate. |
| Serverul merge local, dar telefonul nu se conectează | Verifică `LC_BIND_ADDRESS`, LAN-ul sau VPN-ul, adresa și portul. Compară `LC_TLS_HOST` și pin-ul CA intermediate cu configurația clienților. Pe server verifică `docker compose ps` și `/readyz`. [Configurare ZimaOS](SETUP_ZIMAOS.md) |
| Asocierea rămâne în așteptare | Verifică aprobarea codului pe server și apoi apasă **Verifică aprobarea** în client. Dacă a expirat, creează un cod nou. |
| Sincronizarea rămâne în coadă | Verifică spațiul pe client și server și eventualele conflicte. După reconectare, încearcă o sincronizare manuală și verifică starea înainte de a șterge copia locală. |
| Motorul AI sau un job nu pornește | Verifică spațiul liber, modelul aprobat și directorul AI configurat. Reîncearcă cu profilul Eficient dacă memoria este insuficientă. [Motorul local](LOCAL_AI_ENGINE.md#10-pornire-și-depanare) |
| Vocea este recunoscută, dar răspunsul nu se aude | Verifică dispozitivul de ieșire, volumul, executabilul Piper și fișierele vocii românești. Testează cu push-to-talk înainte să activezi hands-free. [Ghid Piper](VOICE_ASSISTANT.md#4-piper-tts) |
| Asistentul refuză o întrebare despre curs | Verifică materia sau lecția selectată, reconstruiește indexul și încearcă o formulare apropiată de transcript. PDF-urile scanate au nevoie de text extras înainte să poată fi căutate. |

Pe Windows, verifică dispozitivele implicite de intrare și ieșire în **Setări → Sistem → Sunet**. Un adaptor de căști cu volum redus poate face răspunsul greu de auzit. Pentru vocea românească Mihai, folosește executabilul din `piper-tts` 1.8.0 și stabilește calea în **Setări → Voce**. Modelul Silero este detectat în `models/silero-vad/silero_vad.onnx` din directorul aplicației sau din `LocalAI`, dacă este instalat. Oprirea la liniște necesită activarea opțiunii hands-free.

Detecția DLL-urilor CUDA indică răspunsul detectorului de hardware. Pentru a confirma execuția pe GPU, verifică în jurnalul llama.cpp numărul de layere mutate pe CUDA și alocarea VRAM în `nvidia-smi`. Pe RTX 2060, testul Fazei 8 a arătat activitate reală pe GPU, deși câmpul `runtime` al răspunsului a rămas `CPU` când citirea VRAM per proces era indisponibilă. Fallback-ul CPU a fost verificat separat. [Raportul de acceptare](../reports/PHASE_08_FINAL_ACCEPTANCE.md)

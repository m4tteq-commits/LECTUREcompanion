# Ghid de utilizare

Candidatul remediat 0.8.0 se află în `release/phase8/remediation/`. Verifică hash-ul fișierului pe care îl instalezi față de manifestul din același director. [Starea candidatului](../reports/PHASE_08_REMEDIATION.md)

## Instalare și asociere

- **Android 14 sau mai nou.** Pentru candidatul remediat folosește `LectureCompanion-Android-0.8.0-release.apk`. APK-ul Debug din directorul de livrare inițial rămâne util pentru testare.
- **Windows 11 x64.** Rulează `LectureCompanion-Windows-0.8.0-x64-setup.exe`. Installerul rulează pentru utilizatorul curent și include runtime-urile .NET și Windows App SDK. Închide aplicația înainte de actualizare și rulează noul installer în același director. Dezinstalarea din **Aplicații instalate** elimină programul. Biblioteca și setările rămân în `%LOCALAPPDATA%\LectureCompanion`, iar fișierele media pot fi într-un director personalizat.
- **ZimaOS.** Configurează Compose, TLS și pin-ul înainte de asociere, apoi creează și aprobă câte un cod pentru fiecare dispozitiv. În ambele aplicații deschide **Sincronizare**, introdu adresa HTTPS și pin-ul, apoi verifică aprobarea. [Instalare și asociere](SETUP_ZIMAOS.md#6-asociere-dispozitiv)

## Verificarea pachetelor și actualizarea

- APK-ul Release candidat are o cheie dedicată. Android refuză înlocuirea directă a instalării Debug cu această semnătură. Păstrează aplicația Debug până verifici backupul sau sincronizarea datelor locale pe care vrei să le păstrezi. O actualizare ulterioară Release trebuie semnată cu aceeași cheie.
- Installerul Windows remediat este destinat distribuției personale. Windows poate afișa „Editor necunoscut” sau un avertisment SmartScreen. Verifică sursa și SHA-256 înainte de pornire. Pentru actualizare, închide aplicația și motorul AI și rulează installerul în același cont și același director.

- Compară rezultatul `Get-FileHash -Algorithm SHA256 <fișier>` cu valoarea din `SHA256SUMS.txt` pentru APK, installerul Windows și arhiva ZimaOS. Un hash confirmă că fișierul coincide cu manifestul primit. Pentru origine, obține pachetul și manifestul dintr-o sursă de încredere.
- Android acceptă actualizarea când identificatorul aplicației și cheia de semnare sunt compatibile, iar `versionCode` permite actualizarea. Dezinstalarea șterge datele private ale aplicației.
- După actualizarea Windows, verifică o lecție existentă, fișierul audio și modelele. Installerul are statutul Authenticode `NotSigned`.

## De la captură la materiale de studiu

1. Creează sau selectează o materie pe Android. Verifică acordul pentru înregistrare și pornește captura. Folosește notițele și marcajele pentru momentele la care vrei să revii.
2. Oprește captura și verifică lecția în bibliotecă. Când ZimaOS este disponibil, verifică în **Sincronizare** dacă transferul s-a terminat. Înregistrarea și elementele din coadă sunt disponibile local când conexiunea cade.
3. Pe Windows sincronizează, deschide lecția și verifică audio, notițele și marcajele. Poți și importa un fișier audio local.
4. În **AI local**, alege profilul și aprobă instalarea modelelor. Din lecție pornește transcrierea și corectează pasajele incerte înainte să generezi lecția structurată. Modelele instalate procesează local. [Modele și cerințe](AI_MODELS.md)
5. În **Studiu** generează flashcards și quiz-uri. Poți edita lecția și exporta separat un PDF. În **Asistent** alege o materie sau lecție, întreabă despre curs și deschide citările ca să verifici fragmentul. Asistentul vocal păstrează răspunsul în text dacă Piper lipsește. [Studio](STUDY_STUDIO.md) · [Asistent vocal](VOICE_ASSISTANT.md)

În candidatul remediat, sincronizează Windows după ce ai încheiat transcrierea, generarea lecției sau exportul PDF. Apoi sincronizează Android și deschide **Materiale sincronizate** în detaliile lecției. Poți consulta transcrierea editată, lecțiile AI, flashcards, quiz-urile, rezultatele și PDF-urile descărcate și fără conexiune. Generarea, editarea și evaluarea rămân pe Windows. Istoricul chatului rămâne local pe Windows.

Pentru AI local, Qwen folosește CUDA când driverul, runtime-ul și bugetul VRAM permit, cu fallback la CPU. Whisper folosește implicit CPU. În Asistent, întreruperea audio păstrează răspunsul în text și înregistrează starea de redare întreruptă.

# Checklist de acceptare

**Faza 8 ACCEPTATĂ. Release 0.8.0 ACCEPTAT pentru utilizare personală la 6 decembrie 2026**, cu limitările documentate. Pașii de mai jos rămân referință pentru reproducerea verificărilor. [Decizia de acceptare](../reports/PHASE_08_FINAL_ACCEPTANCE.md)

Folosește o materie și materiale fictive. Notează modelul dispozitivului, versiunile, ora, rezultatul și orice eroare.

Captura de 2:01:05 pe Xiaomi 14 a trecut cu ecranul predominant stins. Utilizatorul a confirmat nouă aprinderi intenționate pentru a verifica ora. Pentru orice probă lungă ulterioară, notează interacțiunile, evoluția segmentelor și durata audio decodată. Pentru runda de sincronizare folosește un stack izolat, note și marcaje în ambele sensuri și SHA-256 pe blobul original și pe copia descărcată. Exportul unui fișier din Windows este o verificare de export. [Raportul de acceptare](../reports/PHASE_08_FINAL_ACCEPTANCE.md)

1. Instalează APK-ul pe Xiaomi 14. Înregistrează un curs de probă în română, adaugă două notițe și trei marcaje, repetă pauza și reluarea, apoi verifică salvarea și timestamp-urile. Repetă cu ecranul blocat timp de 2–3 ore. Testează separat un apel, microfonul ocupat și spațiul redus conform [checklistului HyperOS](XIAOMI14_HYPEROS_CHECKLIST.md).
2. Într-un mediu de test ZimaOS, asociază telefonul și Windows. Oprește temporar conexiunea în timpul transferului, adaugă o notiță offline, reconectează și verifică reluarea. Pe Windows deschide audio și compară SHA-256 cu sursa. Verifică funcționarea după restartul stack-ului și revocă numai un dispozitiv de test.
3. Pe Windows pornește ASR în română. Verifică timestamp-urile la început, la mijloc și la final. Editează transcriptul și generează lecția, flashcards și quiz. Verifică proveniența și persistența după repornire. Repetă pe CPU și, dacă runtime-ul CUDA este disponibil, măsoară VRAM și viteza pe RTX 2060.
4. În Asistent întreabă ceva din probă și verifică citarea la timestamp. Întreabă ceva absent și verifică refuzul. Pentru voce folosește push-to-talk cu microfon real și Piper, verifică oprirea redării și confirmarea înainte de modificare. Repetă cu accesul extern oprit pentru verificarea procesării locale.
5. Editează lecția și exportă un PDF lung cu formule, tabele și diacritice. Verifică paginarea, cuprinsul și câteva pagini în cititor. În candidatul remediat verifică transcrierea, lecția AI, flashcards, quiz-ul, rezultatul și PDF-ul în **Materiale sincronizate** pe Android. Compară SHA-256 pe fiecare fișier. După o editare offline, verifică transferul unei singure revizii și ambele opțiuni pentru un conflict.
6. Într-o instalare izolată, fă backup și restore conform [ghidului](BACKUP_RESTORE.md). Verifică dumpul, manifestul, fișierele și totalurile. Pe Windows verifică actualizarea fără pierderea bibliotecii și apoi dezinstalarea programului cu datele păstrate.
7. Calculează SHA-256 pentru cele trei pachete din `release/phase8/`. Verifică certificatul APK și statutul Authenticode al installerului. Revizuiește alertele pe imaginile ZimaOS și acoperirea scanării Android înainte de acceptare.

Manifestul release-ului acceptat se află în `release/phase8/remediation/`. [Probe și limitări](../reports/PHASE_08_REMEDIATION.md)

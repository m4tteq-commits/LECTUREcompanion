# Mesaje gata de trimis agentului AI de coding

Folosește aceste mesaje în ordine, în același workspace/repository. Agentul trebuie să poată citi fișierele din arhiva extrasă. Nu trimite două faze în aceeași solicitare.

## Înainte de Faza 0 — pornirea proiectului

```text
Citește integral README.md, MASTER_SPEC.md și EXECUTION_RULES.md. Apoi citește prompts/PHASE_00_ARCHITECTURE.md și execută exclusiv Faza 0. Nu începe Faza 1 sau alte faze. Lucrează în repository-ul deschis, păstrează toate deciziile și documentele în proiect, verifică mediul disponibil și raportează ce ai putut valida efectiv. La final oprește-te și așteaptă instrucțiunea mea pentru faza următoare.
```

## Faza 1 — Fundația

```text
Aprob rezultatele Fazei 0. Continuăm în același repository. Recitește EXECUTION_RULES.md și documentele de arhitectură create în Faza 0. Citește prompts/PHASE_01_FOUNDATION.md și execută exclusiv Faza 1. Construiește fundația repository-ului și shell-urile native, fără să începi funcționalitățile fazelor următoare. Rulează build-urile și testele disponibile, actualizează PHASE_TRACKER.md și prezintă raportul complet. Oprește-te după Faza 1.
```

## Faza 2 — Android Capture

```text
Aprob Faza 1. Citește prompts/PHASE_02_ANDROID_CAPTURE.md și implementează exclusiv Faza 2: aplicația Android pentru Xiaomi 14, cu înregistrare audio nativă fiabilă, foreground service, salvare locală, notițe rapide și bookmarks cu timestamp. Nu începe sincronizarea completă sau AI-ul. Testează ce poate fi testat în mediul actual și pregătește separat checklist-ul pentru Xiaomi 14/HyperOS real. Actualizează documentația și PHASE_TRACKER.md. Oprește-te după Faza 2.
```

## Faza 3 — ZimaOS Sync

```text
Aprob Faza 2. Citește prompts/PHASE_03_ZIMA_SYNC.md și implementează exclusiv Faza 3: serviciul self-hosted pe ZimaOS, asocierea securizată a dispozitivelor și sincronizarea offline-first, reluabilă, cu checksum. Folosește 192.168.1.134 doar ca valoare inițială configurabilă, nu o hardcoda. Nu începe workspace-ul Windows sau procesarea AI. Testează transferul și comportamentul când serverul este offline, actualizează PHASE_TRACKER.md și oprește-te.
```

## Faza 4 — Windows Workspace

```text
Aprob Faza 3. Citește prompts/PHASE_04_WINDOWS_WORKSPACE.md și implementează exclusiv Faza 4: aplicația nativă Windows 11, biblioteca de cursuri, materiile, importul audio/atașamentelor, playerul cu bookmarks și integrarea cu sincronizarea ZimaOS. Nu integra încă modelele AI, PDF-ul avansat sau chat-ul vocal. Rulează build/teste, verifică primirea unei înregistrări de pe Android prin ZimaOS, actualizează trackerul și oprește-te.
```

## Faza 5 — AI local

```text
Aprob Faza 4. Citește prompts/PHASE_05_LOCAL_AI.md și implementează exclusiv Faza 5: Local AI Engine, manager de modele și pipeline offline ASR în română, transcript cu timestamp-uri, coadă persistentă și generare structurată de lecții cu LLM local. Optimizează pentru Ryzen 7 4800H, RTX 2060 6 GB VRAM și aproximativ 16 GB RAM. Nu folosi cloud și nu descărca modele fără acordul meu. Nu începe PDF-ul avansat sau asistentul vocal. Raportează modelele testate și performanța măsurată, actualizează trackerul și oprește-te.
```

## Faza 6 — Studio de învățare și PDF

```text
Aprob Faza 5. Citește prompts/PHASE_06_STUDY_STUDIO_PDF.md și implementează exclusiv Faza 6: editorul de lecții, versionarea, flashcards, repetarea spațiată, quiz-urile, task-urile și generatorul PDF offline cu trei șabloane. Verifică în special diacriticele românești, formulele, tabelele, paginarea și faptul că PDF-ul reflectă ultima versiune editată. Nu începe RAG sau voce. Actualizează trackerul și oprește-te.
```

## Faza 7 — RAG și asistent vocal

```text
Aprob Faza 6. Citește prompts/PHASE_07_RAG_VOICE.md și implementează exclusiv Faza 7: indexarea locală, căutarea semantică/full-text, RAG cu surse verificabile, chat contextual și asistent vocal local ASR + LLM + TTS. Push-to-talk trebuie să fie modul implicit; microfonul nu trebuie pornit automat. Comenzile care modifică date necesită confirmare. Accesul Android la AI-ul laptopului trebuie să fie opțional și autentificat. Nu folosi servicii cloud. Rulează testele și actualizează trackerul. Oprește-te.
```

## Faza 8 — Stabilizare și livrare

```text
Aprob Faza 7. Citește prompts/PHASE_08_HARDENING_RELEASE.md și execută exclusiv Faza 8: audit funcțional, teste end-to-end, securitate, verificarea traficului de rețea, optimizare, backup/restore și pachete instalabile Android, Windows și ZimaOS. Nu declara testat ceva ce nu ai rulat pe hardware real. Dacă Xiaomi 14 sau laptopul RTX 2060 nu sunt disponibile, pregătește instrucțiunile exacte pentru testarea mea. Actualizează toate documentele și PHASE_TRACKER.md și prezintă raportul final. Oprește-te pentru revizia mea.
```

## Mesaj de corectare — folosește-l dacă faza nu trece verificarea

```text
Nu trece la faza următoare. Rezolvă problemele identificate în raportul ultimei faze, fără să elimini funcționalități existente și fără să ascunzi testele eșuate. Reproduce problema, implementează remedierea, rulează din nou testele relevante și actualizează documentația și PHASE_TRACKER.md. Raportează exact ce s-a schimbat și oprește-te după remediere.
```

## Mesaj pentru o sesiune nouă sau pierderea contextului

```text
Înainte de orice modificare, citește README.md, MASTER_SPEC.md, EXECUTION_RULES.md, PHASE_TRACKER.md, ultimul raport de fază și templates/HANDOFF_TEMPLATE.md. Inspectează repository-ul și starea Git. Nu repeta implementări deja existente și nu reseta proiectul. Continuă doar faza explicit autorizată de mine. Dacă nu este clară faza autorizată, oprește-te și cere clarificare.
```

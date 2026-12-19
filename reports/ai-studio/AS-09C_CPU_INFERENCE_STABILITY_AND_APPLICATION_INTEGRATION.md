# AS-09C — CPU Inference Stability & Application Integration

**Data · 15 decembrie 2026**
**Statut academic · BLOCKED**

**Verdict tehnic · PASS WITH WARNINGS**

Toate cele trei scenarii au produs în final documente prin traseul standard AI Studio v2, cu salvare și redeschidere după restart. Prima încercare a cazului de calcul a fost anulată de termenul clientului de test. Niciun draft nu a fost aprobat academic.

| Scenariu | Job total | Inferență cumulată | TTFT primul apel | Fragmente/s | RAM vârf proces | Oprire apeluri |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Concept, energia și viteza | 197,11 s | 191,80 s | 63,12 s | 1,86 | 2.350,8 MiB | 2 EOS |
| Calcul, reluare pe același snapshot | 414,58 s | 409,16 s | 60,79 s | 2,20 | 2.379,9 MiB | 4 EOS |
| Material sintetic, circuitul apei | 188,51 s | 184,36 s | 64,35 s | 1,58 | 2.469,5 MiB | 2 EOS |
| **Media cazurilor complete** | **266,73 s** | **261,78 s** | **62,76 s** | **1,88** | | |

TTFT este timpul până la primul fragment din prima unitate a jobului, după încărcarea modelului. Debitul folosește timpul nativ cumulat, inclusiv prefill și apelurile suplimentare de reparare a rezultatului. Opt apeluri din rezultatele complete s-au oprit la EOS `151645`. Probele anulate au fost contabilizate separat, fără răspuns prezentat ca fiind complet. Vârful cgroup pentru repetarea calculului a fost ≈2,42 GiB și, după oprire, consumul cgroup a scăzut la ≈105 MiB. Niciun container din probele finale nu a fost omorât de OOM.

### Rezultatul calculului și limita validatorului

Controlul independent al operației este `Ec = 2 kg × (3 m/s)² / 2 = 9 J`. Documentul include același rezultat și aceleași unități în explicația de capitol. Generatorul a respins propunerea de exemplu tipizat de două ori, cu o încercare de reparare. Rezultatul păstrează avertismentul `example_unmarked_hypothesis`, iar lista de exemple tipizate este goală. Cele patru apeluri au atins EOS, deci această respingere ține de conținutul exemplului.

Explicația de capitol include și afirmația „energia cinetice și energia potențială sunt egale (Ec = Ep)”, formula energiei potențiale și valoarea gravitațională, toate în afara transcrierii. Formula potențialului poate fi corectă în contextul potrivit, dar citarea S1 nu susține introducerea acestor afirmații. Validatorul a păstrat avertismentele de verificare umană și nu a produs un blocaj automat pentru pasajele respective. Este o limită semantică observată în această probă. Documentul a rămas draft neaprobat și `CanPrint=false`. Regulile academice rămân cele acceptate anterior.

- [Rezultat conceptual](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/concept.json), [rezultat de calcul](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/calcul-repeat.json), [rezultat pe material sintetic](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/sursa.json)
- [Execuția reluării](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/standard-repeat.log), [logul engine-ului la reluare](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/standard-repeat-engine.log), [măsurători brute și agregate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/measurements.json), [starea containerelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/final-server-state.log)

## EOS și stabilitate

Repetarea promptului liber a rulat la contextul de 2.048 și cu plafon de 128. Observatorul a numărat 78 fragmente vizibile și 79 eșantionări, ultima fiind EOS `151645` (`<|im_end|>`), identificat și în metadata GGUF. Încărcarea a durat 3,654 s, TTFT a fost 9,096 s, iar generarea a durat 20,099 s. Debitul măsurat este ≈3,88 fragmente/s per total și ≈7,00 fragmente/s după prima bucată de text. Numărul de fragmente este un proxy pentru debitul de tokeni. Proba nu a atins plafonul.

> Energiea cinetică Ec depinde de pătratul vitezei v, conform formulei Ec = mv²/2. Această relație indică că o mică schimbare a vitezei poate duce la o mare schimbare a energiei cinetice, pentru că viteza este în pătrat.

Formula este corectă, iar textul se termină cu o propoziție întreagă. Explicația este repetitivă și conține forma „Energiea”. Verdictul academic rămâne separat.

- Primul job de calcul a încheiat apelurile Map și capitol la EOS, apoi a depășit termenul extern de 240 s în prefill-ul exemplului. La 264,965 s jobul era `cancelled`. Nu s-a salvat un rezultat parțial. La reluare am păstrat același SHA-256 al snapshot-ului, context, model și opțiuni. Numai termenul clientului de test a fost extins la 8 minute.
- Cererea separată de anulare a fost confirmată în 55,185 s. Backend-ul a terminat intervalul nativ înainte ca anularea să devină terminală. Rezultatul a fost indisponibil. Un deadline scurt al clientului a fost respectat, iar motorul a rămas sănătos. Un model inexistent a fost respins de ruta v2 cu HTTP 400.
- După oprire și repornire, documentele finalizate și drafturile au fost redeschise cu aceleași hash-uri și versiuni. `PRAGMA integrity_check` a returnat `ok` pentru `jobs.db` și `lecturecompanion.db`. Jobul conceptual și-a reluat același ID și snapshot după oprirea timpurie a clientului de test.
- În seria inițială, vârful cgroup a fost 3.578.310.656 bytes (≈3,33 GiB), iar după oprirea motorului cgroup măsura aproximativ 853 MiB. Gazda a revenit de la 9.068 MiB înainte la 9.084 MiB MemAvailable după. Evenimentele OOM au rămas la zero.
- Două probleme timpurii ale harnessului au fost păstrate în dovezi. Fixture-urile foloseau același ID de transcriere la nivel de job, iar un log al clientului conținea două chei care deveneau ambele `id` prin serializare. Corecțiile au rămas în harness. Rebuild-ul instrumentării a fost verificat prin simbolul din assembly și logul efectiv de sampling.

## Fidelitate academică

Cazul conceptual păstrează relația la masă constantă, formula și factorul patru la dublarea vitezei. Textul AI introduce expresii metatextuale fără suport, precum „backend-ul furnizat”. Cazul bazat pe material sintetic păstrează succesiunea evaporare, condensare și revenire în vas, cu citat legat de sursa `S1`. Unele propoziții sunt repetitive sau formulate stângaci. Documentele complete au putut fi deschise și editate ca draft, cu poarta academică activă și exportul final blocat.

## Metodă

ZimaOS 1.8.1 pe M4tteqServer, Intel Core i3-7020U, Linux 6.18.9 x86_64. S-a reutilizat imaginea izolată din AS-09B, cu libgomp fixat, într-un profil nou. Containerul a avut rețeaua dezactivată, 2 fire CPU, RAM limitată la 5 GiB, fără swap și un singur slot. Qwen2.5-3B Q4_K_M a fost singurul model disponibil. Copia de test conține 2.104.932.768 bytes, cu SHA-256 `626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d`. Volumul AS-09B a fost montat read-only la copiere.

Limita de 128 de tokeni se aplică repetării promptului liber AS-09B. Documentele AI Studio v2 folosesc bugetele standard pe unitate, cu contextul de 4.096 în profilul izolat. Pentru motivul opririi, copia de test a instrumentat sampling-ul existent fără a schimba selecția tokenilor, contractele sau validarea. În binarul standard servit clientului nu există ruta temporară AS-09B.

Traseul standard este `StudyGuideWorkflow.StartAsync` → `StudyGuideContextBuilder` și snapshot persistent → `LocalAiClient` autentificat de `LocalAiEngineHost` → `POST /v2/jobs/study-guide` → workerul și pipeline-ul obișnuit → rezultat SQLite → `StudyGuideWorkflow.ReadAsync` și `StudyGuideDraftService`. Sursele sunt transcrieri sintetice introduse în biblioteca izolată. Apelurile se fac prin serviciile aplicației, dintr-un client de test fără interfață WinUI.

## Probe și conservare

- Windows: `dotnet build windows/LectureCompanion.slnx --no-restore` și `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows.trx' --results-directory $r`. Build cu exit 0. Runnerul a raportat 251 trecute. Șapte verificări strict Linux au ieșit la verificarea platformei, iar sincronizarea ZimaOS opt-in a rămas `SKIPPED / NOT EXECUTED`.
- Linux: `dotnet build windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj` și `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --filter 'FullyQualifiedName~StudyGuide\|FullyQualifiedName~CrossPlatformLocalAiTests\|FullyQualifiedName~Phase5LocalAiTests' --logger 'trx;LogFileName=linux.trx' --results-directory /out`. Build cu exit 0. Runnerul a raportat 141 trecute, cu cazul DPAPI ieșit la verificarea platformei. Cele 11 regresii de precizie au trecut în ambele suite.
- Cele 155 de căi necomise de la intrare, 49 de fișiere originale și copiile lor, 56 de artefacte arhivate și 163 de intrări ale pachetului de evaluare au fost protejate și verificate. Modelul implicit, runtime-ul și serviciile de producție au rămas neschimbate.

## Dovezi

- [Build și teste Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/build.sh), [rezultatele testelor Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/linux.trx), [rezultatele Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/windows.trx)
- [Clientul standard exercitat de harness](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/Program.cs), [instrumentarea](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/stage.py), [scriptul probelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/run.sh)
- [Copierea și SHA-256 model](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/model-copy.log), [protecția artefactelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/integrity.log), [checksum-uri original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/protection-after.json)
- [Logul probei EOS](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/eos.log), [logul clientului standard](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/standard.log), [logul Live LocalAI](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09C-20261215-214255/out/standard-engine.log)

# AS-05 — AI Generation Pipeline

**11 decembrie 2026 · Verdict `PASS WITH WARNINGS` · Checkpoint acceptat explicit de utilizator**

AS-04 a fost acceptată. AS-05 leagă workflow-ul Windows, captura AS-04, validarea AS-03 și generatorul existent. Rezultatul este disponibil ca document tipizat după validare, prin serviciul Windows. Etapa nu instalează o interfață AI Studio sau un renderer PDF v2. [AS-04](AS-04_SOURCE_CONTEXT_AND_PROVENANCE.md) · [Contractul joburilor](../../docs/API_CONTRACT.md#anexă--joburile-de-generare-ai-studio-as-05)

## Implementare

| Graniță | Comportament |
| --- | --- |
| Windows → worker | `StudyGuideWorkflow` fixează contextul înainte de enqueue și transmite proiecția pe loopback autentificat. Workerul verifică snapshot-ul și planul înainte de a încărca modelul. Profilul `study_guide_v2` folosește aceeași coadă `jobs.db`, același scheduler și același `LessonGenerator`. Rutele v1 rămân active cu formatul lor. [Workflow](../../windows/src/LectureCompanion.Services/StudyGuideWorkflow.cs) · [Joburi](../../windows/src/LectureCompanion.LocalAI/Jobs/StudyGuideJobs.cs) |
| Buget | Configurațiile peste 8.192 sunt respinse înainte de încărcare. Adaptorul numără tokenii promptului formatat cu tokenizerul modelului și rezervă ieșirea plus 64 de tokeni. Un Map prea mare se poate subdiviza pe aliasuri și reunește aceleași fragmente. Un prompt care încă depășește bugetul eșuează explicit. [Adaptorul generatorului](../../windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs) |
| Map → Reduce | Map alege prin indici dintre citate și teme literale ale fiecărui alias. GBNF este ASCII și nu conține materialul sursă. Captura rămâne fixă. Reduce vede textul complet al ferestrei și dovezile selectate. Backend-ul stabilește ordinea capitolelor și păstrează o ancoră textuală pentru fiecare alias procesat. Dacă modelul nu păstrează ancora, backend-ul atașează citatul Map. Blocurile identice sunt reunite conservând aliasurile. [Etape și checkpoint](../../windows/src/LectureCompanion.LocalAI/Llm/StudyGuidePipeline.cs) · [Compunere](../../windows/src/LectureCompanion.LocalAI/Llm/StudyGuideComposition.cs) |
| Conținut și proveniență | Proza explicativă este `Explicație AI`. Citatele literale, definițiile explicite și notațiile recunoscute sunt atașate ca `Din curs`, cu ID și locator din snapshot. Pasajele `uncertain` devin `De verificat`. Marcajele inline neautorizate ale modelului nu devin citări. Un exemplu etichetat explicit în material poate fi păstrat ca extras textual și revalidat. Tabelele cer apărarea valorilor prin pasaje și diagramele verifică structura grafului. [Validarea unităților](../../windows/src/LectureCompanion.LocalAI/Llm/StudyGuideParts.cs) · [Extragere literală](../../windows/src/LectureCompanion.LocalAI/Llm/StudyGuideGrounded.cs) |
| Validare și publicare | Ieșirile au GBNF, parsare strictă, validarea formei unității și verificarea AS-03. Pentru o ieșire respinsă se permite o singură nouă completare din dovezi și codul de eroare, fără a reintroduce răspunsul brut. O fereastră eșuată blochează publicarea. O omisiune de fereastră cere motiv explicit. O propunere opțională respinsă produce avertisment și nu elimină sursa. Se verifică existența unei ancore factuale pentru fiecare fragment procesat înainte de tranzacția de publicare. |
| Pause, cancel, retry și revizii | Registrul ferestrelor și fiecare unitate validată intră în checkpoint. Reluarea verifică binding-ul și reutilizează unitățile validate. O cerere de oprire rămâne în așteptare până la revenirea inferenței. Publicarea este condiționată atomic de absența cererii de pause/cancel. Revizuirea creează un job separat, identifică documentul părinte și folosește ferestrele capitolului din snapshot-ul inițial. Celelalte capitole sunt reutilizate. |
| Persistență | Plicul v2 conține payload-ul validat, `schemaVersion=2`, `promptVersion=study-guide-v2`, SHA-256 ale snapshot-ului și planului, registru, model, quantizare, opțiuni, metrice și legătura reviziei. Formatul SQLite v1 și migrațiile sale rămân în uz. |

## Dovezi din inferența locală

Qwen2.5-3B Instruct Q4_K_M a fost copiat într-un profil izolat și SHA-256 a fost verificat față de fișierul local stabil. Qwen3.5-4B a rămas în profilul izolat anterior, în afara catalogului folosit de endpoint-ul de producție. Niciun model implicit, pachet NuGet, backend nativ sau mecanism stabil de fallback nu a fost actualizat. Runnerul comun a primit operația de numărare a tokenilor și comutarea jurnalului brut doar pentru apelurile v2. [Hash-ul copiei](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/stable-model-copy.sha256)

Hardware local verificat. AMD Ryzen 7 4800H, 8 nuclee și 16 fire, aproximativ 15,42 GiB RAM fizici. NVIDIA RTX 2060, driver 621.47, 6.144 MiB VRAM, CUDA 12.9 din instalarea locală existentă. Testele CUDA au confirmat 36 de straturi pe GPU. Testul CPU a folosit zero straturi pe GPU.

| Probă reală Qwen2.5 | Ferestre și acoperire | Timp total | Model / TTFT | Fragmente/s | RAM proces maxim | Rezultat |
| --- | --- | ---: | --- | ---: | ---: | --- |
| Cele patru segmente AS-02, aceleași texte | 1/1, 4/4 | 8,238 s | 5,990 s / 1,070 s | 46,74 | 665 MiB | Document v2, fără repair |
| Patru segmente despre energie | 1/1, 4/4 | 6,536 s | 4,894 s / 0,505 s | 51,90 | 672 MiB | Formulă literală și definiție |
| Transcriere, PDF și notiță | 1/1, 4/4 | 15,961 s | 14,261 s / 0,447 s | 55,96 | 698 MiB | Exemplu citat, diagramă și pagină PDF verificată |
| Revizuire după editarea transcrierii | 1/1, 4/4 | 20,011 s | 18,532 s / 0,442 s | 62,49 | 680 MiB | Același hash ca la documentul părinte |
| Transcriere lungă, 24 de fragmente | 5/5, 24/24 | 35,708 s | 34,046 s / 0,852 s | 55,81 | 682 MiB | Cinci capitole, fără ferestre omise |
| Cerere CPU după anulare | 1/1, 1/1 | 37,510 s | 34,429 s / 6,112 s | 9,32 | 2.472 MiB | Document v2 valid |

[Rezultate CUDA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-gpu-accepted.log) · [Rezultate CPU](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-cpu-final.log) · [Validare independentă JSON Schema](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-schema-validation.log)

Fiecare document publicat din lotul CUDA și din proba CPU a trecut și validatorul independent Draft 2020-12 (6/6). În aceste probe, 144/144 apariții de alias au indicat fragmente procesate, iar 48/48 elemente `course` au avut citări. Din 28 de completări pentru documentele publicate, 23 au trecut validarea unității la acea completare. Celelalte cinci au fost respinse în validare, inclusiv propuneri de exemple cu valori numerice nemarcate. Extrasul etichetat din sursă a furnizat exemplul valid pentru proba mixtă și revizuire. Modelul nu a produs tabel în acele probe. Testul controlat confirmă un tabel valid cu valori exacte și respingerea artefactelor neconforme.

După build-ul final, repetarea celor patru segmente AS-02 în alt job CUDA a produs același SHA-256 al snapshot-ului și un plic al documentului identic. A durat 7,641 s, cu 4/4 fragmente acoperite. [Repetarea CUDA](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-gpu-smoke.log)

Valorile de viteză folosesc fragmentele emise de runner pe timpul apelurilor modelului, cu prefill inclus. TTFT este timpul primei completări a jobului până la primul fragment. NVIDIA-SMI a măsurat VRAM la nivel de dispozitiv, **195 → 2.641 MiB** în runda CUDA, fără estimare per proces. [Mostre VRAM](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-gpu-accepted/gpu-device-samples.json)

Dovezile provin din comenzi `dotnet build <evidence>/probe/As05Probe.csproj --no-restore --nologo` și `dotnet <evidence>/probe/bin/Debug/net10.0/As05Probe.dll <engine.dll> <profil-izolat> gpu|cpu`. Pentru CUDA, scriptul `sample-device.py` a lansat aceeași comandă și a înregistrat NVIDIA-SMI. Probe rulate pe date sintetice, prin workflow, cheie DPAPI, SQLite și endpoint-urile reale. [Harness](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/probe/Program.cs)

Exemplu de bloc normalizat din rezultatul testului cu energie. Locatorul real este rezolvat din snapshot la citire.

~~~json
{"type":"paragraph","text":"Energia cinetică descrie mișcarea corpului.","origin":"course","sourceAliases":["S1"]}
~~~

## Investigații separate

1. **Anulare CPU.** În AS-02, la 18.317 caractere și cerere după 600 ms, timpul până la revenire a fost 92,863 s pe Qwen2.5 și 120,520 s pe Qwen3.5, cu zero fragmente. Repetarea istorică anterioară pentru 3B a durat 162,913 s. LLamaSharp 0.30.0 nu transmite tokenul la apelul inițial de prefill sau la re-prefill. Bucla de decode activ îl transmite. Callback-ul de abort nativ documentat la revizia folosită funcționează pe CPU, dar executarea acestui prefill nu îl primește din acel apel. În AS-05, solicitarea pe 3B după ce workerul a intrat în etapa Map a rămas `cancel_requested` până la starea `cancelled`, după **23,591 s**. Nu a fost publicat un document. Cererea CPU imediat următoare a reușit în **37,510 s**. Intrarea este mai mică decât proba AS-02, astfel măsurarea nu dovedește remedierea prefill-ului sau o anulare imediată. [Raport AS-02](../AI_STUDIO_AS_02_MODEL_COMPATIBILITY.md) · [StatelessExecutor la versiunea fixată](https://github.com/SciSharp/LLamaSharp/blob/v0.30.0/LLama/LLamaStatelessExecutor.cs) · [Antetul llama.cpp la revizia fixată](https://github.com/ggml-org/llama.cpp/blob/c0c7e147e7efa6c5858754b47259ba4880f8a906/include/llama.h)
2. **Cele patru segmente la ambele modele.** Proba brută v1 AS-02 a atins plafonul de 1.100 la ambele. Generatorul v1 a intrat în reparare și a eșuat la ambele. `CallJsonAsync` reconstruiește cererea de repair din răspunsul brut, cu plafon `Math.Min(1000,maxTokens)`. Combinația dintre un obiect unic larg și repararea mai scurtă explică expunerea la trunchiere. Datele nu izolează forma exactă a răspunsurilor reparate în acea rundă. V2 a păstrat separarea pe unități. Aceleași patru texte ale fixture-ului AS-02 au trecut prin protocolul v2 pe 3B, cu 4/4 fragmente acoperite. Proba v1 cu cele două modele rămâne istorică, iar Qwen3.5 nu a fost rulat prin profilul v2 de producție. [Probele v1 AS-02](../AI_STUDIO_AS_02_MODEL_COMPATIBILITY.md)
3. **JSON la prompturi lungi.** Probele inițiale AS-05 cu gramatica generică au respins JSON trunchiat, selecții incomplete și citate schimbate. Un experiment local cu literalele românești introduse în GBNF dinamic a produs eroare de parsare a gramaticii și terminare a engine-ului izolat. Versiunea finală trimite textul numai ca date ale promptului și restrânge GBNF la ASCII, indici și marcaje validate. Probele următoare au separat erorile structurale de afirmațiile fără dovadă. La pasul Reduce, backend-ul redă explicit dovezile literale, iar modelul redactează explicațiile etichetate AI. Limitările profilului v1 rămân documentate. [Probe inițiale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-gpu.log) · [Experimentul GBNF izolat](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/native-gpu-guided/engine.log)

## Teste Windows și conservare

~~~powershell
dotnet build windows/LectureCompanion.slnx --no-incremental --no-restore --nologo
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --filter 'FullyQualifiedName~StudyGuidePipelineTests|FullyQualifiedName~StudyGuideContextTests|FullyQualifiedName~StudyGuideContractTests' --logger 'trx;LogFileName=as05.trx' --results-directory $out
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --logger 'trx;LogFileName=windows.trx' --results-directory $out
~~~

Toate comenzile au returnat exit 0. Build-ul are **0 erori** și **216 avertismente**, aceleași semnături și multiplicități ca la AS-04. Au trecut **58/58** teste de pipeline, context și contracte, dintre care 15 cazuri noi AS-05, și **180 de teste Windows executate efectiv**. Al 181-lea caz raportat `Passed` a ieșit prin opțiunea ZimaOS și rămâne `SKIPPED / NOT EXECUTED`. [Build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/windows-build.log) · [Comparația avertismentelor](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/warning-comparison.log) · [Teste AS-05](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/as05.trx) · [Suita Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/windows.trx)

Worktree-ul `codex/ai-studio-recovery` este la `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Toate cele 86 de căi necomise de la intrarea în etapă sunt prezente, inclusiv cele 80 protejate. Originalul și backup-ul corespund cu **49/49** digesturi din inventar, iar 42/49 încă sunt identice în worktree. Diferențele rămase sunt `RagIndexService.cs` din AS-04 și cele șase fișiere recuperate extinse pentru AS-05. Manifestul AS-01R și worktree-ul curat `codex/phase8-remediation` au fost verificate. Staging gol, fără commit și fără push. [Inventar SHA-256](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/recovery-sha256.csv) · [Stare Git înainte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/git-before.txt) · [Stare Git după](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-05-20261211/git-after.txt)

## Limitări rămase

- Validarea confirmă exactitatea citatelor, forma v2, domeniul aliasurilor și acoperirea. Verificarea automată de text literal și AST nu certifică semantic toate explicațiile AI. Conținutul unei lecții reale necesită evaluare separată. Trecerea de coerență reunește duplicate exacte și păstrează ordinea materialului. Contradicțiile semantice și parafrazele redundante rămân deschise.
- Unitățile de bază sunt obligatorii și artefactele sunt opționale. O diagramă sau un tabel sunt publicate numai dacă trec validarea. Realitatea probelor pentru artefacte este consemnată mai sus. Limitele canonice de capitole, blocuri și liste rămân aplicabile. Planurile care nu încap eșuează explicit.
- Anularea rămâne cooperativă și durata depinde de prefill. Repetarea cu model determinist de test a reprodus plicul. Reproducerea intrărilor și a aliasurilor este garantată prin snapshot și la modelele reale. Egalitatea ieșirilor între backend-uri nu este o cerință demonstrată.
- Nu s-au rulat integrarea autenticată ZimaOS, editarea în WinUI sau exportul PDF v2. AS-06 nu a fost începută.

**AS-05 a fost acceptată explicit cu verdictul PASS WITH WARNINGS.** [Raportul AS-06](AS-06_PDF_RENDERING_ENGINE.md)

# AS-03 — Contracts and Versioning

**11 decembrie 2026 · Verdict tehnic: PASS pentru contracte · Checkpoint acceptat explicit de utilizator**

## Baza verificată

Worktree oficial `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Cele 70 de căi necomise de la intrarea în AS-03 sunt prezente. Am reverificat dimensiunea și SHA-256 pentru cele 49 de fișiere Windows recuperate. Rezultat **49/49**, fără abateri. Staging gol, fără commit și fără push. [Baseline AS-01R](../AI_STUDIO_RECOVERY_BASELINE.md) · [Inventarul de recuperare](../AI_STUDIO_AS_01R_RECOVERY.md)

Acceptarea AS-02 rămâne `PASS WITH WARNINGS` pentru Qwen3.5-4B Q4_K_M numai în profilul izolat și la 8.192 de tokeni. Qwen2.5-3B rămâne modelul implicit. În AS-03, contractele sunt independente de model. [Raport AS-02](../AI_STUDIO_AS_02_MODEL_COMPATIBILITY.md)

## Contracte și limite de responsabilitate

| Graniță | Livrabil și comportament |
| --- | --- |
| Surse → plan | Snapshot local imutabil cu ID-uri, proveniența sursei, conținutul fragmentelor, hash-uri SHA-256 și locatoare tipizate. Planul este legat de hash-ul snapshot-ului, include toate fragmentele selectate și validează contextul înainte ca un viitor apelant să transmită planul inferenței. [Surse și plan](../../windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideSources.cs) |
| Plan → model | Fiecare fereastră furnizează aliasuri și text. ID-urile reale și locatoarele sunt rezolvate în Core. Același snapshot și același plan sunt cerute pentru reducer, regenerare și recitire. Folosirea lor de către joburile aplicației rămâne de conectat. |
| Model → validare | Schema wire locală Draft 2020-12 cu `schemaVersion=2` este inclusă ca resursă din singurul fișier canonic. SHA-256 `7fa89f9274198471ff0b45d4a1cfdaf03d9986e75bef01f9d7191816cb8234f0`. Evaluatorul acceptă vocabularul folosit de acest document, respinge cuvintele-cheie de schemă nesuportate și nu rezolvă referințe externe. Sintaxa, schema, proveniența și acoperirea sunt verificate distinct. Repararea controlată permite cel mult un nou răspuns și reia aceleași verificări. [Schema](../../docs/ai-studio/schemas/AI_STUDIO_STUDY_GUIDE_V2.schema.json) · [Validarea](../../windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideContract.cs) |
| Validare → PDF/WinUI | Consumatorii primesc capitole și blocuri canonice tipizate, inclusiv definiții, ecuații cu reprezentare textuală, tabele, grafuri cu noduri și muchii, liste și referințe. Schema wire v2 înghețată codifică `bulletList` și formulele prin `equation`. Lista numerotată există ca tip canonic. Elementele păstrează proveniența `Din curs`, `Explicație AI` sau `De verificat`. Locatoarele reale provin din snapshot. Stilul, numerotarea vizuală și paginarea aparțin rendererului. [Documentul canonic](../../windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideDocumentV2.cs) · [Normalizarea](../../windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideNormalizer.cs) |
| Persistență → revalidare | Plicul v2 conține payload-ul wire, `schemaVersion`, `promptVersion`, hash-urile snapshot-ului și ale planului și registrul ferestrelor. Recitirea cu snapshot-ul și planul original repetă verificările și reconstruiește documentul în aceeași ordine. Formatul v1 își folosește cititorul existent. Nu este necesară o migrare pentru acest codec. Tabela existentă are `transcript_id` obligatoriu și cititori v1, deci viitorul writer multisursă are nevoie de stocare aditivă pentru document, snapshot și registru. [Contractul V2](../../windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideContract.cs) |

Contractul de proveniență e structural. Un alias existent dovedește legătura cu un fragment procesat, iar verificarea dacă fragmentul susține afirmația rămâne o verificare de conținut. Câmpurile wire fără proveniență factuală, cum sunt sintezele și glosarul, primesc `Explicație AI`. Structura v2 rămâne locală în Core. [Anexa la API](../../docs/API_CONTRACT.md#anexă--contractele-interne-ai-studio-as-03)

## Limitări AS-02 urmărite la acest checkpoint

1. **Map-Reduce și acoperire.** În AS-02 au fost omise trei din cinci ferestre. Contractul AS-03 cere exact un rezultat pentru fiecare fereastră planificată. Admiterea cere cel puțin o fereastră procesată și justificare explicită pentru fiecare omisiune. O fereastră absentă, eșuată, duplicată sau în așteptare blochează publicarea. Citările trebuie să trimită la fragmente din ferestre procesate. Producerea registrului de către Map-Reduce și afișarea omisiunilor în document rămân de conectat.
2. **JSON.** Un JSON parsabil poate eșua la schemă sau la normalizare. Testele acoperă JSON trunchiat, câmpuri obligatorii lipsă, valori nevalide, Unicode, aliasuri inexistente, celule incompatibile cu coloanele și muchii către noduri inexistente. În cazul unei erori reparabile, apelantul are o singură încercare. Erorile de acoperire necesită rezolvarea ferestrelor și blochează repararea textului.
3. **Anulare CPU.** În AS-02, întârzierea de 120,5 s rămâne deschisă. Analiza sursei LLamaSharp 0.30.0 arată că `StatelessExecutor` execută primul prefill prin `DecodeAsync(tokens, LLamaSeqId.Zero, _batch, n_past)`, fără parametrul de anulare. Bucla de generare verifică tokenul și îl transmite apelului de decode corespunzător. La revizia nativă fixată, antetul `llama.h` documentează callback-ul de abort ca fiind disponibil pentru CPU. Citirea codului identifică o zonă de investigat și nu stabilește cauza exactă a celor 120,5 s. Până la măsurători separate pentru prefill și decode, interfața poate comunica „Oprire solicitată” până la terminarea efectivă a lucrului. [LLamaSharp 0.30.0](https://github.com/SciSharp/LLamaSharp/blob/v0.30.0/LLama/LLamaStatelessExecutor.cs) · [llama.cpp la revizia testată](https://github.com/ggml-org/llama.cpp/blob/c0c7e147e7efa6c5858754b47259ba4880f8a906/include/llama.h)
4. **Context și memorie.** Planul refuză 0, valorile negative și orice context peste 8.192 înainte să existe o cerere nouă de inferență bazată pe plan. Limita de 131.072 este astfel invalidă. Documentele mari trebuie împărțite în ferestre pe același snapshot. Aplicarea acestui contract la punctul real de alocare a cache-ului ține de conectarea joburilor. Configurația runtime-ului stabil nu a fost modificată.
5. **Patru segmente.** În AS-02, ambele modele au ajuns la limita de 1.100 de tokeni la proba brută și au dat eșec în generator după reparare. În generatorul existent, `MaxOutput("short")` întoarce 1.100, iar `CallJsonAsync` are o singură reparare pe baza răspunsului brut, plafonată la `Math.Min(1000, maxTokens)`. Datele nu izolează cauza eșecului reparării. Pentru a o stabili, trebuie capturate separat răspunsul inițial, răspunsul reparat, motivul opririi și verdictul de validare pentru ambele modele. [Generatorul v1](../../windows/src/LectureCompanion.LocalAI/Llm/LessonGenerator.cs) · [Dovezi AS-02](../AI_STUDIO_AS_02_MODEL_COMPATIBILITY.md)

## Verificări

Comenzile au fost executate din worktree-ul oficial. Variabila `$evidence` indică `%LOCALAPPDATA%\LectureCompanionRecovery\AS-03-20261211`. Variabilele opt-in ZimaOS (`LC_SERVER`, `LC_PAIRING_CODE`, `LC_PHASE6_OUT`) au fost dezactivate în shell-ul testelor.

~~~powershell
dotnet build windows/LectureCompanion.slnx --no-incremental --no-restore --nologo
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --filter 'FullyQualifiedName~StudyGuideContractTests' --logger 'trx;LogFileName=contracts.trx' --results-directory $evidence
dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --nologo --logger 'trx;LogFileName=windows.trx' --results-directory $evidence
~~~

| Probă | Rezultat | Dovezi |
| --- | --- | --- |
| Rebuild Windows | **Exit 0. 216 avertismente, 0 erori, 1 min 16,84 s.** | [Log build](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/windows-build.log) |
| Contracte AS-03 | **Exit 0. 33 trecute, 0 eșecuri.** | [Log contracte](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/contracts.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/contracts.trx) |
| Suita Windows | **Exit 0. 155 executate cu succes, inclusiv cele 33 AS-03 și exporturile PDF v1. VSTest raportează 156 `Passed`, inclusiv metoda opt-in de mai jos.** | [Log Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/windows-tests.log) · [TRX](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/windows.trx) |
| ZimaOS opt-in | **`SKIPPED / NOT EXECUTED`**. Runnerul marchează metoda `Passed` după ieșirea timpurie. Serverul nu a fost contactat. | [TRX Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/windows.trx) |

Comparația jurnalelor AS-01R și AS-03 după calea de fișier, poziție, cod, mesaj și multiplicitate dă 214 semnături distincte pe fiecare parte și zero diferențe. Toate cele 216 avertismente sunt reproduse din baseline-ul recuperat. Build-ul commitului Git curat rămâne neexecutat. [Log AS-01R](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-01R-Final-20261210/recovery-build.log)

Verificare independentă, exit 0. Am folosit `python -` cu biblioteca `jsonschema` deja izolată din AS-02. `Draft202012Validator.check_schema` a acceptat schema. Validatorul a acceptat același fixture folosit de testele C# și a respins patru variante cu câmp necunoscut, tip greșit, limbă invalidă sau versiune greșită. [Log Draft 2020-12](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-03-20261211/draft2020-crosscheck.log)

Nu au fost introduse modificări în runner, modelul implicit, pachete NuGet, API-urile v1, exportul v1 sau fluxul de lucru al aplicației. Nu s-au rulat noi probe de inferență, alocare de cache, generare PDF v2 sau interacțiune WinUI v2 în acest checkpoint. Contractele au fost testate independent înainte de conectarea lor la aceste componente.

**AS-03 a fost acceptată explicit cu verdictul PASS.** Validarea contractelor confirmă baza AI Studio v2. Conectarea completă la fluxul de generare rămâne un criteriu separat pentru etapele următoare. [AS-04](AS-04_SOURCE_CONTEXT_AND_PROVENANCE.md)

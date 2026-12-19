# AS-09D — Semantic Grounding & Academic Claim Validation

**Checkpoint tehnic · PASS WITH WARNINGS**
**Statut academic · BLOCKED**
**Data · 16 decembrie 2026**

## Cauza și auditul AS-09C

`StudyGuideParts.ReadPart` verifica schema, aliasurile din fereastră și suportul textual al blocurilor `course` și al formulelor tipizate. Un paragraf `ai` putea păstra un alias existent fără ca fiecare propoziție să fie verificată față de acel fragment. Compunerea copia acel paragraf și atașa separat citatul verificat din Map. Astfel, acoperirea corectă a sursei nu dovedea susținerea întregii explicații. `StudyGuideAcademicReview` aplica regulile numerice existente și un avertisment generic neblocant pentru explicațiile AI. Relația `Ec = Ep` nu intra într-o regulă numerică existentă.

| Document | Dovezi din snapshot | Capitol acceptat și concluzie |
| --- | --- | --- |
| calcul | `80cd1881…e816`, `S1`. Formula cinetică, masa de 2 kg, viteza de 3 m/s și rezultatul de 9 J. | Capitolul a introdus `Ep = m g h`, `g ≈ 9.8 m/s²` și `Ec = Ep`. Blocurile `ai` indicau `S1`, care nu susține afirmațiile despre energia potențială. Exemplul tipizat are `json=null` în checkpoint, cu motivul `example_unmarked_hypothesis`. Respingerea exemplului a lăsat în document paragraful generat separat. |
| concept | `da3dbd3d…d62f`, `S1`. Dependența pătratică la masă constantă, formula și factorul patru. | Relația este păstrată. Pasajele despre „backend-ul furnizat” rămân neconfirmate. |
| sursa | `f113db4a…2db`, `S1`. Evaporare, condensare și întoarcerea apei în vas. | Succesiunea are suport. O frază despre vas este formulată stângaci și rămâne pentru revizuire. |

Am verificat ieșirile de capitol acceptate din checkpoint, citatele Map persistate, payloadurile finale și logurile AS-09C. Checkpoint-ul conține JSON-ul normalizat după validarea părții. Completările brute înainte de normalizare și răspunsurile respinse nu au fost capturate de instrumentarea AS-09C. Motivele respingerilor pot fi atribuite numai codurilor înregistrate. [Snapshot-uri și părți efectiv păstrate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/audit-sources.log)

## Arhitectura aplicată

`StudyGuideClaimGrounding` inspectează propoziții și relații recunoscute în câmpurile AI text și plainText. Pentru o clasificare păstrează calea JSON, pasajul, categoria, aliasurile care oferă dovezi, motivul și decizia de blocare. Citarea din JSON este punctul de plecare al căutării. Un fragment nerelevant nu apare în `EvidenceAliases`. Pentru negații categorice, verificarea ia în calcul și sursele contradictorii din snapshot.

| Categorie | Comportament |
| --- | --- |
| `DIRECT_SUPPORTED` | Potrivire textuală a propoziției sau potrivire a relației recunoscute. Reformulările recunoscute ale dependenței pătratice sunt acceptate cu aliasurile relevante. |
| `DERIVED` | Calcul corect la precizia declarată, cu formula în sursele citate și pereche de operanzi din aceeași observație. Rezultatul poate lipsi textual din surse. |
| `SUPPLEMENTARY` | Context suplimentar declarat în text, sub `origin=ai`, fără atribuire unui alias de curs. |
| `UNSUPPORTED` | Propoziție importantă identificată fără suport, inclusiv `Ec = Ep`, folosirea unei formule de energie potențială cu referințe nerelevante sau operanzii care nu corespund dovezilor. Blochează aprobarea. |
| `CONTRADICTORY` | Calcul incompatibil cu formula verificată, relație opusă dovezilor sau o concluzie categorică infirmată de o altă sursă. Blochează aprobarea. |
| `UNVERIFIABLE` | Dovadă insuficientă sau propoziție în afara regulilor deterministe. Sunt blocante rezultatele importante recunoscute fără operanzi neambigui și condițiile decisive nejustificate. Proza generală rămâne la verificare umană. |

Constatările blocante intră în poarta existentă atât la compunerea rezultatului, cât și la deschiderea, editarea, aprobarea și exportul draftului. JSON v2, datele checkpoint-ului și regulile numerice anterioare păstrează formatul și comportamentul. Previzualizarea draftului rămâne utilizabilă, iar exportul academic necesită document complet și aprobare eligibilă. Proba de regresie verifică refuzul aprobării și al exportului final chiar dacă documentul trece schema.

### Fișiere

- `windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideClaimGrounding.cs`
- `windows/src/LectureCompanion.Core/Domain/StudyGuide/StudyGuideAcademicReview.cs`
- `windows/tests/LectureCompanion.Tests/StudyGuidePipelineTests.cs`
- `windows/tests/LectureCompanion.Tests/StudyGuidePdfTests.cs`
- `reports/ai-studio/AS-09D_SEMANTIC_GROUNDING_AND_ACADEMIC_CLAIM_VALIDATION.md`

## Reevaluare fără regenerare

Cele 24 de documente AS-08R-MC au fost citite cu snapshot-urile originale prin contractul v2 și comparate cu ultima rulare a auditului de precizie acceptat. Windows și Linux au dat rezultate identice pentru cele 24 de documente și pentru cele trei rezultate AS-09C. Aceste verdicte exprimă eligibilitatea automată pentru revizuire.

| Model | Caz | Blocaje înainte | Blocaje după |
| --- | --- | ---: | ---: |
| gemma | conflict | 1 | 1 |
| gemma | derivata | 0 | 0 |
| gemma | econ-elastica | 0 | 0 |
| gemma | econ-inelastica | 0 | 0 |
| gemma | econ-unitara | 0 | 0 |
| gemma | energie | 0 | 0 |
| gemma | lung-incomplet | 0 | 0 |
| gemma | mediana | 0 | 0 |
| qwen25 | conflict | 2 | 2 |
| qwen25 | derivata | 0 | 0 |
| qwen25 | econ-elastica | 2 | 2 |
| qwen25 | econ-inelastica | 2 | 2 |
| qwen25 | econ-unitara | 1 | 1 |
| qwen25 | energie | 0 | 0 |
| qwen25 | lung-incomplet | 2 | 2 |
| qwen25 | mediana | 1 | 1 |
| qwen35 | conflict | 0 | 0 |
| qwen35 | derivata | 0 | 0 |
| qwen35 | econ-elastica | 0 | 0 |
| qwen35 | econ-inelastica | 0 | 0 |
| qwen35 | econ-unitara | 0 | 0 |
| qwen35 | energie | 1 | 1 |
| qwen35 | lung-incomplet | 1 | 1 |
| qwen35 | mediana | 0 | 0 |

### Diferențe și erori identificate

- **AS-08R-MC, 24 documente.** Aceleași 9 documente și aceleași 13 motive blocante. Zero blocaje noi și zero blocaje retrase în acest set. Regulile noi au clasificat 6 propoziții ca susținute direct, 3 ca deducții și 192 ca neconfirmabile automat. [Rezultate pe document, cu dovezi și motive](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/comparison.json)
- **AS-09C, trei documente.** «Concept» și «sursa» au rămas eligibile la poarta automată. «Calcul» trece de la eligibil la blocat. Sunt trei constatări pe două paragrafe pentru egalitatea nejustificată și formulele sau datele noi despre energia potențială. Deducția de 9 J păstrează legătura cu S1. [Clasificările și căile pe document](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/replay-final.jsonl)
- **Falsuri pozitive.** În blocajele noi inspectate nu am găsit un pasaj susținut de snapshot care să fi fost respins. Regresiile acoperă reformularea proporționalității, negarea dependenței liniare, calculul corect fără rezultat explicit în sursă și condițiile diferite din două surse. Formulările ambigue semnalate neblocant nu au fost numărate ca falsuri pozitive de blocare.
- **Falsuri negative rămase, exemple verificabile.** Qwen3.5 `econ-unitara` tratează pragul ca alegere între sensibilitate superioară sau inferioară unității, deși perechea −7%/+7% implică exact |E| = 1. Qwen3.5 `econ-inelastica` prezintă −12%/+6% drept ipoteză și citează N1, deși valorile sunt date în S1. Ambele documente rămân eligibile automat. În «concept» AS-09C, afirmația despre aplicarea în „toate contextele specifice backend-ului” nu este susținută de S1 și rămâne `UNVERIFIABLE` neblocant. [Pasaje AI din arhive](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/corpus.txt), [sursele înghețate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/audit-sources.log)
- **Limite.** Recunoașterea automată țintește tiparele dovedite, în special relațiile dintre energii și calculele SI în forme explicite. Omisiunile, relațiile cauzale, condițiile implicite, echivalențele simbolice arbitrare, conversiile de unități și reformulările din alte domenii pot necesita examinare umană. Auditul rămâne o probă tehnică, cu verdict academic BLOCKED.

## Verificări și integritate

- Windows · `dotnet build windows/LectureCompanion.slnx --no-restore` a trecut cu 0 erori și 211 avertismente. `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --logger 'trx;LogFileName=windows.trx' --results-directory $r` a raportat 274/274, inclusiv cazurile cu ramuri condiționate de platformă. Sincronizarea ZimaOS opt-in a rămas `SKIPPED / NOT EXECUTED`. În rularea intermediară filtrată StudyGuide, testul de citare PDF a eșuat o dată înaintea porții academice. A trecut separat cu codul curent și cu baseline-ul anterior, apoi în suita completă. [Build Windows](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/windows-build.log), [teste finale](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/windows.trx), [rulare intermediară](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/windows-study.log), [baseline PDF](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/windows-baseline-pdf.log)
- Linux/ZimaOS · `dotnet build windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj` a trecut cu 0 erori. `dotnet test windows/tests/LectureCompanion.Tests/LectureCompanion.Tests.csproj --no-build --filter 'FullyQualifiedName~StudyGuide\|FullyQualifiedName~CrossPlatformLocalAiTests\|FullyQualifiedName~Phase5LocalAiTests'` a raportat 164/164, inclusiv cazul DPAPI condiționat de platformă. Cele 11 regresii de precizie anterioare au trecut pe ambele sisteme. [Build și comenzi Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/linux.sh), [teste Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/linux/linux.trx), [reevaluare Linux](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/linux/linux-replay.jsonl)
- 49/49 perechi de fișiere au fost verificate în original și în backup. 56/56 artefacte arhivate și 163/163 intrări din pachetul independent au corespuns manifestelor. Cele trei rezultate AS-09C extrase din profilul izolat corespund artefactelor păstrate. Toate cele 156 de căi necomise de la intrare sunt păstrate, iar octeții inițiali ai celor trei fișiere extinse sunt în `before/`. [Integritate și fișiere conservate](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/integrity.json), [SHA-256 original și backup](C:/Users/matte/AppData/Local/LectureCompanionRecovery/AS-09D-20261216-205425/protection-after.json)
- Branch `codex/ai-studio-recovery`, HEAD `ac577b15c9dd5fe923bab7dc00c4ec085c1f7959`. Testarea ZimaOS a folosit un container SDK izolat, fără inferență sau modificări în serviciile de producție. Qwen2.5-3B rămâne implicit. Nu am activat evaluarea cloud. Niciun document arhivat nu a fost regenerat.

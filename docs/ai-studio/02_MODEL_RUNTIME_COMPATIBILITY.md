# AS-02 — Compatibilitatea LLM și runtime local

## Prompt pentru agent

Execută o verificare tehnică limitată pentru alegerea modelului și backend-ului de inferență. Nu schimba încă modelul implicit și nu instala/descărca greutăți fără autorizare explicită. Prioritatea este stabilitatea hardware-ului și păstrarea modelului funcțional actual.

## 1. Principii

- Refolosește `LlamaRunner`, `ModelCatalog`, `ModelManager` și `ModelScheduler` dacă auditul AS-01 confirmă că sunt implementările active.
- Modelul candidat discutat pentru generare este Qwen3.5-4B, dar acesta este doar candidat. Nu presupune că LLamaSharp/llama.cpp din proiect îl suportă.
- Qwen2.5 sau alt model deja instalat și testat rămâne fallback până când candidatul trece probe reale.
- Nu condiționa arhitectura AI Studio de un singur model. Promptul, schema și pipeline-ul trebuie să fie independente de furnizorul LLM.

## 2. Matrice de verificare

Pentru modelul curent și pentru fiecare candidat testat, documentează:

- repo oficial, nume exact al arhitecturii și chat template;
- format și cuantizare GGUF, dimensiunea fișierului, SHA-256 și licență;
- versiunea LLamaSharp/llama.cpp și backend-ul nativ efectiv încărcat;
- încărcare CPU și, dacă mediul o permite, încărcare CUDA;
- generare simplă în română cu diacritice;
- output JSON cu GBNF;
- output suficient pentru o secțiune de curs, fără truncare prematură;
- utilizare RAM/VRAM, timp de încărcare, tokens/sec și stabilitate;
- comportament de cancel și unload.

Nu declara compatibilitate numai pentru că fișierul modelului se încarcă. Verifică tokenizerul/template-ul, EOS/stop tokens, GBNF și generarea de JSON.

## 3. Hardware-țintă

Țintește conservator laptopuri cu 6 GB VRAM și 16–32 GB RAM. Contextul inițial trebuie să fie moderat (ex. 8K) și crescut numai după măsurare. Un suport de curs lung se procesează prin ferestre și checkpoint-uri, nu prin forțarea întregii transcrieri într-un singur prompt.

CPU fallback este obligatoriu. Inferența grea rămâne serializată prin scheduler-ul existent pentru a evita concurența ASR/LLM/TTS pe memoria limitată.

## 4. Adapter doar dacă este necesar

Dacă LLamaSharp nu suportă candidatul, evaluează un backend separat numai după ce confirmi compatibilitatea:

- interfață internă mică `ILlmRuntime` (load, generate constrained JSON, unload, metrics);
- implementare LLamaSharp existentă păstrată;
- backend alternativ numai dacă este local, offline, administrat de aceeași coadă și protejat de aceleași politici;
- fără server public sau port LAN; endpoint-ul local existent rămâne loopback-only;
- nu crea două schedulere independente care ar putea încărca simultan două modele.

Nu adopta un subprocess/runtime suplimentar dacă LLamaSharp funcționează suficient pentru modelul aprobat.

## 5. Securitate și licență

- Modelul intră în allowlist numai cu URL/repository oficial, licență, mărime exactă și SHA-256.
- Nu descărca modele din link-uri trimise de utilizator sau din URL-uri arbitrare.
- Afișează licența și dimensiunea înainte de instalare, prin mecanismul de confirmare deja existent.
- Nu încorpora greutățile în installerul aplicației.
- Nu presupune că toate variantele Qwen au aceeași licență.

## 6. Livrabil

Creează `reports/ai-studio/AS-02_MODEL_COMPATIBILITY.md` cu matrice, probe, măsurători, compatibilitate, decizia recomandată și motivul. Dacă mediul nu are modelul instalat și utilizatorul nu a aprobat descărcarea, marchează clar testul ca „neexecutat”, nu „trecut”.

## 7. Definition of Done

- Modelul curent rămâne funcțional.
- Nicio schimbare de versiune runtime fără motiv măsurat.
- Candidatul nou este recomandat doar după probe de JSON, română, cancel, GPU/CPU și licență.
- Ai Studio poate rula pe un LLM suportat deja, folosind aceeași abstracție.

# Reguli obligatorii de execuție pentru agentul AI

Aceste reguli se aplică în toate fazele și au prioritate față de orice presupunere făcută de agent.

## 1. Lucrează incremental

- Execută numai faza cerută explicit de utilizator.
- Nu începe și nu implementează în avans fazele ulterioare.
- La finalul fiecărei faze, oprește-te și așteaptă o instrucțiune nouă.
- Nu șterge, nu rescrie arbitrar și nu înlocui cod funcțional existent.
- Înainte de modificări ample, inspectează structura repository-ului și starea Git.

## 2. Nu simula implementarea

- Un buton, ecran sau endpoint nu este considerat implementat dacă nu execută fluxul real.
- Nu folosi date mock în fluxurile de producție. Datele demonstrative sunt permise numai în teste și trebuie etichetate.
- Nu declara build/test reușit dacă nu ai rulat efectiv comanda.
- Separă explicit: implementat, parțial, neimplementat, blocat de mediu.
- Nu ascunde erorile și nu dezactiva teste pentru a obține un build verde.

## 3. Confidențialitate și procesare locală

- Fără API-uri AI cloud și fără upload de audio/transcrieri către servicii externe.
- Nu adăuga telemetrie, analytics sau crash reporting care transmite date în afara dispozitivului.
- Nu crea fallback cloud automat.
- Descărcarea modelelor se face doar cu acordul utilizatorului și cu licența/dimensiunea documentate.
- Nu include secrete, parole, token-uri reale sau chei private în repository.
- Nu scrie conținutul cursurilor în loguri. Loghează doar metadate tehnice strict necesare.

## 4. Arhitectură și compatibilitate

- Respectă arhitectura și deciziile aprobate în `docs/`.
- Dacă este necesară o schimbare arhitecturală, explică motivul, alternativele și impactul; documentează într-un ADR înainte de a o aplica.
- Nu hardcoda `192.168.1.134`, porturi, directoare sau credențiale. Valoarea IP este doar implicită în configurare.
- Nu presupune că ZimaOS execută modele AI. AI-ul principal rulează pe Windows.
- Nu presupune că mediul agentului poate compila Android și Windows simultan. Verifică toolchain-ul; dacă lipsește, documentează verificarea care trebuie executată pe sistemul potrivit.

## 5. Fiabilitate și integritatea datelor

- Păstrează întotdeauna audio-ul original.
- Folosește operații sigure la scriere, ID-uri stabile și timestamp-uri coerente.
- Pentru transferuri, verifică integritatea prin checksum și suportă retry/resume unde se cere.
- Nu șterge date sincronizate fără confirmare și mecanism de recuperare.
- Operațiile lungi trebuie să fie asincrone, să afișeze progres și să poată fi reluate/anulate când este relevant.
- Datele trebuie să rămână disponibile local când serverul sau internetul nu sunt disponibile.

## 6. Calitatea conținutului AI

- Păstrează separat sursa originală, transcrierea și conținutul generat.
- Distinge explicit „Conținut din curs”, „Explicație AI” și „De verificat”.
- Nu inventa citate, formule, valori, timestamp-uri sau afirmații atribuite profesorului.
- Când sursa e neclară, marchează incertitudinea.
- Răspunsurile bazate pe curs trebuie să indice sursele disponibile (timestamp/pagină/fragment).

## 7. Actualizarea documentației

La fiecare fază:
- actualizează `PHASE_TRACKER.md`;
- actualizează README-urile și ghidurile afectate;
- păstrează contractele API și schemele sincronizate cu implementarea;
- notează deciziile, limitările și operațiile manuale.

## 8. Formatul raportului final de fază

Folosește `templates/PHASE_REPORT_TEMPLATE.md`. Raportul trebuie să includă:
1. Rezumatul fazei.
2. Livrabile implementate și fișiere importante.
3. Comenzi executate pentru build, teste și lint.
4. Rezultatele exacte (inclusiv eșecuri).
5. Teste manuale necesare și pașii lor.
6. Limitări și probleme rămase.
7. Verificarea confidențialității/offline.
8. Confirmare explicită că nu a început faza următoare.
9. Ce trebuie aprobat sau făcut de utilizator înainte să continue.

Nu folosi formulări ambigue precum „totul funcționează” fără dovezi concrete.

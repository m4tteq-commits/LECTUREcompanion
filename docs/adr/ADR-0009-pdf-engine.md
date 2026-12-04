# ADR-0009 — PDF: QuestPDF Community (licență și distribuție)

- **Status:** Propus — **necesită acordul explicit al utilizatorului**
- **Data:** 2026-11-24
- **Revizuit:** runda PHASE_00_REVIEW, pe baza licenței oficiale QuestPDF Community 3.0
- **Context:** PDF-ul este un livrabil principal: A4, copertă, cuprins, diacritice românești, tabele, formule, imagini, paginare corectă, generare offline.

## Decizie

- **QuestPDF 2026.9.2** pentru generare PDF, **cu condiția acceptării licenței Community 3.0**.
- Fonturi **Noto Sans / Noto Serif** (SIL OFL 1.1), incluse în aplicație.
- Trei șabloane: notițe, material de studiu, fișă de examen.
- Generare din starea curentă a editorului; export versionat.
- Fără resurse web, fără fonturi descărcate la runtime.
- Licența QuestPDF și notice-urile sunt incluse în `THIRD_PARTY_NOTICES.md` și în ecranul „Despre”.

## Termenii licenței (verificați oficial)

Sursa: <https://questpdf.com/license/community.html> — **Community License, versiunea 3.0, efectivă 6 iulie 2026**.

| Aspect | Termen |
|---|---|
| Cost | gratuit pentru categorii eligibile |
| Eligibilitate persoane fizice | **da**, inclusiv proiecte comerciale |
| Firme mici | da, dacă venitul brut anual este **sub 1.000.000 USD** |
| Academii non-profit / caritate / OSS eligibil | da |
| Sector public / companii listate public | **nu sunt eligibile**, indiferent de venit |
| Utilizare comercială | permisă pentru categoriile eligibile |
| Redistribuire | **doar ca componentă compilată** a aplicației; nu se redistribuie codul sursă QuestPDF |
| Notice-uri | nu se elimină notice-urile proprietare |
| Tranziție | dacă eligibilitatea se pierde, 90 de zile pentru licență plătită sau oprirea utilizării |
| OSI | **nu** este open source; MIT nu guvernează utilizarea |
| Concurență | nu se folosește pentru a construi un SDK/serviciu general de PDF care concurează cu QuestPDF |

## Este potrivită pentru distribuția viitoare?

**Da, condiționat**, pentru acest proiect personal:

1. **Utilizare personală pe dispozitivele utilizatorului** — eligibilă ca persoană fizică.
2. **Distribuire către alte persoane, fără scop comercial** — de regulă eligibilă dacă utilizatorul rămâne sub prag și nu este entitate publică/listată; se păstrează notice-urile.
3. **Distribuire comercială viitoare** — permisă numai dacă entitatea este eligibilă (sub 1.000.000 USD venit brut anual, nu sector public, nu companie listată public). La depășirea pragului se cumpără licență Professional/Enterprise în 90 de zile sau se migrează la PDFsharp.
4. **Open source** — codul aplicației poate fi publicat, dar QuestPDF rămâne un pachet compilat sub Community License; nu se redistribuie sursa QuestPDF și nu se sugerează că ar fi MIT.
5. **Dacă utilizatorul nu este eligibil** — se folosește **PDFsharp 6.5.0** (MIT) sau se achiziționează o licență QuestPDF.

**Nu este potrivită** dacă aplicația este oferită ca SDK/API general de generare PDF ori dacă entitatea este publică/listată public.

## Motive tehnice

- Layout engine matur, cu suport bun pentru paginare, tabele și diacritice.
- API C# ergonomic, potrivit pentru WinUI/.NET 10.
- Fonturile OFL acoperă complet `ă â î ș ț`.
- Generare offline, fără dependențe native fragile.

## Consecințe

- Licența **nu este OSI**; trebuie acceptată explicit înainte de Faza 6.
- Se include textul licenței și notice-urile; nu se elimină branding-ul proprietar.
- Dacă eligibilitatea încetează, există un termen de 90 zile; aplicația trebuie să poată migra la PDFsharp fără a rescrie tot editorul (interfață `IPdfRenderer`).
- Fonturile măresc pachetul cu câteva MB.
- PDF-ul trebuie testat vizual, nu doar „generează fără excepție”.

## Alternative

1. **PDFsharp/MigraDoc 6.5.0 (MIT)** — fallback fără restricții de venit; layout mai simplu, mai mult cod manual. Se păstrează ca alternativă implementabilă.
2. **iText** — AGPL/comercial; respins.
3. **HTML → PDF (WebView/Chromium)** — fragil, greu, dependență mare.
4. **LaTeX** — necesită distribuție externă; respins.

## Verificare

- Teste cu diacritice și majuscule.
- PDF scurt/lung, tabele, imagini, formule, page breaks.
- Confirmarea licenței de către utilizator înainte de Faza 6.
- Verificare că nu se contactează niciun serviciu extern.
- `THIRD_PARTY_NOTICES.md` conține licența QuestPDF 3.0 și nota „not OSI / source-available”.
- Interfața de randare PDF permite înlocuirea cu PDFsharp fără rescrierea editorului.

# Lecture Companion 0.8.0

Release acceptat pentru utilizare personală la 6 decembrie 2026. Aplicația înregistrează cursuri pe Android și sincronizează capturile, notițele și materialele de studiu prin ZimaOS. Pe Windows găsești biblioteca, transcrierea și generarea locală, materialele de studiu, asistentul și exportul PDF. [Acceptare și limitări](../reports/PHASE_08_FINAL_ACCEPTANCE.md) · [Raport de remediere](../reports/PHASE_08_REMEDIATION.md)

- Distribuția acceptată include APK-ul Android Release semnat cu cheia dedicată, installerul Windows per utilizator fără semnătură Authenticode și arhiva ZimaOS. Hash-urile sunt în `release/phase8/remediation/SHA256SUMS.txt`.
- Compose limitează implicit portul HTTPS la loopback. Pentru acces din LAN, configurează adresa de ascultare în `.env` înainte de actualizarea stack-ului.
- Modelele AI sunt instalate separat, cu confirmare. Funcțiile de voce depind de microfon și, pentru redarea răspunsului, de Piper și o voce instalată. Căutarea lexicală poate rata sinonime, iar generarea pe CPU durează în funcție de model și de lungimea cursului.
- Materialele AI și PDF-urile sunt generate pe Windows și, după sincronizare, sunt disponibile pentru consultare offline pe Android. [Ghidul de utilizare](USER_GUIDE.md)

Inventarul dependențelor și licențelor este în [DEPENDENCIES.md](DEPENDENCIES.md), iar licențele și verificările modelelor sunt în [AI_MODELS.md](AI_MODELS.md).

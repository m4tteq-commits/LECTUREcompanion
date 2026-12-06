# Backup și restaurare

## ZimaOS

Scriptul `server/scripts/backup.sh` face un dump PostgreSQL, arhivează bloburile și configurația și scrie un manifest SHA-256. Folosește un repo restic criptat și un director temporar cu acces restrâns, pe același volum. Păstrează cheia restic cu permisiuni `600` și o copie accesibilă separat de backup. Arhiva de configurare include `.env` cu secrete. Directorul de lucru poate conține date în clar în timpul operației, iar un proces omorât forțat poate lăsa un director `stage.*` care trebuie verificat și șters din zona de backup.

1. Pentru un snapshot coerent între bază și bloburi, stabilește o fereastră de mentenanță și oprește serviciul `api` cu `docker compose stop api`. Lasă serviciul `db` pornit. Execută `sh /cale/către/backup.sh` și verifică rezultatul `BACKUP_OK`. Repornește API-ul cu `docker compose start api` și verifică `/readyz`, inclusiv după un backup eșuat.
2. Restaurează snapshotul cu `restic restore <snapshot> --target <director-privat>` și verifică hash-urile din `stage/manifest.txt` cu `sha256sum -c`. Folosește o bază PostgreSQL curată și `pg_restore --exit-on-error`, apoi dezarhivează `blobs.tar.gz` într-un volum de test gol, păstrând permisiunile. Verifică fișierele, totalurile și configurarea înainte de a comuta o instalare reală.
3. Dacă volumele Caddy originale au fost pierdute, regenerează certificatele, verifică noul pin și actualizează configurarea clienților. Backupul include configurația Compose/Caddy, iar autoritatea CA depinde de volumul persistent Caddy.

Testul `server/scripts/test-zimaos-release.sh` reproduce restaurarea PostgreSQL și a bloburilor cu o copie privată a directorului `server/`, un proiect Compose aleator, date sintetice și portul loopback `28443`. Nu îl rula din directorul instalării existente. [Documentație operațională](ZIMAOS_DEPLOYMENT.md)

## Windows și Android

- Închide aplicația Windows și așteaptă oprirea motorului AI înainte de a copia `%LOCALAPPDATA%\LectureCompanion`. Include orice directoare media sau AI personalizate din **Setări**. Copiază într-o destinație criptată. Pentru restaurare, salvează întâi separat profilul curent, copiază backupul în profilul de test și verifică biblioteca, audio și PDF-urile exportate. Datele DPAPI de autentificare sunt legate de contul Windows, deci după mutarea pe alt PC reasociază dispozitivul și lasă engine-ul să creeze o cheie nouă dacă e necesar.
- Înainte de resetare Android, verifică pe un alt dispozitiv că audio și notițele sincronizate chiar se deschid. Capturile și modificările rămase în coada locală trebuie sincronizate înainte de dezinstalare. Sistemul Android nu salvează automat baza acestei aplicații.

Un backup de fișiere și o restaurare de server sunt disponibile. Exportul complet unificat și ștergerea definitivă a întregului set de date dintr-o singură acțiune nu sunt livrate în această versiune.

Pentru actualizarea Windows și trecerea Android la un APK semnat cu o altă cheie, verifică separat ce date se află pe server. Backupul ZimaOS acoperă înregistrările și metadatele care au ajuns pe server. Păstrează și backupul Windows pentru transcripturi, lecții AI, flashcards, quiz-uri și PDF-uri. Procedura de restaurare testată folosește o bază și un volum gol. [Verificarea pachetelor și actualizarea](USER_GUIDE.md#verificarea-pachetelor-și-actualizarea)

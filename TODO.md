# TODO

- Skicka offert via mejl från appen
- M29:s egna färger och logga när de levereras: byt värden i `src/M29.Client/Theme/Tokens.axaml`, ikonerna `src/M29.Client/Assets/m29.*` och offert-PDF:ens logga (`src/M29.Api/Offers/logo.png` är tills vidare Avalonias ikon)
- Leverantörsofferter med belopp, giltighetstid och koppling till offertrad
- Gmail-, Microsoft 365- och IMAP-integration
- Export till bokföringssystem (om aktuellt)
- Import av befintliga Nextcloud-mappar och kunder (kräver att dagens mappstruktur kartläggs)
- Veckovy och fasta aktivitetslistor i tidrapporten
- Låsning och attest av tid på fakturerade uppdrag, export av tidrapporter
- Sök i mejlens innehåll och automatisk mejlimport till uppdraget
- Behörighet per mapp och virusskanning av uppladdade filer
- Uppladdning över 25 MB (strömmande) och miniatyrer i bildlistan
- Överskriden kostnad som avvikelse (kräver en timkostnad per timme)
- Mejla lägesrapporten från appen
- ÄTA och reklamationer på offert-PDF:en eller som egen PDF
- Bilagor på ÄTA och reklamationer
- Miniatyrer av lägesrapportens bilder och omordning av poster
- Färre MKCOL-anrop när ett uppdrags mappar skapas
- Sparande av statusposter och bilder när Nextcloud ligger nere (radering kräver idag Nextcloud även utan bilder)

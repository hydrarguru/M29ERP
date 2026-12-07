# Etapp 6: handtest

Körd 2026-11-25 mot lokal Docker-stack (`docker compose up --build` med `Files__Root` i stället för Nextcloud) och en tillfällig MariaDB 11.4. Webbklienten kördes i webbläsarpanelen som Admin och Anställd, skrivbordsklienten startades.

## Resultat per vy

| Vy                                                                         | Roll            | Resultat                                                                                                       |
| -------------------------------------------------------------------------- | --------------- | -------------------------------------------------------------------------------------------------------------- |
| Inloggning, utloggning                                                     | Admin, Anställd | OK. Rollerna ger rätt flikar (Anställd saknar Admin)                                                           |
| Tavla: pilar, dra-och-släpp mellan kolumner, dra inom kolumn (upp och ned) | Anställd        | OK. Ordningen finns kvar efter omladdning                                                                      |
| Tavla: budgetmärke på kort                                                 | Båda            | OK. Visar 3/40 h och 3/50 h efter godkänd ÄTA                                                                  |
| Uppdragsformulär                                                           | Admin           | Hittat: en titel över 200 tecken gav "Något gick fel". Rättat med `MaxLength` på fälten (och 400 från servern) |
| Offerter: rad, summa, spara, godkänn                                       | Admin           | OK. Första klicket på Godkänn direkt efter Spara ignorerades                                                   |
| Offerter                                                                   | Anställd        | OK. Inköpspris och påslag syns inte                                                                            |
| Tid: rad, summa, budget på uppdraget                                       | Admin           | OK. Timfältet tog inte emot tangenttryck från webbläsarpanelen (verktygsbegränsning, inte bekräftat fel)       |
| Filer: Bilder, Mejl (metadata), Leverantörsofferter, Länkar                | Admin           | OK. Länkformulärets fält är mycket smala i 800 px bredd                                                        |
| Uppföljning: lägesrapport, bild, PDF-rapport skapas och listas             | Admin           | OK                                                                                                             |
| Uppföljning: ÄTA godkänns och budgeten höjs                                | Admin           | OK                                                                                                             |
| Uppföljning: beslutad ÄTA                                                  | Anställd        | OK. Ändra är avstängd, Godkänn/Avböj/Ta bort dolda                                                             |
| Kunder, Admin (användare)                                                  | Admin           | OK                                                                                                             |
| API: subfolder-DELETE, felaktig filtyp, PDF-hämtning                       | Admin           | 404, 400 och `application/pdf` som väntat                                                                      |

## Driftkontroller

- Webbimagen bygger med `wasm-tools` (Release) och API-imagen startar. `/api/health` svarar.
- API-containern får adress `172.28.0.2` i nätverket `m29`.
- **MariaDB såg anslutningen från `192.168.215.1` (OrbStacks gateway), inte `172.28.x`.** På OrbStack hade användaren `'m29erp'@'172.28.%'` därför nekats. På Linux-VPS:en kan källadressen skilja sig. `docs/deploy.md` har en kontrollfråga och ett alternativ för det.
- Webbcontainern får bara `DOMAIN`.

## Inte verifierat

- Nextcloud över riktig WebDAV (bara enhetstester med stubbad server och `LocalFileStore`).
- Skrivbordsklienten startade och körde 25 s utan fel, men gicks inte igenom för hand (inget fönsterstyrningsverktyg).
- Filväljare och spara-dialoger (Ladda upp, PDF-nedladdning) går inte att styra från webbläsarpanelen. Uppladdning gjordes med `curl`.
- Firefox och Safari (bara Chromium-baserad panel).
- `dotnet build M29ERP.slnx -warnaserror` kräver workloaden `wasm-tools` lokalt. Utan den ger WASM-projektet ett kodlöst varningsfel. De andra projekten bygger rent med `-warnaserror`.

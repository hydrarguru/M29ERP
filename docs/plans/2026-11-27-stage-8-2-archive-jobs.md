# Etapp 8.2: arkivera och radera uppdrag

## Beslut (användaren)

- Både arkivering och radering.
- Anställd och Admin kan arkivera och återställa. Bara Admin kan radera.
- Uppdrag med tidrader eller godkänd offert kan inte raderas (arkivera i stället).
- Nextcloud-mappen rörs aldrig, varken vid arkivering eller radering.
- Arkiverade uppdrag är dolda på tavlan, tidrapporten och i kundens uppdragslista. De finns i en egen arkivvy med sök och återställ.

## Egna val

- Arkivering är en kolumn `jobs.archived_at` (NULL = aktivt). Befintliga rader blir aktiva utan datamigrering.
- Uppdragsnummer återanvänds aldrig. Radering skriver numrets `(kund, period, löpnr)` i `deleted_job_numbers`, och nästa löpnummer räknas över både `jobs` och den tabellen.
- Arkivering behåller kolumnen. Positionerna i kolumnen numreras om utan det arkiverade uppdraget. Återställning lägger uppdraget sist i sin kolumn.
- Arkiverade uppdrag är skrivskyddade på uppdragsnivå: redigera och flytta ger 409. Underliggande poster (offerter, tid, ÄTA m.m.) blockeras inte i API:t. Klienten når dem bara via arkivvyn, som öppnar uppdraget med Spara avstängt. Serverblockering av barnposter skjuts upp i `TODO.md`.
- Radering tar bort offerter (med rader), leverantörsofferter, länkar, mejlposter, ÄTA, reklamationer, lägesposter och bildposter i en transaktion. Filer i Nextcloud ligger kvar.
- Klienten bekräftar radering med ett andra klick ("Radera permanent?") i stället för en dialog.
- API: `GET /jobs?archived=true` ger bara arkiverade, annars bara aktiva. `POST /jobs/{id}/archive` och `/restore` tar `{ version }`. `DELETE /jobs/{id}` kräver Admin.
- `JobDto` får `bool Archived = false` sist, så befintliga konstruktoranrop är oförändrade.

## Steg

1. Migration 0015: `archived_at`, `deleted_job_numbers`.
2. API (TDD i `JobTests`): arkivera, återställ, filtrering av listan, skrivskydd, radering med regler, numret återanvänds inte.
3. Klient (TDD): `IApiClient`/`HttpApiClient`/`FakeApiClient`, `ArchiveViewModel` (lista, sök, återställ, öppna), nav-post "Arkiv", knappar Arkivera/Återställ/Radera i uppdragets översikt.
4. Uppdatera `DevSeeder` om det behövs, `TODO.md`, `docs/design.md`.
5. Verifiering: `dotnet test`, `dotnet format --verify-no-changes`, lokal stack.

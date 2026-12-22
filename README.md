<p align="center">
  <img src="docs/logo.png" width="112" alt="PC-Rydder-logo">
</p>

<h1 align="center">PC-Rydder</h1>

<p align="center">Alt-i-ett-verktøy for Windows 11: rydding, personvern, tilpasning og vedlikehold. Ingenting slettes før du har bekreftet.</p>

![Optimalisering-siden i lyst tema](docs/optimalisering.png)

## Funksjoner

| Side | Hva den gjør |
| --- | --- |
| **Oversikt** | Viser minne, diskplass, hva som bruker mest minne, og forslag til forbedringer |
| **Rydd opp** | Fjerner midlertidige filer, krasjrapporter, hurtigbuffer fra nettlesere og gamle Windows Update-filer, og tømmer papirkurven |
| **Oppstart** | Slår av og på programmer som starter sammen med PC-en |
| **Optimalisering** | Strømmodus, visuelle effekter, spill, bakgrunnskjøring og Windows Update |
| **Personvern** | Diagnosedata, sporing, reklame, nettsøk, AI-funksjoner og hva apper får tilgang til |
| **Tilpasning** | Utforsker, oppgavelinje, Start-menyen, mørkt tema og vinduer |
| **Apper** | Fjerner forhåndsinstallerte apper du ikke bruker |
| **Store filer** | Finner de 100 største filene i en mappe eller på en disk. Sletter ingen av dem |
| **Verktøy** | Kjører Windows' egne verktøy for reparasjon, diskkontroll, programoppdatering og feilsøking |
| **Sikkerhetskopi** | Lager gjenopprettingspunkt, lagrer og åpner profiler, og tilbakestiller alle brytere |

Oversikten sier fra hvis en innstilling er endret etter at du valgte den, for eksempel av en Windows-oppdatering. Dette sjekkes når du åpner Oversikt, ikke i bakgrunnen.

Appen har mørkt tema og følger aksentfargen i Windows.

![Verktøy-siden i mørkt tema](docs/verktoy.png)

## Trygghet

- Du ser hva som slettes og hvor stort det er, og må bekrefte først. **Sletting kan ikke angres.**
- Midlertidige filer må være eldre enn 3 dager før de fjernes. Filer i bruk hoppes over.
- Snarveier og koblinger til andre mapper følges ikke.
- Passord og historikk i nettlesere røres ikke. Nettleseren må være lukket før hurtigbufferen ryddes.
- Oppstartsprogrammer slås av på samme måte som i Oppgavebehandling, og kan slås på igjen.
- Før en bryter endres, lagres den opprinnelige verdien. «Tilbakestill» setter den nøyaktig tilbake. Strømmodus må endres tilbake manuelt.
- Bare kjente apper som trygt kan fjernes, vises under Apper. Microsoft Store, Edge og systemapper er ikke med.
- «Bruk anbefalte» endrer bare det som er merket som anbefalt. Du ser listen først.
- Noen valg bruker Windows-policyer. Da kan Innstillinger vise at valget styres av organisasjonen din.

Appen har verken «RAM-boost» eller registerrens, fordi det sjelden hjelper og kan skape problemer.

## Krav

- Windows 11 (64-bit)
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0)

Noen funksjoner krever at appen kjøres som administrator. Bruk knappen nede til venstre i appen, og logg inn med din egen konto. Ellers endres innstillingene til administratorkontoen i stedet for dine.

## Bygg selv

Krever [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

```powershell
# Kjør
dotnet run

# Lag én .exe-fil i mappen publish
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

## Oppbygging

| Fil | Innhold |
| --- | --- |
| `Cleaner.cs` | Hva som kan ryddes, og selve slettingen |
| `Startup.cs` | Oppstartsprogrammer |
| `TweakList.cs` | Listen over alle innstillinger. Legg til nye her |
| `Tweaks.cs` | Endring, tilbakestilling og profiler |
| `WindowsSettings.cs` | Animasjoner og strømmodus |
| `Apps.cs` | Forhåndsinstallerte apper og gjenopprettingspunkt |
| `BigFiles.cs` | Søk etter store filer |
| `SystemInfo.cs` | Minne, disker og prosesser |
| `Pages/` | Sidene i appen |
| `Logo.xaml` | Logoen som vektortegning (`app.ico` er laget fra denne) |

<p align="center">
  <img src="docs/logo.png" width="112" alt="PC-Rydder-logo">
</p>

<h1 align="center">PC-Rydder</h1>

<p align="center">
  Alt-i-ett-verktøy for Windows 11: rydding, personvern, tilpasning og vedlikehold.<br>
  På norsk, og ingenting slettes før du har bekreftet.
</p>

<p align="center">
  <img src="docs/personvern.png" width="820" alt="Personvern-siden med brytere for diagnosedata og sporing">
</p>

## Funksjoner

| Side | Hva du kan gjøre |
| --- | --- |
| **Oversikt** | Se minne, diskplass og hva som bruker mest minne, og få forslag til forbedringer |
| **Rydd opp** | Fjerne midlertidige filer, krasjrapporter, hurtigbuffer og gamle oppdateringsfiler, og tømme papirkurven |
| **Oppstart** | Slå av og på programmer som starter sammen med PC-en |
| **Optimalisering** | Justere strømmodus, visuelle effekter, spill, bakgrunnskjøring og Windows Update |
| **Personvern** | Begrense diagnosedata, sporing, reklame, nettsøk, AI-funksjoner og hva apper får tilgang til |
| **Tilpasning** | Endre Utforsker, oppgavelinjen, Start-menyen, tema og vinduer |
| **Apper** | Fjerne forhåndsinstallerte apper du ikke bruker |
| **Store filer** | Finne de 100 største filene i en mappe eller på en disk. Appen sletter ingen av dem |
| **Verktøy** | Reparere Windows, sjekke disken, oppdatere programmer og feilsøke |
| **Sikkerhetskopi** | Lage gjenopprettingspunkt, lagre og bruke profiler, og tilbakestille alle brytere |

De 68 innstillingene er merket med «Anbefalt» eller «Valgfritt», og hver av dem har en kort forklaring. Du kan søke i dem på hver side.

Har noe endret en innstilling etter at du valgte den, for eksempel en Windows-oppdatering, får du beskjed på Oversikt. Dette sjekkes når du åpner siden, ikke i bakgrunnen.

<details>
<summary><b>Flere skjermbilder</b></summary>

### Tilpasning

![Tilpasning-siden med brytere for Utforsker og oppgavelinjen](docs/tilpasning.png)

### Verktøy

![Verktøy-siden med reparasjon, diskkontroll og programoppdatering](docs/verktoy.png)

</details>

## Kom i gang

Du trenger Windows 11 (64-bit) og [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) for å bygge appen.

```powershell
git clone https://github.com/on200w/PC-Rydder.git
cd PC-Rydder
dotnet run
```

Slik lager du én `.exe`-fil i mappen `publish`:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

PC-er som bare skal kjøre den ferdige filen, trenger [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0).

### Administrator

Det meste virker uten administratorrettigheter. Valg som trenger det, er merket i appen. Trykk «Start som administrator» nede til venstre for å bruke dem.

Logg inn med din egen konto når Windows spør. Bruker du en annen konto, endres innstillingene til den kontoen i stedet for dine.

## Trygghet

**Kan angres**

- Den opprinnelige verdien lagres før en bryter endres. «Tilbakestill» setter den tilbake.
- Oppstartsprogrammer slås av på samme måte som i Oppgavebehandling, og kan slås på igjen.
- Strømmodus tilbakestilles ikke automatisk. Den må du endre tilbake selv.

**Kan ikke angres**

- Slettede filer kan ikke hentes tilbake. Du ser hva som slettes og hvor stort det er før du bekrefter.
- Fjernede apper må installeres på nytt. De fleste finnes i Microsoft Store, men innhold som bare var lagret i appen, blir borte.
- Slår du av Recall, kan øyeblikksbilder som alt er lagret, bli slettet.

**Slik unngår appen å ødelegge noe**

- Midlertidige filer må være eldre enn 3 dager før de fjernes. Filer i bruk hoppes over.
- Snarveier og koblinger til andre mapper følges ikke.
- Passord og historikk i nettlesere røres ikke.
- Apper-siden viser bare kjente apper som trygt kan fjernes. Microsoft Store og Edge er ikke med.
- «Bruk anbefalte» viser hva som endres før du bekrefter.

Lag gjerne et gjenopprettingspunkt under Sikkerhetskopi før du endrer mye.

Appen har verken «RAM-boost» eller registerrens, fordi det sjelden hjelper og kan skape problemer.

## Vanlige spørsmål

**Hvorfor står det at noen innstillinger styres av organisasjonen min?**
Noen valg bruker Windows-policyer, og da viser Windows eller Edge denne teksten. Den forsvinner når du tilbakestiller valget, hvis ingen andre policyer er i bruk.

**Hvorfor skjedde det ingenting da jeg endret en bryter?**
Noen valg virker først når du starter Utforsker på nytt (under Verktøy), logger på igjen eller starter PC-en på nytt.

**Hvor lagres sikkerhetskopien av innstillingene?**
I `%LOCALAPPDATA%\PC-Rydder`. Sletter du mappen, kan ikke appen lenger tilbakestille valgene dine.

## For utviklere

Appen er skrevet i C# med WPF og bruker ingen eksterne pakker.

| Fil | Innhold |
| --- | --- |
| `TweakList.cs` | Listen over alle innstillinger. Legg til nye her |
| `Tweaks.cs` | Endring, tilbakestilling og profiler |
| `WindowsSettings.cs` | Animasjoner og strømmodus |
| `Apps.cs` | Forhåndsinstallerte apper og gjenopprettingspunkt |
| `Cleaner.cs` | Hva som kan ryddes, og selve slettingen |
| `Startup.cs` | Oppstartsprogrammer |
| `BigFiles.cs` | Søk etter store filer |
| `SystemInfo.cs` | Minne, disker og prosesser |
| `Pages/` | Sidene i appen |
| `Logo.xaml` | Logoen som vektortegning (`app.ico` er laget fra denne) |

## Takk til

[Win11Debloat](https://github.com/Raphire/Win11Debloat) er brukt som oppslagsverk for mange av registerverdiene. [O&O ShutUp10](https://www.oo-software.com/en/shutup10) og [WinUtil](https://github.com/ChrisTitusTech/winutil) har gitt inspirasjon til funksjonene.

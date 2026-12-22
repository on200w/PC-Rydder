<p align="center">
  <img src="docs/logo.png" width="112" alt="PC-Rydder-logo">
</p>

<h1 align="center">PC-Rydder</h1>

<p align="center">Rydder og optimaliserer Windows 11, uten å slette noe før du har bekreftet.</p>

![Optimalisering-siden i lyst tema](docs/optimalisering.png)

## Funksjoner

| Side | Hva den gjør |
| --- | --- |
| **Oversikt** | Viser minne, diskplass, hva som bruker mest minne, og forslag til forbedringer |
| **Rydd opp** | Fjerner midlertidige filer, krasjrapporter, hurtigbuffer fra nettlesere og gamle Windows Update-filer, og tømmer papirkurven |
| **Oppstart** | Slår av og på programmer som starter sammen med PC-en |
| **Optimalisering** | Strømmodus, animasjoner, spillmodus, spillopptak i bakgrunnen, og reklame og forslag i Windows |
| **Store filer** | Finner de 100 største filene i en mappe eller på en disk. Sletter ingen av dem |
| **Verktøy** | Kjører Windows' egne verktøy for diskoptimalisering, reparasjon og opprydding |

Appen følger lyst eller mørkt tema og aksentfargen i Windows.

![Verktøy-siden i mørkt tema](docs/verktoy.png)

## Trygghet

- Du ser hva som slettes og hvor stort det er, og må bekrefte først. **Sletting kan ikke angres.**
- Midlertidige filer må være eldre enn 3 dager før de fjernes. Filer i bruk hoppes over.
- Snarveier og koblinger til andre mapper følges ikke.
- Passord og historikk i nettlesere røres ikke. Nettleseren må være lukket før hurtigbufferen ryddes.
- Oppstartsprogrammer slås av på samme måte som i Oppgavebehandling, og kan slås på igjen.
- Bryterne under Optimalisering kan settes tilbake med «Tilbakestill». Strømmodus må endres tilbake manuelt.

Appen har verken «RAM-boost» eller registerrens, fordi det sjelden hjelper og kan skape problemer.

## Krav

- Windows 11 (64-bit)
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0)

Noen funksjoner krever at appen kjøres som administrator. Bruk knappen nede til venstre i appen.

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
| `Tweaks.cs` | Windows-innstillinger og strømmodus |
| `BigFiles.cs` | Søk etter store filer |
| `SystemInfo.cs` | Minne, disker og prosesser |
| `Pages/` | Sidene i appen |
| `Logo.xaml` | Logoen som vektortegning (`app.ico` er laget fra denne) |

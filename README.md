<p align="center">
  <img src="docs/logo.png" width="112" alt="PC-Vaktmester-logo">
</p>

<h1 align="center">PC-Vaktmester</h1>

<p align="center">
  Alt-i-ett-verktøy for Windows 11: feilsøking, rydding, personvern og tilpasning.<br>
  På norsk, og ingenting slettes før du har bekreftet.
</p>

<p align="center">
  <img src="docs/diagnose.png" width="820" alt="Diagnose-siden med eksempel på funn og foreslåtte løsninger">
</p>

## Funksjoner

| Side | Hva du kan gjøre |
| --- | --- |
| **Oversikt** | Se minne, diskplass og hva som bruker mest minne, og få forslag til forbedringer |
| **Min PC** | Se prosessor, skjermkort, minne, hovedkort, disker og Windows-versjon, og kopiere alt når du trenger hjelp |
| **Diagnose** | Ta en helsesjekk som finner problemer, forklarer dem og foreslår løsninger |
| **Reparasjon** | Reparere systemfiler, sjekke disken og rette feil med Windows Update og nettverk, tømme utskriftskøen, starte lyd og Bluetooth på nytt, starte Utforsker på nytt og åpne nyttige Windows-verktøy |
| **Oppdateringer** | Se hvilke programmer som har en ny versjon, og velg hvilke du vil oppdatere |
| **Oppstart** | Slå av og på programmer som starter sammen med PC-en. Drivere, sikkerhetsprogrammer og Windows-deler ligger for seg selv, og du får en advarsel før de slås av |
| **Fjern apper** | Fjerne forhåndsinstallerte apper du ikke bruker |
| **Rydd opp** | Fjerne midlertidige filer, krasjrapporter, hurtigbuffer og gamle oppdateringsfiler, tømme papirkurven og optimalisere disken |
| **Ytelse** | Justere strømmodus, visuelle effekter, spill og bakgrunnskjøring |
| **Personvern** | Begrense diagnosedata, sporing, reklame, nettsøk, AI-funksjoner og hva apper får tilgang til |
| **Tilpasning** | Endre Utforsker, oppgavelinjen, Start-menyen, tema, vinduer og Windows Update |
| **Sikkerhetskopi** | Lage gjenopprettingspunkt, lagre og bruke profiler, og tilbakestille alle brytere |

De 68 innstillingene er merket med «Anbefalt» eller «Valgfritt», og hver av dem har en kort forklaring. Du kan søke i dem på hver side.

Har noe endret en innstilling etter at du valgte den, for eksempel en Windows-oppdatering, får du beskjed på Oversikt. Dette sjekkes når du åpner siden, ikke i bakgrunnen.

### Helsesjekken

Helsesjekken bare leser, og endrer ingenting. Den ser på diskplass, diskhelse, Windows-versjon, aktivering, virusbeskyttelse, brannmur, Secure Boot, kryptering, fjernstyringsprogrammer, Windows Update, systemfiler, krasj de siste 30 dagene, viktige tjenester, enheter, minne, batteri og nettverk.

- Det som ikke kan leses, vises som «Ukjent», ikke som i orden. Systemfiler sjekkes bare når appen kjører som administrator.
- Svindelsjekken finner kjente fjernstyringsprogrammer som svindlere ofte ber folk installere, for eksempel AnyDesk og TeamViewer. De har også vanlig bruk, så appen spør om du kjenner dem igjen og fjerner ingenting selv. Den ser hva som er installert eller kjører akkurat nå, ikke filer som bare ligger på disken, og ikke Hurtighjelp, som følger med Windows.
- «Kom i gang» vises første gang du åpner appen. Den sjekker PC-en og gjør bare det du krysser av for. Du finner den igjen på Oversikt.
- Reparasjoner starter aldri av seg selv. Etterpå kontrollerer appen om problemet er borte, bortsett fra ved utskrift, lyd og Bluetooth, der du må prøve selv. Trykk «Vis detaljer» mens en reparasjon kjører for å følge med på hva Windows gjør.
- De 20 siste helsesjekkene lagres på PC-en, så du ser hva som er løst siden sist.
- Du kan lagre en rapport som tekst eller JSON, og velge å fjerne brukernavn, PC-navn og IP-adresser.

Nettverkstesten kontakter ruteren din, `www.msftconnecttest.com` (som Windows selv bruker) og `1.1.1.1`. Ingen resultater sendes ut av PC-en. Når appen starter, kontakter den også `github.com` for å se etter ny versjon. Når du åpner Oppdateringer, henter Microsofts `winget` listen over nye programversjoner, og selve programmene lastes ned fra utgiverne.

<details>
<summary><b>Flere skjermbilder</b></summary>

### Reparasjon

![Reparasjon-siden med nettverk, utskriftskø, lyd og Bluetooth](docs/reparasjon.png)

### Personvern

![Personvern-siden med brytere for diagnosedata og sporing](docs/personvern.png)

### Tilpasning

![Tilpasning-siden med brytere for Utforsker og oppgavelinjen](docs/tilpasning.png)

</details>

## Kom i gang

### Last ned

| | Passer for |
| --- | --- |
| [**Installasjon**](https://github.com/on200w/PC-Vaktmester/releases/latest/download/PC-Vaktmester-Setup.exe) | De fleste. Gir snarvei i Start-menyen og kan avinstalleres i Windows-innstillingene. Legges i Program Files, der skadevare på kontoen din ikke kan bytte ut programmet. Det krever administrator, også ved oppdatering. Har du ikke det, kan du velge å installere bare for deg |
| [**Portabel**](https://github.com/on200w/PC-Vaktmester/releases/latest/download/PC-Vaktmester.exe) | Deg som vil ha én fil du åpner direkte, uten å installere |

Begge er helt like i bruk og kan oppdatere seg selv. Første gang den portable appen starter, pakker den ut rundt 120 MB i `%TEMP%\.net\PC-Vaktmester`. Du finner dem også på [nettsiden](https://on200w.github.io/PC-Vaktmester/).

Når du avinstallerer, beholdes sikkerhetskopien og loggene i `%LOCALAPPDATA%\PC-Vaktmester`. Innstillinger du har endret i Windows, blir også værende, så tilbakestill dem først hvis du vil angre dem.

### Oppdatere

Når appen starter, spør den GitHub om det finnes en ny versjon. Da får du en «Oppdater»-knapp nede til venstre. Du kan også trykke på teksten under versjonsnummeret for å sjekke på nytt. Ingenting lastes ned før du bekrefter, og filen kontrolleres mot kontrollsummen fra GitHub før den tas i bruk. Du ser også hva som er nytt.

Installerte du versjon 3.13 eller eldre, ligger appen i din egen mappe og oppdaterer seg der som før. Last ned og kjør installasjonen på nytt for å flytte den til Program Files. Den gamle utgaven fjernes, og innstillingene beholdes. Har du festet appen til oppgavelinjen, må du feste den på nytt.

Versjon 3.1 og eldre kan ikke oppdatere seg selv. Last ned den nye filen én gang, og bytt ut den gamle.

### Bygg selv

Du trenger Windows 11 (64-bit) og [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) for å bygge appen.

```powershell
git clone https://github.com/on200w/PC-Vaktmester.git
cd PC-Vaktmester
dotnet run
```

Slik lager du én `.exe`-fil med .NET inni, i mappen `publish`:

```powershell
dotnet publish PCRydder.csproj -c Release -r win-x64 -p:DebugType=none -o publish
```

Installasjonsprogrammet bruker løse filer i `publish\installert`:

```powershell
dotnet publish PCRydder.csproj -c Release -r win-x64 -p:DebugType=none -p:PublishSingleFile=false -o publish\installert
```

### Gi ut en ny versjon

Skriv hva som er nytt i `Nytt.md`, øk `<Version>` i `PCRydder.csproj` og push til `main`. GitHub Actions kjører testene, bygger appen og installasjonsprogrammet (`installer.iss`, laget med [Inno Setup](https://jrsoftware.org/isinfo.php)) og legger begge ut som en utgivelse. Nettsiden peker alltid til den nyeste, og henter versjon, dato og SHA-256 derfra.

### Administrator

Det meste virker uten administratorrettigheter. Valg som trenger det, er merket i appen. Trykk «Start som administrator» nede til venstre for å bruke dem.

Logg inn med din egen konto når Windows spør. Bruker du en annen konto, endres innstillingene til den kontoen i stedet for dine.

## Trygghet

**Kan angres**

- Den opprinnelige verdien lagres før en bryter endres. «Tilbakestill» setter den tilbake.
- Appen beholder også forrige versjon av sikkerhetskopien. Er den nyeste ødelagt, brukes den forrige, og du får beskjed.
- Oppstartsprogrammer slås av på samme måte som i Oppgavebehandling, og kan slås på igjen.
- Strømmodus tilbakestilles ikke automatisk. Den må du endre tilbake selv.

**Kan ikke angres**

- Slettede filer kan ikke hentes tilbake. Du ser hva som slettes og hvor stort det er før du bekrefter.
- Reparasjoner kan ikke angres. Appen forklarer hva som skjer før du bekrefter, og lagrer en logg.
- Programoppdateringer kan ikke angres. Du ser hvilke programmer det gjelder før du bekrefter. De installeres stille, og Windows spør om administratortillatelse én gang for alle. Noen få installasjonsprogrammer mangler stille modus og kan fortsatt vise egne vinduer.
- Fjernede apper må installeres på nytt. De fleste finnes i Microsoft Store, men innhold som bare var lagret i appen, blir borte.
- Slår du av Recall, kan øyeblikksbilder som alt er lagret, bli slettet.

**Slik unngår appen å ødelegge noe**

- Midlertidige filer må være eldre enn 3 dager før de fjernes. Filer i bruk hoppes over.
- Snarveier og koblinger til andre mapper følges ikke.
- Passord og historikk i nettlesere røres ikke.
- Fjern apper viser bare kjente apper som trygt kan fjernes. Microsoft Store og Edge er ikke med.
- «Bruk anbefalte» viser hva som endres før du bekrefter.

Lag gjerne et gjenopprettingspunkt under Sikkerhetskopi før du endrer mye.

Appen har verken «RAM-boost» eller registerrens, fordi det sjelden hjelper og kan skape problemer.

## Vanlige spørsmål

**Hvorfor står det at noen innstillinger styres av organisasjonen min?**
Noen valg bruker Windows-policyer, og da viser Windows eller Edge denne teksten. Den forsvinner når du tilbakestiller valget, hvis ingen andre policyer er i bruk.

**Hvorfor skjedde det ingenting da jeg endret en bryter?**
Noen valg virker først når du starter Utforsker på nytt (øverst under Tilpasning), logger på igjen eller starter PC-en på nytt.

**Hvor lagres sikkerhetskopien, helsesjekkene og loggene?**
I `%LOCALAPPDATA%\PC-Vaktmester`. Sletter du mappen, kan ikke appen lenger tilbakestille valgene dine.

**Har appen byttet navn?**
Ja, den het PC-Rydder til og med versjon 3.0. Sikkerhetskopien fra den gamle versjonen flyttes automatisk første gang du starter PC-Vaktmester.

## For utviklere

Appen er skrevet i C# med WPF og bruker ingen eksterne pakker. Testene bruker xUnit og kjøres med `dotnet test Tests`.

| Fil | Innhold |
| --- | --- |
| `TweakList.cs` | Listen over alle innstillinger. Legg til nye her |
| `Tweaks.cs` | Endring, tilbakestilling og profiler |
| `WindowsSettings.cs` | Animasjoner og strømmodus |
| `Apps.cs` | Forhåndsinstallerte apper og gjenopprettingspunkt |
| `Checks.cs` | Kontrollene i helsesjekken. Legg til nye her |
| `Diagnosis.cs` | Kjøring av helsesjekken, historikk og rapporter |
| `Repairs.cs` | Reparasjonene og loggføring av dem |
| `Cleaner.cs` | Hva som kan ryddes, og selve slettingen |
| `Startup.cs` | Oppstartsprogrammer |
| `MyPc.cs` | Hva PC-en består av |
| `Updater.cs` | Ser etter nye versjoner og bytter ut programfilen |
| `SystemInfo.cs` | Minne, disker og prosesser |
| `Pages/` | Sidene i appen |
| `Tests/` | Enhetstester |
| `Nytt.md` | Hva som er nytt i hver versjon. Vises i appen før oppdatering |
| `installer.iss` | Installasjonsprogrammet |
| `docs/` | Nettsiden |
| `Colors.xaml` | Fargene i appen |
| `Logo.xaml` | Logoen som vektortegning (`app.ico` er laget fra denne) |

## Takk til

[Win11Debloat](https://github.com/Raphire/Win11Debloat) er brukt som oppslagsverk for mange av registerverdiene. [O&O ShutUp10](https://www.oo-software.com/en/shutup10) og [WinUtil](https://github.com/ChrisTitusTech/winutil) har gitt inspirasjon til funksjonene.

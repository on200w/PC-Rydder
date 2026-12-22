using Microsoft.Win32;
using static PCRydder.TweakGroup;

namespace PCRydder;

/// <summary>
/// Alle innstillingene i appen. Bryteren viser om Windows-funksjonen er på.
/// Id lagres i profiler og sikkerhetskopier, og må ikke endres.
/// </summary>
public static class Tweaks
{
    const string CV = @"Software\Microsoft\Windows\CurrentVersion\";
    const string Advanced = CV + @"Explorer\Advanced";
    const string Content = CV + "ContentDeliveryManager";
    const string Policies = @"SOFTWARE\Policies\Microsoft\";
    const string Edge = Policies + "Edge";
    const string WindowsAI = Policies + @"Windows\WindowsAI";

    const string Ads = "Reklame og forslag", Telemetry = "Diagnosedata og sporing", Search = "Søk", AI = "Kunstig intelligens",
        Access = "Appers tilgang", Visual = "Visuelle effekter", Games = "Spill", Background = "Oppstart og bakgrunn", Updates = "Oppdateringer",
        Explorer = "Utforsker", Taskbar = "Oppgavelinje og Start", Windows = "Vinduer og tastatur";

    static RegValue User(string key, string name, object? on, object? off, bool defaultOn = true) =>
        new(RegistryHive.CurrentUser, key, name, on, off, defaultOn);

    static RegValue Machine(string key, string name, object? on, object? off, bool defaultOn = true, object? alsoOff = null) =>
        new(RegistryHive.LocalMachine, key, name, on, off, defaultOn, alsoOff);

    static Tweak App(string capability, string name, string description, bool? recommended = null) =>
        new("app-" + capability, Privacy, Access, name, description, recommended,
            User(CV + @"CapabilityAccessManager\ConsentStore\" + capability, "Value", "Allow", "Deny"));

    public static readonly IReadOnlyList<Tweak> All =
    [
        // ---- Optimalisering ----
        new("animations", Performance, Visual, "Animasjoner", "Slå av for at vinduer og menyer skal åpnes med en gang", null)
            { Get = Animations.Get, Set = Animations.Set },
        new("transparency", Performance, Visual, "Gjennomsiktighet", "Slå av for å avlaste grafikken på svakere PC-er", null,
            User(CV + @"Themes\Personalize", "EnableTransparency", 1, 0)),
        new("gamemode", Performance, Games, "Spillmodus", "Prioriterer spillet foran bakgrunnsoppgaver mens du spiller", true,
            User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, 0)),
        new("recording", Performance, Games, "Spillopptak i bakgrunnen", "Tar opp hele tiden mens du spiller, og kan gi lavere FPS", false,
            User(CV + "GameDVR", "HistoricalCaptureEnabled", 1, 0, false)),
        new("mouseaccel", Performance, Games, "Musakselerasjon", "Pekeren går lenger når du beveger musen fort. Mange slår av dette for spill. Gjelder etter ny pålogging", null,
            User(@"Control Panel\Mouse", "MouseSpeed", "1", "0"),
            User(@"Control Panel\Mouse", "MouseThreshold1", "6", "0"),
            User(@"Control Panel\Mouse", "MouseThreshold2", "10", "0")),
        new("faststartup", Performance, Background, "Rask oppstart", "Slå av hvis PC-en får problemer etter «Slå av». Da blir det en full avslutning, men tregere oppstart", null,
            Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1, 0)),
        new("edgebackground", Performance, Background, "Edge i bakgrunnen", "Edge starter på forhånd og fortsetter å kjøre etter at du lukker den", null,
            Machine(Edge, "StartupBoostEnabled", null, 0), Machine(Edge, "BackgroundModeEnabled", null, 0)),
        new("updatesharing", Performance, Updates, "Del oppdateringer med andre PC-er", "Laster ned fra og sender oppdateringer til andre PC-er. Av: bare fra Microsoft", false,
            Machine(Policies + @"Windows\DeliveryOptimization", "DODownloadMode", null, 0, alsoOff: 99)),
        new("earlyupdates", Performance, Updates, "Nye funksjoner så tidlig som mulig", "Får funksjonsoppdateringer før andre. Sikkerhetsoppdateringer kommer uansett", null,
            Machine(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "IsContinuousInnovationOptedIn", 1, 0, false)),
        new("updatedrivers", Performance, Updates, "Drivere fra Windows Update", "La stå på hvis du ikke oppdaterer drivere selv", null,
            Machine(Policies + @"Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", null, 1)),

        // ---- Personvern ----
        new("diagnosticdata", Privacy, Telemetry, "Valgfrie diagnosedata", "Sender detaljert bruk og feil til Microsoft. Av: bare det Windows krever. Insider-programmet trenger at dette er på", false,
            Machine(Policies + @"Windows\DataCollection", "AllowTelemetry", null, 1, alsoOff: 0)),
        new("tailored", Privacy, Telemetry, "Tilpassede opplevelser", "Bruker diagnosedata til å gi deg tilpassede tips og reklame", false,
            User(CV + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 1, 0)),
        new("advertisingid", Privacy, Telemetry, "Reklame-ID", "Lar apper kjenne deg igjen for å vise tilpasset reklame", false,
            User(CV + "AdvertisingInfo", "Enabled", 1, 0)),
        new("activity", Privacy, Telemetry, "Aktivitetslogg", "Lagrer hvilke apper og filer du bruker, og kan sende det til Microsoft", false,
            Machine(Policies + @"Windows\System", "PublishUserActivities", null, 0),
            Machine(Policies + @"Windows\System", "UploadUserActivities", null, 0)),
        new("feedback", Privacy, Telemetry, "Spørsmål om tilbakemelding", "Windows spør av og til hva du synes", false,
            User(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", null, 0)),
        new("typingdata", Privacy, Telemetry, "Send skrivedata", "Sender det du skriver og tegner til Microsoft for å forbedre gjenkjenning", false,
            User(@"Software\Microsoft\Input\TIPC", "Enabled", 1, 0)),
        new("typinghistory", Privacy, Telemetry, "Personlig ordbok", "Lærer av det du skriver for å gi bedre forslag", null,
            User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 0, 1),
            User(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 0, 1),
            User(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 1, 0),
            User(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 1, 0)),
        new("onlinespeech", Privacy, Telemetry, "Talegjenkjenning på nett", "Sender stemmen din til Microsoft. Noen apper trenger dette for diktering", false,
            User(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 1, 0, false)),
        new("languagelist", Privacy, Telemetry, "Del språklisten med nettsteder", "Nettsteder kan se hvilke språk du har valgt i Windows", false,
            User(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", null, 1)),
        new("trackapps", Privacy, Telemetry, "Husk apper du åpner", "Brukes til «Mest brukt» i Start og bedre søketreff", null,
            User(Advanced, "Start_TrackProgs", 1, 0)),
        new("errorreporting", Privacy, Telemetry, "Feilrapportering", "Sender rapport til Microsoft når et program krasjer", null,
            Machine(Policies + @"Windows\Windows Error Reporting", "Disabled", null, 1)),
        new("diagtrack", Privacy, Telemetry, "Telemetritjenesten", "Tjenesten som samler og sender diagnosedata (DiagTrack). Gjelder etter omstart", null,
            Machine(@"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", 2, 4)),
        new("edgedata", Privacy, Telemetry, "Diagnosedata fra Edge", "Bruksdata fra Edge, også til tilpasset reklame og nyheter", null,
            Machine(Edge, "DiagnosticData", null, 0), Machine(Edge, "PersonalizationReportingEnabled", null, 0)),

        new("silentapps", Privacy, Ads, "Automatisk installerte forslag", "Lar Windows installere foreslåtte apper uten å spørre", false,
            User(Content, "SilentInstalledAppsEnabled", 1, 0)),
        new("tips", Privacy, Ads, "Tips og forslag", "Varsler med tips om hvordan du bruker Windows", false,
            User(Content, "SubscribedContent-338389Enabled", 1, 0)),
        new("startads", Privacy, Ads, "Anbefalinger i Start-menyen", "Tips, snarveier og foreslåtte apper i Start", false,
            User(Advanced, "Start_IrisRecommendations", 1, 0)),
        new("startaccount", Privacy, Ads, "Kontovarsler i Start", "Påminnelser om Microsoft-konto, OneDrive og sikkerhetskopi", false,
            User(Advanced, "Start_AccountNotifications", 1, 0)),
        new("lockscreentips", Privacy, Ads, "Tips på låseskjermen", "Fakta, tips og reklame på låseskjermen", false,
            User(Content, "SubscribedContent-338387Enabled", 1, 0), User(Content, "RotatingLockScreenOverlayEnabled", 1, 0)),
        new("settingsads", Privacy, Ads, "Forslag i Innstillinger", "Foreslått innhold i Innstillinger-appen", false,
            User(Content, "SubscribedContent-338393Enabled", 1, 0), User(Content, "SubscribedContent-353694Enabled", 1, 0),
            User(Content, "SubscribedContent-353696Enabled", 1, 0)),
        new("setupnag", Privacy, Ads, "«Fullfør konfigureringen»", "Fullskjermsidene som foreslår Edge, OneDrive og Microsoft 365", false,
            User(CV + "UserProfileEngagement", "ScoobeSystemSettingEnabled", 1, 0)),
        new("explorerads", Privacy, Ads, "Reklame i Utforsker", "Tilbud fra OneDrive og andre skytjenester i Utforsker", false,
            User(Advanced, "ShowSyncProviderNotifications", 1, 0)),

        new("websearch", Privacy, Search, "Nettsøk i Start", "Sender det du søker etter i Start til Bing. Av fjerner også søkeforslag i Utforsker", false,
            User(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", null, 1)),
        new("highlights", Privacy, Search, "Søkehøydepunkter", "Bilder og nyheter fra nettet i søkefeltet", false,
            User(CV + "SearchSettings", "IsDynamicSearchBoxEnabled", 1, 0)),
        new("cloudsearch", Privacy, Search, "Søk i skyen", "Tar med OneDrive, Outlook og andre skytjenester i søket", null,
            User(CV + "SearchSettings", "IsMSACloudSearchEnabled", 1, 0), User(CV + "SearchSettings", "IsAADCloudSearchEnabled", 1, 0)),
        new("searchhistory", Privacy, Search, "Søkehistorikk", "Lagrer søkene dine på denne PC-en", null,
            User(CV + "SearchSettings", "IsDeviceSearchHistoryEnabled", 1, 0)),

        new("recall", Privacy, AI, "Recall-øyeblikksbilder", "Lagrer bilder av skjermen (Copilot+ PC). Av kan slette bilder som alt er lagret, og det kan ikke angres", null,
            Machine(WindowsAI, "DisableAIDataAnalysis", null, 1)),
        new("clicktodo", Privacy, AI, "Klikk for å gjøre", "Analyserer tekst og bilder på skjermen (Copilot+ PC)", null,
            Machine(WindowsAI, "DisableClickToDo", null, 1)),
        new("notepadai", Privacy, AI, "AI i Notisblokk", "Skriv om, oppsummer og lag tekst", null,
            Machine(@"SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures", null, 1)),
        new("paintai", Privacy, AI, "AI i Paint", "Cocreator, bildegenerering og generativ fyll", null,
            Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator", null, 1),
            Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill", null, 1),
            Machine(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator", null, 1)),
        new("edgesidebar", Privacy, AI, "Copilot og sidefelt i Edge", "Sidefeltet til høyre i Edge", null,
            Machine(Edge, "HubsSidebarEnabled", null, 0)),

        App("location", "Posisjon", "Av gjør at kart, vær og «Finn enheten min» ikke vet hvor du er"),
        App("webcam", "Kamera", "Av stopper kameraet i alle apper, også videomøter"),
        App("microphone", "Mikrofon", "Av stopper mikrofonen i alle apper, også videomøter og spill"),
        App("contacts", "Kontakter", "Av kan påvirke e-post- og kalenderapper"),
        App("appointments", "Kalender", "Av kan påvirke kalenderapper"),
        App("email", "E-post", "Lar apper lese og sende e-post"),
        App("chat", "Meldinger", "Lar apper lese og sende tekstmeldinger"),
        App("phoneCallHistory", "Samtalelogg", "Lar apper se hvem du har ringt"),
        App("userNotificationListener", "Varsler", "Lar apper lese varslene dine. Brukes blant annet av smartklokker"),
        App("userAccountInformation", "Kontoinformasjon", "Lar apper se navnet og bildet ditt"),
        App("appDiagnostics", "Informasjon om andre apper", "Lar apper se hvilke andre apper som kjører", false),

        // ---- Tilpasning ----
        new("fileextensions", Customize, Explorer, "Vis filendelser", "Gjør det lettere å oppdage falske filer, som «bilde.jpg.exe»", true,
            User(Advanced, "HideFileExt", 0, 1, false)),
        new("hiddenfiles", Customize, Explorer, "Vis skjulte filer", "Viser filer og mapper som vanligvis er skjult", null,
            User(Advanced, "Hidden", 1, 2, false)),
        new("openthispc", Customize, Explorer, "Åpne i «Denne PC-en»", "Utforsker starter med diskene i stedet for Hjem", null,
            User(Advanced, "LaunchTo", 1, 2, false)),
        new("compactview", Customize, Explorer, "Kompakt visning", "Mindre luft mellom filene", null,
            User(Advanced, "UseCompactMode", 1, 0, false)),
        new("gallery", Customize, Explorer, "Galleri i Utforsker", "Snarveien til bilder i venstremenyen", null,
            User(@"Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "System.IsPinnedToNameSpaceTree", 1, 0)),
        new("classicmenu", Customize, Explorer, "Klassisk høyreklikkmeny", "Viser hele menyen med en gang, uten «Vis flere alternativer». Start Utforsker på nytt etterpå", null,
            User(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "", null, false)),

        new("taskbarleft", Customize, Taskbar, "Venstrestilt oppgavelinje", "Start-knappen helt til venstre, som i Windows 10", null,
            User(Advanced, "TaskbarAl", 0, 1, false)),
        new("taskbarsearch", Customize, Taskbar, "Søk på oppgavelinjen", "Du kan fortsatt søke ved å åpne Start og skrive", null,
            User(CV + "Search", "SearchboxTaskbarMode", 2, 0)),
        new("taskview", Customize, Taskbar, "Oppgavevisning-knapp", "Win + Tab virker uansett", null,
            User(Advanced, "ShowTaskViewButton", 1, 0)),
        new("widgets", Customize, Taskbar, "Widgeter", "Vær, nyheter og aksjer på oppgavelinjen", null,
            Machine(Policies + "Dsh", "AllowNewsAndInterests", null, 0)),
        new("endtask", Customize, Taskbar, "«Avslutt oppgave» på oppgavelinjen", "Høyreklikk på et program som har hengt seg, for å avslutte det", null,
            User(Advanced + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, 0, false)),
        new("clockseconds", Customize, Taskbar, "Sekunder på klokken", "Bruker litt mer strøm", null,
            User(Advanced, "ShowSecondsInSystemClock", 1, 0, false)),
        new("morepins", Customize, Taskbar, "Flere festede apper i Start", "Mer plass til festede apper og mindre til anbefalinger", null,
            User(Advanced, "Start_Layout", 1, 0, false)),

        new("darkmode", Customize, Windows, "Mørkt tema", "For både Windows og apper", null,
            User(CV + @"Themes\Personalize", "AppsUseLightTheme", 0, 1, false),
            User(CV + @"Themes\Personalize", "SystemUsesLightTheme", 0, 1, false)),
        new("snapassist", Customize, Windows, "Forslag når du fester vinduer", "Foreslår hvilket vindu som skal ligge ved siden av", null,
            User(Advanced, "SnapAssist", 1, 0)),
        new("snaplayouts", Customize, Windows, "Oppsett over maksimer-knappen", "Viser vindusoppsett når du holder over maksimer-knappen", null,
            User(Advanced, "EnableSnapAssistFlyout", 1, 0)),
        new("stickykeys", Customize, Windows, "Snarvei for trege taster", "Spør om trege taster når du trykker Shift fem ganger. Gjelder etter ny pålogging", null,
            User(@"Control Panel\Accessibility\StickyKeys", "Flags", "510", "506")),
    ];

    public static List<Tweak> In(TweakGroup group) => [.. All.Where(t => t.Group == group)];

    /// <summary>Anbefalte endringer som ikke er gjort, og som kan gjøres uten flere rettigheter.</summary>
    public static List<(Tweak Tweak, bool On)> Recommended(IEnumerable<Tweak> tweaks) =>
        [.. tweaks.Where(t => t.Usable && t.Recommended is { } r && t.IsOn() != r).Select(t => (t, t.Recommended!.Value))];
}

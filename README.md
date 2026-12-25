# MyMiniCNC Studio · Windows 0.5.14 · Beta

**Public Windows beta / Beta pubblica Windows.**

Zoom with mouse wheel, pan by dragging, double-click or Fit to reset. Green marks calculated movement; red indicates detected PCB clearance conflicts. A blocked PCB does not generate exportable code. The preview does not certify collision-free machining.


**Updates / Aggiornamenti:** the app can check the public version manifest at startup or with the ↻ button; the new-version banner displays localized release notes and lets you skip that specific version. No automatic download, installation or restart. Click the version button to change the startup-check preference. / Verifica della versione all’avvio e manuale, senza download, installazione o riavvio automatici.

**From a Windows font to a CNC toolpath, offline.** Choose material and tool, inspect the path and export G-code. Free, open source and bilingual.

## Illustrated manual / Manuale illustrato

**[Read the complete English tutorial](docs/tutorial-en.md) · [Leggi la guida completa in italiano](docs/tutorial-it.md)**

[Install on Windows (EXE)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.14/MyMiniCNC-Studio-Setup.exe) · [Portable ZIP](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.14/MyMiniCNC-Studio.zip) · [Tutorial IT](https://myminicnc.it/studio-guide.php) · [Tutorial EN](https://myminicnc.it/studio-guide-en.php)

![MyMiniCNC logo](media/logo.png)

[![Download MyMiniCNC Studio for Windows](media/download.svg)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.14/MyMiniCNC-Studio.zip)

[![MyMiniCNC Studio — animated demo](media/demo.gif)](https://myminicnc.it/index-en.php#studio)

[Watch in English](https://myminicnc.it/studio-en.mp4) · [Guarda in italiano](https://myminicnc.it/studio-it.mp4) · [Video files on GitHub](media/)

[Download portable ZIP](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.14/MyMiniCNC-Studio.zip) | [MyMiniCNC.it](https://myminicnc.it/#studio) | [CNC plans](https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed)

Native C# Windows Forms app. Extract and run MyMiniCNC-Studio.exe on Windows 10/11 with .NET Framework 4.x. No browser or account required. Choose the optional installer or portable ZIP. Unsigned binary. Choose EN in the toolbar. External help links open in your default browser. Build from source using build.cmd on Windows x64. MIT.

Engrave text and bitmap images in horizontal passes, generate basic PCB isolation from a limited positive-polarity Gerber subset with signed/modal coordinates and normalized origin, inspect absolute G21 G90 linear G0/G1 paths, and calculate feed. Use Help & project for instructions.

## Italiano

Estrai lo ZIP e apri MyMiniCNC-Studio.exe. Il solo eseguibile funziona offline. Puoi usare anche l’installer con disinstallazione e collegamento al menu Start. Eseguibile non firmato. In Aiuto e progetto trovi istruzioni e collegamenti al progetto della fresatrice, venduto separatamente.

Beta sperimentale. Prova a vuoto predefinita. G54, mandrino CNC controllato: M3 con RPM configurati e attesa G4 P10 nel taglio reale. Z libera almeno 5 mm, M5 e arresto in posizione. Prova a vuoto con mandrino spento, senza affondo. Gerber limitato a linee rette e aperture C/R, scala 1:1 e origine normalizzata. La larghezza V-bit dipende da punta, angolo e profondità. Il motore blocca le geometrie che si uniscono o scompaiono. Controlla comunque isolamento e specchiatura. Nessuna verifica collisioni, connessione macchina o simulazione 3D. Verifica ogni file con un simulatore indipendente e una prova a vuoto sorvegliata.

Experimental beta. Dry run by default. G54, CNC spindle control: M3 with configured RPM and G4 P10 in real-cut mode. At least 5 mm clearance, M5 and stop in place. Dry run keeps spindle off and does not plunge. Limited Gerber (straight tracks and C/R apertures), 1:1 normalized origin. V-bit width depends on tip, included angle and depth. Geometry changes are rejected; independently check isolation and mirroring. No collision checks, machine connection or 3D simulation. Independently simulate and dry run under supervision before cutting.

## 0.3 · Tool library / Libreria utensili

Select a job and tool. Manage tools saves current values locally. XY feed is rounded RPM × flutes × chip load. Outside profiles extend into negative coordinates. No holding tabs.

Scegli operazione e utensile. Imposta i dati della fresa per il materiale scelto e salva tramite Gestisci utensili. Profili locali in %LOCALAPPDATA%\MyMiniCNC\tools-v2.tsv (importazione dei profili v1 se la nuova libreria non esiste). I contorni esterni passano anche in coordinate negative. Nessun ponte di tenuta.
## 0.4 · Vector lettering / Incisione vettoriale

Text now follows font outlines by default. Select all edges, outer shapes or holes, then choose on-line, inside or outside radius compensation. Open contours are not single-line font strokes. Raster fill remains optional for text. Images use a local vector preparation and explicit import stage, not image raster engraving. Machining shows only the selected toolpath; edit artwork to return to preparation. Play visualizes sequence only. Tool width is approximate. Feed time excludes rapids, Z and acceleration.

Il testo segue i profili dei caratteri. Scegli tutti i bordi, le sole sagome o i soli fori. Interno sposta il percorso nel pieno della lettera, esterno nel vuoto. Controlla che il raggio non cancelli dettagli. Usa Play, Impronta fresa e Riepilogo prima di esportare. La prova a vuoto non sostituisce una verifica indipendente. Le immagini restano a righe.


## 0.5 · Getting started / Primi passi

The first-run wizard guides you through operation, material/cutter and a dry-run example. Reopen anytime from Getting started. Select aluminum, plastic, softwood, hardwood, PCB, or your own material. The built-in combinations are explicitly **DEMO, preview only**, not suggested machining data. Save a personal profile with actual tool/manufacturer and machine data, verify it and enable real cutting only after independent checks. XY = RPM × flutes × chip load. Max per pass defines Z passes; real-cut programs use the configured spindle RPM; dry runs never start the spindle. Check envelope compares the path to measured G54 work limits, not machine limits or collision checks. Job sheet exports a TXT summary.

Il wizard guida alla scelta di lavorazione, materiale e fresa, con esempio a Z libera. Riaprilo da Primi passi. Seleziona alluminio, plastica, legno tenero, legno duro, PCB o un materiale personale. I preset **DEMO sono solo per anteprima**: salva un profilo personale con i dati reali di utensile e macchina e verificali prima del taglio. Controllo ingombro confronta il percorso con limiti G54 misurati; non rileva urti. Scheda lavoro salva un riepilogo TXT.

[Support the project / Dona al progetto](https://myminicnc.it/dona.php) · [Acquista i file STL / CNC plans](https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed)

Installer and portable .exe are unsigned. The installer uses a per-user folder and supports uninstall; it does not remove existing user tool profiles. Links to PayPal and Cults3D are optional and unchecked in the finish page.


## 0.5.7 · Tool library and live preview / Libreria utensili e anteprima dinamica

- Graphical shared local tool library: IDs, flat end mills, V-bits, drills, materials and cutting geometry. Legacy v1 profiles can be loaded; sample profiles remain preview-only.
- Width and height controls for lettering and bitmap images, with optional aspect-ratio lock. PCB Gerber stays at 1:1.
- Preview regenerates when supported machining settings change. Generate files in a chosen folder; changing settings invalidates existing output and cutting authorization.
- Libreria utensili grafica condivisa con ID, utensili cilindrici, V-bit, punte, materiali e geometrie. Le impostazioni di esempio sono solo per anteprima.
- Larghezza e altezza dei testi e delle immagini, con proporzioni bloccabili; Gerber PCB a scala 1:1.
- Anteprima dinamica e generazione in cartella scelta. Le modifiche annullano il G-code precedente e le conferme di taglio.

## 0.5.7 · Workspaces / Aree di lavoro
Choose PCB or CNC at launch. Shared tool library; text, images and contours in CNC; basic Gerber in PCB. PRO advanced tools require a license. New dark palette. Software tested, no physical CNC verification.


### SVG and private fonts
Import TTF/OTF with a supported regular style for text engraving. Contour milling → SVG logo / paths supports physical SVG dimensions and scaling: centerline for open/mixed paths and inside/outside only for valid closed contours. Convert unsupported SVG text/effects to vector paths. Each CNC operation can be exported under an explicit filename. No machine collision guarantee.

## 0.5.9 · Zero pezzo G54 / G54 workpiece zero
Scelta di quattro angoli e centro dei bordi alto/basso: Z0 in superficie, riferimento geometria nominale prima della compensazione per testo/forme/logo, rettangolo PCB con margine per Gerber. L'homing e lo zero macchina non cambiano. Il marker azzurro indica G54; il rosso nel PCB segnala passaggio insufficiente, non tutte le collisioni. / Six stock-top work-zero positions; nominal geometry before tool offset for text/shapes/logos, shared PCB frame including margin for Gerber. No homing or machine-zero changes. Cyan marker shows G54; red PCB gap indicates insufficient clearance, not all collisions.

## 0.5.10 · Origine nominale / Nominal origin
Sette posizioni G54: quattro angoli, due centri bordo, centro geometrico. Il margine non sposta più lo zero del PCB. FREE usa l'ingombro del Gerber rame, non il bordo reale scheda quando Edge.Cuts non viene importato. Rigenerare i programmi PCB precedenti e impostare nuovamente G54. / Seven G54 positions (including geometric centre). PCB clearance margin no longer shifts work zero. FREE uses copper-Gerber bounds when a board outline is not imported. Regenerate previous PCB code and re-establish G54.

## 0.5.11 · Gerber KiCad
Supporta macro di pad arrotondati, obround, poligoni, archi multi-quadrante e regioni di rame a contorno chiuso. Geometrie non supportate bloccate; nessun percorso autorizzato se l’isolamento non è verificabile. / Rounded-pad aperture macros, obrounds, polygons, multi-quadrant arcs and closed copper regions. Unsupported geometry or unverifiable isolation blocks export.


## 0.5.12 · Anteprima XYZ e ciclo mandrino / XYZ preview and spindle cycle
Anteprima rotabile con passate effettive e quote Z; nel dry run le profondità obiettivo sono tratteggiate, non movimenti reali. Giallo: isolamento PCB. Rosso spesso: passaggio insufficiente, esportazione bloccata. G54 comune sulle geometrie nominali. Per il rame senza Edge.Cuts, FREE usa l'ingombro del rame. Z libera almeno 5 mm prima di XY, M3/RPM, G4 P10, lavorazione, risalita, M5, M30: nessun ritorno automatico a zero.
Rotatable XYZ with actual passes and Z levels; dashed target depths in dry run are not actual cuts. Yellow PCB isolation; thick red indicates insufficient clearance, export blocked. Shared nominal G54. Without Edge.Cuts, FREE references copper bounds. Clearance at least 5 mm before XY, M3/RPM, G4 P10, cut, retract, M5, M30; no automatic return to work zero. No full collision simulation or CNC bench verification. Use independent checks and a supervised dry run.

## 0.5.13 · Anteprima PCB / PCB preview
Percorso valido verde, zone con passaggio insufficiente rosse, conferma di salvataggio semplificata. / Valid paths in green, insufficient-clearance areas in red, simplified save confirmation.


## 0.5.14 · Ricalco immagini / Image trace

Ricalco vettoriale locale di PNG/JPEG/BMP ad alto contrasto, maschera/contorni, soglia inferiore e superiore, isole, profili e G54. I tratti spessi diventano bordi; non adatto alle foto. Nessuno smoothing geometrico o esportazione SVG.

Local PNG/JPEG/BMP tracing for high-contrast artwork, mask/boundary preview, brightness interval, island filtering, profiles and G54. Thick strokes become boundaries; not intended for photographs. No geometric smoothing or SVG export.

### Stock setup
Set optional XY stock margins without entering a fixture diagram. Any legacy declared envelopes retained by a project are still screened until explicitly cleared. The toolpath preview does not certify physical holding, holder clearance or initial machine position. Tool entries are grouped by geometry; unsupported geometries remain library-only.

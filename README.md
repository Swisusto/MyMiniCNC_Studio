# MyMiniCNC Studio · Windows 0.4.0 beta

**From a Windows font to a CNC toolpath, offline.** Set up a tool profile, inspect the path and export G-code. Free and open source.

[![Download MyMiniCNC Studio for Windows](media/download.svg)](https://raw.githubusercontent.com/Swisusto/MyMiniCNC_Studio/main/download/MyMiniCNC-Studio-0.4.0.zip)

[![MyMiniCNC Studio — animated demo](media/demo.gif)](https://myminicnc.it/index-en.php#studio)

[Watch in English](https://myminicnc.it/studio-en.mp4) · [Guarda in italiano](https://myminicnc.it/studio-it.mp4) · [Video files on GitHub](media/)

[Download portable ZIP](https://raw.githubusercontent.com/Swisusto/MyMiniCNC_Studio/main/download/MyMiniCNC-Studio-0.4.0.zip) | [MyMiniCNC.it](https://myminicnc.it/#studio) | [CNC plans](https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed)

Native C# Windows Forms app. Extract and run MyMiniCNC-Studio.exe on Windows 10/11 with .NET Framework 4.x. No browser, installer or account required. Unsigned binary. Choose EN in the toolbar. External help links open in your default browser. Build from source using build.cmd on Windows x64. MIT.

Engrave text and bitmap images in horizontal passes, generate basic PCB isolation from a limited subset of positive metric Gerber files, inspect absolute G21 G90 linear G0/G1 paths, and calculate feed. Use Help & project for instructions.

## Italiano

Estrai lo ZIP e apri MyMiniCNC-Studio.exe. Il solo eseguibile funziona offline. Nessun programma di installazione. Eseguibile non firmato. In Aiuto e progetto trovi istruzioni e collegamenti al progetto della fresatrice, venduto separatamente.

Beta sperimentale. Prova a vuoto predefinita. G54, mandrino manuale indipendente, passate multiple tranne PCB. Gerber limitato, griglia 0,04 mm. Controlla che l’isolamento non unisca piste distinte. Nessuna verifica collisioni, connessione macchina o simulazione 3D. Verifica ogni file con un simulatore indipendente e una prova a vuoto sorvegliata.

Experimental beta. Dry run by default. G54, independent manual spindle, multiple passes except single-pass PCB. Limited Gerber at 0.04 mm grid. Check for merged traces. No collision checks, machine connection or 3D simulation. Independently simulate and dry run under supervision before cutting.

## 0.3 · Tool library / Libreria utensili

Select a job and tool. Manage tools saves current values locally. XY feed is rounded RPM × flutes × chip load. Outside profiles extend into negative coordinates. No holding tabs.

Scegli operazione e utensile. Imposta i dati della fresa per il materiale scelto e salva tramite Gestisci utensili. Profili locali in %LOCALAPPDATA%\MyMiniCNC\tools-v1.tsv. I contorni esterni passano anche in coordinate negative. Nessun ponte di tenuta.
## 0.4 · Vector lettering / Incisione vettoriale

Text now follows font outlines by default. Select all edges, outer shapes or holes, then choose on-line, inside or outside radius compensation. Open contours are not single-line font strokes. Raster fill remains optional for text. Images still use raster engraving. Play visualizes sequence only. Tool width is approximate. Feed time excludes rapids, Z and acceleration.

Il testo segue i profili dei caratteri. Scegli tutti i bordi, le sole sagome o i soli fori. Interno sposta il percorso nel pieno della lettera, esterno nel vuoto. Controlla che il raggio non cancelli dettagli. Usa Play, Impronta fresa e Riepilogo prima di esportare. La prova a vuoto non sostituisce una verifica indipendente. Le immagini restano a righe.
# MyMiniCNC Studio — tutorial completo
**Versione 0.5.0 beta · Windows 10/11 · Gratuito, MIT, offline**

[Installer Windows](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/MyMiniCNC-Studio-Setup.exe) · [ZIP portatile](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/MyMiniCNC-Studio.zip) · [SHA-256](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/SHA256SUMS.txt) · [Tutorial sul sito](https://myminicnc.it/studio-guide.php) · [English tutorial](tutorial-en.md)

## 1. Installazione e primo avvio
Scegli l'installer, seleziona la lingua e segui le istruzioni. Il programma viene installato nella cartella utente, con collegamento nel menu Start e, a scelta, sul desktop. Nella schermata finale puoi aprire Studio, visitare PayPal per una donazione volontaria o scoprire i file STL su Cults3D. Le ultime due opzioni sono facoltative e non preselezionate. La disinstallazione è disponibile nelle impostazioni di Windows; i profili personali locali vengono conservati.

Per la versione portatile estrai tutto lo ZIP, poi apri MyMiniCNC-Studio.exe. Non serve un account. Requisito: .NET Framework 4.x. I binari di questa beta non sono firmati: scarica dall'area Releases ufficiale, verifica il checksum e non aggirare gli avvisi di sicurezza.

Verifica il file scaricato con PowerShell:

```powershell
Get-FileHash .\MyMiniCNC-Studio-Setup.exe -Algorithm SHA256
```

Confronta l'hash con il file SHA256SUMS.txt della stessa release.

## 2. Primi passi: scegli una lavorazione
Al primo avvio compare il wizard. Puoi riaprirlo con **Primi passi**. Scegli Incisione lettere per iniziare. Annulla non modifica il tuo lavoro; Salta evita di mostrare automaticamente il wizard. Completare il wizard sostituisce l'anteprima corrente.

[![Wizard: scelta della lavorazione](https://myminicnc.it/studio-050-wizard-1-it.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-1-it.png)

## 3. Materiale e utensile
Seleziona alluminio, plastica, legno tenero, legno duro, PCB o altro. Il filtro mostra i profili di fresa per quel materiale. La scelta carica diametro, taglienti, RPM, avanzamento per dente, affondo, profondità e massima passata. I profili DEMO sono solo per anteprima e **non sono parametri di taglio verificati**. 

[![Wizard: selezione del materiale e della fresa](https://myminicnc.it/studio-050-wizard-2-it.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-2-it.png)

- Imposta i dati effettivi del tuo utensile e materiale nel pannello principale, a partire dalla documentazione del produttore e dai limiti della macchina.
- Calcola l'avanzamento XY: RPM × numero di taglienti × mm/dente (mm/min).
- Imposta l'affondo Z separatamente. La profondità finale e la massima profondità per passata definiscono il numero di passate; PCB è a passata singola.
- Usa Gestisci utensili → Salva come nuovo, con un nome riconoscibile e il materiale esatto. I profili locali vengono conservati in %LOCALAPPDATA%\MyMiniCNC\tools-v1.tsv.
- Il taglio reale richiede un profilo personale, la verifica esplicita dei dati utensile/macchina e l'attivazione della casella Taglio reale. Le impostazioni cambiate annullano l'approvazione.

Riferimento: [Autodesk — parametri di lavorazione e variabilità](https://www.autodesk.com/support/technical/article/caas/sfdcarticles/sfdcarticles/Recommended-speeds-and-feeds-for-tools-cutting-wood-in-Fusion-360.html).

## 4. Genera un percorso dimostrativo
Mantieni la casella dell'esempio attiva. Studio genera la prova a vuoto a quota Z libera, senza inviare comandi alla macchina.

[![Wizard: anteprima dimostrativa](https://myminicnc.it/studio-050-wizard-3-it.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-3-it.png)

[![Studio: workspace e simulazione XY](https://myminicnc.it/studio-050-preview-it.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/preview-it.png)

Play mostra la sequenza, non il tempo reale; i rapidi sono arancioni, l'avanzamento è verde. Impronta fresa mostra indicativamente la larghezza dell'utensile. Il riepilogo riporta dimensioni XYZ del centro utensile, lunghezza XY e passate previste.

## 5. Lavorazioni
| Tipo | Impostazioni |
| --- | --- |
| Testo | Font Windows, larghezza, tutti i bordi o sagome/fori, profilo o riempimento a righe. |
| Immagini | PNG/JPEG/BMP, larghezza, soglia e passo righe. |
| PCB | Gerber metrico positivo, singolo strato, supporto limitato. Confronta con KiCad; scarta un risultato che unisce piste distinte. |
| Contorni | Rettangolo o cerchio, dimensioni, centro linea e compensazione interna/esterna. L'esterno può utilizzare coordinate negative. |

## 6. Controlla ed esporta
1. Genera e revisiona il percorso.
2. **Controllo ingombro:** inserisci limiti misurati in coordinate di lavoro G54, non limiti macchina assoluti. Il controllo non rileva urti, staffe o asportazione materiale.
3. **Scheda lavoro:** salva un TXT con riepilogo, materiale, utensile e parametri.
4. **Esporta .nc:** controlla file e origine, quote e fissaggi con un simulatore indipendente. Esegui una prova a vuoto sorvegliata prima di una lavorazione reale.

Studio non comanda la macchina, non accende il mandrino e non effettua verifiche di collisioni. I file generati usano G21/G90/G54, movimenti lineari G0/G1 e M5 iniziale/finale; il mandrino è indipendente e manuale. Valida sempre ogni percorso in base alla macchina.

## 7. Sostieni MyMiniCNC
Studio è gratuito e open source. Il progetto meccanico MyMiniCNC con file STL è venduto separatamente.

- [Dona volontariamente via PayPal](https://myminicnc.it/dona.php)
- [Acquista il progetto CNC e i file STL su Cults3D](https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed)
- [Segnala un problema o proponi un miglioramento](https://github.com/Swisusto/MyMiniCNC_Studio/issues)

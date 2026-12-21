# MyMiniCNC Studio FREE 0.5.15 — Candidate notes / Note candidato

## IT
- Ricalco immagini in due fasi: modifica luminosità e maschera, importa vettori, poi genera il percorso. La lavorazione mostra soltanto il percorso; rimossa la lavorazione raster delle immagini (il riempimento testo resta disponibile).
- Libreria raggruppata per geometria/uso; profili personali conservati. Smussi, spianatura e sferica non implicano strategie dedicate: geometrie non supportate restano solo in libreria.
- Setup 2D di grezzo XY e fissaggi: margini, frecce di posizionamento per morsa/morsetti, ingombri rettangolari dichiarati e controllo conservativo di taglio/rapidi. Non verifica fisicamente tenuta, portautensile, macchina o posizione iniziale.
- G54, anteprima dinamica, dry run e ciclo mandrino invariati.

## EN
- Two-stage image trace: prepare brightness and mask, import vectors, then machine. Machining displays only toolpaths; image raster machining is removed (text filling remains available).
- Tool library grouped by geometry/use; existing personal profiles preserved. Chamfer, surfacing and ball-nose entries do not imply dedicated strategies; unsupported geometries remain library-only.
- 2D stock/holding setup: XY margins, location arrows, declared rectangular envelopes and conservative cutting/rapid screening. This does not verify physical holding, holder, machine or initial position.
- Existing G54, dynamic preview, dry run and spindle cycle preserved.

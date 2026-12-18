# MyMiniCNC Studio — illustrated tutorial
**Version 0.5.0 beta · Windows 10/11 · Free, MIT, offline**

[Windows installer](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/MyMiniCNC-Studio-Setup.exe) · [Portable ZIP](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/MyMiniCNC-Studio.zip) · [SHA-256](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/SHA256SUMS.txt) · [Website tutorial](https://myminicnc.it/studio-guide-en.php) · [Tutorial italiano](tutorial-it.md)

## 1. Install and launch
Choose the installer, select the language and follow the instructions. Studio installs in your user folder, with a Start Menu shortcut and an optional desktop shortcut. The finish page offers Studio launch, a voluntary PayPal donation and an optional link to the STL plans on Cults3D; the support links are unchecked by default. Windows Settings can uninstall the program; saved personal profiles are preserved.

For portable use, extract the complete ZIP and open MyMiniCNC-Studio.exe. No account is required. Requires .NET Framework 4.x. This beta is unsigned: download only from the official Releases page, verify the checksum and do not bypass security warnings.

Verify the downloaded installer in PowerShell:

```powershell
Get-FileHash .\MyMiniCNC-Studio-Setup.exe -Algorithm SHA256
```

Compare the hash against SHA256SUMS.txt from the same release.

## 2. Getting started: choose an operation
The first-run wizard walks through the basics. Reopen it from **Getting started**. For learning, choose Text engraving. Cancel preserves your work; Skip suppresses automatic display. Completing the wizard replaces the current preview.

[![Wizard: operation selection](https://myminicnc.it/studio-050-wizard-1-en.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-1-en.png)

## 3. Material and cutter
Choose aluminum, plastic, softwood, hardwood, PCB or other. The filter lists cutter profiles for that material. The selection loads diameter, flute count, RPM, chip load, plunge, depth and maximum Z pass. DEMO profiles are preview-only and **not verified machining parameters**.

[![Wizard: material and cutter selection](https://myminicnc.it/studio-050-wizard-2-en.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-2-en.png)

- Enter actual tool and material data in the main panel, based on the manufacturer's documentation and your machine limits.
- XY feed = RPM × flute count × feed per tooth (mm/min).
- Set plunge feed separately. Total depth and maximum depth per pass determine the number of passes; PCB is single pass.
- Select Manage tools → Save as new, with a recognizable name and exact material. Local profiles are kept in %LOCALAPPDATA%\MyMiniCNC\tools-v1.tsv.
- Actual cutting requires a personal profile, explicit verification of the machine/tool data and enabling real cutting. Changing parameter values clears approval.

Reference: [Autodesk — machining parameters and variability](https://www.autodesk.com/support/technical/article/caas/sfdcarticles/sfdcarticles/Recommended-speeds-and-feeds-for-tools-cutting-wood-in-Fusion-360.html).

## 4. Generate a demo path
Keep the example checkbox selected. Studio generates a clearance-height dry run without sending commands to your machine.

[![Wizard: dry-run demonstration](https://myminicnc.it/studio-050-wizard-3-en.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/wizard-3-en.png)

[![Studio: workspace and XY preview](https://myminicnc.it/studio-050-preview-en.png)](https://github.com/Swisusto/MyMiniCNC_Studio/releases/download/v0.5.0/preview-en.png)

Play shows motion sequence, not actual runtime; rapids are orange and feed moves green. Tool width shows approximate cutter footprint. Summary displays XYZ tool-center bounds, XY distance and planned passes.

## 5. Operations
| Type | Settings |
| --- | --- |
| Lettering | Windows font, width, all edges or outer shapes/holes, profile or raster fill. |
| Images | PNG/JPEG/BMP, width, threshold and line pitch. |
| PCB | Limited positive metric Gerber, one copper layer. Cross-check with KiCad; discard if distinct tracks merge. |
| Contours | Rectangle or circle, dimensions, centerline and inside/outside offset. Outside may use negative coordinates. |

## 6. Check and export
1. Generate and review the path.
2. **Check envelope:** enter measured permitted G54 work-coordinate bounds, not absolute machine limits. It does not detect collisions, clamps or material removal.
3. **Job sheet:** save a TXT report with bounds, material, tool and settings.
4. **Export .nc:** independently simulate the file and verify zero, clearance, clamps and cutter. Perform a supervised dry run before actually machining.

Studio does not operate the machine, start the spindle or detect collisions. Generated files use G21/G90/G54, G0/G1 linear moves and initial/final M5; the spindle is independent and manual. Always validate against your machine.

## 7. Support MyMiniCNC
Studio is free and open source. The MyMiniCNC mechanical project including STL files is sold separately.

- [Voluntary PayPal donation](https://myminicnc.it/dona.php)
- [Buy the CNC plans and STL files on Cults3D](https://cults3d.com/it/modello-3d/strumento/heavy-duty-mini-cnc-router-zero-backlash-esp32-tb6600-powered-3d-printed)
- [Report an issue or suggest an improvement](https://github.com/Swisusto/MyMiniCNC_Studio/issues)

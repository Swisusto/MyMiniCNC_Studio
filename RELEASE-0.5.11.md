# MyMiniCNC Studio FREE 0.5.11 · Public beta

- Includes 0.5.10 nominal G54 points and margin-independent PCB origin.
- KiCad Gerber: rounded-pad aperture macros, supported standard obround/polygon pads, multi-quadrant circular interpolation and closed filled copper regions. Unsupported input fails closed.
- FREE uses nominal copper bounds when the board outline is not imported. Regenerate old PCB NC and set G54 again.
- Green isolation paths and red insufficient-clearance warnings retained. Windows software tests; physical CNC test pending.

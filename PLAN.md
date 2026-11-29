# MegaSchoen plan

## Goals

- **Reliable profile switching** (milestone: reliable-profiles, target: none)
  Disposition: each profile switch restores the saved positions and modes,
  keeps the UI responsive and logs what it did.
  Done when: repeated switches between saved profiles restore the expected
  positions and modes each time, the UI stays responsive during each switch,
  and the log records what each switch applied.

- **Move the daily driver to Avalonia** (milestone: avalonia-migration, target: none)
  Disposition: replace the MAUI app with Avalonia for daily use, including
  the analyzer and coverage work tracked under this milestone.
  Done when: the Avalonia app handles the owner's daily workflows without
  the MAUI app, the MAUI app is retired, and the milestone's analyzer and
  coverage items are complete.

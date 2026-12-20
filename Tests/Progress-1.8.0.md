# Vanilla Research Tree 1.8.0 preview

The in-game probe runs only in a separate RimWorld quicktest colony. Build with `Build.cmd test`. The probe assembly stays outside the release. The progress check changes research values only in the paused test colony.

## What to check

- Select Heavy turrets. With one of its three requirements finished, the sidebar shows 1 / 3. The two remaining red rows still open the correct projects. Returning to the goal leaves active research unchanged.
- Observe [45% progress](../Screenshots/1.8.0/Progress-EN.png) and [completion](../Screenshots/1.8.0/Complete-EN.png). The count advances to 2 / 3, the completed row stops behaving like a link, and the short frame highlight stops when animations are disabled.
- For a [mixed chain](../Screenshots/1.8.0/Mixed-RU.png), compare a completed prerequisite with an active one. Visible connections use muted green and gold. RimWorld still decides which prerequisites have graph edges. Requirements that appear only in the sidebar remain accessible there.
- Turn off prerequisite chains for the original list. Turn off progress for the original button fill without the extra strip and percentage. The percentage is omitted with external Research Icons, knowledge categories, techprints, study counters or insufficient space.

The screenshots come from test sessions with developer controls enabled. The saves and config of the regular game are not used to store test progress.

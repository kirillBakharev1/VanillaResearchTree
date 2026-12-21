# Navigation checks for Vanilla Research Tree 1.9.0

Use the separate quicktest profile with LayoutProbe. The probe is excluded from the release.

- Open the [Russian tree](../Screenshots/1.9.0/Eras-RU.png). The counter follows the era title and the underline represents completed projects. A clipped header gives priority to the title.
- Switch between Main and Anomaly with horizontal offsets of 411 and 213. Reopen the window on Anomaly and verify the same tab and offset. The position is clamped if the tree becomes narrower. Starting another colony clears this state.
- With prerequisite highlighting off, use the target beside search to return to the current project. Check selection, horizontal centering and zero vertical offset.
- The narrow English profile adds twelve temporary research tabs with one project each to the three existing tabs. At 1280 × 720, [four tabs and +11](../Screenshots/1.9.0/Tabs-EN.png) fit on one row. The probe invokes the last overflow option and checks its original tab callback. The [selected tab](../Screenshots/1.9.0/Overflow-EN.png) occupies the last visible slot.
- The slot checks cover every possible selected index for 1–80 tabs at six widths. They verify unique visible tabs and inclusion of the selection.

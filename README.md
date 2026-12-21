# Vanilla Research Tree 2.0.0

**[Russian guide](README-RU.md)**

A research window mod for RimWorld 1.7 by Kirillos. Requires Harmony.

The tree uses the available height to keep related projects close together. It tries different row orders to reduce crossing lines and gives busy branches more room. Your spacing settings still apply.

## Installation

Copy the VanillaResearchTree folder from the release archive into RimWorld/Mods. Enable it after Harmony and any optional content mods. Disable Clean Research Sort and other research window replacements before restarting RimWorld.

When a mod listed under `incompatibleWith` in About/About.xml is active, Vanilla Research Tree leaves the research window to that mod and logs its package ID.

Research Icons is optional. When it is active, it supplies the icons on project cards. Disable it and restart RimWorld to use the built-in project icons or hide them. Era symbols work in both modes.

## Options

Open the mod settings list and select Vanilla Research Tree. The strip at the top previews the era headers. Hover over each setting for an explanation. Changes are saved when you close the dialog.

- Choose whether to show era symbols, colors, progress and built-in project icons.
- Adjust the minimum gaps between cards. Steep links and branching paths get extra horizontal space. Projects move to a new column when vertical space runs out.
- Adjust the brightness of background connections. Hover highlights and animated pulses can be turned off separately.
- Set the speed of the pulses and the mouse wheel. Turn off smooth transitions for instant jumps between eras.
- Select **Restore defaults** to reset the settings.

## Tab symbols

The era counter sits next to the title. A thin line beneath them shows how much of that era is complete. On narrow headers the title takes priority. Vanilla Expanded uses stacked layers. For other modded tabs, the mod checks the defName and English or Russian label. If neither identifies a subject, a strict majority of visible project names can determine the icon. Mixed tabs use layers. Keyword matching is approximate. In tight spaces tab labels take priority over icons.

An optional entry in a ResearchTabDef's modExtensions explicitly sets the icon.

~~~xml
<li Class="VanillaResearchLayout.TabIcon" MayRequire="kirillos.vanillaresearchlayout">
  <symbol>Leaf</symbol>
</li>
~~~

Supported symbols include Layers, Leaf, Food, Brew, Health, Plant (industry), Energy, Chip, House, Shield, Gene, Cloth, Flask, Crate, Compass, Spark, Animal, Spacer, Medieval and Neolithic. Main and Anomaly retain their own symbols.

## Research window

Active projects have a thin progress bar. A percentage appears next to the cost when space allows. The frame briefly lights up if research finishes while the card is in view. Turn off **Animate links and completion** for static highlights.

Select a project to trace its visible prerequisites on this tab. Gold lines mark pending steps and muted green lines mark completed steps. Unrelated paths fade into the background. The left panel counts direct prerequisites, including visible projects on other tabs. Hidden projects and locked tabs remain inaccessible.

Click a red prerequisite in the left panel, including one without a connecting line, to open its tab and locate its card. Click **Goal** beside the prerequisites heading to return to the original project and tab. Browsing leaves the selection and current research unchanged. Clicking a card selects a new goal.

Disable **Prerequisite chain** in the navigation settings to highlight only direct links.

Tabs stay in one row. Click +N to open the remaining tabs. The selected tab stays visible. Use the target icon near search to jump to active research. Each tab remembers its horizontal position until the colony is reloaded.

The top tabs show completed and total projects for unlocked tabs. During a search, each tab shows its match count. Hover over a tab for details.

When the tree is wider than the window and there is enough room beside the search box, click an era symbol to jump to it. The underline shows which part of that era is in view. On narrow screens, click the era header or use the mouse wheel. Turn off **Enhanced tabs and era shortcuts** to restore the original tab strip while keeping the tree layout.

Use the mouse wheel to scroll sideways. Hold Shift to scroll faster. Click anywhere on an era header to jump to the start of that era. The pulse follows a connection from a prerequisite to the project it unlocks. Connections cross each era divider in a straight line and branch on the far side. Anomaly retains its Basic and Advanced groups.

Projects and tabs added by content mods are read from the standard research definitions. Custom research windows may require a separate compatibility patch. This mod does not change research costs, requirements or saved progress.

Semi-Random Research: P-Fork Continued works alongside this mod: Semi-Random offers projects in its own window, and Vanilla Research Tree is shown in the standard research window, which that mod's tree switch button opens. While another mod owns the Research tab, the mod settings show a short hint. Research window replacements listed in incompatibleWith in About.xml are blocked from loading together with this mod.

## License

The mod’s source code is available under the [MIT License](LICENSE). RimWorld and third-party materials remain the property of their respective owners.

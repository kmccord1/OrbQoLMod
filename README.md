# OrbQoLMod

A BepInEx 5 plugin for [Orb of Creation](https://store.steampowered.com/app/1910680/Orb_of_Creation/) that switches the game's number library from BreakInfinity to BreakEternity, fixes late-game slowdowns, removes several progression caps, and cleans up the UI.

The mod runs alongside the game without replacing any game files. The plugin DLL is the only file you need to install.

## What it does

### Numbers and performance

- **Much larger numbers** - switches the game from BreakInfinity to BreakEternity and raises the maximum value from `e9.22 Quintillion` to `F1.79e308` (`10^^1.79e308`). Existing saves and base-game values are converted automatically, while new saves use the extended format.
- **Huge resource level-ups** - dumping enormous amounts of resources no longer stalls the game or freezes level-ups.
- **Extreme resource calculations** - resource gains, Eulers, interest, loss, and decay no longer snap to zero or produce invalid values at extreme magnitudes.
- **Mastery and artifact levels** - mastery and artifact levels can now grow far beyond the old limits and save correctly.
- **Rating calculations** - trigger counts and trigger chances are calculated instantly instead of looping, and the x100 trigger cap is removed.
- **Level All Spells** - the "level all" button now processes spells for up to 250 ms per click instead of freezing or crashing on large spell lists.

### Progression tweaks

- **Research queue** - queued research levels complete together in one step instead of one at a time.
- **Achievements** - most achievements have no level cap. `OrbularGrowth` is capped at 60 and `ChallengeSavant` at 23. `PerfectLuck` also gains a 2% Luck penalty reduction and +1 Luck limit through its completion effects.
- **Challenges** - all challenges can be leveled without limit, except `WeakenedTimeRunes`.
- **Steam achievements** - fixes unlock checks for `Spellslinger`, `OrbularGrowth`, `ChallengeSavant`, and `BountyBoard`.

### UI

- **Number display** - uses named suffixes (`K`, `M`, ... `Dc`), stacked `e` notation after those, and `F` notation for the largest values. Scientific mode follows the same rules, and tiny values use matching negative forms. The display is no longer capped, and unclear values like `7.75e181234` are cleaned up to `e181K`.
- Broken values display as `NaN` or `Infinity` instead of breaking the UI.
- Roman numerals are no longer limited to a fixed range.
- Rating tooltips show the first nine trigger chances plus the next threshold, along with the rating or penalty needed to unlock it.
- The main menu version text is suffixed with `+ OrbQoLMod` when the plugin is loaded.

## Installation

### Requirements

- A Steam copy of Orb of Creation for Windows.
- [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) **x64** (built and tested with 5.4.23.5).

### Steps

1. Download the BepInEx 5 x64 release archive.
2. Extract the archive into your game folder, next to `Orb Of Creation.exe`:
   `C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation\`
   After extracting, `BepInEx\`, `winhttp.dll`, and `doorstop_config.ini` should sit in that folder.
3. Launch the game once, then close it. This generates the `BepInEx\plugins\` folder and config files.
4. Copy `OrbQoLMod.dll` into:
   `C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation\BepInEx\plugins\`
5. Launch the game. The main menu version text should now end with `+ OrbQoLMod`.

If the mod does not appear to load, check `BepInEx\LogOutput.log` for errors.

### Updating

Replace the existing `BepInEx\plugins\OrbQoLMod.dll` with the new build. No config changes are required.

### Uninstalling

Delete `BepInEx\plugins\OrbQoLMod.dll`. BepInEx itself can stay installed.

> **Save note:** The mod writes numbers in an extended format. Back up your save before installing. Saves created or re-saved with the mod loaded may not be readable by an unmodded game.

## Development profiling

CPU and memory optimization use two complementary profilers. [PROFILING.md](docs/PROFILING.md) documents the local setup, agent analysis tools, and the required validation workflow. Live windowed captures are user-run:

- **CPU (Superluminal):** `scripts/ProfileCpu.ps1` records the modded game with native and managed call stacks and resolves the capture for Superluminal MCP analysis.
- **Memory (Owlcat Mono Profiler):** `scripts/ProfileMemory.ps1` records managed allocations and process memory through a local development bridge, without adding the bridge to the shipped plugin.

The raw captures and local builds live under the ignored `profiles/` directory. Headless `scripts/TestSave.ps1` checks cover functional correctness only; changes to runtime project code require both CPU and memory evidence from representative captures.

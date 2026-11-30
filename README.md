# OrbQoLMod

A BepInEx 5 plugin for [Orb of Creation](https://store.steampowered.com/app/1910680/Orb_of_Creation/) that fixes late-game slowdowns, removes several progression caps, and cleans up the UI.

The mod is applied at runtime with HarmonyX. It does not replace any game files, and the plugin DLL is the only file you need to install.

## What it does

### Performance and large-number support

- **BigDouble replacement** - swaps the game's number type for a 16-byte BreakEternity-style implementation with a much larger exponent range, an LRU cache, and faster arithmetic. Existing saves and asset values are converted on read.
- **Bulk resource level-ups** - `ResourceSO.CheckIfLeveledUp` uses an analytic cost model instead of looping one level at a time, so dumping huge amounts of resources no longer stalls the game.
- **Mastery XP** - `ExperienceContainer.GetGainedLevelsList` computes gained levels directly instead of iterating for every level, keeping mastery gains fast even at extreme XP values.
- **Rating calculations** - trigger counts and trigger chances are computed in O(1) rather than looping, and the x100 trigger hardcap is removed.
- **Level All Spells** - the "level all" button now processes spells for up to 250 ms per click instead of freezing or crashing on large spell lists.

### Progression tweaks

- **Research queue** - queued research levels complete together in one step instead of one at a time.
- **Achievements** - most achievements have no level cap. `OrbularGrowth` is capped at 60 and `ChallengeSavant` at 23. `PerfectLuck` also gains a 2% Luck penalty reduction and +1 Luck limit through its completion effects.
- **Challenges** - all challenges can be leveled without limit, except `WeakenedTimeRunes`.
- **Steam achievements** - fixes unlock checks for `Spellslinger`, `OrbularGrowth`, `ChallengeSavant`, and `BountyBoard`.

### UI

- Cleaner `BigDouble` formatting, including `NaN`/`Infinity` handling and unbounded scientific notation.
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

> **Save note:** The mod writes numbers in an extended string format. Back up your save before installing. Saves created or re-saved with the mod loaded may not be readable by an unmodded game.

## Building from source

Requirements: .NET SDK and the Steam version of the game installed at the default path.

```powershell
dotnet build OrbQoLMod/OrbQoLMod.csproj -c Release
```

The project references the game assemblies from `C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation`; update the `HintPath` entries in `OrbQoLMod/OrbQoLMod.csproj` if your install is elsewhere. A successful build copies `OrbQoLMod.dll` into the game's `BepInEx\plugins\` folder automatically. `OoC Assets/` is not required for the build.

## Reference assets

`OoC Assets/` is **not included in this repository**. It contains optional, read-only reference data extracted from the game and is not required to build or run the mod. If you want it locally, you must supply your own copy; it is excluded by `.gitignore` and will not be committed.

## Project layout

- `OrbQoLMod/Plugin.cs` - BepInEx entry point.
- `OrbQoLMod/Patches/` - one file per patched game type or feature.
- `OrbQoLMod/Patches/BigDouble.cs` - the replacement number type, forwarders, and serialization patches.
- `OoC Assets/` - optional, user-supplied reference data; not included in the repository.
- `AGENTS.md` - notes on the patch architecture and the HarmonyX struct-return rules used by this project.

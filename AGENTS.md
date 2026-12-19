# OrbQoLMod Agent Guide

This is a BepInEx 5 plugin for **Orb of Creation**. It uses **HarmonyX** (the Harmony 2.2-compatible fork shipped with BepInEx 5) to patch the game at runtime.

- Game install is hardcoded in `OrbQoLMod/OrbQoLMod.csproj`:
  `C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation`
- Build with `dotnet build OrbQoLMod/OrbQoLMod.csproj`.
- The build copies `OrbQoLMod.dll` into `BepInEx/plugins`.
- `OoC Assets/...` is read-only reference data. Never write to it.
- Read `OoC Assets/ExportedProject/Assets/Scripts/...` for game scripts.
- This project is connected to a repo (`https://github.com/kmccord1/OrbQoLMod`), do not push anything, this should be left to the user, it is a good idea though to check current state on git.

## Working rules (read first)

- **Keep personal information and runtime process IDs out of tracked files.** Local usernames, real names, email addresses, machine-specific paths, credentials/tokens, and process IDs (PIDs) from test or profiling runs are private runtime details, not project data. Before staging or committing (REMINDER: dont do this yourself unless user asks), review the complete diff and search tracked files for these values; use placeholders such as `C:/Users/<User>/...`, environment variables, or relative paths in docs, scripts, and code. Keep raw logs, captures, dumps, validation reports, and diagnostic output containing usernames, local paths, or PIDs under ignored `profiles/`, not in tracked files, test fixtures, commit messages, or PR text. If any sensitive or transient identifier reaches a commit, redact it and rewrite the affected commit(s): deleting it in a later commit is not enough because history retains it. If the commit was already pushed, tell the user; do not rewrite the remote yourself.
- **BigDouble work must be O(1).** Patches that handle BigDouble values must not loop, recurse, or iterate over any value-derived range, including magnitude, layer (layers can be as large as `1e308`), level, or quantity. Otherwise they become unusable at extreme values. Tie-break priority is accuracy first, performance second, while keeping implementations O(1) wherever possible. **This mostly applies to ANY work done in this mod, prioritize one-shot O(1), over a lazy low-effort binary search.**
- **BreakEternity's BigDouble math can be unrepresentable at layers >0 and <0.** Operations such as adding, subtracting, multiplying, dividing can mean absolutely nothing againt extremely large values such as ee10 or greater. Make sure BigDouble work does not break on larger layers and works in the full layers 0 - 1.79e308 range, including tiny layers like -1 and lower.
- **Do not introduce new save fields for BE sidecars** (for example `____BD` or `____BIG` fields). Keep the existing save schema; serialize sidecar values through existing fields/compatible JSON values, never by adding new persistent members to game save data types.
- **If a large task gets stuck after many changes, do NOT revert or undo it yourself.** Report the blocking issue and ask for help. Leave undoing large changes to the user.
- **Build and TestSave need no separate elevation request in the current DSH desktop profile.** Its tool allowlist already covers the exact build command `dotnet build OrbQoLMod/OrbQoLMod.csproj` and `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/TestSave.ps1` with any arguments. Do not ask the user for elevation or pass `sandbox_permissions`/`justification` for those commands. This does not permit agents to run the windowed profiling scripts.

## Project layout

- `Plugin.cs` — BepInEx entry point. Calls `HarmonyInstance.PatchAll()`, then `BigDoublePatch.InitializeStaticValues()`, then subscribes to scene loading.
- `Patches/` — gameplay Harmony patches only: one file per patched game type (or feature). Gameplay patch classes live in `OrbQoLMod.Patches`.
- `Utils/` — non-patch helpers (`MultiBuy_Helpers` in namespace `OrbQoLMod.Helpers`, `ScalingModel`). If a file contains no Harmony patch, it belongs here, not in `Patches/`.
- `Tests/` — test-only code, diagnostics, and headless test support (`MultiBuyTests.cs`, `CostModelTests.cs`, `CostAudit.cs`, `TestSaveMode.cs`, `TestSaveAudio.cs`). Test-support patches belong here; do not put gameplay patches here.
- `Patches/BigDouble.cs` — the BreakEternity `BigDouble` replacement, external-value storage, forwarders, and serialization patches. This is a large generated compatibility layer; keep the redirect strategy intact when editing.

## Patch naming and file conventions

- Patch files are named after the original game file/type they patch: `ResourceSO.cs`, `ExperienceContainer.cs`, `AdvancementSO.cs`, and so on.
- Harmony patch classes are named `<PatchedType>_<PatchedMember>`: `ResourceSO_CheckIfLeveledUp`, `ExperienceContainer_GetGainedLevelsList`, `AdvancementSO_GainLevels`. Constructors use `<PatchedType>_Constructor` or `<PatchedType>_CopyConstructor`.
- Reusable non-patch logic for a patched type goes in a `<PatchedType>_Helpers` class in that type's patch file. Do not introduce ad-hoc helper class names for patch support code.
- Keep patches for different game types in their own files. If a feature needs to patch another type, put those patches in that type's file and share state through the relevant `_Helpers` class.
- Tests go in `Tests/`, named `*Tests.cs` or test-support files. They must not contain production patches.
- The utility namespace is `OrbQoLMod.Helpers` (not `OrbQoLMod.Utils`) because the game already has a `Utils` type; `using OrbQoLMod.Utils;` would shadow it inside `OrbQoLMod.Patches`.

## Current patch architecture

### BigDouble replacement

The game's original `BigDouble` is a 16-byte value type:

```csharp
double mantissa;
long exponent;
```

`Patches/BigDouble.cs` defines `BreakEternity.BigDouble`, which still has the 16-byte ABI shape but is **not a compact self-contained value anymore**. Small/new-format values are stored inline as:

```csharp
double magBits;
ulong layerStorage; // tag + sign + layer bits
```

Very large layers, and any value whose layer exceeds `MAX_LAYER` (`1152921504606846975.0`), are stored as an **external handle**: `layerStorage` becomes `EXTERNAL_MARKER | index`, and the actual value lives in the global `BigDoubleExternals` list as a three-double struct:

```csharp
internal sealed class BigDoubleExternal
{
    public readonly double Sign;
    public readonly double Mag;
    public readonly double Layer;
}
```

The 16-byte ABI slot is therefore not a compact number for these values: it is a tagged pointer/index into the shared 3-double backing store. Copies copy the handle; external entries are globally deduplicated by `(Sign, Mag, Layer)` and are not freed. Use the `sign`/`mag`/`layer` properties or `ToNew`; do not read the raw `magBits`/`layerStorage` fields as if they were the value. `ToOld`/`ToNew` reinterpret the same 16 bytes, so handles survive the old ABI.

Key pieces:

- `BigDoubleBridge.ToNew(OldBigDouble)` — reinterprets a tagged value (inline or external handle), or detects a legacy `(mantissa, exponent)` value and converts it via `Normalize`.
- `BigDoubleBridge.ToOld(NewBigDouble)` — reinterprets the new 16-byte layout back into the old struct storage.
- `BigDoubleForwarders` — exact-signature forwarding methods used as redirect targets. They keep the old parameter/return shape and internally use `ToNew`/`ToOld`.
- `BigDoubleRedirectPatch` — uses `Transpilers.ReplaceWith` to replace the old `BigDouble` method bodies with matching forwarder bodies.
- `BigDoubleStructCallRedirectPatch` — scans game IL (including this mod's own assembly) and redirects call sites/delegates for the four struct-return instance methods that must not be Harmony-patched.
- `BigDoubleConverterReadJsonPatch` / `BigDoubleConverterWriteJsonPatch` — replace `BreakInfinity.BigDoubleConverter` serialization.
- `BigDoublePatch.InitializeStaticValues()` — rewrites the old `BigDouble.Zero/One/MaxValue/NaN/Infinity` static fields to new-format values after `PatchAll`.

### New-format tag and legacy values

New values carry a tag in the high bits of `layerStorage`:

- `10` — inline new-format value (`magBits` + packed sign/layer).
- `11` — external handle (`BigDoubleExternals` index).

`ToNew` treats tagged values as new-format and untagged 16-byte values as legacy `BigDouble(mantissa, exponent)` values, converting them lazily. This is why old saves and old serialized asset values keep working without rewriting the read-only assets.

`BigDouble.PositiveInfinity` is represented by infinite `mag` (not by an external layer). Comparisons must keep infinity above all finite multi-layer values; `cmpabs` special-cases infinite magnitudes for that reason. Do not use `BigDouble.MaxValue` as an “unbounded” sentinel: it is only `10^long.MaxValue` (~`ee18.96`). Use `PositiveInfinity` and the overflow-safe helpers below.

`BigDouble(mantissa, exponent)` is intentionally kept compatible with the legacy constructor. New internal construction uses the new-format constructors/factories.

### BigDouble sidecars

`StructureSO`, `ResearchSO`, and `UpgradeSO` keep their game-facing `int`/legacy fields, but the authoritative large values live in `ConditionalWeakTable` sidecars backed by BE `BigDouble` (for example `ResearchSO_LevelHelpers`, `StructureSO_LevelHelpers`, `UpgradeSO_LevelHelpers`). The int fields are mirrors for the game ABI; do not treat them as the source of truth when the sidecar exists.

- Use the `_LevelHelpers` accessors for reading/writing level/quantity/queued state.
- Save data writes sidecar values as BE strings and restores them after the legacy save object is applied.
- Extreme values remain BE `BigDouble`; only the game-facing mirror is clamped to `int`.


### Serialization

- Writes use the new BreakEternity string format (for example `"1.25e2109"` or `"ee18"`).
- Reads accept:
  - new strings,
  - old JSON arrays `[mantissa, exponent]`,
  - old JSON objects with `mantissa`/`exponent`.
- Old data is converted to the new format and re-saved as strings.

### Methods that must not be Harmony-patched

The following old `BigDouble` members are value-type instance methods that return `BigDouble` and are therefore vulnerable to the HarmonyX struct-return bug:

- `AsPercent`
- `AsPenaltyPercent`
- `Invert`
- `InvertExponent`

They are **not** patched. Instead, `BigDoubleStructCallRedirectPatch` rewrites `call`, `callvirt`, `ldftn`, and `ldvirtftn` instructions at their call sites to `FW_*` forwarders (including by-value `*Delegate` variants). The scan covers `Assembly-CSharp`, `Assembly-CSharp-firstpass`, and `OrbQoLMod` itself.

Old `BigDouble` constructors are also left unpatched. They call the patched static `Normalize`/`FromMantissaExponentNoNormalize` methods and initialize correctly without a struct-return detour.

### Patch code and BE BigDoubles

Do patch arithmetic in the new BreakEternity type. Alias it per file, inside the namespace block:

```csharp
namespace OrbQoLMod.Patches
{
    using BigDouble = BreakEternity.BigDouble;
```

- `BreakEternity.BigDouble` has implicit conversions to/from `global::BigDouble`, so game API values can be assigned and passed directly; the conversions bridge through `BigDoubleBridge`.
- Harmony-facing signatures and `HarmonyPatch` type arrays must use `global::BigDouble` (the legacy 16-byte ABI). Prefix/postfix parameters have to match the game signature exactly.
- Use `.log10()` / `.log(BigDouble)` (returns BE `BigDouble`). The static `BigDouble.Log10` returns a `double` and loses range at large layers.
- Do not trust subtraction for very large values: BE addition/subtraction returns the larger operand once either operand is layer 2+ or the magnitudes differ by more than ~16 orders. Use `BigDoubleMath.IsNegligible`, `BigDoubleMath.CanRepresentDifference`, and `BigDoubleMath.SubtractOrKeep` to skip the difference and set the result directly.

### Patch behavior notes

- `RatingReport` is a struct. Its `GetBaseChanceAtTrigger` method cannot be safely Harmony-patched because it returns `BigDouble`. The mod's `RatingReport_Helpers.GetBaseChanceAtTrigger`/`GetPenaltyPercent` reimplement the penalty-sensitive path and explicitly call the BreakEternity forwarder.
- `ToString` and the `Equals(object)`/`CompareTo(object)` overloads are deliberately left on the original implementation; they call patched members internally. `Utils.BeautifyNumber` handles new-format formatting quirks (for example Infinity).
- `ToInt`/`ToLong` are clamped and NaN-safe to avoid overflow from malformed or infinite values.

### Other patches

Most other patches are conventional Harmony prefixes that return `false` to replace an expensive or undesirable original method:

- `AchievementSO` / `ChallengeSO` — tweak achievement/challenge limits in `Initialize`.
- `ExperienceContainer` — replaces the mastery XP level loop with a bounded/analytic calculation.
- `RatingReport` — O(1) trigger-chance calculations and upgraded tooltip display.
- `ResearchSO.SetLevel` — completes queued research levels together.
- `ResearchSO` — full BE sidecars for level/queue/self-bonus; O(1) cost model covers per-level modifiers and cost wedges with live modifier order; queue range follows the purchased level (bonus levels are display/effect state, matching the game), uses live leeway, max-investment, requirement modifiers, and nested `OrRequirement`/`AndRequirement` conditions, and floors all percentage/max queue counts so fractional levels are never queued.
- `ResourceSO.CheckIfLeveledUp` — advancement gain model applies post-level progression-cap modifiers in order; covered for cap multipliers from x0.01 through x1e-300 and xF1e-300.
- `PlotNodeSO` — bulk guards for size-mod loops so huge expired phase counts cannot freeze the game.
- `SpellManager.TryLevelAllSpells` — bounds the level-all loop to avoid freezes.
- `Utils` — number formatting for the new BigDouble representation.

## HarmonyX usage

HarmonyX documentation: https://github.com/BepInEx/HarmonyX/wiki

Always patch at runtime from the plugin. Typical patterns:

### Annotation patches

```csharp
[HarmonyPatch(typeof(GameType), nameof(GameType.Method))]
public static class GameType_Method
{
    [HarmonyPrefix]
    public static bool Prefix(GameType __instance, ref int __result)
    {
        __result = 42;
        return false; // skip the original method
    }
}
```

Overloads can be disambiguated with argument types:

```csharp
[HarmonyPatch(typeof(GameType), nameof(GameType.Method), new[] { typeof(int), typeof(string) })]
```

Other useful patch attributes:

- `[HarmonyPostfix]` — runs after the original.
- `[HarmonyTranspiler]` — rewrites IL.
- `[HarmonyFinalizer]` — runs even when the original throws.
- `[HarmonyReversePatch]` — call the original implementation from a patch.
- `[HarmonyPatch(..., MethodType.Constructor)]`
- `[HarmonyPatch(..., MethodType.StaticConstructor)]`
- `[HarmonyPatch(..., MethodType.Getter)]` / `MethodType.Setter`

Prefixes can inject:

- `__instance` — target instance (or `ref T __instance` for structs).
- `__result` — return value (use `ref` where needed).
- `__state` — data passed from prefix to postfix.
- `__originalMethod` — the patched `MethodBase`.
- `___fieldName` — private field.
- `__0`, `__1`, ... — original arguments by position.
- `ILGenerator` — available to transpilers.

Returning `false` from a prefix skips the original. Postfixes can modify the result with `ref __result`.

### Manual patching

`PatchAll` is not required. You can patch a specific method directly:

```csharp
var harmony = new Harmony("OrbQoLMod");
MethodInfo original = AccessTools.Method(typeof(GameType), "Method");
harmony.Patch(
    original,
    prefix: new HarmonyMethod(typeof(MyPatch), nameof(MyPatch.Prefix)),
    postfix: new HarmonyMethod(typeof(MyPatch), nameof(MyPatch.Postfix)),
    transpiler: new HarmonyMethod(typeof(MyPatch), nameof(MyPatch.Transpiler)));
```

Use manual patching when the target is selected dynamically, when you only want a single patch, or when `TargetMethods`/`PatchAll` would be too broad.

### Transpilers

Transpilers receive `IEnumerable<CodeInstruction>` and can rewrite, insert, or remove instructions:

```csharp
[HarmonyTranspiler]
public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
{
    foreach (CodeInstruction instruction in instructions)
    {
        // inspect / replace instruction
        yield return instruction;
    }
}
```

Useful helpers:

- `Transpilers.MethodReplacer(instructions, from, to)` — redirect calls.
- `Transpilers.ReplaceWith(method, il)` — replace the entire body with another method's IL.
- `AccessTools.Method`, `AccessTools.PropertyGetter`, `AccessTools.Field` — reflection helpers.
- `CodeInstruction.Call`, `CodeInstruction.LoadArgument`, etc. — instruction construction.

For dynamic target selection, use a `[HarmonyPatch]` class with:

```csharp
private static IEnumerable<MethodBase> TargetMethods()
{
    yield return AccessTools.Method(typeof(GameType), "SomeMethod");
}
```

`HarmonyInstance.PatchAll()` scans the assembly for annotated patch classes. Call it once during `Awake`.

The project references the game assemblies with `Publicize=true`, so private fields/methods are visible to the compiler (for example `__instance.experience`).

## NEVER use a preloader

Do not add a BepInEx preloader patcher, a preloader assembly, or any change to `doorstop_config.ini`/preloader entry points.

Reasons:

- It complicates installation: users expect a single plugin DLL in `BepInEx/plugins`.
- It requires extra files, load-order coordination, and version-specific handling.
- It makes debugging and uninstalling harder.
- Everything needed here can be done at runtime with HarmonyX: prefixes/postfixes, transpilers, call-site redirects, and reflection.

If an assembly-level rewrite ever feels necessary, implement it from the plugin at runtime (for example by scanning IL and redirecting call sites) instead of adding a preloader.

## HarmonyX struct-return corruption bug (READ THIS)

HarmonyX in BepInEx 5 uses the Harmony 2.2-era patching backend. Patching a method that returns a struct can corrupt the stack, especially when the method also has a value-type `this` and/or several struct parameters. Symptoms include:

- Return values that are `1`, `0`, or garbage.
- Data that changes between game boots.
- Randomly missing or corrupted values in game state/UI.

Issue and background: https://github.com/pardeike/Harmony/issues/527

Rules for this project:

1. Never patch a value-type instance method that returns a struct with a prefix/postfix that writes `__result`.
2. Do not use `Transpilers.ReplaceWith` on a value-type instance method that returns a struct.
3. Do not patch struct constructors.
4. Redirect call sites instead: patch the caller's IL and replace the call with a static forwarder whose stack signature matches the old call (including a `ref` first argument for value-type instance methods). The forwarder can reinterpret the struct safely.
5. If a struct method must be changed, reimplement the logic in a normal static helper in this mod and call it from a safe patch/prefix, rather than patching the struct method itself.

The BigDouble redirects in `Patches/BigDouble.cs` follow these rules. Preserve them when adding new patches.

## CPU and memory profiling (follow this when looking for optimization targets)

- **CPU performance — Superluminal Performance.** Use it to find and compare real CPU hot functions/call paths: sampled native + managed stacks, thread activity, exclusive/inclusive time. It is the CPU profiler. Follow the linked DSH Superluminal MCP tools; they analyze saved captures.
- **Memory — Owlcat Mono Profiler.** Use it to find and compare managed allocation types/call stacks, heap growth, and the process committed/working-set/GC-heap series. It is the memory profiler. Use `scripts/OwlcatQuery.ps1` on saved `.owl` captures.

A lower CPU number does not show an allocation improvement, a smaller heap/growth result does not show a CPU improvement, and a passing build or functional test shows neither. Read [docs/PROFILING.md](docs/PROFILING.md) for the installed layout, commands, limitations, and validation evidence before using the tools.

### Required workflow

1. **Define the target and baseline.** Identify the save, action, and time window that exercise the changed code. Capture the baseline for that scenario before optimizing when possible; use the same save, duration, and activity for baseline and candidate. Include startup in the recordings, so choose enough duration to reach and repeat the real action after the save loads. A new capture for a different scenario is not a before/after comparison.
2. **Request user-run live captures.** Coding agents must **never launch the game windowed**, including by running `scripts/ProfileCpu.ps1` or `scripts/ProfileMemory.ps1`. Ask the user to run the relevant scripts from a PowerShell terminal in the repository with a clear filename label, for example:
   - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ProfileCpu.ps1 -DurationSeconds 60 -Label <scenario-before>`
   - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ProfileMemory.ps1 -DurationSeconds 60 -Label <scenario-before>`
   The CPU script self-elevates for Superluminal, resolves symbols, and prints the analyzed `profiles/cpu/<stem>/<stem>.session` path. The memory script records the ordinary modded game with the local bridge and prints `profiles/memory/<stem>.owl`; the user should close the game normally only after `Memory capture saved` so the script removes the bridge. Both recordings include startup and may take time after gameplay ends to pack/resolve.
3. **Analyze both saved results yourself.** Refresh the DSH `mcp__superluminal__*` tool names from the live tools object. Open the **inner `.session` file** with `session.Open`, not the directory or raw `.etl`. Check capture duration/process/thread metadata, inspect `functionlist.Open` (regex full-match, for example `.*OrbQoLMod.*`, no Limit there) then `GetFunctions`, and use call-graph tools to locate callers/callees. For memory run `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/OwlcatQuery.ps1 -Capture profiles/memory/<stem>.owl -Command summary`, then use `frames`, `top-types`, `growth`, and call-stack/object commands to find when and where allocations grow. The wrapper sets the required workspace TEMP root; do not bypass it.
4. **Optimize from evidence, then repeat both checks.** Change one hypothesis at a time, rebuild, get the candidate captures for the same scenario, and compare both CPU and memory. Headless captures may validate that instrumentation works, but batchmode has no representative gameplay frame series and does not replace live measurements. Headless `scripts/TestSave.ps1` runs still establish functional/save correctness independently; they do not establish a performance or allocation win.
5. **Report evidence, not guesses.** Before finishing, list the actual baseline and candidate capture paths (or the paths the user supplied) and the observed CPU hot-path and memory-growth results for each. State the workload and any missing representative data. If the user has not supplied live captures, explicitly say **live CPU and memory validation is pending user-run captures** and give the exact commands needed; never claim both profiling checks were completed or that the change improved CPU or memory when only a build/test or a headless smoke capture exists.

Superluminal on this machine is a locally patched install with the updater disabled and trial token removed; its MCP works without activation. Typical tools under `profiles/` are ignored local binaries. Do not reinstall, run a Superluminal installer/repair/update, restore originals over the installed binaries, commit `profiles/`, or redistribute patched Superluminal files. Do not stage `OwlcatProfilerBridge.dll` in a shipped plugin set; the local memory script stages and removes it for a capture only. Agents analyzing saved captures do not need to launch the game and must not modify installed profiler binaries.

## Real-save headless testing (`-testsave`)

Gameplay/save changes must be exercised against a real save. Launching with `-testsave`:

- boots straight into the `Main` scene (no menu interaction),
- forces save slot 1 (or `-testsave-slot <n>`),
- copies `ooc_save_<slot>.sav` and its `.bak.sav` into `<Application.persistentDataPath>/orbqolmod-testsave/`,
- redirects every `SaveStateManager` save path there and allows saving to the temp copy,
- keeps delete and PlayerPrefs write entry points disabled.

The real save files are only read once to make the copy; the game never opens them for writing. Do not redirect any save path back to the real save directory.

Use the helper script for the full path (it requests a temp save near the end, verifies the temp save was written, and verifies the real save hashes are unchanged):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/TestSave.ps1
```

Direct launch (the script wraps this):

```powershell
& "<game>\Orb Of Creation.exe" -batchmode -nographics -testsave -logFile <path>
```

Options: `-Slot <n>` (default 1), `-Seconds <n>` (default 0, optional post-READY exercise time), `-ReadyTimeoutSeconds <n>` (default 10), `-SaveTimeoutSeconds <n>` (default 10), `-CloseTimeoutSeconds <n>` (default 10), `-TestTimeoutSeconds <n>` (default 30), `-VerboseLogs`. The script exits non-zero if READY is not reached, the save is not loaded, the temp save was not written, any log exception is found, or any real `ooc_save_*` file changed.

When running the multibuy suite (`OOC_MULTIBUY_TEST=1`), omit `-Seconds`; the script waits for `[MultiBuyTest] DONE`, then requests the temp save and waits for the actual save-complete marker. The suite finishes in about 3.2 seconds of test execution. The script prints lifecycle timings (`launch-to-main`, `main-to-save-loaded`, `launch-to-ready`, `ready-to-test-done`, `ready-to-save-request`, `save-request-to-saved`, `close-request-to-closed`, `total`, `wall`); stage timings are logged as `[MultiBuyTest] stage <name> ms=... total=...` in `BepInEx/LogOutput.log` and echoed under `=== test stage timings ===`. The slowest stages are `accuracy` (~1.7s), `research-scaling-accuracy` (~0.5s), and `echo-power-averages` (~0.65s).

Save time is actual game save work and **varies a lot based on what is in the save** (roughly 2-4+ seconds, sometimes more with large extreme-value state). Do not treat a long `save-request-to-saved` as a hang or as script idle; the script is waiting for the real save-complete marker and verifies the file afterward. Current floor on this machine is roughly 9.4s without tests (boot ~5.2s, load-to-READY ~2.0s, save ~2-4s, close ~0.1s) and ~11-13s with the full multibuy suite.

Markers to look for in `BepInEx/LogOutput.log`:

```text
[TestSave] enabled slot=1 writable=true ...
[TestSave] scene-loaded=Main
[TestSave] save-loaded=True slot=1
[TestSave] READY saveFound=True slot=1
[TestSave] save-request received
[TestSave] save-requested slot=1 path=...orbqolmod-testsave\ooc_save_1.sav
[TestSave] save-complete exists=True
```

The game does not exit on its own; terminate only the `-testsave` process tree (the script does this). Never launch the game windowed from an agent — windowed/UI verification remains user-run.

## Development checklist

1. Identify the target method and its exact overload.
2. Prefer a prefix or postfix when the method returns a reference type, primitive, or void.
3. Use a transpiler only for IL-level changes or call-site redirects.
4. Check the return type and `this` type: if either is a struct, follow the struct-corruption rules above.
5. Build with `dotnet build OrbQoLMod/OrbQoLMod.csproj`.
6. Testing: agents must ONLY run headless checks, `-batchmode -nographics -logFile <path>`. For gameplay/save changes, always test with a real save using `-testsave` (prefer `scripts/TestSave.ps1`) and wait for `[TestSave] READY` with `save-loaded=True`; confirm the real save files are unchanged and the temp save was written. Never launch the game in windowed mode. Windowed tests (for example UI/tooltip verification) have to be run by the user; ask them to test and report back.
8. Remove temporary debug logging before finishing.
9. Keep Harmony-bound types on `global::BigDouble`; use the per-file BE alias for the math and layer-aware skips.

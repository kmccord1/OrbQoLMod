# OrbQoLMod Agent Guide

This is a BepInEx 5 plugin for **Orb of Creation**. It uses **HarmonyX** (the Harmony 2.2-compatible fork shipped with BepInEx 5) to patch the game at runtime.

- Game install is hardcoded in `OrbQoLMod.csproj`:
  `C:\Program Files (x86)\Steam\steamapps\common\Orb of Creation`
- Build with `dotnet build OrbQoLMod/OrbQoLMod.csproj`.
- The build copies `OrbQoLMod.dll` into `BepInEx/plugins`.
- `OOC Assets/` is read-only reference data. Never write to it.

## Project layout

- `Plugin.cs` — BepInEx entry point. Calls `HarmonyInstance.PatchAll()`, then `BigDoublePatch.InitializeStaticValues()`, then subscribes to scene loading.
- `Patches/` — one file per patched game type (or feature). All patch classes live in `OrbQoLMod.Patches`.
- `BigDouble.cs` — the BreakEternity `BigDouble` replacement, LRU cache, forwarders, and serialization patches. This is a large generated compatibility layer; keep the redirect strategy intact when editing.
- `Utils.cs`, `RatingReport.cs`, `ResourceSO.cs`, etc. — targeted gameplay/QoL patches.

## Patch naming and file conventions

- Patch files are named after the original game file/type they patch: `ResourceSO.cs`, `ExperienceContainer.cs`, `AdvancementSO.cs`, and so on.
- Harmony patch classes are named `<PatchedType>_<PatchedMember>`: `ResourceSO_CheckIfLeveledUp`, `ExperienceContainer_GetGainedLevelsList`, `AdvancementSO_GainLevels`. Constructors use `<PatchedType>_Constructor` or `<PatchedType>_CopyConstructor`.
- Reusable non-patch logic for a patched type goes in a `<PatchedType>_Helpers` class in that type's patch file. Do not introduce ad-hoc helper class names for patch support code.
- Keep patches for different game types in their own files. If a feature needs to patch another type, put those patches in that type's file and share state through the relevant `_Helpers` class.

## Current patch architecture

### BigDouble replacement

The game's original `BigDouble` is a 16-byte value type:

```csharp
double mantissa;
long exponent;
```

`Patches/BigDouble.cs` defines `BreakEternity.BigDouble`, a 16-byte struct with `double mag` and `ulong layerStorage`, plus a merged `LRUCache`. Because a managed type cannot simply be replaced in a loaded assembly, the old type's methods are redirected to the new implementation.

Key pieces:

- `BigDoubleBridge.ToNew(OldBigDouble)` — reinterprets a tagged value, or detects a legacy `(mantissa, exponent)` value and converts it via `Normalize`.
- `BigDoubleBridge.ToOld(NewBigDouble)` — reinterprets the new 16-byte layout back into the old struct storage.
- `BigDoubleForwarders` — exact-signature forwarding methods used as redirect targets. They keep the old parameter/return shape and internally use `ToNew`/`ToOld`.
- `BigDoubleRedirectPatch` — uses `Transpilers.ReplaceWith` to replace the old `BigDouble` method bodies with matching forwarder bodies.
- `BigDoubleStructCallRedirectPatch` — scans game IL (including this mod's own assembly) and redirects call sites/delegates for the four struct-return instance methods that must not be Harmony-patched.
- `BigDoubleConverterReadJsonPatch` / `BigDoubleConverterWriteJsonPatch` — replace `BreakInfinity.BigDoubleConverter` serialization.
- `BigDoublePatch.InitializeStaticValues()` — rewrites the old `BigDouble.Zero/One/MaxValue/NaN/Infinity` static fields to new-format values after `PatchAll`.

### New-format tag and legacy values

New values carry a tag in the high bits of `layerStorage` (top two bits `10`). `ToNew` treats tagged values as new-format and untagged 16-byte values as legacy `BigDouble(mantissa, exponent)` values, converting them lazily. This is why old saves and old serialized asset values keep working without rewriting the read-only assets.

`BigDouble(mantissa, exponent)` is intentionally kept compatible with the legacy constructor. New internal construction uses the new-format constructors/factories.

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
- `ResourceSO.CheckIfLeveledUp` — replaces the repeated level-up loop with a direct formula.
- `RatingReport` — O(1) trigger-chance calculations and upgraded tooltip display.
- `ResearchSO.SetLevel` — completes queued research levels together.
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

Options: `-Slot <n>` (default 1), `-Seconds <n>` (default 15, time the loaded save runs), `-VerboseLogs`. The script exits non-zero if READY is not reached, the save is not loaded, the temp save was not written, any log exception is found, or any real `ooc_save_*` file changed.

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
7. Remove temporary debug logging before finishing.
8. Keep Harmony-bound types on `global::BigDouble`; use the per-file BE alias for the math and layer-aware skips.

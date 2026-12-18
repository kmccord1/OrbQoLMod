# Profiling OrbQoLMod

Use both profilers when changing runtime project code. **Superluminal is the CPU profiler; Owlcat Mono Profiler is the memory profiler.** A CPU result does not establish an allocation improvement, and a smaller managed heap does not establish a CPU improvement.

## What is installed and what it answers

| Tool | Questions it answers | Main limits |
| --- | --- | --- |
| Superluminal Performance | Which native or managed functions consume CPU? Which threads are busy? What are the exclusive/inclusive costs and call paths of a patched helper or a BigDouble conversion? | CPU sampling, not a memory profiler. The live game is recorded from startup, so short gameplay events need a suitable duration. |
| Owlcat Mono Profiler | Which managed types allocate? What survives? How does the tracked Mono heap grow across recorded frames? What are the process committed memory, working set, and GC heap? | Managed Mono heap and process-level memory, not attribution of native Unity allocations. Recording slows the game and can create multi-GB captures. |

The installed Superluminal agent and Owlcat bridge are **local development tools**. Do not add them to a release install or publish patched Superluminal binaries. Captures, extracted databases, symbol caches, and downloaded tools live under the ignored `profiles/` directory.

## Local installation layout

- **Superluminal CPU:** installed in `C:/Program Files/Superluminal/Performance`, with the x64 Unity agent `Unity/x64/mono-profiler-superluminal.dll` copied beside `Orb Of Creation.exe`. `Profiler.exe` and `SuperluminalCmd.exe` have local patches removing the automatic-update/licence-trial requirement. The updater executable has been removed from the installation directory, and the original binaries and trial token were deleted at the user’s request. **Do not run an installer, repair, or manual update**: that would undo the local patches. Verified patched SHA-256 values are `8CA57767DE4ABD22D9A850235581BC5B4BF1C524DA4FB8900C80F20190F65177` for `Profiler.exe` and `DA2F8FC3176B68558F4ECB64D18185A5B90D36706C14B00D1F7850033C2F6509` for `SuperluminalCmd.exe`; `SuperluminalAutoUpdater.exe` is absent from the install directory.
- **DSH integration:** Superluminal is registered as a managed **Custom MCP server** in the desktop DSH profile at `C:/Users/<User>/.dsh/profiles/desktop/cordis.patch.yml` (row id `mcp-server-superluminal`, name `@deepseek-ai/dsh-mcp-manager/server`, `serverName: superluminal`). The registration lives outside this project workspace; no workspace MCP bundle or profile dependency is used. DSH launches the installed `C:/Program Files/Superluminal/Performance/SuperluminalCmd.exe` with the argument `mcp` over stdio. The live server exposes 21 `mcp__superluminal__*` tools. Tool names include runtime-generated suffixes: look them up from the `tools` object instead of hard-coding a suffix. On another DSH profile, add Superluminal as a Custom MCP server (stdio command `SuperluminalCmd.exe`, argument `mcp`) or add an equivalent managed row in that profile’s `cordis.patch.yml`, using that machine’s CLI path. No activation is needed on this machine: after removing the trial token, real capture open, process/thread metadata, managed function tables, and call-graph open were verified through these tools.
- **Owlcat memory:** the local build is from upstream [OwlcatGames/OwlcatMonoProfiler](https://github.com/OwlcatGames/OwlcatMonoProfiler) commit `c5a4b802e6fa0be31b2dae67e10f695c70f87dc7` (version 0.7.0). The scratch source is `profiles/_owlcat-src`; the Release build tree is `profiles/_owlcat-build-ninja`. The reliable binaries are `profiles/_owlcat-build-ninja/owl_capture/owl_capture.exe` and `owl_query/owl_query.exe`. The runtime agent is `profiles/tools/OwlcatMonoProfiler/runtime/mono_profiler_mono.dll`, with the matching Unity Player PDB in `profiles/tools/OwlcatMonoProfiler/symbols/` and beside the game executable. Copies in the install directory can be quarantined, which is why the wrappers prefer the build-tree binaries.
- **Owlcat bridge:** [tools/owlcat-bridge/OwlcatProfilerBridge.cs](../tools/owlcat-bridge/OwlcatProfilerBridge.cs) is a tracked, local-only BepInEx plugin. It does nothing without `-owlcat-memory`; with it, the plugin loads the native agent and lets an external `owl_capture --attach` connect before the mod loads. `ProfileMemory.ps1` stages `OwlcatProfilerBridge.dll` into `BepInEx/plugins`, then removes only that file after the game exits. Always rebuild after editing the bridge: `dotnet build tools/owlcat-bridge/OwlcatProfilerBridge.csproj -c Release`. The script prefers `tools/owlcat-bridge/bin/Release/netstandard2.1/OwlcatProfilerBridge.dll`. The native attach mode lives in [tools/owlcat-capture/owl_capture.cpp](../tools/owlcat-capture/owl_capture.cpp). The bridge is deliberately outside the shipped plugin.

Unity MemoryProfiler snapshots were investigated and discarded for this Steam build: the release player did not produce a usable snapshot. Owlcat is the memory route used by this workflow. Superluminal recordings and Owlcat captures are separate captures; do not expect timestamps to align exactly.

## User-run live captures

**Only the user starts windowed captures. Coding agents must never invoke `ProfileCpu.ps1` or `ProfileMemory.ps1`, or otherwise launch the game windowed.** Agents can run read-only analysis on a saved capture, and may run ordinary `scripts/TestSave.ps1` headless checks. Both scripts start a new modded game window and include startup in the recording. For a representative gameplay measurement, allow enough time to load the save and reproduce the target; 45–60 seconds or more is usually more useful than the default. Use the same save and scenario for baseline and candidate captures. Move the mouse/play normally after the window opens so the sampled workload is the target. Leave enough free disk for raw captures, symbol resolution and extraction; keep required captures elsewhere before cleanup.

### CPU capture with Superluminal

From a PowerShell terminal in the repository:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ProfileCpu.ps1 -DurationSeconds 60 -FrequencyHz 8190 -MaxSizeMiB 2048 -Label combat-before
```

The script requests Windows elevation, stages the Unity agent if needed, and runs `SuperluminalCmd.exe run windows` with `-monoProfiler superluminal` on the modded game. It logs CLI output under `profiles/cpu/logs` (and may also create `profiles/cpu/sl-logs`), stops the game when the timer expires, and resolves symbols automatically. Leave the window open through symbol resolution. Omit `-NoResolve` for analysis; `-NoResolve` is only for archiving a raw `.etl`. Other parameters: `-Label` (filename-safe label, default `live`), `-GamePath`, `-SuperluminalPath`.

A successful resolved run prints and creates:

```text
profiles/cpu/cpu-<label>-<timestamp>/cpu-<label>-<timestamp>.session
profiles/cpu/cpu-<label>-<timestamp>.etl                 (raw input, can be much larger)
```

The `.session` path is the one to give the agent. It is the resolved Superluminal package; the MCP server does not accept the raw `.etl` or its containing directory as the session path.

### Memory capture with Owlcat

From a PowerShell terminal in the repository (ordinary user rights; no elevation needed):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ProfileMemory.ps1 -DurationSeconds 60 -Label combat-before
```

The script verifies the game is not already running, stages the local bridge, sets `OWLCAT_PROFILER_PORT=8899` (change with `-Port`), starts the normal windowed game with `-owlcat-memory` and the native runtime, attaches `owl_capture`, and records for `-DurationSeconds` (5–300, default 20). Play normally while recording. **Do not close the game until the script prints `Memory capture saved`.** After recording stops, close the game normally and leave the PowerShell window open until it exits: the script then removes the staged `BepInEx/plugins/OwlcatProfilerBridge.dll`. If a run is interrupted hard, confirm the game is closed and remove only that staged bridge file before the next run. Never remove `OrbQoLMod.dll`.

Successful output:

```text
profiles/memory/memory-<label>-<timestamp>.owl
profiles/memory/logs/memory-<label>-<timestamp>.capture.log
profiles/memory/logs/memory-<label>-<timestamp>.capture.stderr.log
```

`.owl` is the retained capture. Intermediate `.working.sqlite` files belong to the capture process; do not delete them while recording. The native profiler’s stderr can contain many harmless finalization warnings, so the launcher redirects stdout and stderr to separate files rather than treating warnings as failures.

## Agent analysis

### CPU: Superluminal MCP in DSH

Use the existing linked tools, not another CLI daemon. Inspect `Object.keys(tools).filter(k => k.includes("superluminal"))` in the current DSH runtime, because each tool name carries a stable-for-that-server suffix. Call the observed names; a model-generated suffix is not valid.

1. `session.Open` with `{ Path: "C:/.../profiles/cpu/<stem>/<stem>.session" }`. Use forward slashes and the inner `.session` file. The response contains a `SessionKey`.
2. Inspect the capture with `general.GetInformation({ SessionKey })`, `general.GetProcesses`, and `general.GetThreads`. Check duration, the `Orb Of Creation` process, and thread utilization before trusting a timing.
3. `functionlist.Open` accepts `SessionKey` and a full-match C++ regex in `FunctionNameRegEx`. Use `.*OrbQoLMod.*` for mod functions or `.*BigDouble.*` for wider matches. It has **no Limit argument**. Pass returned `FunctionListKey` to `functionlist.GetFunctions` with `Limit`, `Offset`, and optional filters. Each row includes module, name, function key, and exclusive/inclusive time. `functionlist.GetSource` uses the function-list key and function key.
4. For context use `callgraph.Open({ SessionKey })`, then `callgraph.Traverse` with the returned `CallGraphKey` and bounded depth/threshold arguments (for example `MaxNodeDepth`, `MinInclusivePctOfCallGraph`, or `MinInclusivePctOfParent`). Use observed schema names rather than the DSH wrapper guesses; unknown arguments are rejected. `callgraph.GetSource` retrieves source at a node.
5. Close the downloaded session with `session.Close({ SessionKey })` when finished. Capture files stay in `profiles/`.

Read the CPU numbers as sampling estimates for the recorded workload. Exclusive time identifies self-cost; inclusive time includes callees. Compare function costs and call paths for the same activity window across baseline/candidate captures; startup symbolization/conversion work is not a measure of steady-state gameplay. Headless captures can verify the pipeline but are not representative gameplay measurements.

### Memory: Owlcat query wrapper

From bash/PowerShell, for a saved capture:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/OwlcatQuery.ps1 -Capture profiles/memory/<capture>.owl -Command summary
```

The wrapper resolves the capture, selects the clean build-tree `owl_query.exe` first (falling back to the local tools copy), and sets **both `TEMP` and `TMP` to `profiles/tmp` for the child process only**. This is required: the default Windows Temp ACL rejected Owlcat extraction here. It prints Owlcat JSON and returns its exit code. Each query one-shot extracts the compressed capture into that workspace temp directory, so allow time and disk and close other memory-heavy tools. Queries can run sequentially; the wrapper is not a concurrent service. The retained `.owl` is read-only.

Commands and useful options:

- `summary` — allocation/free counts, heap peak/latest, process memory, type and call-stack counts.
- `frames --buckets N` — heap and process-memory timeline across the capture. Use this to locate a growth interval rather than blaming startup.
- `top-types --top N --sort bytes|count --type <substring>` — types at a point in time.
- `growth --base-from A --base-to B --top N` — types growing between time points; use the frame/time bounds shown by the query tool.
- `callstacks --top N --type <substring>` and `objects --top N --type <substring>` — allocation call paths and objects for a type.
- Common `--from`/`--to` filters narrow the analysis; native symbolication can be requested with `--symbols "dir1;dir2"` if needed. Run the wrapper with the command and options as separate arguments, for example `-Command frames --buckets 20`.

Key distinctions: `tracked_heap` is managed heap known to the profiler; `process_memory` is whole-process memory for the observed frames. Owlcat reports managed allocation/free events and stacks, so it cannot by itself prove where native Unity or graphics allocations came from. `process_memory.available=false` or `frames.min=max=0` means that capture has no usable process/frame series; it is not a zero-consumption measurement. Prefer live windowed captures for gameplay; headless batchmode frames are dominated by startup and can contain only a couple of frame records.

To reclaim extracted query databases when no query is running, remove only `profiles/tmp/OwlcatMonoProfiler`. Keep `.owl`, `.session`, and raw captures that are still needed. The top-level `profiles/` directory is gitignored so multi-GB captures and machine-specific binaries are never committed.

## Validation performed on this installation

- **CPU pipeline:** a real headless modded run recorded `profiles/cpu/headless-validation.etl` and resolved it to `profiles/cpu/headless-validation/headless-validation.session`. MCP reported a 30.31 s capture, one `Orb Of Creation` process, 87 threads, and 432 OrbQoLMod functions; managed rows included `BigDoubleBridge.ToNew` and `BigDoubleForwarders.FW_AsPercent`. After disabling the trial token and applying the local CLI patch, the same saved session was reopened through DSH: metadata, process list, function table and call-graph open all succeeded with no activation. This proves real capture/analysis; it is not a gameplay performance verdict.
- **Memory pipeline:** the final clean bridge was rebuilt and validated in a headless real-save run. BepInEx reported the bridge loading, attaching and recording, then `OrbQoLMod` loading; Unity reached `[TestSave] READY saveFound=True slot=1`. `profiles/memory/bridge-test.owl` was 706,136,984 bytes. The wrapper summary returned 7,656,469 allocations, 5,509,374 frees, final/peak tracked heap 168,325,452 bytes, process-memory series available with final committed 1,176,133,632 bytes, final working set 1,085,091,840 bytes, final GC heap 140,144,640 bytes, 1,967 types and 56,726 call stacks. The runner stopped only its own headless process and confirmed the staged bridge was removed. Headless frames were 0–1; this validates recording and analysis, not live allocation behavior.
- **Windowed captures:** the live launcher scripts have been syntax-checked and their output conventions verified. Agents did not launch the game windowed; user-run live CPU and memory captures remain the source of optimization measurements.

# AGENTS.md — SharpGrid Agentic Factory Rules

SharpGrid is a native, cross-platform SQL client in C# (.NET 10 NativeAOT, ADO.NET, Avalonia 12) designed for Rust-grade startup speed and zero-boxing result streaming.

## Architecture & Feature Map
- `src/SharpGrid.Core` — `IDatabaseProvider`, schema models, zero-boxing `IColumnBuffer`s, `QueryExecutor`.
- `src/SharpGrid.Providers.Sqlite` — SQLite ADO.NET provider (`Microsoft.Data.Sqlite`).
- `src/SharpGrid.Providers.Postgres` — PostgreSQL ADO.NET provider (`Npgsql`).
- `src/SharpGrid.Cli` — NativeAOT CLI & `--smoke-test` harness (`PublishAot=true`).
- `src/SharpGrid.Desktop` — Avalonia 12 desktop UI (`CommunityToolkit.Mvvm`, compiled bindings).
- `tests/` — `SharpGrid.Core.Tests` (buffers, architecture invariants), `SharpGrid.Providers.Sqlite.Tests`, `SharpGrid.Desktop.Tests` (headless + Skia screenshots).
- `benchmarks/` — `SharpGrid.Benchmarks` (BenchmarkDotNet).
- See `docs/FEATURE_MAP.md` for every user-facing feature, its invariants, and exact verification command. Keep vertical slices isolated to avoid merge conflicts.

## Inverse Trust Rule (Enforce Fixes in Code, Not Prose)
When you fix a recurring agent mistake or invariant violation, **encode the guardrail into `BannedSymbols.txt`, `ArchitectureGuardrailTests.cs`, or an automated unit/UI test** — do not rely on adding more prose here.

## Mandatory Verification Before Every PR
Every command below MUST pass locally (exit 0, zero warnings) before running `gh pr create`:
1. `dotnet format SharpGrid.sln --verify-no-changes`
2. `dotnet build SharpGrid.sln -c Release`
3. `dotnet test SharpGrid.sln -c Release`
4. `dotnet publish src/SharpGrid.Cli/SharpGrid.Cli.csproj -c Release -r linux-x64 -p:PublishAot=true`
5. `./src/SharpGrid.Cli/bin/Release/net10.0/linux-x64/publish/SharpGrid.Cli --smoke-test`
- For UI changes: also run `./scripts/verify-ui.sh` and attach `artifacts/screenshots/main-window-results.png` to the PR (`gh pr comment <PR> --attach ...`) and update `docs/FEATURE_MAP.md`.

## Engineering Rules
- **NativeAOT & Hot Paths:** Non-UI library projects must keep `IsAotCompatible=true` and `IsTrimmable=true` with zero `IL2xxx`/`IL3xxx` warnings. Never use reflection, `DataTable`, `Activator`, or `object` boxing in row/column hot paths.
- **No Blocking Calls:** Never call `Task.Wait`, `Task<T>.Result`, or `Thread.Sleep` (`BannedSymbols.txt` fails the build).
- **Small PRs:** Target **200–400 changed lines** per PR (never >800 lines unless explicitly justified). One issue per branch/PR; never push directly to `main`.
- **Avalonia UI & Testing:** Use compiled bindings (`x:DataType`). Keep `[AvaloniaFact]` tests strictly in `SharpGrid.Desktop.Tests`.
- **Central Package Management:** Pin package versions exclusively in `Directory.Packages.props`. Stay on `xunit.v3` `3.2.2`.

## Unsupervised vs. Human-Gated Boundaries
- **Allowed Unsupervised (branch -> implement -> verify -> open PR):** Issues labeled `agent-ready`, bug fixes with reproduction tests, exporters, SQL parsers, unit/UI tests, benchmarks, docs.
- **Requires Explicit Human Review (`needs-human-review`):** Changes to `IDatabaseProvider`, security/credentials, `.github/workflows/*`, `BannedSymbols.txt`, or `Directory.Packages.props`.

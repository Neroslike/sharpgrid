# AGENTS.md — SharpGrid Agentic Factory Rules

SharpGrid is a native, cross-platform SQL client in C# (.NET 10 NativeAOT, ADO.NET, Avalonia 12) designed for Rust-grade startup speed and zero-boxing result streaming.

## Architecture Map
- `src/SharpGrid.Core` — `IDatabaseProvider`, schema models, zero-boxing typed `IColumnBuffer`s, `QueryExecutor` (`IAsyncEnumerable<ResultChunk>`).
- `src/SharpGrid.Providers.Sqlite` — SQLite ADO.NET provider (`Microsoft.Data.Sqlite`).
- `src/SharpGrid.Providers.Postgres` — PostgreSQL ADO.NET provider (`Npgsql`).
- `src/SharpGrid.Cli` — NativeAOT CLI & `--smoke-test` harness (`PublishAot=true`).
- `src/SharpGrid.Desktop` — Avalonia 12 desktop UI (`CommunityToolkit.Mvvm`, compiled bindings).
- `tests/` — `SharpGrid.Core.Tests`, `SharpGrid.Providers.Sqlite.Tests`, `SharpGrid.Desktop.Tests`.
- `benchmarks/` — `SharpGrid.Benchmarks` (BenchmarkDotNet).

Keep vertical slices isolated so parallel agents touch separate folders without merge conflicts.

## Mandatory Verification Before Every PR
Every command below MUST pass locally (exit 0, zero warnings) before running `gh pr create`:
1. `dotnet format SharpGrid.sln --verify-no-changes`
2. `dotnet build SharpGrid.sln -c Release`
3. `dotnet test SharpGrid.sln -c Release`
4. `dotnet publish src/SharpGrid.Cli/SharpGrid.Cli.csproj -c Release -r linux-x64 -p:PublishAot=true`
5. `./src/SharpGrid.Cli/bin/Release/net10.0/linux-x64/publish/SharpGrid.Cli --smoke-test`

## Engineering Rules
- **NativeAOT & Hot Paths:** All non-UI library projects must keep `IsAotCompatible=true` and `IsTrimmable=true` with zero `IL2xxx`/`IL3xxx` warnings. Never use reflection, `dynamic`, or `object` boxing in row/column hot paths (`QueryExecutor`, `IColumnBuffer` implementations).
- **Small PRs:** Target **200–400 changed lines** per PR (never exceed 800 lines unless explicitly requested). One issue per branch and per PR. Never push directly to `main`; always open a PR via `gh pr create` and include verification command outputs.
- **Avalonia UI & Testing:** Use compiled bindings (`AvaloniaUseCompiledBindingsByDefault=true`, `x:DataType`). Keep `[AvaloniaFact]` UI tests strictly in `SharpGrid.Desktop.Tests` and do not mix plain `[Fact]` tests that instantiate Avalonia controls in that assembly.
- **Central Package Management:** Package versions are managed exclusively in `Directory.Packages.props`. Do not pin versions in individual `.csproj` files. Stay on `xunit.v3` `3.2.2` for `Avalonia.Headless.XUnit 12.2.2` compatibility.

## Unsupervised vs. Human-Gated Boundaries
- **Allowed Unsupervised (branch -> implement -> verify -> open PR):**
  - Issues labeled `agent-ready`
  - Bug fixes accompanied by a failing reproduction test
  - New exporters, SQL parsers, unit/headless tests, benchmarks, documentation
- **Requires Explicit Human Review Before Merge (`needs-human-review`):**
  - Changes to `IDatabaseProvider` or core public contracts
  - Credential storage, authentication, or TLS/security changes
  - `.github/workflows/*` CI gate edits
  - Adding or upgrading NuGet packages in `Directory.Packages.props`

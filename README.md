# SharpGrid

A native, cross-platform SQL client in **C# (.NET 10 NativeAOT, ADO.NET, Avalonia 12)** built for Rust-grade cold-start speed, zero-boxing columnar result streaming, and high-velocity agentic engineering.

## Why SharpGrid?
Traditional JVM/Electron SQL clients (DataGrip, DBeaver) carry heavy startup latency and memory footprints. SharpGrid compiles core execution paths ahead of time via **.NET 10 NativeAOT** and streams `DbDataReader` results directly into typed columnar buffers (`long[]`, `double[]`, `string?[]`) with zero per-cell heap boxing.

## Architecture

| Project | Role | Notes |
| :--- | :--- | :--- |
| `src/SharpGrid.Core` | Columnar buffers, `QueryExecutor`, `IDatabaseProvider` | `IsAotCompatible=true`, `IAsyncEnumerable<ResultChunk>`, `SequentialAccess` |
| `src/SharpGrid.Providers.Sqlite` | SQLite ADO.NET provider | `Microsoft.Data.Sqlite`, `sqlite_master` + `PRAGMA table_info` schema snapshot |
| `src/SharpGrid.Providers.Postgres` | PostgreSQL ADO.NET provider | `Npgsql` (NativeAOT-compatible), `information_schema` schema snapshot |
| `src/SharpGrid.Cli` | NativeAOT CLI & `--smoke-test` | Compiled with `PublishAot=true` to verify native cold start & throughput |
| `src/SharpGrid.Desktop` | Cross-platform desktop UI | Avalonia 12 + `CommunityToolkit.Mvvm` + compiled bindings |
| `tests/*.Tests` | Core, Provider, and Headless UI tests | `xunit.v3` + `Avalonia.Headless.XUnit` (runs in headless Linux CI) |
| `benchmarks/SharpGrid.Benchmarks` | Allocation & throughput suite | `BenchmarkDotNet` |

## Local Verification & NativeAOT Build

```bash
dotnet restore SharpGrid.sln
dotnet format SharpGrid.sln --verify-no-changes
dotnet build SharpGrid.sln -c Release --no-restore
dotnet test SharpGrid.sln -c Release --no-restore

# Compile native binary via .NET 10 NativeAOT and run 10k-row smoke benchmark
dotnet publish src/SharpGrid.Cli/SharpGrid.Cli.csproj -c Release -r linux-x64 -p:PublishAot=true
./src/SharpGrid.Cli/bin/Release/net10.0/linux-x64/publish/SharpGrid.Cli --smoke-test
```

## Agentic Engineering Factory Workflow
This repository is structured for parallel autonomous agents with fail-closed gates:
1. **Contract-first rules:** `AGENTS.md` defines architecture boundaries, verification commands, and unsupervised vs. human-gated changes.
2. **Zero-setup remote boot:** `.agents/environment.json` pre-restores NuGet dependencies on VM boot.
3. **Fail-closed CI gates:** Branch protection on `main` blocks merges unless `format-and-build`, `test` (including headless Avalonia UI tests), and `aot-gate` (real NativeAOT binary publish + `--smoke-test`) all pass.
4. **Parallel vertical slices:** `agent-ready` issues target isolated modules so multiple agents can ship PRs concurrently without merge conflicts.

## Downloads & Releases
Prebuilt cross-platform binaries (**Windows x64**, **Linux x64**, **macOS arm64**) for both `SharpGrid.Desktop` (self-contained single-file) and `SharpGrid.Cli` (NativeAOT) plus `SHA256SUMS.txt` are published on [GitHub Releases](https://github.com/Neroslike/sharpgrid/releases):

- **Rolling Nightly:** Automatically rebuilt and updated under the `nightly` pre-release on every push/merge to `main`.
- **Versioned Releases:** Push any `v*` tag (or trigger `Release` manually via `workflow_dispatch` with a tag name):
  ```bash
  git tag v0.1.0
  git push origin v0.1.0
  ```

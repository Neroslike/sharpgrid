# SharpGrid Feature Map

Shared navigation & verification contract for humans and autonomous agents.

## Shipped Features

| Feature | Entry Point | Project | Key Invariants | Exact Verification Command |
| :--- | :--- | :--- | :--- | :--- |
| **Columnar Streaming Engine** | `QueryExecutor.ExecuteStreamingAsync` | `src/SharpGrid.Core` | Zero-boxing `Int64ColumnBuffer` / `DoubleColumnBuffer` / `StringColumnBuffer`, `SequentialAccess`, cooperative `CancellationToken`, zero external deps | `dotnet test tests/SharpGrid.Core.Tests/SharpGrid.Core.Tests.csproj -c Release` |
| **SQLite Provider & Schema Introspection** | `SqliteProvider` | `src/SharpGrid.Providers.Sqlite` | `IsAotCompatible=true`, safe quote escaping in `PRAGMA table_info`, tables + views + PK flags | `dotnet test tests/SharpGrid.Providers.Sqlite.Tests/SharpGrid.Providers.Sqlite.Tests.csproj -c Release` |
| **PostgreSQL Provider** | `PostgresProvider` & `PostgresSchemaQueries` | `src/SharpGrid.Providers.Postgres` | `IsAotCompatible=true`, excludes `pg_catalog` & `information_schema` | `dotnet test tests/SharpGrid.Core.Tests/SharpGrid.Core.Tests.csproj -c Release --filter PostgresSchemaQueries` |
| **NativeAOT CLI & 10k-Row Smoke Gate** | `SharpGrid.Cli` (`--smoke-test`, `--provider`) | `src/SharpGrid.Cli` | `PublishAot=true`, zero AOT/trim warnings, streams 10,000 SQLite rows cleanly | `dotnet publish src/SharpGrid.Cli/SharpGrid.Cli.csproj -c Release -r linux-x64 -p:PublishAot=true && ./src/SharpGrid.Cli/bin/Release/net10.0/linux-x64/publish/SharpGrid.Cli --smoke-test` |
| **Avalonia Desktop SQL Workspace & Cancellation** | `MainWindow` / `MainWindowViewModel` | `src/SharpGrid.Desktop` | Compiled bindings (`x:DataType`), async-only UI commands (no `.Wait()` / `.Result`), columnar grid + active `CancelQuery` | `dotnet test tests/SharpGrid.Desktop.Tests/SharpGrid.Desktop.Tests.csproj -c Release` |
| **Skia Pixel Rendering & Visual Proof** | `VisualVerificationTests` / `scripts/verify-ui.sh` | `tests/SharpGrid.Desktop.Tests` | Real Skia framebuffer (`UseHeadlessDrawing=false`), multi-color non-blank render, PNG artifact saved | `./scripts/verify-ui.sh` |
| **Build-Time & Architecture Guardrails** | `BannedSymbols.txt` & `ArchitectureGuardrailTests` | Root / `tests/SharpGrid.Core.Tests` | No sync-over-async (`Task.Wait`/`Result`), no `DataTable`/`Activator`, isolated providers, 0-byte buffer hot-path allocs | `dotnet build SharpGrid.sln -c Release && dotnet test tests/SharpGrid.Core.Tests/SharpGrid.Core.Tests.csproj -c Release --filter ArchitectureGuardrailTests` |
| **Streaming CSV & JSON Exporter** | `CsvResultExporter` / `JsonResultExporter` | `src/SharpGrid.Export` | `IsAotCompatible=true`, RFC 4180 CSV escaping, zero-reflection `Utf8JsonWriter` from typed `IColumnBuffer`s | `dotnet test tests/SharpGrid.Export.Tests/SharpGrid.Export.Tests.csproj -c Release` |
| **SQL Splitter & Safety Classifier** | `SqlStatementSplitter` / `SqlSafetyClassifier` | `src/SharpGrid.Sql` | `IsAotCompatible=true`, quote/comment/`$$` aware splitting, classifies `Safe` / `Write` / `Destructive` statements | `dotnet test tests/SharpGrid.Sql.Tests/SharpGrid.Sql.Tests.csproj -c Release` |
| **Cross-Platform Automated Releases** | `.github/workflows/release.yml` | `.github/workflows` | Rolling `nightly` pre-release on `main` + `v*` tagged releases; builds Win x64, Linux x64, macOS arm64 + `SHA256SUMS.txt` | `gh workflow view release.yml` |

## Maintenance Rule
Any PR adding, removing, or modifying a user-facing feature or architecture boundary **must** update this file in the same PR.

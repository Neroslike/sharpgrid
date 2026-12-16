using System.Collections.ObjectModel;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Execution;
using SharpGrid.Core.Models;
using SharpGrid.Providers.Sqlite;

namespace SharpGrid.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IDatabaseProvider _provider;
    private readonly QueryExecutor _executor;

    [ObservableProperty]
    private string _connectionString = "Data Source=:memory:";

    [ObservableProperty]
    private string _sqlText = "SELECT 1 AS id, 'SharpGrid ready' AS status;";

    [ObservableProperty]
    private string _statusText = "Ready.";

    [ObservableProperty]
    private bool _isRunning;

    public MainWindowViewModel()
        : this(new SqliteProvider(), new QueryExecutor())
    {
    }

    public MainWindowViewModel(IDatabaseProvider provider, QueryExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(executor);
        _provider = provider;
        _executor = executor;
    }

    public ObservableCollection<string> ResultLines { get; } = [];

    [RelayCommand]
    private async Task RunQueryAsync(CancellationToken cancellationToken)
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        ResultLines.Clear();
        StatusText = "Running query...";

        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            int totalRows = 0;
            bool headerAdded = false;
            QueryExecutionOptions options = new(ChunkSize: 512, MaxRows: 10_000);

            await foreach (ResultChunk chunk in _executor.ExecuteStreamingAsync(
                _provider,
                ConnectionString,
                SqlText,
                options,
                cancellationToken))
            {
                if (!headerAdded)
                {
                    ResultLines.Add(FormatHeader(chunk.Columns));
                    headerAdded = true;
                }

                StringBuilder sb = new();
                for (int row = 0; row < chunk.RowCount; row++)
                {
                    sb.Clear();
                    for (int col = 0; col < chunk.Buffers.Count; col++)
                    {
                        if (col > 0)
                        {
                            sb.Append(" | ");
                        }

                        sb.Append(chunk.Buffers[col].FormatValue(row));
                    }

                    ResultLines.Add(sb.ToString());
                }

                totalRows += chunk.RowCount;
            }

            stopwatch.Stop();
            StatusText = string.Create(
                CultureInfo.InvariantCulture,
                $"{totalRows} row(s) in {stopwatch.Elapsed.TotalMilliseconds:F1} ms");
        }
        catch (OperationCanceledException)
        {
            StatusText = "Query cancelled.";
        }
        catch (DbException ex)
        {
            StatusText = $"SQL error: {ex.Message}";
        }
        catch (ArgumentException ex)
        {
            StatusText = $"Invalid input: {ex.Message}";
        }
        catch (InvalidOperationException ex)
        {
            StatusText = $"Execution error: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    private static string FormatHeader(IReadOnlyList<ColumnMetadata> columns)
    {
        StringBuilder sb = new();
        for (int i = 0; i < columns.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(" | ");
            }

            sb.Append(columns[i].Name);
        }

        return sb.ToString();
    }
}

using System.Collections.ObjectModel;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Execution;
using SharpGrid.Core.Models;
using SharpGrid.Providers.Sqlite;

namespace SharpGrid.Desktop.ViewModels;

public sealed partial class ResultColumnHeader : ObservableObject
{
    [ObservableProperty]
    private double _width;

    public ResultColumnHeader(string name, string dbType, double width)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(dbType);
        Name = name;
        DbType = dbType;
        _width = width;
    }

    public string Name { get; }

    public string DbType { get; }
}

public sealed class ResultCell
{
    public ResultCell(ResultColumnHeader column, string value, bool isNull)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(value);
        Column = column;
        Value = value;
        IsNull = isNull;
    }

    public ResultColumnHeader Column { get; }

    public string Value { get; }

    public bool IsNull { get; }
}

public sealed class ResultRow
{
    public ResultRow(int rowIndex, IReadOnlyList<ResultCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        RowIndex = rowIndex;
        Cells = cells;
    }

    public int RowIndex { get; }

    public IReadOnlyList<ResultCell> Cells { get; }
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private const double MinColumnWidth = 96;
    private const double MaxColumnWidth = 360;
    private const double MonospaceCharWidth = 8.4;
    private const double CellHorizontalPadding = 24;

    private readonly IDatabaseProvider _provider;
    private readonly QueryExecutor _executor;
    private CancellationTokenSource? _activeQueryCts;

    [ObservableProperty]
    private string _connectionString = "Data Source=:memory:";

    [ObservableProperty]
    private string _sqlText = "SELECT 1 AS id, 'SharpGrid ready' AS status;";

    [ObservableProperty]
    private string _statusText = "Ready.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunQueryCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelQueryCommand))]
    private bool _isRunning;

    [ObservableProperty]
    private bool _hasColumns;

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

    public ObservableCollection<ResultColumnHeader> Columns { get; } = [];

    public ObservableCollection<ResultRow> Rows { get; } = [];

    private bool CanRunQuery() => !IsRunning;

    private bool CanCancelQuery() => IsRunning;

    [RelayCommand(CanExecute = nameof(CanCancelQuery))]
    private void CancelQuery()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _activeQueryCts, null);
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Query already finished and disposed its token source.
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunQuery))]
    private async Task RunQueryAsync(CancellationToken cancellationToken)
    {
        if (IsRunning)
        {
            return;
        }

        CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Interlocked.Exchange(ref _activeQueryCts, linkedCts);

        IsRunning = true;
        Columns.Clear();
        Rows.Clear();
        HasColumns = false;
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
                linkedCts.Token))
            {
                if (!headerAdded)
                {
                    for (int col = 0; col < chunk.Columns.Count; col++)
                    {
                        ColumnMetadata metadata = chunk.Columns[col];
                        Columns.Add(new ResultColumnHeader(
                            metadata.Name,
                            metadata.DatabaseTypeName,
                            ComputeColumnWidth(metadata.Name.Length)));
                    }

                    HasColumns = Columns.Count > 0;
                    headerAdded = true;
                }

                for (int row = 0; row < chunk.RowCount; row++)
                {
                    ResultCell[] cells = new ResultCell[chunk.Buffers.Count];
                    for (int col = 0; col < chunk.Buffers.Count; col++)
                    {
                        IColumnBuffer buffer = chunk.Buffers[col];
                        bool isNull = buffer.IsNull(row);
                        string formatted = buffer.FormatValue(row);
                        ResultColumnHeader header = Columns[col];

                        double requiredWidth = ComputeColumnWidth(formatted.Length);
                        if (requiredWidth > header.Width)
                        {
                            header.Width = requiredWidth;
                        }

                        cells[col] = new ResultCell(header, formatted, isNull);
                    }

                    Rows.Add(new ResultRow(totalRows + row + 1, cells));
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
            Interlocked.Exchange(ref _activeQueryCts, null);
            linkedCts.Dispose();
            IsRunning = false;
        }
    }

    private static double ComputeColumnWidth(int characterCount)
    {
        double width = (characterCount * MonospaceCharWidth) + CellHorizontalPadding;
        return Math.Clamp(width, MinColumnWidth, MaxColumnWidth);
    }
}

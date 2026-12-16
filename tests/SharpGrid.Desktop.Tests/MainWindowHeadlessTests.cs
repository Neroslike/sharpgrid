using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SharpGrid.Core.Abstractions;
using SharpGrid.Core.Execution;
using SharpGrid.Core.Models;
using SharpGrid.Desktop.ViewModels;
using SharpGrid.Desktop.Views;
using Xunit;

namespace SharpGrid.Desktop.Tests;

public sealed class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public async Task RunQueryCommand_DisplaysMultiColumnResultsAndUpdatesStatusLabel()
    {
        MainWindowViewModel vm = new()
        {
            SqlText = "SELECT 1 AS id, 'SharpGrid' AS name, 3.5 AS score UNION ALL SELECT 2, 'Avalonia', NULL;"
        };
        MainWindow window = new()
        {
            DataContext = vm
        };

        window.Show();
        try
        {
            await vm.RunQueryCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            TextBlock? statusLabel = window.FindControl<TextBlock>("StatusLabel");
            ItemsControl? resultsHeader = window.FindControl<ItemsControl>("ResultsHeader");
            ListBox? resultsList = window.FindControl<ListBox>("ResultsList");
            Button? cancelButton = window.FindControl<Button>("CancelButton");

            Assert.NotNull(statusLabel);
            Assert.NotNull(resultsHeader);
            Assert.NotNull(resultsList);
            Assert.NotNull(cancelButton);

            Assert.Contains("2 row(s)", statusLabel.Text, StringComparison.Ordinal);
            Assert.True(vm.HasColumns);
            Assert.Equal(3, vm.Columns.Count);
            Assert.Equal("id", vm.Columns[0].Name);
            Assert.Equal("name", vm.Columns[1].Name);
            Assert.Equal("score", vm.Columns[2].Name);
            Assert.All(vm.Columns, column => Assert.True(column.Width > 0));

            Assert.Equal(2, vm.Rows.Count);
            Assert.Equal(["1", "SharpGrid", "3.5"], vm.Rows[0].Cells.Select(cell => cell.Value).ToArray());
            Assert.Equal(["2", "Avalonia", "NULL"], vm.Rows[1].Cells.Select(cell => cell.Value).ToArray());
            Assert.True(vm.Rows[1].Cells[2].IsNull);
            Assert.Equal(3, resultsHeader.ItemCount);
            Assert.Equal(2, resultsList.ItemCount);
            Assert.False(vm.IsRunning);
            Assert.False(vm.CancelQueryCommand.CanExecute(null));
            Assert.False(cancelButton.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RunQueryCommand_WithInvalidSql_ReportsErrorInStatusBarWithoutCrashing()
    {
        MainWindowViewModel vm = new()
        {
            SqlText = "SELECT * FROM table_that_does_not_exist;"
        };
        MainWindow window = new()
        {
            DataContext = vm
        };

        window.Show();
        try
        {
            await vm.RunQueryCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            TextBlock? statusLabel = window.FindControl<TextBlock>("StatusLabel");
            Assert.NotNull(statusLabel);
            Assert.StartsWith("SQL error:", statusLabel.Text, StringComparison.Ordinal);
            Assert.Empty(vm.Columns);
            Assert.Empty(vm.Rows);
            Assert.False(vm.HasColumns);
            Assert.False(vm.IsRunning);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task CancelQueryCommand_CancelsActiveQueryAndUpdatesStatusLabel()
    {
        BlockingDatabaseProvider provider = new();
        MainWindowViewModel vm = new(provider, new QueryExecutor());
        MainWindow window = new()
        {
            DataContext = vm
        };

        window.Show();
        try
        {
            TextBlock? statusLabel = window.FindControl<TextBlock>("StatusLabel");
            Button? runButton = window.FindControl<Button>("RunButton");
            Button? cancelButton = window.FindControl<Button>("CancelButton");

            Assert.NotNull(statusLabel);
            Assert.NotNull(runButton);
            Assert.NotNull(cancelButton);

            Assert.False(vm.IsRunning);
            Assert.False(vm.CancelQueryCommand.CanExecute(null));
            Assert.False(cancelButton.IsEnabled);
            Assert.True(runButton.IsEnabled);

            Task runTask = vm.RunQueryCommand.ExecuteAsync(null);
            await provider.QueryStarted.WaitAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.IsRunning);
            Assert.True(vm.CancelQueryCommand.CanExecute(null));
            Assert.True(cancelButton.IsEnabled);
            Assert.False(runButton.IsEnabled);

            vm.CancelQueryCommand.Execute(null);
            await runTask;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("Query cancelled.", statusLabel.Text);
            Assert.False(vm.IsRunning);
            Assert.False(vm.CancelQueryCommand.CanExecute(null));
            Assert.False(cancelButton.IsEnabled);
            Assert.True(runButton.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class BlockingDatabaseProvider : IDatabaseProvider
    {
        private readonly TaskCompletionSource _queryStarted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task QueryStarted => _queryStarted.Task;

        public string ProviderId => "blocking-test";

        public string DisplayName => "Blocking Test Provider";

        public DbConnection CreateConnection(string connectionString) =>
            new BlockingDbConnection(_queryStarted);

        public Task<SchemaSnapshot> GetSchemaAsync(
            DbConnection connection,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new SchemaSnapshot(ProviderId, [], DateTimeOffset.UtcNow));
    }

    private sealed class BlockingDbConnection(TaskCompletionSource queryStarted) : DbConnection
    {
        private string _connectionString = string.Empty;

        [AllowNull]
        public override string ConnectionString
        {
            get => _connectionString;
            set => _connectionString = value ?? string.Empty;
        }

        public override string Database => string.Empty;

        public override string DataSource => string.Empty;

        public override string ServerVersion => "0.0";

        public override ConnectionState State => ConnectionState.Closed;

        public override void ChangeDatabase(string databaseName) =>
            throw new NotSupportedException();

        public override void Close()
        {
        }

        public override void Open() =>
            throw new NotSupportedException();

        public override async Task OpenAsync(CancellationToken cancellationToken)
        {
            queryStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
            throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() =>
            throw new NotSupportedException();
    }
}

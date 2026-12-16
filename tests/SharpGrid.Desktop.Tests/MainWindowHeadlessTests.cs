using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SharpGrid.Desktop.ViewModels;
using SharpGrid.Desktop.Views;
using Xunit;

namespace SharpGrid.Desktop.Tests;

public sealed class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public async Task RunQueryCommand_DisplaysRowsAndUpdatesStatusLabel()
    {
        MainWindowViewModel vm = new();
        MainWindow window = new()
        {
            DataContext = vm
        };

        window.Show();
        try
        {
            await vm.RunQueryCommand.ExecuteAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            TextBlock? statusLabel = window.FindControl<TextBlock>("StatusLabel");
            ListBox? resultsList = window.FindControl<ListBox>("ResultsList");

            Assert.NotNull(statusLabel);
            Assert.NotNull(resultsList);
            Assert.Contains("1 row(s)", statusLabel.Text, StringComparison.Ordinal);
            Assert.Equal(2, vm.ResultLines.Count);
            Assert.Equal("id | status", vm.ResultLines[0]);
            Assert.Equal("1 | SharpGrid ready", vm.ResultLines[1]);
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
            await vm.RunQueryCommand.ExecuteAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            TextBlock? statusLabel = window.FindControl<TextBlock>("StatusLabel");
            Assert.NotNull(statusLabel);
            Assert.StartsWith("SQL error:", statusLabel.Text, StringComparison.Ordinal);
            Assert.Empty(vm.ResultLines);
            Assert.False(vm.IsRunning);
        }
        finally
        {
            window.Close();
        }
    }
}

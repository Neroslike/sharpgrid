using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SharpGrid.Desktop.ViewModels;
using SharpGrid.Desktop.Views;
using Xunit;

namespace SharpGrid.Desktop.Tests;

public sealed class VisualVerificationTests
{
    [AvaloniaFact]
    public async Task MainWindow_RendersNonBlankSkiaFrameAndOptionallySavesScreenshot()
    {
        MainWindowViewModel vm = new()
        {
            SqlText = "SELECT 1 AS id, 'SharpGrid' AS engine, 3.5 AS score UNION ALL SELECT 2, 'NativeAOT', NULL;"
        };
        MainWindow window = new()
        {
            DataContext = vm,
            Width = 1024,
            Height = 680
        };

        window.Show();
        try
        {
            await vm.RunQueryCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.True(frame.PixelSize.Width >= 800, $"Expected width >= 800, got {frame.PixelSize.Width}");
            Assert.True(frame.PixelSize.Height >= 500, $"Expected height >= 500, got {frame.PixelSize.Height}");

            HashSet<int> distinctColors = [];
            using (ILockedFramebuffer fb = frame.Lock())
            {
                int stepX = Math.Max(1, fb.Size.Width / 32);
                int stepY = Math.Max(1, fb.Size.Height / 32);

                for (int y = 0; y < fb.Size.Height; y += stepY)
                {
                    for (int x = 0; x < fb.Size.Width; x += stepX)
                    {
                        int pixel = Marshal.ReadInt32(fb.Address, (y * fb.RowBytes) + (x * 4));
                        distinctColors.Add(pixel);
                    }
                }
            }

            Assert.True(
                distinctColors.Count >= 2,
                $"Expected rendered UI with multiple pixel colors, found only {distinctColors.Count}.");

            string? screenshotDir = Environment.GetEnvironmentVariable("SHARPGRID_SCREENSHOT_DIR");
            if (!string.IsNullOrWhiteSpace(screenshotDir))
            {
                Directory.CreateDirectory(screenshotDir);
                string outputPath = Path.Combine(screenshotDir, "main-window-results.png");
                frame.Save(outputPath, PngBitmapEncoderOptions.Default);

                FileInfo info = new(outputPath);
                Assert.True(info.Exists, $"Screenshot was not written to {outputPath}");
                Assert.True(info.Length > 1024, $"Screenshot looks empty ({info.Length} bytes).");
            }
        }
        finally
        {
            window.Close();
        }
    }
}

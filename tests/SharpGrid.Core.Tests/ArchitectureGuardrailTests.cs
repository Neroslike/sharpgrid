using System.Xml.Linq;
using SharpGrid.Core.Buffers;
using SharpGrid.Core.Models;
using Xunit;

namespace SharpGrid.Core.Tests;

public sealed class ArchitectureGuardrailTests
{
    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SharpGrid.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate SharpGrid.sln from test base directory.");
    }

    private static IEnumerable<string> EnumerateProjectFiles(string repoRoot, params string[] topFolders)
    {
        foreach (string folder in topFolders)
        {
            string fullPath = Path.Combine(repoRoot, folder);
            if (!Directory.Exists(fullPath))
            {
                continue;
            }

            foreach (string csproj in Directory.EnumerateFiles(fullPath, "*.csproj", SearchOption.AllDirectories))
            {
                yield return csproj;
            }
        }
    }

    [Fact]
    public void CoreProject_HasNoProjectOrProviderDependencies()
    {
        string repoRoot = FindRepoRoot();
        string coreCsproj = Path.Combine(repoRoot, "src", "SharpGrid.Core", "SharpGrid.Core.csproj");
        XDocument doc = XDocument.Load(coreCsproj);

        List<string> projectRefs = doc.Descendants("ProjectReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToList();
        List<string> packageRefs = doc.Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToList();

        Assert.Empty(projectRefs);
        Assert.Empty(packageRefs);
    }

    [Fact]
    public void ProviderProjects_AreIsolatedFromEachOtherAndDesktop()
    {
        string repoRoot = FindRepoRoot();
        List<string> providerProjects = EnumerateProjectFiles(repoRoot, "src")
            .Where(path => Path.GetFileNameWithoutExtension(path)
                .StartsWith("SharpGrid.Providers.", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(providerProjects);

        foreach (string providerPath in providerProjects)
        {
            string selfName = Path.GetFileNameWithoutExtension(providerPath);
            XDocument doc = XDocument.Load(providerPath);

            List<string> refs = doc.Descendants("ProjectReference")
                .Select(e => Path.GetFileNameWithoutExtension(
                    (e.Attribute("Include")?.Value ?? string.Empty).Replace('\\', '/')))
                .ToList();

            Assert.DoesNotContain(refs, r =>
                !string.Equals(r, selfName, StringComparison.Ordinal)
                && (r.StartsWith("SharpGrid.Providers.", StringComparison.Ordinal)
                    || string.Equals(r, "SharpGrid.Desktop", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void AllNonUiLibraryProjects_EnableNativeAotAndTrimming()
    {
        string repoRoot = FindRepoRoot();
        List<string> libraryProjects = EnumerateProjectFiles(repoRoot, "src")
            .Where(path =>
            {
                string name = Path.GetFileNameWithoutExtension(path);
                return !string.Equals(name, "SharpGrid.Desktop", StringComparison.Ordinal)
                    && !string.Equals(name, "SharpGrid.Cli", StringComparison.Ordinal);
            })
            .ToList();

        Assert.NotEmpty(libraryProjects);

        foreach (string projectPath in libraryProjects)
        {
            XDocument doc = XDocument.Load(projectPath);
            string? isAot = doc.Descendants("IsAotCompatible").FirstOrDefault()?.Value;
            string? isTrimmable = doc.Descendants("IsTrimmable").FirstOrDefault()?.Value;

            Assert.True(
                string.Equals(isAot, "true", StringComparison.OrdinalIgnoreCase),
                $"Expected <IsAotCompatible>true</IsAotCompatible> in {Path.GetFileName(projectPath)}");
            Assert.True(
                string.Equals(isTrimmable, "true", StringComparison.OrdinalIgnoreCase),
                $"Expected <IsTrimmable>true</IsTrimmable> in {Path.GetFileName(projectPath)}");
        }
    }

    [Fact]
    public void AllProjects_UseCentralPackageManagementWithoutInlineVersions()
    {
        string repoRoot = FindRepoRoot();
        List<string> allProjects = EnumerateProjectFiles(repoRoot, "src", "tests", "benchmarks").ToList();
        Assert.NotEmpty(allProjects);

        foreach (string projectPath in allProjects)
        {
            XDocument doc = XDocument.Load(projectPath);
            List<XElement> badRefs = doc.Descendants("PackageReference")
                .Where(e => e.Attribute("Version") is not null || e.Element("Version") is not null)
                .ToList();

            Assert.True(
                badRefs.Count == 0,
                $"Inline PackageReference Version found in {Path.GetFileName(projectPath)}; pin versions in Directory.Packages.props.");
        }
    }

    [Fact]
    public void DesktopProject_EnablesCompiledBindingsByDefault()
    {
        string repoRoot = FindRepoRoot();
        string desktopCsproj = Path.Combine(repoRoot, "src", "SharpGrid.Desktop", "SharpGrid.Desktop.csproj");
        XDocument doc = XDocument.Load(desktopCsproj);

        string? compiledBindings = doc.Descendants("AvaloniaUseCompiledBindingsByDefault").FirstOrDefault()?.Value;
        Assert.True(
            string.Equals(compiledBindings, "true", StringComparison.OrdinalIgnoreCase),
            "SharpGrid.Desktop.csproj must keep <AvaloniaUseCompiledBindingsByDefault>true</AvaloniaUseCompiledBindingsByDefault>.");
    }

    [Fact]
    public void TypedColumnBuffers_PerformZeroPerCellBoxingAllocations()
    {
        const int rowCount = 10_000;
        ColumnMetadata intMeta = new("id", "INTEGER", typeof(long), IsNullable: true);
        ColumnMetadata doubleMeta = new("score", "REAL", typeof(double), IsNullable: true);

        // Warm up JIT and static metadata before measuring thread allocations.
        Int64ColumnBuffer warmupInt = new(intMeta, initialCapacity: 16);
        DoubleColumnBuffer warmupDouble = new(doubleMeta, initialCapacity: 16);
        _ = RunBufferHotPath(warmupInt, warmupDouble, 16);

        Int64ColumnBuffer intBuffer = new(intMeta, initialCapacity: rowCount);
        DoubleColumnBuffer doubleBuffer = new(doubleMeta, initialCapacity: rowCount);

        long before = GC.GetAllocatedBytesForCurrentThread();
        double checksum = RunBufferHotPath(intBuffer, doubleBuffer, rowCount);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(checksum > 0);
        Assert.Equal(rowCount, intBuffer.Count);
        Assert.Equal(rowCount, doubleBuffer.Count);
        Assert.Equal(0L, allocated);
    }

    private static double RunBufferHotPath(
        Int64ColumnBuffer intBuffer,
        DoubleColumnBuffer doubleBuffer,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (i % 10 == 0)
            {
                intBuffer.AddNull();
                doubleBuffer.AddNull();
            }
            else
            {
                intBuffer.Add(i);
                doubleBuffer.Add(i * 0.5);
            }
        }

        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            if (!intBuffer.IsNull(i))
            {
                sum += intBuffer.GetValue(i);
            }

            if (!doubleBuffer.IsNull(i))
            {
                sum += doubleBuffer.GetValue(i);
            }
        }

        return sum;
    }
}

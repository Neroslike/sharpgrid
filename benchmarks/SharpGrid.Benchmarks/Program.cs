using BenchmarkDotNet.Running;
using SharpGrid.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(StreamingBenchmarks).Assembly).Run(args);

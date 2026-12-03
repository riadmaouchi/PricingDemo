using BenchmarkDotNet.Running;

BenchmarkSwitcher.FromAssembly(typeof(Pricing.Benchmarks.OptionChainRevaluationBenchmarks).Assembly).Run(args);

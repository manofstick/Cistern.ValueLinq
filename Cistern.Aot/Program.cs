using System;
using System.Diagnostics;

const int Rounds = 5;
const int Iterations = 20;

var data = Data.Create();

Console.WriteLine($"{Data.OrderCount:N0} orders, {Data.CustomerCount:N0} customers, {Iterations} iterations per timing, {(typeof(Data).Assembly.Location.Length == 0 ? "AOT" : "JIT")}");

#if HANDCODED
Run("Hand-coded", HandcodedPipelines.All, data);
#endif
#if LINQ
Run("System.Linq", LinqPipelines.All, data);
#endif
#if CISTERN
Run("Cistern.ValueLinq", CisternPipelines.All, data);
#endif

static void Run(string library, (string Name, Func<Data, long> Run)[] pipelines, Data data)
{
    Console.WriteLine();
    Console.WriteLine(library);

    for (var round = 1; round <= Rounds; ++round)
    {
        Console.WriteLine($"  round {round}");

        foreach (var (name, pipeline) in pipelines)
        {
            var result = 0L;
            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < Iterations; ++i)
                result += pipeline(data);
            stopwatch.Stop();

            var perIteration = stopwatch.Elapsed.TotalMicroseconds / Iterations;
            if (round >= 5)
            Console.WriteLine($"    {name,-24}{perIteration,12:N1} us   result {result}");
        }
    }
}

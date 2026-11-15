#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Linqs.Tests.Aot
{
    public sealed class RunnerException(string message) : Exception(message);

    // One line per test case: PASS|FAIL|SKIP, name, row ("-" for a fact), then for a failure the exception's type and
    // message, its stack indented beneath. The log is flushed per line, so a run that dies names the case it died in by
    // the RUN line left without a result.
    //
    // nonAot holds what an AOT run skips, each entry a test's name or, for one row of it, the name, a tab and the row
    // as logged: tests that reach reflection xunit.assert or the test itself has no native code for.
    public sealed class Registry(TextWriter log, string? filter, HashSet<string>? nonAot)
    {
        public int Passed, Failed, Skipped;
        string? _current;
        long _startedAt;
        bool _slowReported;

        bool Selected(string name) => filter is null || name.Contains(filter, StringComparison.Ordinal);

        public void Fact(string name, string? skip, Action body)
        {
            if (Selected(name))
                Run(name, "-", skip, body);
        }

        public void Inline(string name, int row, string? skip, Action body)
        {
            if (Selected(name))
                Run(name, "inline " + row.ToString(CultureInfo.InvariantCulture), skip, body);
        }

        public void Member(string name, string member, string? skip, int expectedRows, Func<object> data, Action<int, object?[]> body)
        {
            if (!Selected(name))
                return;
            if (skip is not null)
            {
                Record("SKIP", name, member, skip);
                Skipped++;
                return;
            }

            var rows = new List<object?[]>();
            try
            {
                foreach (var row in (IEnumerable)data())
                    rows.Add((object?[])row);
            }
            catch (Exception e)
            {
                Fail(name, member + " data", e);
                return;
            }
            for (var i = 0; i < rows.Count; i++)
            {
                var index = i;
                var row = rows[i];
                Run(name, member + " " + i.ToString(CultureInfo.InvariantCulture), null, () => body(index, row));
            }
            if (expectedRows >= 0 && rows.Count != expectedRows)
                Fail(name, member + " count", new RunnerException($"{rows.Count} rows at run time, {expectedRows} at generation"));
        }

        void Run(string name, string row, string? skip, Action body)
        {
            if (skip is null && nonAot is not null && (nonAot.Contains(name) || nonAot.Contains(name + "\t" + row)))
                skip = "not run under AOT";
            if (skip is not null)
            {
                Record("SKIP", name, row, skip);
                Skipped++;
                return;
            }
            log.WriteLine($"RUN\t{name}\t{row}");
            Volatile.Write(ref _current, name + " " + row);
            Volatile.Write(ref _startedAt, Stopwatch.GetTimestamp());
            _slowReported = false;
            try
            {
                body();
                Record("PASS", name, row, null);
                Passed++;
            }
            catch (Exception e)
            {
                Fail(name, row, e);
            }
            finally
            {
                Volatile.Write(ref _current, null);
            }
        }

        void Fail(string name, string row, Exception e)
        {
            Failed++;
            lock (log)
            {
                log.WriteLine($"FAIL\t{name}\t{row}\t{e.GetType().FullName}\t{OneLine(e.Message)}");
                for (var inner = e; inner is not null; inner = inner.InnerException)
                {
                    if (inner != e)
                        log.WriteLine($"    ---> {inner.GetType().FullName}: {OneLine(inner.Message)}");
                    foreach (var line in (inner.StackTrace ?? "").Split('\n'))
                        if (line.Trim().Length > 0)
                            log.WriteLine("    " + line.TrimEnd('\r'));
                }
            }
        }

        void Record(string outcome, string name, string row, string? detail)
        {
            lock (log)
                log.WriteLine(detail is null ? $"{outcome}\t{name}\t{row}" : $"{outcome}\t{name}\t{row}\t{OneLine(detail)}");
        }

        static string OneLine(string s) => s.Replace("\r\n", " ⏎ ").Replace('\n', ' ').Replace('\r', ' ');

        public void Watch()
        {
            var thread = new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(5000);
                    var current = Volatile.Read(ref _current);
                    if (current is null || _slowReported)
                        continue;
                    var elapsed = Stopwatch.GetElapsedTime(Volatile.Read(ref _startedAt));
                    if (elapsed > TimeSpan.FromSeconds(60))
                    {
                        _slowReported = true;
                        lock (log)
                            log.WriteLine($"SLOW\t{current}\t{elapsed.TotalSeconds:F0}s");
                        Console.Error.WriteLine($"SLOW {current} {elapsed.TotalSeconds:F0}s");
                    }
                }
            }) { IsBackground = true };
            thread.Start();
        }
    }

    public static class Runner
    {
        public static readonly Xunit.Abstractions.ITestOutputHelper Output = new NullOutput();

        sealed class NullOutput : Xunit.Abstractions.ITestOutputHelper
        {
            public void WriteLine(string message) { }

            public void WriteLine(string format, params object[] args) { }
        }

        public static void Arity(object?[] row, int count)
        {
            if (row.Length != count)
                throw new RunnerException($"row of {row.Length} values for {count} parameters");
        }

        // xunit 2's argument conversion: the value as is when it is already a T, else through IConvertible.
        public static T Arg<T>(object?[] row, int k)
        {
            var value = row[k];
            if (value is T t)
                return t;
            if (value is null)
            {
                if (default(T) is null)
                    return default!;
                throw new RunnerException($"null for a {typeof(T)} parameter");
            }
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture);
        }
    }

    static partial class Dispatch
    {
        static HashSet<string> NonAot()
        {
            var entries = new HashSet<string>(StringComparer.Ordinal);
            using var reader = new StreamReader(typeof(Dispatch).Assembly.GetManifestResourceStream("NonAot.txt")!);
            while (reader.ReadLine() is string line)
                if (line.Length > 0 && line[0] != '#')
                    entries.Add(line);
            return entries;
        }

        static int Main(string[] args)
        {
            string? output = null, filter = null;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--out": output = args[++i]; break;
                    case "--filter": filter = args[++i]; break;
                    default: Console.Error.WriteLine($"unknown argument {args[i]}"); return 2;
                }
            }

            using var log = output is null ? Console.Out : new StreamWriter(output, false, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            // the build carries PublishAot's feature switches under the JIT too, so IsDynamicCodeSupported is false in
            // both; an assembly loaded from a file is the JIT's
            var aot = typeof(Dispatch).Assembly.Location.Length == 0;
            var registry = new Registry(log, filter, aot ? NonAot() : null);
            registry.Watch();
            var stopwatch = Stopwatch.StartNew();
            log.WriteLine($"START\t{(aot ? "aot" : "jit")}\t{DateTime.Now:O}");
            RegisterAll(registry);
            var summary = $"DONE\tpassed {registry.Passed}\tfailed {registry.Failed}\tskipped {registry.Skipped}\t{stopwatch.Elapsed.TotalSeconds:F1}s";
            log.WriteLine(summary);
            if (output is not null)
                Console.WriteLine(summary);
            return registry.Failed == 0 ? 0 : 1;
        }
    }
}

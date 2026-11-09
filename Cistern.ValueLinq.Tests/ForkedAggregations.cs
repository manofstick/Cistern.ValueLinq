using System;
using System.Collections.Generic;
using Xunit;

namespace Cistern.ValueLinq.Tests
{
    // A Fork gives each of its aggregations the value it has alone, whether the first is pushed or answered by a request
    // (Last of a Where-Select over an array, found by a backward scan), with two aggregations or three.
    public class ForkedAggregations
    {
        private static readonly int[] Data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        private static IEnumerable<int> Iterate(int[] values)
        {
            foreach (var value in values)
                yield return value;
        }

        [Fact]
        public void Two_OverAnArrayAndAnIterator()
        {
            Func<int, bool> isEven = x => x % 2 == 0;
            Func<int, long> widen = x => x;

            Assert.Equal((10L, 5), Data.Where(isEven).Select(widen).Fork(x => x.Last(), x => x.Count()));
            Assert.Equal((10L, 5), Iterate(Data).Where(isEven).Select(widen).Fork(x => x.Last(), x => x.Count()));
            Assert.Equal((5, 10L), Data.Where(isEven).Select(widen).Fork(x => x.Count(), x => x.Last()));
        }

        [Fact]
        public void Three_OverAnArrayAndAnIterator()
        {
            Func<int, bool> isEven = x => x % 2 == 0;
            Func<int, long> widen = x => x;

            Assert.Equal((10L, 5, 6.0), Data.Where(isEven).Select(widen).Fork(x => x.Last(), x => x.Count(), x => x.Average()));
            Assert.Equal((10L, 5, 6.0), Iterate(Data).Where(isEven).Select(widen).Fork(x => x.Last(), x => x.Count(), x => x.Average()));
            Assert.Equal((5, 10L, 2L), Data.Where(isEven).Select(widen).Fork(x => x.Count(), x => x.Last(), x => x.First()));
        }

        // each lambda returns a type other than its aggregation's: a smaller value, a reference from a value, and a value
        // from a reference
        [Fact]
        public void Two_WhoseLambdasConvertTheirResults()
        {
            Func<int, bool> isEven = x => x % 2 == 0;
            Func<int, long> widen = x => x;

            Assert.Equal((true, "10"), Data.Where(isEven).Select(widen).Fork(x => x.Count() > 0, x => x.Last().ToString()));
            Assert.Equal((true, "10"), Iterate(Data).Where(isEven).Select(widen).Fork(x => x.Count() > 0, x => x.Last().ToString()));
            Assert.Equal(("10", 5), Data.Where(isEven).Select(widen).Fork(x => x.Last().ToString(), x => x.ToList().Count));
            Assert.Equal(("10", 5), Iterate(Data).Where(isEven).Select(widen).Fork(x => x.Last().ToString(), x => x.ToList().Count));
        }

        [Fact]
        public void Three_WhoseLambdasConvertTheirResults()
        {
            Func<int, bool> isEven = x => x % 2 == 0;
            Func<int, long> widen = x => x;

            Assert.Equal(("10", true, 5), Data.Where(isEven).Select(widen).Fork(x => x.Last().ToString(), x => x.Count() > 0, x => x.ToList().Count));
            Assert.Equal(("10", true, 5), Iterate(Data).Where(isEven).Select(widen).Fork(x => x.Last().ToString(), x => x.Count() > 0, x => x.ToList().Count));
            Assert.Equal((5, "2", 6.0f), Data.Where(isEven).Select(widen).Fork(x => x.ToList().Count, x => x.First().ToString(), x => (float)x.Average()));
        }
    }
}

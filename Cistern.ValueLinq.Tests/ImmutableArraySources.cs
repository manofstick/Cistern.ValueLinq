using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Xunit;

namespace Cistern.ValueLinq.Tests
{
    // An ImmutableArray runs as the array behind it, and that array is handed back only as an ImmutableArray: by
    // ToImmutableArray over the source itself or over a Where or Filter that accepted every element, never by ToArray
    // and never from a mutable array.
    public class ImmutableArraySources
    {
        private static readonly ImmutableArray<int> Data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

        private static bool SameArray<T>(ImmutableArray<T> a, ImmutableArray<T> b) =>
            ReferenceEquals(ImmutableCollectionsMarshal.AsArray(a), ImmutableCollectionsMarshal.AsArray(b));

        [Fact]
        public void ToImmutableArray_OfSource_IsSource()
        {
            Assert.True(SameArray(Data, Data.ToImmutableArray()));
            Assert.True(SameArray(Data, Data.OfImmutableArray().ToImmutableArray()));
        }

        [Fact]
        public void ToImmutableArray_OfWhereAcceptingAll_IsSource()
        {
            Assert.True(SameArray(Data, Data.Where(x => x > 0).ToImmutableArray()));
            Assert.True(SameArray(Data, Data.Filter(x => x > 0).ToImmutableArray()));
        }

        [Fact]
        public void ToImmutableArray_OfWhereRejectingSome_IsFiltered()
        {
            Assert.Equal<IEnumerable<int>>([2, 4, 6, 8, 10, 12], Data.Where(x => x % 2 == 0).ToImmutableArray());
            Assert.Equal<IEnumerable<int>>([2, 4, 6, 8, 10, 12], Data.Filter(x => x % 2 == 0).ToImmutableArray());
            Assert.Empty(Data.Where(x => x < 0).ToImmutableArray());
        }

        [Fact]
        public void ToImmutableArray_OfEmptySource()
        {
            Assert.Empty(ImmutableArray<int>.Empty.Where(x => x > 0).ToImmutableArray());
            Assert.Empty(ImmutableArray<int>.Empty.OfImmutableArray().ToImmutableArray());
        }

        [Fact]
        public void ToArray_IsAlwaysACopy()
        {
            var backing = ImmutableCollectionsMarshal.AsArray(Data);

            var all = Data.OfImmutableArray().ToArray();
            Assert.NotSame(backing, all);
            Assert.Equal(backing, all);

            var accepted = Data.Where(x => x > 0).ToArray();
            Assert.NotSame(backing, accepted);
            Assert.Equal(backing, accepted);
        }

        [Fact]
        public void ToImmutableArray_OverMutableSource_IsACopy()
        {
            int[] array = [1, 2, 3];
            Assert.NotSame(array, ImmutableCollectionsMarshal.AsArray(array.OfArray().ToImmutableArray()));
            Assert.NotSame(array, ImmutableCollectionsMarshal.AsArray(array.Where(x => x > 0).ToImmutableArray()));
            Assert.Equal<IEnumerable<int>>(array, array.Where(x => x > 0).ToImmutableArray());

            var list = new List<int> { 1, 2, 3 };
            Assert.Equal<IEnumerable<int>>([1, 2, 3], list.Where(x => x > 0).ToImmutableArray());
            Assert.Equal<IEnumerable<int>>([2, 3], list.Where(x => x > 1).ToImmutableArray());
        }

        [Fact]
        public void ToImmutableArray_OverASlice_IsACopy()
        {
            Assert.Equal<IEnumerable<int>>(Data, Data.Skip(0).ToImmutableArray());
            Assert.False(SameArray(Data, Data.Skip(1).Where(x => x > 0).ToImmutableArray()));
            Assert.Equal<IEnumerable<int>>([2, 3], Data.Skip(1).Take(2).Where(x => x > 0).ToImmutableArray());
        }

        [Fact]
        public void ToImmutableArray_OfOtherChains()
        {
            Assert.Equal<IEnumerable<int>>([2, 4, 6], Data.Take(3).Select(x => x * 2).ToImmutableArray());
            Assert.Equal<IEnumerable<int>>([12, 11, 10], Data.Reverse().Take(3).ToImmutableArray());
            Assert.Equal<IEnumerable<int>>([2, 4], Data.Where(x => x % 2 == 0).Where(x => x < 5).ToImmutableArray());
        }

        [Fact]
        public void RunsAsAnArray()
        {
            Assert.Equal(78, Data.Sum());
            Assert.Equal(156, Data.Select(x => x * 2).Sum());
            Assert.Equal(12, Data.Count());
            Assert.True(Data.Any());
            Assert.Equal(12, Data.Last());
            Assert.Equal(3, Data.ElementAt(2));
            Assert.Equal([3, 4], Data.Skip(2).Take(2).ToArray());
            Assert.Equal([1, 2, 3, 1, 2, 3], Data.Take(3).Concat(Data.Take(3)).ToArray());

            var pulled = new List<int>();
            foreach (var item in Data.Where(x => x > 10))
                pulled.Add(item);
            Assert.Equal([11, 12], pulled);

            pulled.Clear();
            foreach (var item in Data.OfImmutableArray())
                pulled.Add(item);
            Assert.Equal<IEnumerable<int>>(Data, pulled);
        }

        [Fact]
        public void DefaultSource_Throws()
        {
            Assert.Throws<ArgumentNullException>("source", () => default(ImmutableArray<int>).Sum());
            Assert.Throws<ArgumentNullException>("source", () => default(ImmutableArray<int>).Count());
            Assert.Throws<ArgumentNullException>("source", () => default(ImmutableArray<int>).Where(x => x > 0));
        }
    }
}

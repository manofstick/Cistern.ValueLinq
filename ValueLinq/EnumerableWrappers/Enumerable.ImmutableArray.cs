using Cistern.ValueLinq.Containers;
using Cistern.ValueLinq.Nodes;
using Cistern.ValueLinq.Optimizations;
using Cistern.ValueLinq.ValueEnumerable;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace Cistern.ValueLinq
{
    public static partial class ValueLinqImmutableArray
    {

        public static bool Any<TSource>(this ImmutableArray<TSource> source) => Enumerable.ToNode(source)._array.Length > 0;

        // --

        public static TSource Last<TSource>(this ImmutableArray<TSource> source) => source.OfImmutableArray().Last();
        public static TSource Last<TSource>(this ImmutableArray<TSource> source, Func<TSource, bool> predicate) => source.OfImmutableArray().Last(predicate);
        public static TSource? LastOrDefault<TSource>(this ImmutableArray<TSource> source) => source.OfImmutableArray().LastOrDefault();
        public static TSource? LastOrDefault<TSource>(this ImmutableArray<TSource> source, Func<TSource, bool> predicate) => source.OfImmutableArray().LastOrDefault(predicate);
        public static TSource LastOrDefault<TSource>(this ImmutableArray<TSource> source, TSource defaultValue) => source.OfImmutableArray().LastOrDefault(defaultValue);
        public static TSource LastOrDefault<TSource>(this ImmutableArray<TSource> source, Func<TSource, bool> predicate, TSource defaultValue) => source.OfImmutableArray().LastOrDefault(predicate, defaultValue);

        public static ImmutableArray<T> ToImmutableArray<T>(this ImmutableArray<T> source) => source;

        public static List<T> ToList<T>(this ImmutableArray<T> source) => source.OfImmutableArray().ToList();

        public static int Count<T>(this ImmutableArray<T> source) => Enumerable.ToNode(source)._array.Length;

        public static long LongCount<T>(this ImmutableArray<T> source) => Enumerable.ToNode(source)._array.LongLength;

        public static bool TryGetNonEnumeratedCount<T>(this ImmutableArray<T> source, out int count)
        {
            count = Enumerable.ToNode(source)._array.Length;
            return true;
        }

        public static ValueEnumerable<T, Nodes.AppendPrepend.Node<T, SystemImmutableArray.Node<T>>, Nodes.AppendPrepend.Pull<T, SystemImmutableArray.Node<T>, SystemImmutableArray.Pull<T>>> Append<T>(this ImmutableArray<T> source, T element)
            => new (NodeImpl.Append<T, SystemImmutableArray.Node<T>>(Enumerable.ToNode(source), element));

        public static ValueEnumerable<T, Nodes.AppendPrepend.Node<T, SystemImmutableArray.Node<T>>, Nodes.AppendPrepend.Pull<T, SystemImmutableArray.Node<T>, SystemImmutableArray.Pull<T>>> Prepend<T>(this ImmutableArray<T> source, T element)
            => new (NodeImpl.Prepend<T, SystemImmutableArray.Node<T>>(Enumerable.ToNode(source), element));

        public static TSource ElementAt<TSource>(this ImmutableArray<TSource> source, int index)
            => NodeImpl.ElementAt<TSource, SystemImmutableArray.Node<TSource>>(Enumerable.ToNode(source), index);
        public static TSource? ElementAtOrDefault<TSource>(this ImmutableArray<TSource> source, int index)
            => NodeImpl.ElementAtOrDefault<TSource, SystemImmutableArray.Node<TSource>>(Enumerable.ToNode(source), index);

        public static (U, V) Fork<T, U, V>(this ImmutableArray<T> source, Func<ValueEnumerable<T, Aggregation.Fork<T>, Aggregation.ForkEnumerator<T>>, U> t2u, Func<ValueEnumerable<T, Aggregation.Fork<T>, Aggregation.ForkEnumerator<T>>, V> t2v)
            => NodeImpl.Fork(Enumerable.ToNode(source), t2u, t2v);
        public static (U, V, W) Fork<T, U, V, W>(this ImmutableArray<T> source, Func<ValueEnumerable<T, Aggregation.Fork<T>, Aggregation.ForkEnumerator<T>>, U> t2u, Func<ValueEnumerable<T, Aggregation.Fork<T>, Aggregation.ForkEnumerator<T>>, V> t2v, Func<ValueEnumerable<T, Aggregation.Fork<T>, Aggregation.ForkEnumerator<T>>, W> t2w)
            => NodeImpl.Fork(Enumerable.ToNode(source), t2u, t2v, t2w);

        public static ValueEnumerable<System.Linq.IGrouping<TKey, TSource>, Nodes.GroupBy.Node<TSource, TKey, SystemImmutableArray.Node<TSource>>, Nodes.GroupBy.Pull<TSource, TKey, SystemImmutableArray.Node<TSource>>> GroupBy<TSource, TKey>(this ImmutableArray<TSource> source, Func<TSource, TKey> keySelector, IEqualityComparer<TKey>? comparer = null)
            => new(NodeImpl.GroupBy(Enumerable.ToNode(source), keySelector, comparer));
        public static ValueEnumerable<System.Linq.IGrouping<TKey, TElement>, Nodes.GroupBy.Node<TSource, TKey, TElement, SystemImmutableArray.Node<TSource>>, Nodes.GroupBy.Pull<TSource, TKey, TElement, SystemImmutableArray.Node<TSource>>> GroupBy<TSource, TKey, TElement>(this ImmutableArray<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector, IEqualityComparer<TKey>? comparer = null)
            => new(NodeImpl.GroupBy(Enumerable.ToNode(source), keySelector, elementSelector, comparer));

        public static ValueEnumerable<TResult, Nodes.GroupByResult.Node<TSource, TKey, TResult, SystemImmutableArray.Node<TSource>>, Nodes.GroupByResult.Pull<TSource, TKey, TResult, SystemImmutableArray.Node<TSource>>> GroupBy<TSource, TKey, TResult>(this ImmutableArray<TSource> source, Func<TSource, TKey> keySelector, Func<TKey, IEnumerable<TSource>, TResult> resultSelector, IEqualityComparer<TKey>? comparer = null)
            => new(NodeImpl.GroupBy(Enumerable.ToNode(source), keySelector, resultSelector, comparer));
        public static ValueEnumerable<TResult, Nodes.GroupByResult.Node<TSource, TKey, TElement, TResult, SystemImmutableArray.Node<TSource>>, Nodes.GroupByResult.Pull<TSource, TKey, TElement, TResult, SystemImmutableArray.Node<TSource>>> GroupBy<TSource, TKey, TElement, TResult>(this ImmutableArray<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector, Func<TKey, IEnumerable<TElement>, TResult> resultSelector, IEqualityComparer<TKey>? comparer = null)
            => new(NodeImpl.GroupBy(Enumerable.ToNode(source), keySelector, elementSelector, resultSelector, comparer));
    }
}

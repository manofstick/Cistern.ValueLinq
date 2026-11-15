namespace Cistern.ValueLinq.Containers;

using Cistern.ValueLinq.Chain;
using System;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// An ImmutableArray held as the array behind it and run as an array is. Its node is its own type for the one answer
// an array cannot give: that array itself, to an asker that never mutates it.
public static partial class SystemImmutableArray
{
    [Answerer(Forwards = true)]
    public readonly partial struct Node<TSource>
        : INode<TSource>
        , Optimizations.IOptimizationToArray<TSource>
    {
        internal readonly TSource[] _array;

        public void GetCountInformation(out CountInformation info) =>
            info = new CountInformation(_array.Length, true);

        public Node(ImmutableArray<TSource> array) =>
            _array = ImmutableCollectionsMarshal.AsArray(array) ?? throw new ArgumentNullException("source");

        private bool ToArray(in Optimizations.ToArray request, [MaybeNullWhen(false)] out TSource[] response)
        {
            if (!request.Shareable)
                return Forward(in request, out response);

            response = _array;
            return true;
        }

        private bool Forward<TRequest, TRequestResult>(in TRequest request, [MaybeNullWhen(false)] out TRequestResult result)
            where TRequest : notnull
            => new SystemArray.Node<TSource>(_array, false).TryPushOptimization<TRequest, TRequestResult>(in request, out result);

        internal TPushResult CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in ChainOptions options, in TPushFiller filler)
            where TPushEnumerator : IPushEnumerator<TSource>
            where TPushFiller : IPushFiller<TPushEnumerator>, allows ref struct
            => SystemArray.ExecutePush<TSource, TPushResult, TPushEnumerator>(_array, PushFiller.Fill<TPushEnumerator, TPushFiller>(in filler));

        TPushResult INode<TSource>.CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in ChainOptions options, in TPushFiller filler)
            => CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in options, in filler);
    }

    [Puller]
    public partial struct Pull<TSource>
    {
        private readonly TSource[] _array;
        private int _idx;

        private Pull(TSource[] array)
        {
            _array = array;
            _idx = -1;
        }

        private static Pull<TSource> Create(in Node<TSource> node)
            => new(node._array);

        public bool MoveNext() => ++_idx < _array.Length;

        public TSource Current => _array[_idx];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static TResult ExecutePush<TSource, TResult, TPushEnumerator>(ImmutableArray<TSource> source, TPushEnumerator fenum)
        where TPushEnumerator : IPushEnumerator<TSource>
        => SystemArray.ExecutePush<TSource, TResult, TPushEnumerator>(ImmutableCollectionsMarshal.AsArray(source)!, fenum);
}

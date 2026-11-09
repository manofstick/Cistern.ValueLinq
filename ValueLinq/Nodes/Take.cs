namespace Cistern.ValueLinq.Nodes;

using Cistern.ValueLinq.Chain;
using Cistern.ValueLinq.Containers;
using System;
using System.Runtime.CompilerServices;

// At most the first _count elements of the source. A Take over this node narrows it, and a Skip over it stacks on
// it, so the pull here carries the one count and its MoveNext the one test.
public static partial class Take
{
    [Operator(Forwards = true)]
    public partial struct Node<T, NodeT>
        : INode<T>
        , Optimizations.IOptimizationSkipTake<T>
        , Optimizations.IOptimizationElementAt<T>
        where NodeT : INode<T>
    {
        internal NodeT _nodeT;
        [Propagate] internal int _count;

        // this take, then at most count of what it yields
        internal readonly Node<T, NodeT> Then(int count) =>
            new(in _nodeT, Math.Min(_count, count));

        public void GetCountInformation(out CountInformation info)
        {
            _nodeT.GetCountInformation(out info);
            CountInformationAfter(ref info, _count);
        }

        private bool SkipTake(in Optimizations.SkipTake request, out NodeContainer<T> response)
        {
            Unsafe.SkipInit(out response);

            return HandleSkipTake(request.Skip, request.Take, ref response);
        }

        // any other request is put to the source re-sliced, where it can be; only a Concat, and a Where over a span
        // (MaterialiseList), answer the Materialise requests, and a source re-sliced is never either, so they are declined
        // without building it (tested here, where native AOT's scanner folds it)
        private bool Forward<TRequest, TRequestResult>(in TRequest request, [MaybeNullWhen(false)] out TRequestResult result)
            where TRequest : notnull
        {
            if (typeof(TRequest) != typeof(Optimizations.MaterialiseArray)
                && typeof(TRequest) != typeof(Optimizations.MaterialiseList)
                && Optimizations.SkipTake.Try<T, NodeT>(ref _nodeT, 0, _count, out var node))
            {
                return node.TryPushOptimization<TRequest, TRequestResult>(in request, out result);
            }

            result = default;
            return false;
        }

        // index i is the source's i when below the count, and nothing otherwise; a from-end index is made one from the
        // start by this sequence's length, so without a known length it is left to the container path
        private bool ElementAt(in Optimizations.ElementAt request, out (bool, T) response)
        {
            var index = request.Index;
            var offset = index.Value;
            if (index.IsFromEnd)
            {
                GetCountInformation(out var info);
                if (info.IsStale || info.ActualSize is not int size)
                {
                    response = default;
                    return false;
                }
                offset = size - index.Value;
            }

            if (offset < 0 || offset >= _count)
            {
                response = (false, default!);
                return true;
            }

            return _nodeT.TryPushOptimization<Optimizations.ElementAt, (bool, T)>(new Optimizations.ElementAt(new Index(offset)), out response);
        }

        private bool HandleSkipTake(long skip, long take, ref NodeContainer<T> container)
        {
            Optimizations.SkipTake.Compose(0, _count, skip, take, out var composedSkip, out var composedTake);

            return Optimizations.SkipTake.Answer<T, NodeT>(ref _nodeT, composedSkip, composedTake, ref container);
        }

        TPushResult INode<T>.CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in ChainOptions options, in TPushFiller filler)
        {
            // the struct, as Empty is an INode<T> whose CreateViaPush native AOT resolves against every node type
            if (_count <= 0)
            {
                var empty = new CisternEmpty.Node<T>();

                return Helper.CreateViaPush<CisternEmpty.Node<T>, T, TPushResult, TPushEnumerator, TPushFiller>(in options, in empty, in filler);
            }

            if (SystemArray.TryPushSlice<T, NodeT, TPushResult, TPushEnumerator, TPushFiller>(in _nodeT, 0, _count, in filler, out var sliced))
                return sliced;

            if (Optimizations.SkipTake.Try<T, NodeT>(ref _nodeT, 0, _count, out var node))
                return node.CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in options, in filler);

            return _nodeT.CreateViaPush<TPushResult, Push<T, TPushEnumerator>, Filler<T, TPushEnumerator, TPushFiller>>(in options, new Filler<T, TPushEnumerator, TPushFiller>(_count, in filler));
        }
    }

    partial struct Push<T, Next>
    {
        // halts on the last element taken, so the source produces nothing past it
        public bool ProcessNext(T input)
        {
            if (_count <= 0)
                return false;

            --_count;
            return _next.ProcessNext(input) && _count > 0;
        }
    }

    public partial struct Pull<T, NodeT, TInEnumerator>
    {
        private const int SourceNotCreated = -1;

        static Pull<T, NodeT, TInEnumerator> INodeEnumerator<Node<T, NodeT>, Pull<T, NodeT, TInEnumerator>>.Create(in Node<T, NodeT> node)
            => node._count > 0
                ? new(TInEnumerator.Create(in node._nodeT), node._count)
                : new(default, SourceNotCreated);

        static bool IPullEnumerator<T>.RebuildChanges => TInEnumerator.RebuildChanges || typeof(TInEnumerator).IsAssignableTo(typeof(Optimizations.IPullOptimizationMergeSkipTake<T>));

        static bool IPullEnumerator<T>.PreferRebuilt => TInEnumerator.PreferRebuilt || typeof(TInEnumerator).IsAssignableTo(typeof(Optimizations.IPullOptimizationMergeSkipTake<T>));

        public void Dispose()
        {
            if (_count != SourceNotCreated)
                _enumerator.Dispose();
        }

        public bool MoveNext()
        {
            if (_count <= 0)
                return false;

            --_count;
            return _enumerator.MoveNext();
        }

        public T Current => _enumerator.Current;
    }

    // rebuilds the take over the node that comes back up, merged into it where that node is a buffering node's window
    readonly ref partial struct ChainBuilder<T, TBuilt, TBuilder>
    {
        TBuilt IChainBuilder<T, TBuilt>.Build<TNode, TEnumerator>(in TNode node)
        {
            if (TEnumerator.TryPullOptimization<Optimizations.MergeSkipTake, TNode, TBuilt, TBuilder>(new(0, _count), in node, in GetBuilder(), out var merged))
                return merged;

            return BuildDefault<TNode, TEnumerator>(in node);
        }
    }

    // a source's count information once at most count of its elements are taken
    internal static void CountInformationAfter(ref CountInformation info, int count)
    {
        if (count <= 0)
        {
            info = new CountInformation(0, true);
        }
        else
        {
            // bounded by the count even when the source's length is unknown; the actual length stays unknown
            info.MaximumLength = Math.Min(info.MaximumLength ?? count, count);
        }
    }
}

namespace Cistern.ValueLinq.Nodes;

using Cistern.ValueLinq.Chain;
using System;
using System.Runtime.CompilerServices;

// Select under the caller's promise that the selector is pure: no side effects, and a result that depends only on its
// argument. Nothing then pins when or how often it runs, so it runs only for the elements a result is made of: a count,
// an Any or a skip never runs it, an element is found in the source and only it projected, and a reversal or a slice
// is the source's with the projection over it.
public static partial class Map
{
    [Operator]
    public partial struct Node<T, U, NodeT>
        : INode<U>
        , Optimizations.IOptimizationCount
        , Optimizations.IOptimizationAny
        , Optimizations.IOptimizationElementAt<U>
        , Optimizations.IOptimizationCopyTo<U>
        , Optimizations.IOptimizationToArray<U>
        , Optimizations.IOptimizationSkipTake<U>
        , Optimizations.IOptimizationReverse<U>
        where NodeT : INode<T>
    {
        internal NodeT _nodeT;
        [Propagate] internal Func<T, U> _selector;

        public void GetCountInformation(out CountInformation info) =>
            _nodeT.GetCountInformation(out info);

        private bool Count(in Optimizations.Count request, out int response) => Answers.Count<T, NodeT>(ref _nodeT, in request, out response);

        private bool Any(in Optimizations.Any request, out bool response) => Answers.Any<T, NodeT>(ref _nodeT, out response);

        private bool ElementAt(in Optimizations.ElementAt request, out (bool, U) response) => Answers.ElementAt(ref _nodeT, _selector, in request, out response);

        private bool ToArray(in Optimizations.ToArray request, [MaybeNullWhen(false)] out U[] response) =>
            Select.FilteredToArray(ref _nodeT, _selector, out response);

        private bool CopyTo(in Optimizations.CopyTo<U> request, out int response) =>
            Select.ProjectedCopyTo(ref _nodeT, _selector, in request, out response);

        // the source's slice where it slices; otherwise a skip is moved below the projection, so the skipped elements
        // are passed over unprojected (a take alone gains nothing from the move, as the push halts at its end either way)
        private bool SkipTake(in Optimizations.SkipTake request, out NodeContainer<U> response)
        {
            response = default;

            var sourceSlice = default(NodeContainer<T>);
            if (Optimizations.SkipTake.Answer<T, NodeT>(ref _nodeT, request.Skip, request.Take, ref sourceSlice))
            {
                if (sourceSlice.Type == NodeType.Empty)
                    response.SetEmpty();
                else
                    response.SetNode(new Node<T, U, NodeContainerNode<T>>(new NodeContainerNode<T>(in sourceSlice), _selector));

                return true;
            }

            if (request.Skip == 0)
                return false;

            if (!request.TakesAll && request.Take > int.MaxValue)
                return false;

            response.SetNode(new Sliced<T, U, NodeT>(in _nodeT, request.Skip, request.Take, _selector));

            return true;
        }

        private bool Reverse(in Optimizations.Reverse request, out NodeContainer<U> response) => Answers.Reverse(ref _nodeT, _selector, out response);

        // pushed through Select's forwarder, whose batch paths it shares
        TPushResult INode<U>.CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in ChainOptions options, in TPushFiller filler) =>
            _nodeT.CreateViaPush<TPushResult, Select.Push<T, U, TPushEnumerator>, Select.Filler<T, U, TPushEnumerator, TPushFiller>>(in options, new Select.Filler<T, U, TPushEnumerator, TPushFiller>(_selector, in filler));
    }

    public partial struct Pull<T, U, NodeT, TInEnumerator>
    {
        public bool MoveNext() => _enumerator.MoveNext();

        public U Current => _selector(_enumerator.Current);
    }

    // a slice its source could not answer: the source skipped, and taken where the slice takes, then projected. A further
    // slice is composed into it, and nothing here is built as a Node over the sliced source, as ILC compiles a SkipTake
    // answer for every node type in a program that asks one through shared code, and that Node's would build a Sliced
    // one Skip deeper
    internal readonly struct Sliced<T, U, NodeT>
        : INode<U>
        where NodeT : INode<T>
    {
        private readonly NodeT _nodeT;
        private readonly long _skip;
        private readonly long _take;
        private readonly Func<T, U> _selector;

        public Sliced(in NodeT nodeT, long skip, long take, Func<T, U> selector)
        {
            _nodeT = nodeT;
            _skip = skip;
            _take = take;
            _selector = selector;
        }

        private Skip.Node<T, NodeT> Skipped => new(in _nodeT, _skip);

        private Take.Node<T, Skip.Node<T, NodeT>> Taken => new(Skipped, (int)_take);

        public void GetCountInformation(out CountInformation info)
        {
            if (_take == long.MaxValue)
                Skipped.GetCountInformation(out info);
            else
                Taken.GetCountInformation(out info);
        }

        public bool TryPushOptimization<TRequest, TRequestResult>(in TRequest request, [MaybeNullWhen(false)] out TRequestResult result)
            where TRequest : notnull
        {
            if (typeof(TRequest) == typeof(Optimizations.SkipTake))
                return SkipTake(in Optimizations.Request.As<TRequest, Optimizations.SkipTake>(in request), out Optimizations.Request.Result<TRequestResult, NodeContainer<U>>(out result));

            if (_take == long.MaxValue)
            {
                var skipped = Skipped;

                var answeredSkipped = Answer<Skip.Node<T, NodeT>, TRequest, TRequestResult>(ref skipped, in request, out result);
                return answeredSkipped;
            }

            var taken = Taken;

            var answeredTaken = Answer<Take.Node<T, Skip.Node<T, NodeT>>, TRequest, TRequestResult>(ref taken, in request, out result);
            return answeredTaken;
        }

        // composed with this slice and put to the node it was answered for, which answers a slice its source cannot with
        // another Sliced over the same source
        private bool SkipTake(in Optimizations.SkipTake request, out NodeContainer<U> response)
        {
            // a take alone is left to the push, as Map leaves it: answered, the asker would ask again
            if (request.Skip == 0)
            {
                response = default;
                return false;
            }

            Optimizations.SkipTake.Compose(_skip, _take, request.Skip, request.Take, out var skip, out var take);

            var whole = new Node<T, U, NodeT>(in _nodeT, _selector);

            var answered = Optimizations.SkipTake.Try<U, Node<T, U, NodeT>>(ref whole, skip, take, out response);
            return answered;
        }

        private bool Answer<TSource, TRequest, TRequestResult>(ref TSource source, in TRequest request, [MaybeNullWhen(false)] out TRequestResult result)
            where TSource : INode<T>
            where TRequest : notnull
        {
            if (typeof(TRequest) == typeof(Optimizations.Count))
                return Answers.Count<T, TSource>(ref source, in Optimizations.Request.As<TRequest, Optimizations.Count>(in request), out Optimizations.Request.Result<TRequestResult, int>(out result));

            if (typeof(TRequest) == typeof(Optimizations.Any))
                return Answers.Any<T, TSource>(ref source, out Optimizations.Request.Result<TRequestResult, bool>(out result));

            if (typeof(TRequest) == typeof(Optimizations.ElementAt))
                return Answers.ElementAt(ref source, _selector, in Optimizations.Request.As<TRequest, Optimizations.ElementAt>(in request), out Optimizations.Request.Result<TRequestResult, (bool, U)>(out result));

            if (typeof(TRequest) == typeof(Optimizations.ToArray))
                return Select.FilteredToArray(ref source, _selector, out Optimizations.Request.Result<TRequestResult, U[]?>(out result));

            if (typeof(TRequest) == typeof(Optimizations.CopyTo<U>))
                return Select.ProjectedCopyTo(ref source, _selector, in Optimizations.Request.As<TRequest, Optimizations.CopyTo<U>>(in request), out Optimizations.Request.Result<TRequestResult, int>(out result));

            if (typeof(TRequest) == typeof(Optimizations.Reverse))
                return Answers.Reverse(ref source, _selector, out Optimizations.Request.Result<TRequestResult, NodeContainer<U>>(out result));

            result = default;
            return false;
        }

        // as Node pushes its source
        TPushResult INode<U>.CreateViaPush<TPushResult, TPushEnumerator, TPushFiller>(in ChainOptions options, in TPushFiller filler)
        {
            var selectFiller = new Select.Filler<T, U, TPushEnumerator, TPushFiller>(_selector, in filler);

            if (_take == long.MaxValue)
            {
                var skipped = Skipped;

                var pushedSkipped = Helper.CreateViaPush<Skip.Node<T, NodeT>, T, TPushResult, Select.Push<T, U, TPushEnumerator>, Select.Filler<T, U, TPushEnumerator, TPushFiller>>(in options, in skipped, in selectFiller);
                return pushedSkipped;
            }

            var taken = Taken;

            var pushedTaken = Helper.CreateViaPush<Take.Node<T, Skip.Node<T, NodeT>>, T, TPushResult, Select.Push<T, U, TPushEnumerator>, Select.Filler<T, U, TPushEnumerator, TPushFiller>>(in options, in taken, in selectFiller);
            return pushedTaken;
        }
    }

    // the answers of a projected source, for Node and for Sliced
    private static class Answers
    {
        public static bool Count<T, TSource>(ref TSource source, in Optimizations.Count request, out int response)
            where TSource : INode<T>
        {
            if (request.DryRun)
                return NodeImpl.TryGetNonEnumeratedCount<T, TSource>(in source, out response);

            response = NodeImpl.Count<T, TSource>(in source, request.IgnorePotentialSideEffects);
            return true;
        }

        public static bool Any<T, TSource>(ref TSource source, out bool response)
            where TSource : INode<T>
        {
            response = NodeImpl.Any<T, TSource>(source);
            return true;
        }

        // any index, from the start or the end, is found in the source, run without the selector where the source
        // declines it
        public static bool ElementAt<T, U, TSource>(ref TSource source, Func<T, U> selector, in Optimizations.ElementAt request, out (bool, U) response)
            where TSource : INode<T>
        {
            if (!source.TryPushOptimization<Optimizations.ElementAt, (bool, T)>(in request, out var answer))
                answer = FindByPush<T, TSource>(in source, request.Index);

            response = answer.Item1 ? (true, selector(answer.Item2)) : (false, default!);
            return true;
        }

        public static bool Reverse<T, U, TSource>(ref TSource source, Func<T, U> selector, out NodeContainer<U> response)
            where TSource : INode<T>
        {
            if (!Optimizations.Reverse.Try<T, TSource>(ref source, out var reversedSource))
            {
                response = default;
                return false;
            }

            Unsafe.SkipInit(out response);
            response.SetNode(new Node<T, U, NodeContainerNode<T>>(new NodeContainerNode<T>(in reversedSource), selector));
            return true;
        }

        private static (bool, T) FindByPush<T, TSource>(in TSource node, Index index)
            where TSource : INode<T>
        {
            if (index.IsFromEnd && index.Value != 1)
            {
                if (index.Value == 0)
                    return (false, default!);

                if (NodeImpl.TryGetNonEnumeratedCount<T, TSource>(in node, out var count))
                {
                    if (count < index.Value)
                        return (false, default!);

                    index = new Index(count - index.Value);
                }
                else
                {
                    var last = new TakeRange.Node<T, TSource>(in node, new Range(index, new Index(index.Value - 1, fromEnd: true)));
                    return Found<T, TakeRange.Node<T, TSource>>(in last, new Index(0));
                }
            }

            return Found<T, TSource>(in node, index);
        }

        private static (bool, T) Found<T, TSource>(in TSource node, Index index)
            where TSource : INode<T>
            => node.CreateViaPush<(bool, T), Aggregation.FoundElementAt<T>, Construct<Aggregation.FoundElementAt<T>, Aggregation.FoundElementAt<T>.Args>>(default(ChainOptions), new Construct<Aggregation.FoundElementAt<T>, Aggregation.FoundElementAt<T>.Args>(new Aggregation.FoundElementAt<T>.Args(index)));
    }
}

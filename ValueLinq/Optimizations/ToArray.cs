namespace Cistern.ValueLinq.Optimizations
{
    [PushOptimization]
    internal interface IOptimizationToArray<T>
    {
        bool ToArray(in ToArray request, [MaybeNullWhen(false)] out T[] response);
    }

    /// <summary>
    /// Returns a T[]
    /// </summary>
    readonly struct ToArray
    {
        private ToArray(bool shareable) => Shareable = shareable;

        /// <summary>
        /// The asker never mutates the array nor hands it out as one (ToImmutableArray), so a node holding its elements
        /// in an array nothing can mutate (an ImmutableArray's) answers with that array rather than a copy of it.
        /// </summary>
        public bool Shareable { get; }

        public static bool Try<T, Node>(ref Node node, [MaybeNullWhen(false)] out T[] array, bool shareable = false)
            where Node : INode<T>
            => node.TryPushOptimization(new ToArray(shareable), out array);
    }
}

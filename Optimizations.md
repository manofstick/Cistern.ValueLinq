# Optimizations

Candidate performance work, with the measurement that motivates each. Ratios are against the hand-coded loop
in the matching benchmark on .NET 11 RC2, short job, in-process (see `CLAUDE.md` for the run recipe and its
caveat). The mechanism behind most of these is described in `ValueLinq/Docs/BatchFromLocalCopy.md`.

## Current standing against ZLinq and System.Linq

One sitting, Handcoded, Cistern, ZLinq and Linq per class in one process. Cistern leads every row; Cistern and ZLinq
allocate nothing. Cistern's weakest rows, as ratios to hand-coded:

| Benchmark | Cistern | ZLinq | Linq |
|---|---|---|---|
| `WhereWhereSum` Array / List, 1000 and 100000 | 1.95–2.11 | 4.83–5.33 | 3.83–5.11 |
| `SelectManyWhereSum` row length 10 (100 and 10000 rows) | 2.44–2.52 | 2.82–2.85 | 9.89–10.08 |
| `SelectSelectSum` Array / List, 1000 and 100000 | 1.45–1.51 | 5.79–6.53 | 13.59–15.69 |
| Length 10 on List (the six Coverage sums) | 1.69–2.18 | 2.11–2.92 | 4.17–11.05 |

Elsewhere on Array and List from length 1000 Cistern is 1.13–1.25 (ZLinq 3.35–5.62); on Enumerable 1.04–1.22.

The ref-push redesign (chain passed by `ref`, state in cells) was built and measured against this; its outcome and
where the implementation is kept are in `RefPushRollout.md`.

## A type-level "always answers `AsSpanSource`" marker

`SelectMany.Push` reaches its chain as `ref (_common == null ? ref _next : ref _common.Chain)`, a byref of unknown
location, so the chain stays in memory and its write-backs take a write barrier. Hard-wiring the skip for
`SystemArray.Node` inner types (`typeof(NodeU) == typeof(SystemArray.Node<U>)`) took `SelectManyWhereSum` at row length 10 from
about 2.0× to 1.17×, the largest gain measured on that benchmark. The general form is a marker on inner node types
that always answer `AsSpanSource` (array, list, memory), so `_common` is never consulted for them.

## Fuse consecutive `Where`s and consecutive `Select`s

`WhereWhereSum` and `SelectSelectSum` are the weakest flat chains. A forwarder two levels above the leaf cannot have
the leaf promoted by its batch copy (see `ValueLinq/Docs/BatchFromLocalCopy.md`, "Constraints"); one
forwarder holding both delegates keeps a single level, and keeps each delegate separate so Dynamic PGO can still
guard and inline each. Not yet confirmed by a listing.

## Copy mutable state only

A member on `IPushEnumerator` that copies only the mutable state, so a batch writes back the accumulator rather
than the whole chain. Built as a hard-wired hack for `SelectManyWhereSum`'s chain it measured 1.36 / 1.13 / 1.24 /
1.23 at row lengths 2 / 10 / 100 / 1000 against 1.55 / 1.16 / 1.29 / 1.32 without.

## Other weak spots from the full Coverage run

`SkipTakeSum` on array/list (~2.6× ZLinq although `Optimizations.SkipTake` slices; cause unknown); `Cast`,
`OfType`, `Aggregate` and `Zip` slow on `List<T>` only; `SelectToList`, unknown-length `ToArray`, `ToDictionary`
presizing and `OrderBy` allocation; `Except`/`Distinct` allocation; fixed per-query cost at length 10, worst on lists.

## Batch paths for the remaining forwarders

`SelectFoward`, `WhereFoward`, and the `SkipWhile`/`TakeWhile` forwarders with their indexed variants answer the span
batch request. `SelectIdxFoward`, `WhereIdxFoward`, the `Select_In`/`Where_In` variants, `ValueSelect`/`ValueWhere`,
`Skip` and `Take` return `Unavailable`, so any chain through them falls to the per-element loop with the
memory-carried accumulator.
Same local-copy pattern, a few lines each; `Skip` and `Take` can slice the span instead of counting elements.

`Except.Push` and `Intersect.Push` have no `ProcessBatch`: the span run against a local copy of the downstream, as
`Where.Push.ProcessElements` does. Nor have `Join.Push` and `LeftJoin.Push`: the outer span run against a local copy,
as `Select.Push.ProcessBatch` does, each outer element's matches (or results) pushed into the copy.

`CisternSequence.PushLength` pushes element by element. Its elements generated into a `StackBuffer<T>` and offered as
batches (`ProcessBatch`, `BatchKinds.Container`) would put an aggregator's span path (`Sum`'s SIMD loop) over them;
`SystemRange` would take the same.

## Indexed `SelectMany` wrappers still close over the selector

The `Func<TSource, int, IEnumerable<TResult>>` overloads (`Transforms.tt`, built by `NodeImpl.SelectManyEnumerable`)
wrap the selector in a lambda, so each query allocates a closure and a delegate (80 B), as do the result-selector
overloads' pairing of each source element with its inner sequence. The non-indexed overloads use `ValueSelectNode` with
the `EnumerableNodeSelector` functor; the indexed ones need an indexed `ValueSelect` node first.

## Buffers still allocated where ZLinq rents

What Reverse, Shuffle and OrderBy buffer for a push or a `foreach` is rented. Still allocated, from the Parity and Toub
reports:

- A window of a buffering node (`OrderBy().Skip(n).Take(m)`, `Reverse().Take(m)`) builds its elements in an array of
  its own, which `BufferedWindow` pushes, pulls or copies out with `ToArray`. Pushed or pulled it could be rented as
  the whole ordering is; `ToArray` copies it a second time where it could be the result.
- Distinct and Union allocate their set (B74, B77, A21, Toub Net6 N01: up to 130 KB where ZLinq allocates under 100 B).
  The set lives only as long as the push, so a set over pooled storage would remove it.

## Requests a node could answer and does not

From reading the request answers of every node and container; none of these is measured.

- **A window of a `Reverse` buffers its whole source.** `Reverse`'s `IBuffered.GetWindow` slices the reversed array, so
  `xs.Select(f).Reverse().Take(10)` runs `f` on every element and `OrderBy(k).Reverse().Take(10)` sorts in full. Its
  `TryContains` already mirrors the window into the source's own `SkipTake` where the count is known without
  enumerating; `GetWindow` doing the same (the mirrored slice copied out and reversed) covers the push and the pull,
  and over an `OrderBy` is the partial sort of the window.
- **`Where(p).Select(f).ToList()`** is pushed, where `ToArray` of the same chain is `Where`'s two passes through
  `FilteredSpanSource`. `ToList` asks `CopyTo` and `MaterialiseList`, and `Select` answers neither over a `Where`: it
  needs `Select` answering `MaterialiseList` and a list-writing form of `Where.ToArray<T, U>`.
- **`CisternConcat` answers neither `SkipTake` nor `Reverse`**, both of which `AppendPrepend` answers.
  `a.Concat(b).Skip(n)` runs through `Skip.CountPush`, element by element; with the leading part's count known it is
  a slice of one part, or a Concat of two slices. `Reverse` as each part reversed, in the opposite order, gives
  `Last(predicate)` its backwards scan and `Reverse()` no buffer.
- **`Where(p).Last()` over a source with no span** runs the predicate on every element: `Where.ElementAt` takes `^1`
  only through `AsSpanSource`. `^1` passed on as `LastMatch` with the node's predicate is `Last(p)`'s path: a backward
  scan of an `IList<T>`, one selection over an `OrderBy`. Index 0 would be served by `FirstMatch` (below).
- **`Any` is not passed through operators that cannot change emptiness**, which costs only over a source whose first
  element is expensive (a buffering node): `OrderBy(k).Index().Any()` and `OrderBy(k).Append(x).Any()` sort.
  `Indexed` and `Chunk` forward it; `DefaultIfEmpty`, and an `AppendPrepend` holding an element, are true whatever the
  source holds; a Concat asks its first part and then its second; `Select` answers through its source's
  `ElementAt(0)`, running the selector on that element as System.Linq's `TryGetFirst` does. Whether a corefx test
  pins the source being enumerated in the two always-true cases is not checked.
- **`Select`'s variants answer only `Count`'s dry run.** `ValueSelect`, `Select_In` and `SelectIdx` have none of
  `Select`'s `CopyTo`, `ElementAt` and `SkipTake`, so `arr.Select(new MyFunc()).ToArray()` is pushed where the `Func`
  overload is one counted loop into the destination. `SelectIdx` answers `ElementAt` from the start with the index as
  its argument, and `SkipTake` given a start index as `Indexed` holds. `ValueWhere` and `Where_In` likewise have none
  of `Where`'s `ToArray`, `MaterialiseList` and `ElementAt`.
- **`Reverse` on the generated sequences.** `SystemRange` does not answer it, so `Range(0, n).Reverse()` buffers n
  ints; `CisternSequence` answers with its step negated, and a Range can answer with that node. `CisternRepeat` is its
  own reversal. `CisternInfiniteSequence` of known length over an `IsAssociative` type reverses as `CisternSequence`
  does (its last element, the step negated); `IAdditionOperators` gives no negation, so it needs a `typeof` dispatch
  to the integer type's own.
- **`Reverse` on `Indexed`**, over a source that reverses itself, as a node counting its index down from the source's
  length, which needs that length known when the request is asked.
- **`Reverse` on `Chunk`**, over a source answering `AsSpanSource`, as the span's chunks taken from the last (the short
  one) back to the first; any other source needs its length known when the request is asked, to place the chunk
  boundaries.
- **`SkipTake` and `Reverse` on `Zip`** for a selector with no side effects, as the node over both sources' slices
  (each cut to the shorter length to reverse), which needs a pull enumerator over `NodeContainerNode<U>`.
- **`CopyTo` on `Indexed` and `GroupJoin` over a source that answers `CopyTo` without a span** (a Concat, an
  `AppendPrepend`): the source copied into a pooled buffer and paired, or joined, from there.
- **`ToArray` and `CopyTo` on `Except` for the identity key** (Distinct, Union): the push's set copied out at its exact
  size by `HashSet<T>.CopyTo`, which keeps first-seen order as nothing is removed from it. System.Linq's Distinct and
  Union build their arrays from the set so.

## Requests that do not exist yet

- **`LongCount`**: the `Count` request with a long result, answered by the nodes that answer `Count` (a Concat or
  SelectMany adding its parts, a collection its `Count`), so a chain of unbounded length is counted without a push.
- **`FirstMatch`**: the first element matching a predicate, as (found, element), answered by an `OrderBy` with one
  scan of its source for the least matching element (the earliest among equal keys, keeping the sort's stability)
  instead of sorting it all. It serves `First(predicate)`, `FirstOrDefault(predicate)` and a `Where`'s `ElementAt(0)`.
- **`NonEnumeratedSingle`**: whether the chain holds no element, one, or more, answered without running anything. A
  collection answers from its `Count` (System.Linq's `IList<T>` path, which throws for a count above one without
  enumerating), and `OrderBy`, `Reverse` and `Shuffle`, whose order does not change the answer, forward it to their
  source where nothing they run could throw (an `OrderBy`'s key selector runs over every element today, so its
  exceptions are part of the answer). Count information alone does not do it: an `OrderBy` reports its source's
  length with no side effects, so a throwing key selector would give way to "more than one element".
- **`Extremum`**: the least (or greatest) element under a given comparer, as (found, element), answered without a scan
  where the chain knows it: Repeat its element, Range its first (or last) under `Comparer<int>.Default`, an `OrderBy`
  on the identity key under the same comparer its first (or last) element by one selection; forwarded by `Reverse` and
  `Shuffle`. It serves `Min(comparer)` and `Max(comparer)`, and `Min()`/`Max()` over a generic T with the default
  comparer. Under a key selector it serves `MinBy` and `MaxBy`: an `OrderBy` whose first key is that selector and
  comparer answers with one selection skipping null keys, in place of its sort.
- **The source of a node that only orders.** `OrderBy`, `Reverse` and `Shuffle` each hand `Any`, `Contains` and `Count`
  to their source one request at a time. One request answered with that source lets every aggregate that ignores
  order skip the buffer (`Count(p)`, `Any(p)`, `All`, `Sum`, `Min`/`Max`, `Contains(comparer)`, `ToHashSet`) and takes
  in `Extremum`'s forwarding through `Reverse` and `Shuffle`. An `OrderBy`'s key selectors then do not run for those
  aggregates, as they do not for the three it answers today.

## Merges at compile time

An overload on a specific node type merges as the query is written: Skip over Skip, Take over Take, Append and Prepend
onto `AppendPrepend`, `ThenBy`, Union over Union. Not merged (and see "Fuse consecutive `Where`s and consecutive
`Select`s" above):

- **Skip over Take.** `Take(n).Skip(m)` is `Skip(m).Take(n - m)`. A `Skip` overload on `Take.Node` returning
  `Take.Node<T, Skip.Node<T, TPrior>>` (the shape `TakeRange.Resolved` builds), with `Skip` and `Take` overloads on that
  shape, makes any run of skips and takes one pair. Where `n <= m` the merged form never enumerates the source; stacked,
  it runs n elements of it.
- **Select over Where.** `FilteredSpanSource` finds at run time what the overload's static type already says. A `Select`
  overload on `Where.Node` returning a fused node holds both delegates in one forwarder, answers `ToArray` and `ToList`
  itself and replaces the request, for a third node type and its pull enumerator.
- **OrderBy over OrderBy.** The sort is stable, so `OrderBy(a).OrderBy(b)` is `OrderBy(b).ThenBy(a)`: one sort and one
  buffer. The nested `KeySelectors` type is nameable only for a fixed depth, so it is one overload, for an inner
  ordering of a single key.

## Smaller items

- `SequenceEqual` of two lengths known without enumerating that differ answers false, as System.Linq answers two
  `ICollection<T>`s of different `Count`. `CountInformation` cannot be used as it is: `OrderBy` and Cast report their
  source's length with no `PotentialSideEffects` while running a key selector or a cast that System.Linq would run, so
  it needs a flag for a length reached with no user code.
- `Order` and `OrderDescending` sort through `Identity<T>.KeySelector`. An `IKeySelectors` of its own for the identity
  key copies the keys from the elements with no delegate call per element, for the types not sorted directly
  (`OrderBy.Node.SortInPlace`).
- The three-sequence `Zip` is a Zip of a Zip, the outer node pulling the third through its heap enumerator. Three
  sources answering `AsSpanSource` can be zipped in one loop, as `FastEnumerate` zips two.
- `CisternSequence.LengthOf` knows a length only for the primitive integers. An `Int128`, `UInt128` or `BigInteger`
  sequence's is its distance in `BigInteger` (which allocates past a long's range, at construction); a floating-point
  walk's is known only by walking it.

## Results

Landed changes with their before and after, same job and machine as above, Cistern against hand-coded.

- `ListPopulator` classes replaced by `CollectionsMarshal.SetCount` plus `AsSpan`, and `NodesEnd` overriding the
  `INodes` default member: `Synthetic.WhereToList` at 10 and 64 unchanged at 46 ns and 128 ns. Robustness, not
  speed.
- Non-indexed `SelectMany` wrappers on `ValueSelectNode` with the `EnumerableNodeSelector` functor instead of a
  capturing lambda: `Synthetic.SelectManyWhereSum` allocation 80 B to 0 B per query, the one-row case 25 ns to
  19 ns, 10k rows of length 10 from 249 µs to 217 µs.
- `IPushEnumerator.TryProcessBatch<TObject, TRequest>` with its `GetSpan` delegate replaced by
  `TryProcessSpan(ReadOnlySpan<T>, BatchOrigin)`: `Synthetic.SelectManyWhereSum` and `Synthetic.Pipeline` within
  noise of before (1.42× and 1.23× at 10k rows; 1.34× and 0.96×). Deletes the request dispatch, `UseSpan` and
  `Chunk<T>`; no speed change.

## Known floors, not optimizations

- `Sum` on integers uses a `checked` add; it costs about 30% on a one-cycle loop. `SIMDOptions.Fastest` is the
  existing opt-out, so this is a semantics choice, not a defect.
- `SelectMany` over inner sequences that expose no span (`Synthetic.SelectManyEnumerableSum`, `Queue<int>` rows) is
  3.4×, level with ZLinq at 3.7× and ahead of System.Linq at 5.0×. The whole gap is the boxed `IEnumerator<T>` per
  row (40 B, the same in all three libraries) and interface dispatch per element; the shared
  `ErasedChain.PushSink` is one object per query, so holding the chain by `ref` instead would not move it.
- `Sum`, `Min`, `Max` and `Average` reach their SIMD span paths only when attached directly to a container;
  anything between them and the source makes the chain scalar. A batch path on the intervening forwarder (above)
  restores the register loop but not the vectorisation.

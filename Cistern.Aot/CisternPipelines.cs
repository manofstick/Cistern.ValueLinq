using System;
using System.Collections.Generic;
using Cistern.ValueLinq;

public static class CisternPipelines
{
    public static readonly (string Name, Func<Data, long> Run)[] All =
    [
        ("TakeSelectSum", TakeSelectSum),
        ("WhereSelectSum", WhereSelectSum),
        ("GroupByTop10", GroupByTop10),
        ("SelectManyWhereCount", SelectManyWhereCount),
        ("JoinWhereSum", JoinWhereSum),
        ("OrderByThenBySkipTake", OrderByThenBySkipTake),
        ("WhereToList", WhereToList),
        ("FusedEnumerableTakeSum", FusedEnumerableTakeSum),
        ("FusedChainWhereSum", FusedChainWhereSum),
        ("ForeachWhereSelect", ForeachWhereSelect),
        ("ForeachSkipTake", ForeachSkipTake),
        ("ForeachOrderByTake", ForeachOrderByTake),
        ("ForeachSelectManyWhere", ForeachSelectManyWhere),
    ];

    static long ForeachWhereSelect(Data data)
    {
        var sum = 0L;
        foreach (var quantity in data.Orders.Where(o => o.Amount > 5_000).Select(o => (long)o.Quantity))
            sum += quantity;
        return sum;
    }

    static long ForeachSkipTake(Data data)
    {
        var sum = 0L;
        foreach (var amount in data.Orders.Skip(1_000).Take(5_000).Select(o => (long)o.Amount))
            sum += amount;
        return sum;
    }

    static long ForeachOrderByTake(Data data)
    {
        var sum = 0L;
        foreach (var o in data.Orders.OrderBy(o => o.Amount).Take(100))
            sum += o.Id;
        return sum;
    }

    static long ForeachSelectManyWhere(Data data)
    {
        var sum = 0L;
        foreach (var tag in data.Orders.SelectMany(o => o.Tags).Where(tag => tag % 3 == 0))
            sum += tag;
        return sum;
    }

    // the inner chain handed out fused, so the outer chain pushes through its node
    static long FusedEnumerableTakeSum(Data data)
    {
        IEnumerable<Order> inner =
            data.Orders
            .Where(o => o.Category < 10)
            .ToEnumerable(EnumerableOptions.Fuse);

        return
            inner
            .Select(o => (long)o.Quantity)
            .Take(20_000)
            .Sum();
    }

    // the outer chain asks to be fused with the chain behind the IEnumerable<T>
    static long FusedChainWhereSum(Data data)
    {
        IEnumerable<Order> inner =
            data.Orders
            .Where(o => o.Amount > 2_000);

        return
            inner
            .Fuse()
            .Where(o => o.Quantity > 10)
            .Select(o => (long)o.Amount)
            .Sum();
    }

    static long TakeSelectSum(Data data) =>
        data.Orders
        .Take(50_000)
        .Select(o => (long)o.Amount)
        .Sum();

    static long WhereSelectSum(Data data) =>
        data.Orders
        .Where(o => o.Amount > 5_000)
        .Select(o => (long)o.Amount * o.Quantity)
        .Sum();

    static long GroupByTop10(Data data) =>
        data.Orders
        .GroupBy(o => o.CustomerId)
        .Select(g => g.Sum(o => (long)o.Amount))
        .OrderByDescending(total => total)
        .Take(10)
        .Sum();

    static long SelectManyWhereCount(Data data) =>
        data.Orders
        .SelectMany(o => o.Tags)
        .Where(tag => tag % 3 == 0)
        .Count();

    static long JoinWhereSum(Data data) =>
        data.Orders
        .Join(data.Customers, o => o.CustomerId, c => c.Id, (o, c) => (Order: o, Customer: c))
        .Where(x => x.Customer.Active && x.Customer.Region < 5)
        .Select(x => (long)x.Order.Quantity)
        .Sum();

    static long OrderByThenBySkipTake(Data data) =>
        data.Orders
        .OrderBy(o => o.Category)
        .ThenByDescending(o => o.Amount)
        .Skip(1_000)
        .Take(500)
        .Select(o => (long)o.Id)
        .Sum();

    static long WhereToList(Data data) =>
        data.Orders
        .Where(o => o.Category < 5)
        .Select(o => o.Amount)
        .ToList()
        .Count;
}

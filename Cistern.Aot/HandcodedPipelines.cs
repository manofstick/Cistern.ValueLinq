using System;
using System.Collections.Generic;
using System.Linq;

public static class HandcodedPipelines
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
        foreach (var o in data.Orders)
        {
            if (o.Amount > 5_000)
                sum += o.Quantity;
        }
        return sum;
    }

    static long ForeachSkipTake(Data data)
    {
        var sum = 0L;
        var index = 0;
        foreach (var o in data.Orders)
        {
            if (index >= 1_000 + 5_000)
                break;
            if (index++ >= 1_000)
                sum += o.Amount;
        }
        return sum;
    }

    // Id is the order's position in the source, so breaking ties on it gives the stable order OrderBy promises
    static long ForeachOrderByTake(Data data)
    {
        var sorted = (Order[])System.Linq.Enumerable.ToArray(data.Orders);
        Array.Sort(sorted, static (a, b) =>
        {
            var byAmount = a.Amount.CompareTo(b.Amount);
            return byAmount != 0 ? byAmount : a.Id.CompareTo(b.Id);
        });

        var sum = 0L;
        for (var i = 0; i < Math.Min(sorted.Length, 100); ++i)
            sum += sorted[i].Id;
        return sum;
    }

    static long ForeachSelectManyWhere(Data data)
    {
        var sum = 0L;
        foreach (var o in data.Orders)
        {
            foreach (var tag in o.Tags)
            {
                if (tag % 3 == 0)
                    sum += tag;
            }
        }
        return sum;
    }

    static long FusedEnumerableTakeSum(Data data)
    {
        var sum = 0L;
        var taken = 0;
        foreach (var o in data.Orders)
        {
            if (o.Category >= 10)
                continue;

            sum += o.Quantity;
            if (++taken == 20_000)
                break;
        }
        return sum;
    }

    static long FusedChainWhereSum(Data data)
    {
        var sum = 0L;
        foreach (var o in data.Orders)
        {
            if (o.Amount > 2_000 && o.Quantity > 10)
                sum += o.Amount;
        }
        return sum;
    }

    static long TakeSelectSum(Data data)
    {
        var orders = data.Orders;
        var sum = 0L;
        var i = 1;
        foreach(var o in orders)
        {
            sum += o.Amount;
            if (i++ >= 50_000)
                break;
        }
        return sum;
    }

    static long WhereSelectSum(Data data)
    {
        var sum = 0L;
        foreach (var o in data.Orders)
        {
            if (o.Amount > 5_000)
                sum += (long)o.Amount * o.Quantity;
        }
        return sum;
    }

    static long GroupByTop10(Data data)
    {
        var totals = new Dictionary<int, long>();
        foreach (var o in data.Orders)
        {
            totals.TryGetValue(o.CustomerId, out var total);
            totals[o.CustomerId] = total + o.Amount;
        }

        var values = new long[totals.Count];
        totals.Values.CopyTo(values, 0);
        Array.Sort(values);

        var sum = 0L;
        for (var i = values.Length - 1; i >= Math.Max(0, values.Length - 10); --i)
            sum += values[i];
        return sum;
    }

    static long SelectManyWhereCount(Data data)
    {
        var count = 0L;
        foreach (var o in data.Orders)
        {
            foreach (var tag in o.Tags)
            {
                if (tag % 3 == 0)
                    ++count;
            }
        }
        return count;
    }

    // Data gives every customer a distinct Id, so each order joins with at most one customer
    static long JoinWhereSum(Data data)
    {
        var customers = new Dictionary<int, Customer>(data.Customers.Count());
        foreach (var c in data.Customers)
            customers[c.Id] = c;

        var sum = 0L;
        foreach (var o in data.Orders)
        {
            if (customers.TryGetValue(o.CustomerId, out var c) && c.Active && c.Region < 5)
                sum += o.Quantity;
        }
        return sum;
    }

    // Id is the order's position in the source, so breaking ties on it gives the stable order OrderBy promises
    static long OrderByThenBySkipTake(Data data)
    {
        var sorted = (Order[])System.Linq.Enumerable.ToArray(data.Orders);
        Array.Sort(sorted, static (a, b) =>
        {
            var byCategory = a.Category.CompareTo(b.Category);
            if (byCategory != 0)
                return byCategory;

            var byAmount = b.Amount.CompareTo(a.Amount);
            return byAmount != 0 ? byAmount : a.Id.CompareTo(b.Id);
        });

        var end = Math.Min(sorted.Length, 1_000 + 500);
        var sum = 0L;
        for (var i = 1_000; i < end; ++i)
            sum += sorted[i].Id;
        return sum;
    }

    static long WhereToList(Data data)
    {
        var list = new List<int>();
        foreach (var o in data.Orders)
        {
            if (o.Category < 5)
                list.Add(o.Amount);
        }
        return list.Count;
    }
}

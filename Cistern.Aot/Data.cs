using System;
using System.Collections.Generic;

public sealed record Order(int Id, int CustomerId, int Category, int Amount, int Quantity, int[] Tags);

public sealed record Customer(int Id, int Region, bool Active);

public sealed class Data
{
    public const int OrderCount = 100_000;
    public const int CustomerCount = 1_000;

    public required IEnumerable<Order> Orders { get; init; }
    public required IEnumerable<Customer> Customers { get; init; }

    public static Data Create()
    {
        var random = new Random(42);

        var customers = new Customer[CustomerCount];
        for (var i = 0; i < customers.Length; ++i)
            customers[i] = new Customer(i, random.Next(10), random.Next(4) != 0);

        var orders = new Order[OrderCount];
        for (var i = 0; i < orders.Length; ++i)
        {
            var tags = new int[random.Next(5)];
            for (var t = 0; t < tags.Length; ++t)
                tags[t] = random.Next(50);

            orders[i] = new Order(i, random.Next(CustomerCount), random.Next(20), random.Next(1, 10_000), random.Next(1, 20), tags);
        }

        return new Data { Orders = orders, Customers = customers };
    }
}

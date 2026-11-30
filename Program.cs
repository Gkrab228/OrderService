using Dumpify;
using Microsoft.Extensions.DependencyInjection;

static class Program
{
    static void Main()
    {
        var services = new ServiceCollection();

        services.AddSingleton<ISourceRate, FixedSource>(implementationFactory: static _ => new FixedSource(0.9m));
        services.AddScoped<IOrderStore, OrderStore>();
        services.AddScoped<OrderService>();
        services.AddSingleton<INotifier, Notifier>();
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using var checkout1 = provider.CreateScope();
        var orderService = checkout1.ServiceProvider.GetRequiredService<OrderService>();

        Console.WriteLine(orderService.AddOrder(new Order(Currency.USD)));
        Console.WriteLine(orderService.AddOrder(new Order(Currency.USD)));

        orderService.AddItemById(1, new OrderItem("Apple", new Money(1.99m, Currency.USD)));
        orderService.AddItemById(2, new OrderItem("Apple", new Money(1.99m, Currency.USD)));

        orderService.PrintReceipt(1, Currency.USD);
        orderService.PrintReceipt(2, Currency.USD);

        using var checkout2 = provider.CreateScope();
        var orderService2 = checkout2.ServiceProvider.GetRequiredService<OrderService>();

    }
}
public class Order(Currency currency)
{
    private bool isPending = true;
    private readonly List<OrderItem> Items = new();
    public readonly Currency DefaultCurrency = currency;

    public void CloseOrder()
    {
        isPending = false;
    }

    public void AddItem(OrderItem orderItem)
    {
        if (!isPending)
            throw new InvalidOperationException("The order isn't pending");
        if (DefaultCurrency != orderItem.money.Currency)
            throw new ArgumentException("Invalid Currency");

        Items.Add(orderItem);
    }

    public List<OrderItem> GetOrderItems()
    {
        return new List<OrderItem>(Items);
    }

    public Money TotalPrice()
    {
        return new Money(Items.Sum(OrderItem => OrderItem.money.Amount), DefaultCurrency);
    }
}

public class OrderService(IOrderStore orderStore, INotifier notifier, ISourceRate sourceRate)
{
    private int receiptCount = 1;
    public void CloseOrderById(int Id)
    {
        var order = orderStore.GetOrderById(Id);
        var money = order.TotalPrice();
        var message = $"Order #{Id} closed - total {money.Amount} {money.Currency}";
        order.CloseOrder();

        notifier.SendMessage(message);
    }
    public void PrintReceipt(int Id, Currency currency)
    {
        var order = orderStore.GetOrderById(Id);
        var Items = order.GetOrderItems();
        if (Items.Count == 0)
        {
            notifier.SendMessage("The order is empty");
            return;
        }

        string message = null!;


        decimal conversionRate = currency != order.DefaultCurrency ? sourceRate.GetConversionRate(order.DefaultCurrency, currency) : 1;

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(conversionRate);

        message = $"Receipt #{receiptCount}\n";
        foreach (var item in Items)
        {
            message += $"Item: {item.Name} {Math.Round(item.money.Amount * conversionRate, 2)} {currency}\n";
        }
        message += "--------------------------------------\n";
        message += $"--- Total: {Math.Round(order.TotalPrice().Amount * conversionRate, 2)} {currency}\n";

        receiptCount++;

        notifier.SendMessage(message);
    }

    public int AddOrder(Order order) => orderStore.AddOrder(order);


    public void AddItemById(int Id, OrderItem orderItem)
    {
        var order = orderStore.GetOrderById(Id);
        order.AddItem(orderItem);
    }
}

public interface IOrderStore
{
    int AddOrder(Order order);
    Order GetOrderById(int Id);
}

public class OrderStore() : IOrderStore
{
    readonly List<Order> OrderList = new();
    public int AddOrder(Order order)
    {
        OrderList.Add(order);
        return OrderList.Count;
    }
    // public void AddItemById(int Id, OrderItem orderItem)
    // {
    //     var order = OrderList[Id - 1];
    //     order.AddItem(orderItem);
    // }
    public Order GetOrderById(int Id)
    {
        return OrderList[Id - 1];
    }
}
public record OrderItem(string Name, Money money);

public enum Currency
{
    USD,
    EUR,
}

public readonly record struct Money
{
    public Currency Currency { get; }
    public decimal Amount { get; }

    public Money(decimal Amount, Currency Currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Amount);
        this.Amount = Amount;
        this.Currency = Currency;
    }
}

public interface ISourceRate
{
    decimal GetConversionRate(Currency from, Currency to);
}

readonly struct LiveSource(Random random) : ISourceRate
{
    readonly Dictionary<Currency, Decimal> ConversionRate = new Dictionary<Currency, decimal>()
    {
        { Currency.USD, 1 },
        { Currency.EUR, random.Next(110, 120) / 100m },
    };

    public readonly decimal GetConversionRate(Currency from, Currency to)
    {
        return ConversionRate[to] / ConversionRate[from];
    }
}

class FixedSource : ISourceRate
{
    readonly decimal Rate;

    int timesAsked;
    public FixedSource(decimal Rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Rate);
        this.Rate = Rate;
    }

    public int GetTimesAsked() => timesAsked;
    public decimal GetConversionRate(Currency from, Currency to)
    {
        timesAsked++;
        return Rate;
    }
}


struct FakeSource : ISourceRate
{
    public decimal GetConversionRate(Currency from, Currency to)
    {
        return 0;
    }
}

public interface INotifier

{
    void SendMessage(string Message);
}

public class Notifier : INotifier
{
    public void SendMessage(string Message)
    {
        Console.WriteLine(Message);
    }
}

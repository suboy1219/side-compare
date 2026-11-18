using System;
using System.Collections.Generic;
using System.Linq;

namespace Shop.Ordering;

public sealed class OrderService
{
    private readonly IOrderRepository _repository;
    private readonly ILogger _logger;
    private readonly IClock _clock;

    public OrderService(IOrderRepository repository, ILogger logger, IClock clock)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public Order CreateOrder(Customer customer, IReadOnlyList<OrderLine> lines)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (lines.Count == 0)
        {
            throw new ArgumentException("订单至少需要一行商品", nameof(lines));
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            CreatedAt = _clock.UtcNow,
            Status = OrderStatus.Created
        };

        foreach (var line in lines.Where(l => l.Quantity > 0))
        {
            order.AddLine(line.ProductId, line.Quantity, line.UnitPrice);
        }

        _logger.Info($"订单 {order.Id} 已创建，共 {order.Lines.Count} 行");
        return order;
    }
}

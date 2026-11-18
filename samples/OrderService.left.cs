using System;
using System.Collections.Generic;

namespace Shop.Ordering;

public sealed class OrderService
{
    private readonly IOrderRepository _repository;
    private readonly ILogger _logger;

    public OrderService(IOrderRepository repository, ILogger logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public Order CreateOrder(Customer customer, IReadOnlyList<OrderLine> lines)
    {
        if (customer == null)
        {
            throw new ArgumentNullException(nameof(customer));
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            CreatedAt = DateTime.UtcNow,
            Status = OrderStatus.Pending
        };

        foreach (var line in lines)
        {
            order.AddLine(line.ProductId, line.Quantity, line.UnitPrice);
        }

        _logger.Info($"订单 {order.Id} 已创建");
        return order;
    }
}

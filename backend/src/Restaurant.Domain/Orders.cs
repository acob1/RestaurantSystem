namespace Restaurant.Domain;

public enum OrderStatus
{
    Draft,
    AwaitingConfirmation,
    AwaitingPayment,
    PaymentUnderReview,
    Paid,
    Accepted,
    Preparing,
    Ready,
    OutForDelivery,
    Completed,
    Cancelled,
    Expired,
    Refunded
}

public enum FulfillmentType { Pickup, Delivery }

public sealed class Order
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CustomerId { get; private set; }
    public string OrderNumber { get; private set; } = "";
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;
    public FulfillmentType Fulfillment { get; private set; } = FulfillmentType.Pickup;
    public string? DeliveryAddress { get; private set; }
    public string? DeliveryLandmark { get; private set; }
    public long SubtotalMinor { get; private set; }
    public long DeliveryFeeMinor { get; private set; }
    public long DiscountMinor { get; private set; }
    public long TotalMinor { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    /// <summary>Unpaid orders expire after this. Orders placed before this rule existed have none.</summary>
    public DateTimeOffset? PaymentDueAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? PromotionName { get; private set; }
    public string? Notes { get; private set; }
    private readonly List<OrderItem> _items = [];
    public IReadOnlyList<OrderItem> Items => _items;

    private Order() { }

    public Order(Guid customerId, string orderNumber, FulfillmentType fulfillment)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer is required.");
        if (string.IsNullOrWhiteSpace(orderNumber) || orderNumber.Length > 30) throw new ArgumentException("Order number invalid.");
        CustomerId = customerId;
        OrderNumber = orderNumber;
        Fulfillment = fulfillment;
    }

    public OrderItem AddItem(Guid menuItemId, string name, long unitPriceMinor, int quantity, string? instructions = null, string? options = null)
    {
        if (Status != OrderStatus.Draft) throw new BusinessRuleException("Cannot modify finalized order.");
        var item = new OrderItem(Id, menuItemId, name, unitPriceMinor, quantity, instructions, options);
        _items.Add(item);
        RecalculateTotals();
        return item;
    }

    public void SetDeliveryDetails(string address, string? landmark, long deliveryFeeMinor)
    {
        if (Fulfillment != FulfillmentType.Delivery) throw new BusinessRuleException("Not a delivery order.");
        if (string.IsNullOrWhiteSpace(address) || address.Length > 500) throw new ArgumentException("Address invalid.");
        DeliveryAddress = address.Trim();
        DeliveryLandmark = landmark?.Trim();
        DeliveryFeeMinor = deliveryFeeMinor;
        RecalculateTotals();
    }

    public void ApplyDiscount(long discountMinor, string promotionName)
    {
        PromotionName = promotionName;
        if (discountMinor < 0 || discountMinor > SubtotalMinor) throw new ArgumentOutOfRangeException(nameof(discountMinor));
        DiscountMinor = discountMinor;
        RecalculateTotals();
    }

    public void SetPaymentDue(DateTimeOffset dueAt) => PaymentDueAt = dueAt;

    private void RecalculateTotals()
    {
        SubtotalMinor = _items.Sum(x => x.LineTotalMinor);
        TotalMinor = SubtotalMinor + DeliveryFeeMinor - DiscountMinor;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetNotes(string? notes)
    {
        if (notes?.Length > 1000) throw new ArgumentException("Notes too long.");
        Notes = notes?.Trim();
    }

    private static readonly Dictionary<OrderStatus, OrderStatus[]> ValidTransitions = new()
    {
        [OrderStatus.Draft] = [OrderStatus.AwaitingConfirmation, OrderStatus.Cancelled],
        [OrderStatus.AwaitingConfirmation] = [OrderStatus.AwaitingPayment, OrderStatus.Cancelled, OrderStatus.Expired],
        [OrderStatus.AwaitingPayment] = [OrderStatus.PaymentUnderReview, OrderStatus.Paid, OrderStatus.Cancelled, OrderStatus.Expired],
        [OrderStatus.PaymentUnderReview] = [OrderStatus.Paid, OrderStatus.AwaitingPayment, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.Accepted, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Accepted] = [OrderStatus.Preparing, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Preparing] = [OrderStatus.Ready, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Ready] = [OrderStatus.OutForDelivery, OrderStatus.Completed, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.OutForDelivery] = [OrderStatus.Completed, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Completed] = [OrderStatus.Refunded],
        [OrderStatus.Cancelled] = [],
        [OrderStatus.Expired] = [],
        [OrderStatus.Refunded] = []
    };

    /// <summary>Statuses kitchen and management move an order through once payment is verified.</summary>
    public static readonly IReadOnlySet<OrderStatus> StaffProgressStatuses = new HashSet<OrderStatus>
        { OrderStatus.Accepted, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Completed };

    public void TransitionTo(OrderStatus newStatus)
    {
        if (newStatus == OrderStatus.OutForDelivery && Fulfillment == FulfillmentType.Pickup)
            throw new BusinessRuleException("A pickup order cannot go out for delivery.");
        if (newStatus == OrderStatus.Completed && Status == OrderStatus.Ready && Fulfillment == FulfillmentType.Delivery)
            throw new BusinessRuleException("A delivery order must go out for delivery before it is completed.");
        if (!ValidTransitions[Status].Contains(newStatus))
            throw new BusinessRuleException($"Cannot transition from {Status} to {newStatus}.");
        Status = newStatus;
        UpdatedAt = DateTimeOffset.UtcNow;
        if (newStatus == OrderStatus.Paid) PaidAt = DateTimeOffset.UtcNow;
        if (newStatus is OrderStatus.Completed or OrderStatus.Cancelled or OrderStatus.Refunded) CompletedAt = DateTimeOffset.UtcNow;
    }
}

public sealed class OrderItem
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }
    public Guid MenuItemId { get; private set; }
    public string Name { get; private set; } = "";
    public long UnitPriceMinor { get; private set; }
    public int Quantity { get; private set; }
    public string? Instructions { get; private set; }
    public string? Options { get; private set; }
    public long LineTotalMinor => UnitPriceMinor * Quantity;
    private OrderItem() { }
    public OrderItem(Guid orderId, Guid menuItemId, string name, long unitPriceMinor, int quantity, string? instructions, string? options)
    {
        if (orderId == Guid.Empty) throw new ArgumentException("Order is required.");
        if (menuItemId == Guid.Empty) throw new ArgumentException("Menu item is required.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 160) throw new ArgumentException("Name invalid.");
        if (unitPriceMinor <= 0) throw new ArgumentOutOfRangeException(nameof(unitPriceMinor));
        if (quantity < 1 || quantity > 50) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (instructions?.Length > 500) throw new ArgumentException("Instructions too long.");
        OrderId = orderId; MenuItemId = menuItemId; Name = name; UnitPriceMinor = unitPriceMinor; Quantity = quantity;
        Instructions = instructions?.Trim(); Options = options;
    }
}

public sealed class OrderStatusHistory
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }
    public OrderStatus FromStatus { get; private set; }
    public OrderStatus ToStatus { get; private set; }
    public string? Reason { get; private set; }
    public string? ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; } = DateTimeOffset.UtcNow;
    private OrderStatusHistory() { }
    public OrderStatusHistory(Guid orderId, OrderStatus from, OrderStatus to, string? reason = null, string? changedBy = null)
    {
        OrderId = orderId; FromStatus = from; ToStatus = to; Reason = reason; ChangedBy = changedBy;
    }
}

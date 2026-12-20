namespace Restaurant.Application;

public sealed record OrderDto(
    Guid Id,
    Guid CustomerId,
    string OrderNumber,
    string Status,
    string Fulfillment,
    string? DeliveryAddress,
    string? DeliveryLandmark,
    long SubtotalMinor,
    long DeliveryFeeMinor,
    long DiscountMinor,
    long TotalMinor,
    IReadOnlyList<OrderItemDto> Items,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaymentDueAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? CompletedAt,
    string? Notes,
    string? PromotionName
);

public sealed record OrderItemDto(Guid Id, Guid MenuItemId, string Name, long UnitPriceMinor, int Quantity, string? Instructions, long LineTotalMinor, string? Options);
public sealed record OrderSummaryDto(Guid Id, string OrderNumber, string Status, long TotalMinor, DateTimeOffset CreatedAt, int ItemCount, string Fulfillment, string Customer);
public sealed record OrderHistoryDto(string From, string To, string? Reason, string? ChangedBy, DateTimeOffset ChangedAt);

public sealed record CheckoutRequest(string Fulfillment, string? DeliveryAddress, string? DeliveryLandmark, string? Notes);
public sealed record UpdateOrderStatusRequest(string Status, string? Reason);

public interface IOrderService
{
    Task<OrderDto> Checkout(Guid customerId, CheckoutRequest request, CancellationToken ct);
    Task<OrderDto?> GetById(Guid id, CancellationToken ct);
    Task<OrderDto?> GetByOrderNumber(string orderNumber, CancellationToken ct);
    Task<IReadOnlyList<OrderSummaryDto>> GetByCustomer(Guid customerId, CancellationToken ct);
    Task<Page<OrderSummaryDto>> List(int page, int pageSize, string? status, string? search, CancellationToken ct);
    Task<OrderDto> UpdateStatus(Guid id, UpdateOrderStatusRequest request, CancellationToken ct);
    Task<OrderDto> Cancel(Guid id, string? reason, CancellationToken ct);
    Task<IReadOnlyList<OrderHistoryDto>> History(Guid id, CancellationToken ct);
}

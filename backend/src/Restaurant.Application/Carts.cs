namespace Restaurant.Application;

public sealed record CartDto(Guid Id, Guid CustomerId, IReadOnlyList<CartItemDto> Items, long SubtotalMinor, DateTimeOffset UpdatedAt);
public sealed record CartItemDto(Guid Id, Guid MenuItemId, string Name, long UnitPriceMinor, int Quantity, string? Instructions, long LineTotalMinor, string? Options);
public sealed record AddToCartRequest(Guid MenuItemId, int Quantity, string? Instructions, Guid? VariantId = null, Guid[]? AddonIds = null);
public sealed record UpdateCartItemRequest(int Quantity);

public interface ICartService
{
    Task<CartDto?> GetCartByCustomerId(Guid customerId, CancellationToken ct);
    Task<CartItemDto> AddItem(Guid customerId, AddToCartRequest request, CancellationToken ct);
    Task<CartDto> UpdateItemQuantity(Guid customerId, Guid itemId, int quantity, CancellationToken ct);
    Task<CartDto> RemoveItem(Guid customerId, Guid itemId, CancellationToken ct);
    Task ClearCart(Guid customerId, CancellationToken ct);
}

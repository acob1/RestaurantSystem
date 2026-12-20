using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CartService(BusinessDbContext db, ICatalogQueries catalog) : ICartService
{
    public async Task<CartDto> GetOrCreateCart(Guid customerId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
        if (cart is null)
        {
            cart = new Cart(customerId);
            db.Carts.Add(cart);
            await db.SaveChangesAsync(ct);
        }
        return ToDto(cart);
    }

    public async Task<CartDto?> GetCartByCustomerId(Guid customerId, CancellationToken ct)
    {
        var cart = await db.Carts.AsNoTracking().Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
        return cart is null ? null : ToDto(cart);
    }

    public async Task<CartItemDto> AddItem(Guid customerId, AddToCartRequest request, CancellationToken ct)
    {
        var menuItem = await catalog.ItemById(request.MenuItemId, ct)
            ?? throw new NotFoundException("Menu item not found.");
        if (!menuItem.Available)
            throw new BusinessRuleException("Menu item is not available.");

        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);

        if (cart is null)
        {
            // New cart - create and add via domain method
            cart = new Cart(customerId);
            db.Carts.Add(cart);
            var item = cart.AddItem(request.MenuItemId, menuItem.Name, menuItem.PriceMinor, request.Quantity, request.Instructions);
            await db.SaveChangesAsync(ct);
            return new CartItemDto(item.Id, item.MenuItemId, item.Name, item.UnitPriceMinor, item.Quantity, item.Instructions, item.LineTotalMinor);
        }

        // Existing cart - check for existing item with same menu item and instructions
        var existing = cart.Items.FirstOrDefault(x => x.MenuItemId == request.MenuItemId && x.Instructions == request.Instructions);
        if (existing is not null)
        {
            // Update existing item quantity
            cart.UpdateItemQuantity(existing.Id, existing.Quantity + request.Quantity);
            await db.SaveChangesAsync(ct);
            return new CartItemDto(existing.Id, existing.MenuItemId, existing.Name, existing.UnitPriceMinor, existing.Quantity + request.Quantity, existing.Instructions, existing.UnitPriceMinor * (existing.Quantity + request.Quantity));
        }

        // Add new item directly to DbContext to avoid cart tracking issues
        var newItem = new CartItem(cart.Id, request.MenuItemId, menuItem.Name, menuItem.PriceMinor, request.Quantity, request.Instructions);
        db.CartItems.Add(newItem);
        await db.SaveChangesAsync(ct);
        return new CartItemDto(newItem.Id, newItem.MenuItemId, newItem.Name, newItem.UnitPriceMinor, newItem.Quantity, newItem.Instructions, newItem.LineTotalMinor);
    }

    public async Task<CartDto> UpdateItemQuantity(Guid customerId, Guid itemId, int quantity, CancellationToken ct)
    {
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct)
            ?? throw new NotFoundException("Cart not found.");
        cart.UpdateItemQuantity(itemId, quantity);
        await db.SaveChangesAsync(ct);
        return ToDto(cart);
    }

    public async Task<CartDto> RemoveItem(Guid customerId, Guid itemId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct)
            ?? throw new NotFoundException("Cart not found.");
        cart.RemoveItem(itemId);
        await db.SaveChangesAsync(ct);
        return ToDto(cart);
    }

    public async Task ClearCart(Guid customerId, CancellationToken ct)
    {
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
        if (cart is not null)
        {
            cart.Clear();
            await db.SaveChangesAsync(ct);
        }
    }

    private static CartDto ToDto(Cart cart) => new(
        cart.Id,
        cart.CustomerId,
        cart.Items.Select(i => new CartItemDto(i.Id, i.MenuItemId, i.Name, i.UnitPriceMinor, i.Quantity, i.Instructions, i.LineTotalMinor)).ToList(),
        cart.SubtotalMinor,
        cart.UpdatedAt
    );
}

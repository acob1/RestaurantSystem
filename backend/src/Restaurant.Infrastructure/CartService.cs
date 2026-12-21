using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CartService(BusinessDbContext db) : ICartService
{
    public async Task<CartDto?> GetCartByCustomerId(Guid customerId, CancellationToken ct) =>
        await db.Carts.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct) is { } cart ? ToDto(cart) : null;

    public async Task<CartItemDto> AddItem(Guid customerId, AddToCartRequest request, CancellationToken ct)
    {
        await using var tx = await db.LockCustomer(customerId, ct);
        var menuItem = await db.MenuItems.AsNoTracking().Include(x => x.Variants).Include(x => x.Addons).SingleOrDefaultAsync(x => x.Id == request.MenuItemId && !x.Archived, ct)
            ?? throw new NotFoundException("Menu item not found.");
        var price = menuItem.Price(request.VariantId, request.AddonIds ?? []);
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct);
        if (cart is null) db.Carts.Add(cart = new Cart(customerId));
        var item = cart.AddItem(menuItem.Id, menuItem.Name, price.UnitPriceMinor, request.Quantity, request.Instructions, request.VariantId, request.AddonIds, price.Label);
        await db.SaveChangesAsync(ct);
        await Commit(tx, ct);
        return ToDto(item);
    }

    public Task<CartDto> UpdateItemQuantity(Guid customerId, Guid itemId, int quantity, CancellationToken ct) =>
        Change(customerId, cart => cart.UpdateItemQuantity(itemId, quantity), ct);

    public Task<CartDto> RemoveItem(Guid customerId, Guid itemId, CancellationToken ct) => Change(customerId, cart => cart.RemoveItem(itemId), ct);

    public async Task ClearCart(Guid customerId, CancellationToken ct)
    {
        await using var tx = await db.LockCustomer(customerId, ct);
        if (await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct) is { } cart) cart.Clear();
        await db.SaveChangesAsync(ct);
        await Commit(tx, ct);
    }

    private async Task<CartDto> Change(Guid customerId, Action<Cart> change, CancellationToken ct)
    {
        await using var tx = await db.LockCustomer(customerId, ct);
        var cart = await db.Carts.Include(x => x.Items).SingleOrDefaultAsync(x => x.CustomerId == customerId, ct) ?? throw new NotFoundException("Cart not found.");
        change(cart);
        await db.SaveChangesAsync(ct);
        await Commit(tx, ct);
        return ToDto(cart);
    }

    private static Task Commit(IDbContextTransaction? tx, CancellationToken ct) => tx?.CommitAsync(ct) ?? Task.CompletedTask;
    private static CartItemDto ToDto(CartItem i) => new(i.Id, i.MenuItemId, i.Name, i.UnitPriceMinor, i.Quantity, i.Instructions, i.LineTotalMinor, i.Options);
    private static CartDto ToDto(Cart cart) => new(cart.Id, cart.CustomerId, cart.Items.Select(ToDto).ToList(), cart.SubtotalMinor, cart.UpdatedAt);
}

public static class CustomerLock
{
    /// <summary>
    /// Serializes cart and checkout work per customer, so a double tap or repeated message cannot lose an update or order twice.
    /// Joins the caller's transaction (returning null) when there is one.
    /// </summary>
    public static async Task<IDbContextTransaction?> LockCustomer(this BusinessDbContext db, Guid customerId, CancellationToken ct)
    {
        var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var found = await db.Database.SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM "Customers" WHERE "Id" = {customerId} FOR UPDATE""").ToListAsync(ct);
        if (found.Count == 1) return tx;
        if (tx is not null) await tx.DisposeAsync();
        throw new NotFoundException("Customer not found.");
    }
}

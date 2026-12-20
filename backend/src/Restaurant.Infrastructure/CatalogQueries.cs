using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CatalogQueries(BusinessDbContext db) : ICatalogQueries
{
    public Task<RestaurantDto?> Restaurant(CancellationToken ct) => db.Restaurants.AsNoTracking()
        .Select(x => new RestaurantDto(x.Id, x.Name, x.Currency, x.TimeZone)).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CategoryDto>> Categories(CancellationToken ct) => await db.MenuCategories.AsNoTracking()
        .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new CategoryDto(x.Id, x.Name, x.SortOrder)).ToListAsync(ct);

    public async Task<Page<MenuItemDto>> Items(int page, int pageSize, bool forStaff, CancellationToken ct)
    {
        var query = db.MenuItems.AsNoTracking().Where(x => !x.Archived);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).Select(Map(forStaff)).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public Task<MenuItemDto?> ItemById(Guid id, bool forStaff, CancellationToken ct) =>
        db.MenuItems.AsNoTracking().Where(x => x.Id == id && !x.Archived).Select(Map(forStaff)).SingleOrDefaultAsync(ct);

    // Staff see the switch they control; customers see whether the dish can actually be ordered.
    private Expression<Func<MenuItem, MenuItemDto>> Map(bool forStaff) => x => new MenuItemDto(x.Id, x.CategoryId, x.Name, x.Description, x.PriceMinor,
        x.Available && (forStaff || x.StockQuantity == null || x.StockQuantity > 0), x.Allergens, x.PreparationMinutes,
        db.MediaAssets.Where(m => m.Id == x.ImageAssetId).Select(m => m.PublicUrl).FirstOrDefault(),
        x.Variants.OrderBy(v => v.PriceMinor).ThenBy(v => v.Name).Select(v => new MenuOptionDto(v.Id, v.Name, v.PriceMinor, v.Available)).ToList(),
        x.Addons.OrderBy(a => a.Name).Select(a => new MenuOptionDto(a.Id, a.Name, a.PriceMinor, a.Available)).ToList(),
        forStaff ? x.StockQuantity : null);
}

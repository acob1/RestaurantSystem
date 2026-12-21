using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class MenuService(BusinessDbContext db, ICatalogQueries catalog, IMediaStorage storage, ICurrentActor current, ILogger<MenuService> logger) : IMenuService
{
    public async Task<CategoryDto> CreateCategory(SaveCategoryRequest request, CancellationToken ct)
    {
        var category = new MenuCategory(request.Name, request.SortOrder);
        db.MenuCategories.Add(category);
        db.Audit(current.Actor, "menu.category_created", category.Id, "MenuCategory", category.Name);
        await db.SaveChangesAsync(ct);
        return new(category.Id, category.Name, category.SortOrder);
    }

    public async Task<CategoryDto> UpdateCategory(Guid id, SaveCategoryRequest request, CancellationToken ct)
    {
        var category = await FindCategory(id, ct);
        category.Update(request.Name, request.SortOrder);
        db.Audit(current.Actor, "menu.category_updated", id, "MenuCategory", category.Name);
        await db.SaveChangesAsync(ct);
        return new(category.Id, category.Name, category.SortOrder);
    }

    public async Task DeleteCategory(Guid id, CancellationToken ct)
    {
        var category = await FindCategory(id, ct);
        if (await db.MenuItems.AnyAsync(x => x.CategoryId == id, ct))
            throw new ConflictException("Move or rename instead: dishes, including removed ones kept for order history, still belong to this category.");
        db.MenuCategories.Remove(category);
        db.Audit(current.Actor, "menu.category_deleted", id, "MenuCategory", category.Name);
        await db.SaveChangesAsync(ct);
    }

    public async Task<MenuItemDto> CreateItem(SaveMenuItemRequest request, CancellationToken ct)
    {
        await FindCategory(request.CategoryId, ct);
        var item = new MenuItem(request.CategoryId, request.Name, request.Description ?? "", request.PriceMinor);
        Apply(item, request);
        db.MenuItems.Add(item);
        db.Audit(current.Actor, "menu.item_created", item.Id, "MenuItem", $"{item.Name}; price={item.PriceMinor}");
        await db.SaveChangesAsync(ct);
        return (await catalog.ItemById(item.Id, true, ct))!;
    }

    public async Task<MenuItemDto> UpdateItem(Guid id, SaveMenuItemRequest request, CancellationToken ct)
    {
        await FindCategory(request.CategoryId, ct);
        var item = await FindItem(id, ct);
        var oldPrice = item.PriceMinor;
        Apply(item, request);
        db.Audit(current.Actor, "menu.item_updated", id, "MenuItem", oldPrice == item.PriceMinor ? item.Name : $"{item.Name}; price {oldPrice} → {item.PriceMinor}");
        await db.SaveChangesAsync(ct);
        return (await catalog.ItemById(id, true, ct))!;
    }

    private static void Apply(MenuItem item, SaveMenuItemRequest request)
    {
        static MenuOption[] Options(MenuOptionRequest[]? list) => (list ?? []).Select(x => new MenuOption(x.Id, x.Name ?? "", x.PriceMinor, x.Available)).ToArray();
        item.Update(request.CategoryId, request.Name, request.Description ?? "", request.PriceMinor, request.Allergens, request.PreparationMinutes);
        item.SetOptions(Options(request.Variants), Options(request.Addons));
        item.SetStock(request.StockQuantity);
        item.SetAvailability(request.Available);
    }

    public async Task<MenuItemDto> SetAvailability(Guid id, bool available, CancellationToken ct)
    {
        var item = await FindItem(id, ct);
        item.SetAvailability(available);
        db.Audit(current.Actor, "menu.availability", id, "MenuItem", $"{item.Name}; available={available}");
        await db.SaveChangesAsync(ct);
        return (await catalog.ItemById(id, true, ct))!;
    }

    public async Task ArchiveItem(Guid id, CancellationToken ct)
    {
        var item = await FindItem(id, ct);
        item.Archive();
        await db.CartItems.Where(x => x.MenuItemId == id).ExecuteDeleteAsync(ct);
        db.Audit(current.Actor, "menu.item_removed", id, "MenuItem", item.Name);
        await db.SaveChangesAsync(ct);
    }

    public async Task<MenuItemDto> SetImage(Guid id, byte[] image, CancellationToken ct)
    {
        var file = ImageFile.Read(image);
        var item = await FindItem(id, ct);
        var stored = await storage.StoreMenuImage(file.Bytes, file.Format, ct);
        var asset = new MediaAsset(MediaKind.MenuImage, stored.PublicId, stored.AssetId, stored.DeliveryType, file.Format, file.Bytes.Length, file.Sha256, stored.PublicUrl);
        var previous = item.ImageAssetId;
        db.MediaAssets.Add(asset);
        item.SetImage(asset.Id);
        db.Audit(current.Actor, "menu.image_changed", id, "MenuItem", item.Name);
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            // The database never learned about this upload, so nothing else would clean it up.
            try { await storage.Delete(stored.PublicId, stored.DeliveryType, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning("Orphaned menu image could not be deleted ({Type}).", ex.GetType().Name); }
            throw;
        }
        await DeleteAsset(previous, ct);
        return (await catalog.ItemById(id, true, ct))!;
    }

    public async Task<MenuItemDto> RemoveImage(Guid id, CancellationToken ct)
    {
        var item = await FindItem(id, ct);
        var previous = item.ImageAssetId;
        item.SetImage(null);
        db.Audit(current.Actor, "menu.image_removed", id, "MenuItem", item.Name);
        await db.SaveChangesAsync(ct);
        await DeleteAsset(previous, ct);
        return (await catalog.ItemById(id, true, ct))!;
    }

    private async Task DeleteAsset(Guid? assetId, CancellationToken ct)
    {
        if (assetId is null || await db.MediaAssets.SingleOrDefaultAsync(x => x.Id == assetId && x.DeletedAt == null, ct) is not { } asset) return;
        try
        {
            await storage.Delete(asset.PublicId, asset.DeliveryType, ct);
            asset.MarkDeleted();
            await db.SaveChangesAsync(ct);
        }
        // The dish no longer shows the old picture; the asset row remains undeleted so cleanup can retry.
        catch (BusinessRuleException) { logger.LogWarning("Replaced menu image {AssetId} is awaiting deletion.", assetId); }
    }

    public async Task<IReadOnlyList<PromotionDto>> Promotions(CancellationToken ct) =>
        (await db.Promotions.AsNoTracking().OrderByDescending(x => x.EndsAt).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<PromotionDto> SavePromotion(Guid? id, SavePromotionRequest r, CancellationToken ct)
    {
        Promotion promotion;
        if (id is null) db.Promotions.Add(promotion = new Promotion(r.Name, r.PercentOff, r.MinimumSubtotalMinor, r.StartsAt, r.EndsAt, r.Active));
        else
        {
            promotion = await db.Promotions.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Promotion not found.");
            promotion.Update(r.Name, r.PercentOff, r.MinimumSubtotalMinor, r.StartsAt, r.EndsAt, r.Active);
        }
        db.Audit(current.Actor, "promotion.saved", promotion.Id, "Promotion", $"{promotion.Name}; {promotion.PercentOff}%; active={promotion.Active}");
        await db.SaveChangesAsync(ct);
        return ToDto(promotion);
    }

    public async Task DeletePromotion(Guid id, CancellationToken ct)
    {
        var promotion = await db.Promotions.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Promotion not found.");
        db.Promotions.Remove(promotion);
        db.Audit(current.Actor, "promotion.deleted", id, "Promotion", promotion.Name);
        await db.SaveChangesAsync(ct);
    }

    private async Task<MenuCategory> FindCategory(Guid id, CancellationToken ct) =>
        await db.MenuCategories.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Category not found.");
    private async Task<MenuItem> FindItem(Guid id, CancellationToken ct) =>
        await db.MenuItems.Include(x => x.Variants).Include(x => x.Addons).SingleOrDefaultAsync(x => x.Id == id && !x.Archived, ct)
            ?? throw new NotFoundException("Menu item not found.");
    private static PromotionDto ToDto(Promotion x) => new(x.Id, x.Name, x.PercentOff, x.MinimumSubtotalMinor, x.StartsAt, x.EndsAt, x.Active);
}

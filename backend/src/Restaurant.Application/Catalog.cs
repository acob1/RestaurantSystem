using System.ComponentModel.DataAnnotations;

namespace Restaurant.Application;

public sealed record RestaurantDto(Guid Id, string Name, string Currency, string TimeZone);
public sealed record CategoryDto(Guid Id, string Name, int SortOrder);
public sealed record MenuOptionDto(Guid Id, string Name, long PriceMinor, bool Available);
/// <summary>Available already accounts for stock. StockQuantity is only filled in for staff.</summary>
public sealed record MenuItemDto(Guid Id, Guid CategoryId, string Name, string Description, long PriceMinor, bool Available, string? Allergens,
    int? PreparationMinutes, string? ImageUrl, IReadOnlyList<MenuOptionDto> Variants, IReadOnlyList<MenuOptionDto> Addons, int? StockQuantity);
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int Total);
public sealed record SystemStatusDto(string Phase, string PaymentMode, string Currency, string[] AvailableFeatures, string[] PlannedFeatures);

public sealed record SaveCategoryRequest([Required] string Name, int SortOrder);
public sealed record MenuOptionRequest(Guid? Id, [Required] string Name, long PriceMinor, bool Available = true);
public sealed record SaveMenuItemRequest(Guid CategoryId, [Required] string Name, string? Description, long PriceMinor, bool Available,
    string? Allergens, int? PreparationMinutes, int? StockQuantity, MenuOptionRequest[]? Variants, MenuOptionRequest[]? Addons);
public sealed record AvailabilityRequest(bool Available);
public sealed record PromotionDto(Guid Id, string Name, int PercentOff, long MinimumSubtotalMinor, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool Active);
public sealed record SavePromotionRequest([Required] string Name, int PercentOff, long MinimumSubtotalMinor, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool Active);

public sealed record DayHoursDto(string Day, string Opens, string Closes, bool Closed);
public sealed record SettingsDto(string RestaurantName, long DeliveryFeeMinor, bool DeliveryEnabled, bool OrderingPaused, string PickupAddress,
    int PaymentWindowMinutes, IReadOnlyList<DayHoursDto> OpeningHours, PaymentDetailsDto PaymentDetails, bool OpenNow);
public sealed record SaveSettingsRequest([Required] string RestaurantName, long DeliveryFeeMinor, bool DeliveryEnabled, bool OrderingPaused,
    [Required] string PickupAddress, int PaymentWindowMinutes, [Required] DayHoursDto[] OpeningHours);

public interface ICatalogQueries
{
    Task<RestaurantDto?> Restaurant(CancellationToken ct);
    Task<IReadOnlyList<CategoryDto>> Categories(CancellationToken ct);
    Task<Page<MenuItemDto>> Items(int page, int pageSize, bool forStaff, CancellationToken ct);
    Task<MenuItemDto?> ItemById(Guid id, bool forStaff, CancellationToken ct);
}

public interface IMenuService
{
    Task<CategoryDto> CreateCategory(SaveCategoryRequest request, CancellationToken ct);
    Task<CategoryDto> UpdateCategory(Guid id, SaveCategoryRequest request, CancellationToken ct);
    Task DeleteCategory(Guid id, CancellationToken ct);
    Task<MenuItemDto> CreateItem(SaveMenuItemRequest request, CancellationToken ct);
    Task<MenuItemDto> UpdateItem(Guid id, SaveMenuItemRequest request, CancellationToken ct);
    Task<MenuItemDto> SetAvailability(Guid id, bool available, CancellationToken ct);
    Task ArchiveItem(Guid id, CancellationToken ct);
    Task<MenuItemDto> SetImage(Guid id, byte[] image, CancellationToken ct);
    Task<MenuItemDto> RemoveImage(Guid id, CancellationToken ct);
    Task<IReadOnlyList<PromotionDto>> Promotions(CancellationToken ct);
    Task<PromotionDto> SavePromotion(Guid? id, SavePromotionRequest request, CancellationToken ct);
    Task DeletePromotion(Guid id, CancellationToken ct);
}

public interface ISettingsService
{
    Task<SettingsDto> Get(CancellationToken ct);
    Task<SettingsDto> Save(SaveSettingsRequest request, CancellationToken ct);
    Task<SettingsDto> SavePaymentDetails(PaymentDetailsDto request, CancellationToken ct);
    Task<PaymentDetailsDto> PaymentDetails(CancellationToken ct);
}

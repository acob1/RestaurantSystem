namespace Restaurant.Domain;

public sealed class RestaurantProfile
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = "Accra Kitchen";
    public string Currency { get; private set; } = "GHS";
    public string TimeZone { get; private set; } = "Africa/Accra";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 160) throw new ArgumentException("Restaurant name must contain 1–160 characters.");
        Name = name.Trim();
    }
}

/// <summary>Opening time for one weekday. Closing earlier than opening means past midnight; equal times mean open all day.</summary>
public sealed record DayHours(DayOfWeek Day, TimeOnly Opens, TimeOnly Closes, bool Closed);

public sealed class RestaurantSettings
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public long DeliveryFeeMinor { get; private set; } = 1500;
    public bool DeliveryEnabled { get; private set; } = true;
    public bool OrderingPaused { get; private set; }
    public string PickupAddress { get; private set; } = "Accra Kitchen, Osu";
    public int PaymentWindowMinutes { get; private set; } = 120;
    public string BankName { get; private set; } = "";
    public string BankAccountNumber { get; private set; } = "";
    public string BankAccountName { get; private set; } = "";
    public string MoMoNumber { get; private set; } = "";
    public string MoMoName { get; private set; } = "";
    public IReadOnlyList<DayHours> OpeningHours { get; private set; } =
        Enum.GetValues<DayOfWeek>().Select(x => new DayHours(x, new(10, 0), new(22, 0), false)).ToList();
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    public void UpdateOperations(long deliveryFeeMinor, bool deliveryEnabled, bool orderingPaused, string pickupAddress, int paymentWindowMinutes, IReadOnlyList<DayHours> hours)
    {
        if (deliveryFeeMinor is < 0 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(deliveryFeeMinor), "Delivery fee must be 0–1000000 pesewas.");
        if (string.IsNullOrWhiteSpace(pickupAddress) || pickupAddress.Length > 300) throw new ArgumentException("Pickup address must contain 1–300 characters.");
        if (paymentWindowMinutes is < 10 or > 2880) throw new ArgumentOutOfRangeException(nameof(paymentWindowMinutes), "Payment window must be 10–2880 minutes.");
        if (hours.Count != 7 || hours.Select(x => x.Day).Distinct().Count() != 7) throw new BusinessRuleException("Opening hours must list each weekday once.");
        DeliveryFeeMinor = deliveryFeeMinor; DeliveryEnabled = deliveryEnabled; OrderingPaused = orderingPaused; PickupAddress = pickupAddress.Trim();
        PaymentWindowMinutes = paymentWindowMinutes; OpeningHours = hours.OrderBy(x => x.Day).ToList(); UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void UpdatePaymentDetails(string bankName, string accountNumber, string accountName, string moMoNumber, string moMoName)
    {
        if (new[] { bankName, accountNumber, accountName, moMoNumber, moMoName }.Any(x => x.Length > 100)) throw new ArgumentException("Payment details must be at most 100 characters each.");
        BankName = bankName.Trim(); BankAccountNumber = accountNumber.Trim(); BankAccountName = accountName.Trim();
        MoMoNumber = moMoNumber.Trim(); MoMoName = moMoName.Trim(); UpdatedAt = DateTimeOffset.UtcNow;
    }

    public bool IsOpen(DateTime localTime)
    {
        var time = TimeOnly.FromDateTime(localTime);
        var today = OpeningHours.Single(x => x.Day == localTime.DayOfWeek);
        if (!today.Closed && (today.Opens == today.Closes || (today.Opens < today.Closes ? time >= today.Opens && time < today.Closes : time >= today.Opens))) return true;
        // The tail of yesterday's service when it runs past midnight.
        var yesterday = OpeningHours.Single(x => x.Day == localTime.AddDays(-1).DayOfWeek);
        return !yesterday.Closed && yesterday.Closes < yesterday.Opens && time < yesterday.Closes;
    }
}

/// <summary>Last order number issued on a business day. Advanced atomically in the checkout transaction.</summary>
public sealed class OrderNumberCounter
{
    public DateOnly Day { get; private set; }
    public int Last { get; private set; }
}

public sealed class MenuCategory
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = "";
    public int SortOrder { get; private set; }
    private MenuCategory() { }
    public MenuCategory(string name, int sortOrder = 0) => Update(name, sortOrder);
    public void Update(string name, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
            throw new ArgumentException("Category name must contain 1–100 characters.", nameof(name));
        Name = name.Trim(); SortOrder = sortOrder;
    }
}

public sealed class MenuItem
{
    public const long MaxPriceMinor = 100_000_000;
    private readonly List<MenuVariant> _variants = [];
    private readonly List<MenuAddon> _addons = [];

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CategoryId { get; private set; }
    public string Name { get; private set; } = "";
    public string Description { get; private set; } = "";
    public long PriceMinor { get; private set; }
    public bool Available { get; private set; } = true;
    public string? Allergens { get; private set; }
    public int? PreparationMinutes { get; private set; }
    /// <summary>Null means stock is not tracked for this item.</summary>
    public int? StockQuantity { get; private set; }
    public Guid? ImageAssetId { get; private set; }
    /// <summary>Removed items stay in the database because past orders refer to them.</summary>
    public bool Archived { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public IReadOnlyList<MenuVariant> Variants => _variants;
    public IReadOnlyList<MenuAddon> Addons => _addons;

    private MenuItem() { }
    public MenuItem(Guid categoryId, string name, string description, long priceMinor) => Update(categoryId, name, description, priceMinor, null, null);

    public void Update(Guid categoryId, string name, string description, long priceMinor, string? allergens, int? preparationMinutes)
    {
        if (categoryId == Guid.Empty) throw new ArgumentException("Category is required.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 160) throw new ArgumentException("Item name must contain 1–160 characters.");
        if (description.Length > 2000) throw new ArgumentException("Description is too long.");
        if (allergens?.Length > 500) throw new ArgumentException("Allergens must be at most 500 characters.");
        if (preparationMinutes is < 1 or > 600) throw new ArgumentOutOfRangeException(nameof(preparationMinutes), "Preparation time must be 1–600 minutes.");
        CheckPrice(priceMinor);
        CategoryId = categoryId; Name = name.Trim(); Description = description.Trim(); PriceMinor = priceMinor;
        Allergens = string.IsNullOrWhiteSpace(allergens) ? null : allergens.Trim(); PreparationMinutes = preparationMinutes;
        Touch();
    }

    public void SetAvailability(bool available) { Available = available; Touch(); }
    public void SetStock(int? quantity)
    {
        if (quantity is < 0 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(quantity), "Stock must be 0–1000000, or empty when not tracked.");
        StockQuantity = quantity; Touch();
    }
    public void SetImage(Guid? assetId) { ImageAssetId = assetId; Touch(); }
    public void Archive() { Archived = true; Available = false; Touch(); }

    /// <summary>Replaces the option lists, keeping the identity of options that are only edited.</summary>
    public void SetOptions(IReadOnlyCollection<MenuOption> variants, IReadOnlyCollection<MenuOption> addons)
    {
        if (variants.Count > 20 || addons.Count > 30) throw new BusinessRuleException("An item can have at most 20 sizes and 30 add-ons.");
        foreach (var list in new[] { variants, addons })
            if (list.Select(x => x.Name.Trim().ToLowerInvariant()).Distinct().Count() != list.Count)
                throw new BusinessRuleException("Option names must be unique.");
        _variants.RemoveAll(x => variants.All(v => v.Id != x.Id));
        foreach (var option in variants)
            if (_variants.FirstOrDefault(x => x.Id == option.Id) is { } existing) existing.Update(option.Name, option.PriceMinor, option.Available);
            else _variants.Add(new MenuVariant(Id, option.Name, option.PriceMinor, option.Available));
        _addons.RemoveAll(x => addons.All(v => v.Id != x.Id));
        foreach (var option in addons)
            if (_addons.FirstOrDefault(x => x.Id == option.Id) is { } existing) existing.Update(option.Name, option.PriceMinor, option.Available);
            else _addons.Add(new MenuAddon(Id, option.Name, option.PriceMinor, option.Available));
        Touch();
    }

    /// <summary>The single source of truth for what a configured dish costs right now.</summary>
    public PricedSelection Price(Guid? variantId, IReadOnlyCollection<Guid> addonIds)
    {
        if (Archived || !Available || StockQuantity == 0) throw new BusinessRuleException($"{Name} is not available.");
        MenuVariant? variant = null;
        if (variantId is not null)
        {
            variant = _variants.FirstOrDefault(x => x.Id == variantId) ?? throw new BusinessRuleException($"That size is not offered for {Name}.");
            if (!variant.Available) throw new BusinessRuleException($"{Name} ({variant.Name}) is not available.");
        }
        else if (_variants.Any(x => x.Available))
            throw new BusinessRuleException($"Choose a size for {Name}: {string.Join(", ", _variants.Where(x => x.Available).Select(x => x.Name))}.");
        var addons = new List<MenuAddon>();
        foreach (var id in addonIds.Distinct())
        {
            var addon = _addons.FirstOrDefault(x => x.Id == id) ?? throw new BusinessRuleException($"That add-on is not offered for {Name}.");
            if (!addon.Available) throw new BusinessRuleException($"{addon.Name} is not available.");
            addons.Add(addon);
        }
        var labels = (variant is null ? [] : new[] { variant.Name }).Concat(addons.OrderBy(x => x.Name).Select(x => "+ " + x.Name)).ToArray();
        return new((variant?.PriceMinor ?? PriceMinor) + addons.Sum(x => x.PriceMinor), labels.Length == 0 ? null : string.Join(", ", labels));
    }

    internal static void CheckPrice(long priceMinor, long minimum = 1)
    {
        if (priceMinor < minimum || priceMinor > MaxPriceMinor)
            throw new ArgumentOutOfRangeException(nameof(priceMinor), $"Price must be {minimum}–{MaxPriceMinor} pesewas.");
    }
    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}

public sealed record MenuOption(Guid? Id, string Name, long PriceMinor, bool Available);
public sealed record PricedSelection(long UnitPriceMinor, string? Label);

/// <summary>A size or version of a dish. Its price replaces the dish's base price.</summary>
public sealed class MenuVariant
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MenuItemId { get; private set; }
    public string Name { get; private set; } = "";
    public long PriceMinor { get; private set; }
    public bool Available { get; private set; }
    private MenuVariant() { }
    internal MenuVariant(Guid menuItemId, string name, long priceMinor, bool available) { MenuItemId = menuItemId; Update(name, priceMinor, available); }
    internal void Update(string name, long priceMinor, bool available)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60) throw new ArgumentException("Size name must contain 1–60 characters.");
        MenuItem.CheckPrice(priceMinor);
        Name = name.Trim(); PriceMinor = priceMinor; Available = available;
    }
}

/// <summary>An optional extra whose price is added to the dish. Free extras are allowed.</summary>
public sealed class MenuAddon
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MenuItemId { get; private set; }
    public string Name { get; private set; } = "";
    public long PriceMinor { get; private set; }
    public bool Available { get; private set; }
    private MenuAddon() { }
    internal MenuAddon(Guid menuItemId, string name, long priceMinor, bool available) { MenuItemId = menuItemId; Update(name, priceMinor, available); }
    internal void Update(string name, long priceMinor, bool available)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60) throw new ArgumentException("Add-on name must contain 1–60 characters.");
        MenuItem.CheckPrice(priceMinor, 0);
        Name = name.Trim(); PriceMinor = priceMinor; Available = available;
    }
}

public sealed class Promotion
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = "";
    public int PercentOff { get; private set; }
    public long MinimumSubtotalMinor { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public bool Active { get; private set; }
    private Promotion() { }
    public Promotion(string name, int percentOff, long minimumSubtotalMinor, DateTimeOffset startsAt, DateTimeOffset endsAt, bool active) =>
        Update(name, percentOff, minimumSubtotalMinor, startsAt, endsAt, active);
    public void Update(string name, int percentOff, long minimumSubtotalMinor, DateTimeOffset startsAt, DateTimeOffset endsAt, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) throw new ArgumentException("Promotion name must contain 1–100 characters.");
        // A 100% discount would create an order with nothing to pay, which no payment method can settle.
        if (percentOff is < 1 or > 90) throw new ArgumentOutOfRangeException(nameof(percentOff), "Discount must be 1–90 percent.");
        if (minimumSubtotalMinor < 0) throw new ArgumentOutOfRangeException(nameof(minimumSubtotalMinor), "Minimum subtotal cannot be negative.");
        if (endsAt <= startsAt) throw new ArgumentException("The promotion must end after it starts.");
        Name = name.Trim(); PercentOff = percentOff; MinimumSubtotalMinor = minimumSubtotalMinor;
        StartsAt = startsAt.ToUniversalTime(); EndsAt = endsAt.ToUniversalTime(); Active = active;
    }
    /// <summary>Discount in pesewas, rounded down so the customer is never credited a fraction that does not exist.</summary>
    public long DiscountFor(long subtotalMinor, DateTimeOffset now) =>
        Active && now >= StartsAt && now < EndsAt && subtotalMinor >= MinimumSubtotalMinor ? subtotalMinor * PercentOff / 100 : 0;
}

public enum ReservationState { Reserved, Committed, Released }

public sealed class InventoryReservation
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }
    public Guid MenuItemId { get; private set; }
    public int Quantity { get; private set; }
    public ReservationState State { get; private set; } = ReservationState.Reserved;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    private InventoryReservation() { }
    public InventoryReservation(Guid orderId, Guid menuItemId, int quantity)
    {
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity));
        OrderId = orderId; MenuItemId = menuItemId; Quantity = quantity;
    }
}

public enum MediaKind { MenuImage, Receipt }

/// <summary>Identifiers of a file held by Cloudinary. Receipts never carry a stored URL.</summary>
public sealed class MediaAsset
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public MediaKind Kind { get; private set; }
    public string PublicId { get; private set; } = "";
    public string AssetId { get; private set; } = "";
    public string ResourceType { get; private set; } = "image";
    public string DeliveryType { get; private set; } = "";
    public string Format { get; private set; } = "";
    public long Bytes { get; private set; }
    public string Sha256 { get; private set; } = "";
    public string? PublicUrl { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; private set; }
    private MediaAsset() { }
    public MediaAsset(MediaKind kind, string publicId, string assetId, string deliveryType, string format, long bytes, string sha256, string? publicUrl)
    {
        if (kind == MediaKind.Receipt && publicUrl is not null) throw new ArgumentException("Receipts must not have a public URL.");
        Kind = kind; PublicId = publicId; AssetId = assetId; DeliveryType = deliveryType; Format = format; Bytes = bytes; Sha256 = sha256; PublicUrl = publicUrl;
    }
    public void MarkDeleted() { DeletedAt = DateTimeOffset.UtcNow; PublicUrl = null; }
}

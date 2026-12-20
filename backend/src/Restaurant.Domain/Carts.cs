namespace Restaurant.Domain;

public sealed class Cart
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CustomerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    private readonly List<CartItem> _items = [];
    public IReadOnlyList<CartItem> Items => _items;
    private Cart() { }
    public Cart(Guid customerId)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer is required.");
        CustomerId = customerId;
    }
    public CartItem AddItem(Guid menuItemId, string name, long unitPriceMinor, int quantity, string? instructions = null)
    {
        if (quantity < 1 || quantity > 50) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be 1–50.");
        var existing = _items.FirstOrDefault(x => x.MenuItemId == menuItemId && x.Instructions == instructions);
        if (existing is not null)
        {
            existing.SetQuantity(existing.Quantity + quantity);
            UpdatedAt = DateTimeOffset.UtcNow;
            return existing;
        }
        var item = new CartItem(Id, menuItemId, name, unitPriceMinor, quantity, instructions);
        _items.Add(item);
        UpdatedAt = DateTimeOffset.UtcNow;
        return item;
    }
    public void UpdateItemQuantity(Guid itemId, int quantity)
    {
        var item = _items.FirstOrDefault(x => x.Id == itemId) ?? throw new NotFoundException("Item not found.");
        if (quantity < 1)
        {
            _items.Remove(item);
        }
        else
        {
            item.SetQuantity(quantity);
        }
        UpdatedAt = DateTimeOffset.UtcNow;
    }
    public void RemoveItem(Guid itemId)
    {
        var item = _items.FirstOrDefault(x => x.Id == itemId);
        if (item is not null)
        {
            _items.Remove(item);
            UpdatedAt = DateTimeOffset.UtcNow;
        }
    }
    public void Clear()
    {
        _items.Clear();
        UpdatedAt = DateTimeOffset.UtcNow;
    }
    public long SubtotalMinor => _items.Sum(x => x.LineTotalMinor);
}

public sealed class CartItem
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CartId { get; private set; }
    public Guid MenuItemId { get; private set; }
    public string Name { get; private set; } = "";
    public long UnitPriceMinor { get; private set; }
    public int Quantity { get; private set; }
    public string? Instructions { get; private set; }
    public long LineTotalMinor => UnitPriceMinor * Quantity;
    private CartItem() { }
    public CartItem(Guid cartId, Guid menuItemId, string name, long unitPriceMinor, int quantity, string? instructions)
    {
        if (cartId == Guid.Empty) throw new ArgumentException("Cart is required.");
        if (menuItemId == Guid.Empty) throw new ArgumentException("Menu item is required.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 160) throw new ArgumentException("Name must be 1–160 characters.");
        if (unitPriceMinor <= 0) throw new ArgumentOutOfRangeException(nameof(unitPriceMinor));
        if (quantity < 1 || quantity > 50) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (instructions?.Length > 500) throw new ArgumentException("Instructions too long.");
        CartId = cartId; MenuItemId = menuItemId; Name = name; UnitPriceMinor = unitPriceMinor; Quantity = quantity;
        Instructions = instructions?.Trim();
    }
    public void SetQuantity(int quantity)
    {
        if (quantity < 1 || quantity > 50) throw new ArgumentOutOfRangeException(nameof(quantity));
        Quantity = quantity;
    }
}

namespace Restaurant.Domain;

public sealed class Customer
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string WhatsAppId { get; private set; } = "";
    public string? Name { get; private set; }
    public string? Phone { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastActiveAt { get; private set; }
    private Customer() { }
    public Customer(string whatsAppId)
    {
        if (whatsAppId is not { Length: >= 8 and <= 15 } || !whatsAppId.All(char.IsAsciiDigit))
            throw new ArgumentException("WhatsApp ID must contain 8–15 digits.", nameof(whatsAppId));
        WhatsAppId = whatsAppId;
    }
    public void UpdateProfile(string? name, string? phone)
    {
        if (name is not null && name.Trim().Length > 100) throw new ArgumentException("Name is too long.");
        if (phone is not null && phone.Length > 20) throw new ArgumentException("Phone is too long.");
        Name = name?.Trim();
        Phone = phone;
    }
    public void RecordActivity() => LastActiveAt = DateTimeOffset.UtcNow;
}

public sealed class CustomerAddress
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CustomerId { get; private set; }
    public string Label { get; private set; } = "";
    public string Address { get; private set; } = "";
    public string? Landmark { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public bool IsDefault { get; private set; }
    private CustomerAddress() { }
    public CustomerAddress(Guid customerId, string label, string address, string? landmark = null)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer is required.");
        if (string.IsNullOrWhiteSpace(label) || label.Length > 50) throw new ArgumentException("Label must be 1–50 characters.");
        if (string.IsNullOrWhiteSpace(address) || address.Length > 500) throw new ArgumentException("Address must be 1–500 characters.");
        if (landmark?.Length > 200) throw new ArgumentException("Landmark is too long.");
        CustomerId = customerId; Label = label.Trim(); Address = address.Trim(); Landmark = landmark?.Trim();
    }
    public void SetLocation(double lat, double lng) { Latitude = lat; Longitude = lng; }
    public void SetDefault(bool isDefault) => IsDefault = isDefault;
}

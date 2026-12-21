namespace Restaurant.Application;

public sealed record CustomerDto(Guid Id, string WhatsAppId, string? Name, string? Phone, DateTimeOffset CreatedAt, DateTimeOffset? LastActiveAt);
public sealed record CustomerAddressDto(Guid Id, string Label, string Address, string? Landmark, bool IsDefault);
public sealed record CreateCustomerRequest(string WhatsAppId);
public sealed record UpdateCustomerRequest(string? Name, string? Phone);

public interface ICustomerService
{
    Task<CustomerDto?> GetByWhatsAppId(string whatsAppId, CancellationToken ct);
    Task<CustomerDto> GetOrCreate(string whatsAppId, CancellationToken ct);
    Task<CustomerDto?> GetById(Guid id, CancellationToken ct);
    Task<Page<CustomerDto>> List(int page, int pageSize, string? search, CancellationToken ct);
    Task<CustomerDto> Update(Guid id, UpdateCustomerRequest request, CancellationToken ct);
}

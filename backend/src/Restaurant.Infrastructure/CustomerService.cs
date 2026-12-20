using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CustomerService(BusinessDbContext db) : ICustomerService
{
    public async Task<CustomerDto?> GetByWhatsAppId(string whatsAppId, CancellationToken ct)
    {
        return await db.Customers.AsNoTracking()
            .Where(x => x.WhatsAppId == whatsAppId)
            .Select(x => new CustomerDto(x.Id, x.WhatsAppId, x.Name, x.Phone, x.CreatedAt, x.LastActiveAt))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<CustomerDto> GetOrCreate(string whatsAppId, CancellationToken ct)
    {
        var existing = await db.Customers.SingleOrDefaultAsync(x => x.WhatsAppId == whatsAppId, ct);
        if (existing is not null)
        {
            existing.RecordActivity();
            await db.SaveChangesAsync(ct);
            return new CustomerDto(existing.Id, existing.WhatsAppId, existing.Name, existing.Phone, existing.CreatedAt, existing.LastActiveAt);
        }

        var customer = new Customer(whatsAppId);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return new CustomerDto(customer.Id, customer.WhatsAppId, customer.Name, customer.Phone, customer.CreatedAt, customer.LastActiveAt);
    }

    public async Task<CustomerDto?> GetById(Guid id, CancellationToken ct)
    {
        return await db.Customers.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new CustomerDto(x.Id, x.WhatsAppId, x.Name, x.Phone, x.CreatedAt, x.LastActiveAt))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<Page<CustomerDto>> List(int page, int pageSize, string? search, CancellationToken ct)
    {
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x => x.WhatsAppId.Contains(term) || (x.Name != null && x.Name.ToLower().Contains(term)) || (x.Phone != null && x.Phone.Contains(term)));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.LastActiveAt ?? x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new CustomerDto(x.Id, x.WhatsAppId, x.Name, x.Phone, x.CreatedAt, x.LastActiveAt)).ToListAsync(ct);
        return new(items, page, pageSize, total);
    }

    public async Task<CustomerDto> Update(Guid id, UpdateCustomerRequest request, CancellationToken ct)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Customer not found.");
        customer.UpdateProfile(request.Name, request.Phone);
        await db.SaveChangesAsync(ct);
        return new CustomerDto(customer.Id, customer.WhatsAppId, customer.Name, customer.Phone, customer.CreatedAt, customer.LastActiveAt);
    }
}

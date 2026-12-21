using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class SettingsService(BusinessDbContext db, ICurrentActor current, IConfiguration config, TimeProvider time) : ISettingsService
{
    public async Task<SettingsDto> Get(CancellationToken ct)
    {
        var settings = await db.CurrentSettings(ct);
        var profile = await db.Restaurants.AsNoTracking().FirstOrDefaultAsync(ct) ?? new RestaurantProfile();
        return new(profile.Name, settings.DeliveryFeeMinor, settings.DeliveryEnabled, settings.OrderingPaused, settings.PickupAddress, settings.PaymentWindowMinutes,
            settings.OpeningHours.Select(x => new DayHoursDto(x.Day.ToString(), x.Opens.ToString("HH:mm"), x.Closes.ToString("HH:mm"), x.Closed)).ToList(),
            Details(settings), settings.IsOpen(LocalTime.Now(time, profile.TimeZone)));
    }

    public async Task<SettingsDto> Save(SaveSettingsRequest r, CancellationToken ct)
    {
        static TimeOnly Time(string value) => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed : throw new BusinessRuleException("Opening times must use 24-hour HH:mm.");
        await Change(settings => settings.UpdateOperations(r.DeliveryFeeMinor, r.DeliveryEnabled, r.OrderingPaused, r.PickupAddress, r.PaymentWindowMinutes,
            r.OpeningHours.Select(x => new DayHours(Parse.Name<DayOfWeek>(x.Day, "day"), Time(x.Opens), Time(x.Closes), x.Closed)).ToList()),
            "settings.updated", async () =>
            {
                var profile = await db.Restaurants.FirstOrDefaultAsync(ct);
                if (profile is null) db.Restaurants.Add(profile = new RestaurantProfile());
                profile.Rename(r.RestaurantName);
            }, ct);
        return await Get(ct);
    }

    public async Task<SettingsDto> SavePaymentDetails(PaymentDetailsDto r, CancellationToken ct)
    {
        await Change(x => x.UpdatePaymentDetails(r.BankName ?? "", r.BankAccountNumber ?? "", r.BankAccountName ?? "", r.MoMoNumber ?? "", r.MoMoName ?? ""),
            "settings.payment_details_changed", () => Task.CompletedTask, ct);
        return await Get(ct);
    }

    public async Task<PaymentDetailsDto> PaymentDetails(CancellationToken ct) => Details(await db.CurrentSettings(ct));

    private async Task Change(Action<RestaurantSettings> change, string action, Func<Task> also, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(710002)", ct); // Only one settings row may ever be created.
        var settings = await db.RestaurantSettings.FirstOrDefaultAsync(ct);
        if (settings is null) db.RestaurantSettings.Add(settings = new RestaurantSettings());
        change(settings);
        await also();
        db.Audit(current.Actor, action, settings.Id, "RestaurantSettings");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // Environment values remain the fallback until staff enter details in the dashboard.
    private PaymentDetailsDto Details(RestaurantSettings s)
    {
        string Value(string stored, string name) => stored.Length > 0 ? stored : config["Payments:" + name] ?? "";
        return new(Value(s.BankName, "BankName"), Value(s.BankAccountNumber, "BankAccountNumber"), Value(s.BankAccountName, "BankAccountName"),
            Value(s.MoMoNumber, "MoMoNumber"), Value(s.MoMoName, "MoMoName"));
    }
}

public static class SettingsExtensions
{
    /// <summary>Stored settings, or the documented defaults when staff have not saved any yet.</summary>
    public static async Task<RestaurantSettings> CurrentSettings(this BusinessDbContext db, CancellationToken ct) =>
        await db.RestaurantSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new RestaurantSettings();
}

public static class LocalTime
{
    public static DateTime Now(TimeProvider time, string zone) => TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone)).DateTime;
}

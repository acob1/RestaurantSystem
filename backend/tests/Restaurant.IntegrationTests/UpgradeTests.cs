using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Restaurant.Infrastructure;

namespace Restaurant.IntegrationTests;

/// <summary>An empty database hides migrations that fail on real rows, so this one upgrades a populated old database.</summary>
public sealed class UpgradeTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task ADatabaseWithOrdersAndReceiptsUpgradesWithoutLosingData()
    {
        var name = $"upgrade_{Guid.NewGuid():N}_test";
        var configured = fixture.Factory.Services.GetRequiredService<IConfiguration>()["ConnectionStrings:DefaultConnection"]!;
        await using var admin = new NpgsqlConnection(configured);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin)) await create.ExecuteNonQueryAsync();
        var connection = new NpgsqlConnectionStringBuilder(configured) { Database = name, Pooling = false }.ConnectionString;
        try
        {
            await using var db = new BusinessDbContext(new DbContextOptionsBuilder<BusinessDbContext>().UseNpgsql(connection).Options);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("RemoveCartRowVersion");
            await db.Database.ExecuteSqlRawAsync(OldData);
            await migrator.MigrateAsync();

            Assert.Empty((await db.CartItems.AsNoTracking().SingleAsync()).AddonIds);
            Assert.Equal(5000, (await db.Orders.AsNoTracking().SingleAsync()).TotalMinor);
            await AssertReceipt(db);
            Assert.Equal(3000, (await db.PaymentTransactions.AsNoTracking().SingleAsync()).AmountMinor);
            Assert.Equal(1, await db.ConversationMessages.CountAsync(x => x.ExternalMessageId == "wamid.twice"));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task AssertReceipt(BusinessDbContext db)
    {
        var evidence = await db.PaymentEvidences.AsNoTracking().SingleAsync();
        var asset = await db.MediaAssets.AsNoTracking().SingleAsync(x => x.Id == evidence.MediaAssetId);
        Assert.Equal(("payment-evidence/old", "upload", "jpg", "ABCD", null), (asset.PublicId, asset.DeliveryType, asset.Format, asset.Sha256, asset.PublicUrl));
    }

    private const string OldData = """
        INSERT INTO "MenuCategories" ("Id","Name") VALUES ('00000000-0000-0000-0000-000000000001','Rice');
        INSERT INTO "MenuItems" ("Id","CategoryId","Name","Description","PriceMinor","Available","UpdatedAt") VALUES ('00000000-0000-0000-0000-000000000002','00000000-0000-0000-0000-000000000001','Jollof','',5000,true,now());
        INSERT INTO "Customers" ("Id","WhatsAppId","CreatedAt") VALUES ('00000000-0000-0000-0000-000000000003','233201234567',now());
        INSERT INTO "Carts" ("Id","CustomerId","CreatedAt","UpdatedAt") VALUES ('00000000-0000-0000-0000-000000000004','00000000-0000-0000-0000-000000000003',now(),now());
        INSERT INTO "CartItems" ("Id","CartId","MenuItemId","Name","UnitPriceMinor","Quantity") VALUES ('00000000-0000-0000-0000-000000000005','00000000-0000-0000-0000-000000000004','00000000-0000-0000-0000-000000000002','Jollof',5000,1);
        INSERT INTO "Orders" ("Id","CustomerId","OrderNumber","Status","Fulfillment","SubtotalMinor","DeliveryFeeMinor","DiscountMinor","TotalMinor","CreatedAt","UpdatedAt") VALUES ('00000000-0000-0000-0000-000000000006','00000000-0000-0000-0000-000000000003','RST-20261031-1234','PaymentUnderReview','Pickup',5000,0,0,5000,now(),now());
        INSERT INTO "PaymentAttempts" ("Id","OrderId","Reference","Method","Status","AmountMinor","Currency","CreatedAt","UpdatedAt") VALUES ('00000000-0000-0000-0000-000000000007','00000000-0000-0000-0000-000000000006','PAY-1','MoMo','Pending',5000,'GHS',now(),now());
        INSERT INTO "PaymentEvidences" ("Id","PaymentAttemptId","CloudinaryPublicId","CloudinaryAssetId","CloudinaryUrl","FileHash","UploadedAt") VALUES ('00000000-0000-0000-0000-000000000008','00000000-0000-0000-0000-000000000007','payment-evidence/old','asset-old','https://res.cloudinary.com/demo/old.jpg','ABCD',now());
        INSERT INTO "PaymentReviews" ("Id","PaymentAttemptId","EvidenceId","CreatedAt") VALUES ('00000000-0000-0000-0000-000000000009','00000000-0000-0000-0000-000000000007','00000000-0000-0000-0000-000000000008',now());
        INSERT INTO "PaymentAttempts" ("Id","OrderId","Reference","Method","Status","AmountMinor","Currency","CreatedAt","UpdatedAt","VerifiedAt") VALUES ('00000000-0000-0000-0000-000000000010','00000000-0000-0000-0000-000000000006','PAY-0','MoMo','Verified',3000,'GHS',now(),now(),now());
        INSERT INTO "ConversationSessions" ("Id","CustomerId","State","StartedAt","LastMessageAt") VALUES ('00000000-0000-0000-0000-000000000011','00000000-0000-0000-0000-000000000003','Active',now(),now());
        INSERT INTO "ConversationMessages" ("Id","SessionId","Direction","Content","ExternalMessageId","Timestamp") VALUES
            ('00000000-0000-0000-0000-000000000012','00000000-0000-0000-0000-000000000011','Inbound','Hi','wamid.twice',now()),
            ('00000000-0000-0000-0000-000000000013','00000000-0000-0000-0000-000000000011','Inbound','Hi','wamid.twice',now());
        """;
}

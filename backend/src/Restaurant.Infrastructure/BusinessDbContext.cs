using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;
using Restaurant.Domain;
namespace Restaurant.Infrastructure;

public sealed class BusinessDbContext(DbContextOptions<BusinessDbContext> options) : DbContext(options)
{
    public DbSet<RestaurantProfile> Restaurants => Set<RestaurantProfile>();
    public DbSet<MenuCategory> MenuCategories => Set<MenuCategory>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MetaWebhookEvent> MetaWebhookEvents => Set<MetaWebhookEvent>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistories => Set<OrderStatusHistory>();
    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();
    public DbSet<PaymentEvidence> PaymentEvidences => Set<PaymentEvidence>();
    public DbSet<PaymentReview> PaymentReviews => Set<PaymentReview>();
    public DbSet<ConversationSession> ConversationSessions => Set<ConversationSession>();
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<StaffUser> StaffUsers => Set<StaffUser>();
    public DbSet<StaffSession> StaffSessions => Set<StaffSession>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<RestaurantSettings> RestaurantSettings => Set<RestaurantSettings>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<InventoryReservation> InventoryReservations => Set<InventoryReservation>();

    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();
    public DbSet<NotificationDelivery> NotificationDeliveries => Set<NotificationDelivery>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        // Restaurant
        model.Entity<RestaurantProfile>(b => {
            b.ToTable("Restaurants"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.TimeZone).HasMaxLength(80).IsRequired();
        });

        // Menu
        model.Entity<MenuCategory>(b => {
            b.ToTable("MenuCategories"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.HasIndex(x => x.Name).IsUnique();
        });
        model.Entity<MenuItem>(b => {
            b.ToTable("MenuItems", t => t.HasCheckConstraint("CK_MenuItems_PriceMinor", "\"PriceMinor\" > 0 AND \"PriceMinor\" <= 100000000"));
            b.HasKey(x => x.Id); b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            b.HasOne<MenuCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.CategoryId, x.Name }).IsUnique().HasFilter("NOT \"Archived\"");
            b.Property<uint>("Version").IsRowVersion();
            b.Property(x => x.Allergens).HasMaxLength(500);
            b.ToTable(t => t.HasCheckConstraint("CK_MenuItems_StockQuantity", "\"StockQuantity\" IS NULL OR \"StockQuantity\" >= 0"));
            b.HasOne<MediaAsset>().WithMany().HasForeignKey(x => x.ImageAssetId).OnDelete(DeleteBehavior.SetNull);
            b.HasMany(x => x.Variants).WithOne().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(x => x.Addons).WithOne().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Variants).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(x => x.Addons).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        model.Entity<MenuVariant>(b => {
            b.ToTable("MenuVariants", t => t.HasCheckConstraint("CK_MenuVariants_PriceMinor", "\"PriceMinor\" > 0")); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(60).IsRequired();
            b.HasIndex(x => x.MenuItemId);
        });
        model.Entity<MenuAddon>(b => {
            b.ToTable("MenuAddons", t => t.HasCheckConstraint("CK_MenuAddons_PriceMinor", "\"PriceMinor\" >= 0")); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(60).IsRequired();
            b.HasIndex(x => x.MenuItemId);
        });
        model.Entity<Promotion>(b => {
            b.ToTable("Promotions"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        });
        model.Entity<MediaAsset>(b => {
            b.ToTable("MediaAssets"); b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.PublicId).HasMaxLength(200).IsRequired();
            b.Property(x => x.AssetId).HasMaxLength(200).IsRequired();
            b.Property(x => x.ResourceType).HasMaxLength(20).IsRequired();
            b.Property(x => x.DeliveryType).HasMaxLength(20).IsRequired();
            b.Property(x => x.Format).HasMaxLength(10).IsRequired();
            b.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            b.Property(x => x.PublicUrl).HasMaxLength(500);
            b.HasIndex(x => x.PublicId).IsUnique();
            b.HasIndex(x => x.Sha256);
        });
        model.Entity<RestaurantSettings>(b => {
            b.ToTable("RestaurantSettings"); b.HasKey(x => x.Id);
            b.Property(x => x.PickupAddress).HasMaxLength(300).IsRequired();
            foreach (var name in new[] { "BankName", "BankAccountNumber", "BankAccountName", "MoMoNumber", "MoMoName" }) b.Property<string>(name).HasMaxLength(100).IsRequired();
            b.Property(x => x.OpeningHours).HasColumnType("jsonb").HasConversion(
                x => JsonSerializer.Serialize(x, JsonSerializerOptions.Default), x => JsonSerializer.Deserialize<List<DayHours>>(x, JsonSerializerOptions.Default)!,
                new ValueComparer<IReadOnlyList<DayHours>>((a, c) => a!.SequenceEqual(c!), x => x.Aggregate(0, (hash, day) => HashCode.Combine(hash, day)), x => x.ToList()));
            b.Property<uint>("Version").IsRowVersion();
        });
        model.Entity<OrderNumberCounter>(b => { b.ToTable("OrderNumberCounters"); b.HasKey(x => x.Day); });
        model.Entity<InventoryReservation>(b => {
            b.ToTable("InventoryReservations", t => t.HasCheckConstraint("CK_InventoryReservations_Quantity", "\"Quantity\" > 0")); b.HasKey(x => x.Id);
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<MenuItem>().WithMany().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OrderId, x.MenuItemId }).IsUnique();
        });

        // Meta Webhook
        model.Entity<MetaWebhookEvent>(b => {
            b.ToTable("MetaWebhookEvents"); b.HasKey(x => x.Id);
            b.Property(x => x.MessageId).HasMaxLength(200).IsRequired();
            b.Property(x => x.PhoneNumberId).HasMaxLength(80).IsRequired();
            b.Property(x => x.SenderWaId).HasMaxLength(32).IsRequired();
            b.Property(x => x.Text).HasMaxLength(1000).IsRequired();
            b.Property(x => x.State).HasMaxLength(24).IsRequired();
            b.Property(x => x.MediaId).HasMaxLength(100);
            b.Property(x => x.MediaOutcome).HasMaxLength(30);
            b.HasIndex(x => x.MessageId).IsUnique();
            b.HasIndex(x => new { x.State, x.ReceivedAt });
        });

        // Customers
        model.Entity<Customer>(b => {
            b.ToTable("Customers"); b.HasKey(x => x.Id);
            b.Property(x => x.WhatsAppId).HasMaxLength(32).IsRequired();
            b.Property(x => x.Name).HasMaxLength(100);
            b.Property(x => x.Phone).HasMaxLength(20);
            b.HasIndex(x => x.WhatsAppId).IsUnique();
        });
        model.Entity<CustomerAddress>(b => {
            b.ToTable("CustomerAddresses"); b.HasKey(x => x.Id);
            b.Property(x => x.Label).HasMaxLength(50).IsRequired();
            b.Property(x => x.Address).HasMaxLength(500).IsRequired();
            b.Property(x => x.Landmark).HasMaxLength(200);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        // Carts
        model.Entity<Cart>(b => {
            b.ToTable("Carts"); b.HasKey(x => x.Id);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.CustomerId).IsUnique();
            b.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.CartId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        model.Entity<CartItem>(b => {
            b.ToTable("CartItems"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Instructions).HasMaxLength(500);
            b.Property(x => x.Options).HasMaxLength(2000);
            b.HasOne<MenuItem>().WithMany().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Restrict);
            b.Ignore(x => x.LineTotalMinor);
        });

        // Orders
        model.Entity<Order>(b => {
            b.ToTable("Orders"); b.HasKey(x => x.Id);
            b.Property(x => x.OrderNumber).HasMaxLength(30).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(x => x.Fulfillment).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.DeliveryAddress).HasMaxLength(500);
            b.Property(x => x.DeliveryLandmark).HasMaxLength(200);
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.Property(x => x.PromotionName).HasMaxLength(100);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OrderNumber).IsUnique();
            b.HasIndex(x => x.CustomerId);
            b.HasIndex(x => x.Status);
            b.HasIndex(x => x.CreatedAt);
            b.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Property<uint>("Version").IsRowVersion();
        });
        model.Entity<OrderItem>(b => {
            b.ToTable("OrderItems"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(160).IsRequired();
            b.Property(x => x.Instructions).HasMaxLength(500);
            b.Property(x => x.Options).HasMaxLength(2000);
            b.HasOne<MenuItem>().WithMany().HasForeignKey(x => x.MenuItemId).OnDelete(DeleteBehavior.Restrict);
            b.Ignore(x => x.LineTotalMinor);
        });
        model.Entity<OrderStatusHistory>(b => {
            b.ToTable("OrderStatusHistories"); b.HasKey(x => x.Id);
            b.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(500);
            b.Property(x => x.ChangedBy).HasMaxLength(100);
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.OrderId);
        });

        // Payments
        model.Entity<PaymentAttempt>(b => {
            b.ToTable("PaymentAttempts"); b.HasKey(x => x.Id);
            b.Property(x => x.Reference).HasMaxLength(100).IsRequired();
            b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.ExternalReference).HasMaxLength(200);
            b.Property(x => x.CheckoutUrl).HasMaxLength(500);
            b.Property(x => x.FailureReason).HasMaxLength(500);
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.Reference).IsUnique();
            b.HasIndex(x => x.OrderId);
            b.HasIndex(x => x.Status);
            b.Property<uint>("Version").IsRowVersion();
        });
        model.Entity<PaymentTransaction>(b => {
            b.ToTable("PaymentTransactions"); b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Provider).HasMaxLength(20).IsRequired();
            b.Property(x => x.ExternalId).HasMaxLength(200).IsRequired();
            b.Property(x => x.ProviderId).HasMaxLength(100);
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Environment).HasMaxLength(20).IsRequired();
            b.Property(x => x.Detail).HasMaxLength(500);
            b.Property(x => x.RecordedBy).HasMaxLength(100).IsRequired();
            b.Property(x => x.ResolvedBy).HasMaxLength(100);
            b.Property(x => x.Resolution).HasMaxLength(500);
            b.HasOne<PaymentAttempt>().WithMany().HasForeignKey(x => x.PaymentAttemptId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.Provider, x.Kind, x.ExternalId }).IsUnique();
            b.HasIndex(x => x.State);
        });
        model.Entity<OutboxEvent>(b => {
            b.ToTable("OutboxEvents"); b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(60).IsRequired();
            b.Property(x => x.Detail).HasMaxLength(500);
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.CreatedAt).HasFilter("\"ProcessedAt\" IS NULL");
        });
        model.Entity<NotificationDelivery>(b => {
            b.ToTable("NotificationDeliveries"); b.HasKey(x => x.Id);
            b.Property(x => x.Audience).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.Topic).HasMaxLength(60).IsRequired();
            b.Property(x => x.Text).HasMaxLength(2000).IsRequired();
            b.Property(x => x.ExternalMessageId).HasMaxLength(200);
            b.Property(x => x.LastError).HasMaxLength(200);
            b.HasOne<OutboxEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.EventId, x.Audience }).IsUnique();
            b.HasIndex(x => new { x.State, x.NextAttemptAt });
        });
        model.Entity<WebhookEvent>(b => {
            b.ToTable("WebhookEvents"); b.HasKey(x => x.Id);
            b.Property(x => x.Source).HasMaxLength(20).IsRequired();
            b.Property(x => x.EventKey).HasMaxLength(100).IsRequired();
            b.Property(x => x.Type).HasMaxLength(60).IsRequired();
            b.Property(x => x.Reference).HasMaxLength(100).IsRequired();
            b.Property(x => x.State).HasMaxLength(20).IsRequired();
            b.Property(x => x.LastError).HasMaxLength(200);
            b.HasIndex(x => new { x.Source, x.EventKey }).IsUnique();
            b.HasIndex(x => new { x.State, x.NextAttemptAt });
        });
        model.Entity<PaymentEvidence>(b => {
            b.ToTable("PaymentEvidences"); b.HasKey(x => x.Id);
            b.Property(x => x.OcrText).HasMaxLength(4000);
            b.Property(x => x.OcrTransactionRef).HasMaxLength(100);
            b.HasOne<PaymentAttempt>().WithMany().HasForeignKey(x => x.PaymentAttemptId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<MediaAsset>().WithMany().HasForeignKey(x => x.MediaAssetId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PaymentReview>(b => {
            b.ToTable("PaymentReviews"); b.HasKey(x => x.Id);
            b.Property(x => x.ReviewedBy).HasMaxLength(100);
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.HasOne<PaymentAttempt>().WithMany().HasForeignKey(x => x.PaymentAttemptId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<PaymentEvidence>().WithMany().HasForeignKey(x => x.EvidenceId).OnDelete(DeleteBehavior.SetNull);
        });

        // Conversations
        model.Entity<ConversationSession>(b => {
            b.ToTable("ConversationSessions"); b.HasKey(x => x.Id);
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(x => x.CurrentIntent).HasMaxLength(50);
            b.Property(x => x.HandoffReason).HasMaxLength(500);
            b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Cart>().WithMany().HasForeignKey(x => x.ActiveCartId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<Order>().WithMany().HasForeignKey(x => x.ActiveOrderId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(x => new { x.CustomerId, x.State });
        });
        model.Entity<ConversationMessage>(b => {
            b.ToTable("ConversationMessages"); b.HasKey(x => x.Id);
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
            b.Property(x => x.Content).HasMaxLength(4000).IsRequired();
            b.Property(x => x.Intent).HasMaxLength(50);
            b.Property(x => x.ExternalMessageId).HasMaxLength(200);
            b.HasOne<ConversationSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => x.SessionId);
            // One stored message per WhatsApp message, whatever is delivered twice.
            b.HasIndex(x => x.ExternalMessageId).IsUnique();
        });

        // Staff
        model.Entity<Role>(b => {
            b.ToTable("Roles"); b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(30).IsRequired();
            b.HasIndex(x => x.Name).IsUnique();
            b.HasData(StaffRoles.All.Select((name, i) => new { Id = new Guid($"00000000-0000-0000-0000-00000000000{i + 1}"), Name = name }));
        });
        model.Entity<StaffUser>(b => {
            b.ToTable("StaffUsers"); b.HasKey(x => x.Id);
            b.Property(x => x.Email).HasMaxLength(254).IsRequired();
            b.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
            b.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            b.HasIndex(x => x.Email).IsUnique();
            b.HasMany(x => x.Roles).WithMany().UsingEntity("StaffUserRoles",
                r => r.HasOne(typeof(Role)).WithMany().HasForeignKey("RoleId").OnDelete(DeleteBehavior.Restrict),
                l => l.HasOne(typeof(StaffUser)).WithMany().HasForeignKey("StaffUserId").OnDelete(DeleteBehavior.Cascade));
            b.Navigation(x => x.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        model.Entity<StaffSession>(b => {
            b.ToTable("StaffSessions"); b.HasKey(x => x.Id);
            b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.StaffUserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<AuditLog>(b => {
            b.ToTable("AuditLogs"); b.HasKey(x => x.Id);
            b.Property(x => x.ActorType).HasMaxLength(20).IsRequired();
            b.Property(x => x.ActorName).HasMaxLength(100).IsRequired();
            b.Property(x => x.Action).HasMaxLength(60).IsRequired();
            b.Property(x => x.ResourceType).HasMaxLength(60).IsRequired();
            b.Property(x => x.ResourceId).HasMaxLength(100).IsRequired();
            b.Property(x => x.Detail).HasMaxLength(500);
            b.HasIndex(x => x.OccurredAt);
            b.HasIndex(x => x.ResourceId);
        });

        // Every aggregate assigns its own key, so a new child found through a tracked parent is an insert, not an update.
        foreach (var entity in model.Model.GetEntityTypes())
            if (entity.FindProperty("Id") is { ClrType: var type } id && type == typeof(Guid))
                id.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}

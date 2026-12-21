-- Gives the API's runtime role exactly the table rights it needs. Safe to run again after every schema update.
-- Run as the database owner, after restaurant-business-dev.sql and create-restaurant-api-test-role.sql.
-- The integration tests run the API under these same rights.
BEGIN;

DO $guard$
BEGIN
    IF current_database() <> 'restaurant_business_dev' AND current_database() NOT LIKE '%\_test' THEN
        RAISE EXCEPTION 'Wrong database: select restaurant_business_dev';
    END IF;
END $guard$;

GRANT USAGE ON SCHEMA public TO restaurant_api_test;
REVOKE ALL ON ALL TABLES IN SCHEMA public FROM restaurant_api_test;

-- Read-only. Roles are fixed by migrations.
GRANT SELECT ON "Roles" TO restaurant_api_test;
-- The one restaurant profile is created on first use (owner setup or first settings save) and never deleted.
GRANT SELECT, INSERT, UPDATE ON "Restaurants" TO restaurant_api_test;

-- History can be added to but never changed or removed by the API.
GRANT SELECT, INSERT ON "AuditLogs", "OrderStatusHistories", "OrderItems" TO restaurant_api_test;

-- Business records are kept: no delete.
GRANT SELECT, INSERT, UPDATE ON
    "Customers", "CustomerAddresses", "MenuItems", "Carts", "Orders", "OrderNumberCounters", "InventoryReservations",
    "PaymentAttempts", "PaymentTransactions", "PaymentEvidences", "PaymentReviews", "MediaAssets", "RestaurantSettings",
    "ConversationSessions", "StaffUsers"
    TO restaurant_api_test;

-- Records staff can remove, or that retention clears.
GRANT SELECT, INSERT, UPDATE, DELETE ON
    "MenuCategories", "MenuVariants", "MenuAddons", "Promotions", "CartItems", "ConversationMessages", "MetaWebhookEvents",
    "WebhookEvents", "OutboxEvents", "NotificationDeliveries", "StaffSessions", "StaffUserRoles"
    TO restaurant_api_test;

DO $verify$
DECLARE forgotten text;
BEGIN
    SELECT string_agg(c.relname, ', ') INTO forgotten FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname <> '__EFMigrationsHistory' AND NOT has_table_privilege('restaurant_api_test', c.oid, 'SELECT');
    IF forgotten IS NOT NULL THEN RAISE EXCEPTION 'These tables have no rights assigned: %', forgotten; END IF;
    IF has_schema_privilege('restaurant_api_test', 'public', 'CREATE') OR has_table_privilege('restaurant_api_test', '"AuditLogs"', 'UPDATE, DELETE')
        OR has_table_privilege('restaurant_api_test', '"PaymentTransactions"', 'DELETE') THEN
        RAISE EXCEPTION 'The runtime role has more rights than intended. Check roles it was granted.';
    END IF;
END $verify$;

COMMIT;
SELECT 'API access is up to date' AS result;

-- Generated from every EF Core migration. Safe to run again: steps already applied are skipped.
-- Run as the database owner in the Neon SQL Editor with database restaurant_business_dev selected.
-- Take a Neon branch or backup first when the database already holds data. Then run grant-restaurant-api-access.sql.
DO $business_guard$
BEGIN
    IF current_database() <> 'restaurant_business_dev' THEN
        RAISE EXCEPTION 'Wrong database: select restaurant_business_dev before running this script';
    END IF;
END $business_guard$;

CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    CREATE TABLE "MenuCategories" (
        "Id" uuid NOT NULL,
        "Name" character varying(100) NOT NULL,
        CONSTRAINT "PK_MenuCategories" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    CREATE TABLE "Restaurants" (
        "Id" uuid NOT NULL,
        "Name" character varying(160) NOT NULL,
        "Currency" character varying(3) NOT NULL,
        "TimeZone" character varying(80) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Restaurants" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    CREATE TABLE "MenuItems" (
        "Id" uuid NOT NULL,
        "CategoryId" uuid NOT NULL,
        "Name" character varying(160) NOT NULL,
        "Description" character varying(2000) NOT NULL,
        "PriceMinor" bigint NOT NULL,
        "Available" boolean NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuItems" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_MenuItems_PriceMinor" CHECK ("PriceMinor" > 0 AND "PriceMinor" <= 100000000),
        CONSTRAINT "FK_MenuItems_MenuCategories_CategoryId" FOREIGN KEY ("CategoryId") REFERENCES "MenuCategories" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    CREATE UNIQUE INDEX "IX_MenuCategories_Name" ON "MenuCategories" ("Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    CREATE UNIQUE INDEX "IX_MenuItems_CategoryId_Name" ON "MenuItems" ("CategoryId", "Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261026115543_InitialCatalog') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261026115543_InitialCatalog', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261027023343_MetaTestInbox') THEN
    CREATE TABLE "MetaWebhookEvents" (
        "Id" uuid NOT NULL,
        "MessageId" character varying(200) NOT NULL,
        "PhoneNumberId" character varying(80) NOT NULL,
        "SenderWaId" character varying(32) NOT NULL,
        "Text" character varying(1000) NOT NULL,
        "ReceivedAt" timestamp with time zone NOT NULL,
        "State" character varying(24) NOT NULL,
        CONSTRAINT "PK_MetaWebhookEvents" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261027023343_MetaTestInbox') THEN
    CREATE UNIQUE INDEX "IX_MetaWebhookEvents_MessageId" ON "MetaWebhookEvents" ("MessageId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261027023343_MetaTestInbox') THEN
    CREATE INDEX "IX_MetaWebhookEvents_State_ReceivedAt" ON "MetaWebhookEvents" ("State", "ReceivedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261027023343_MetaTestInbox') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261027023343_MetaTestInbox', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "Customers" (
        "Id" uuid NOT NULL,
        "WhatsAppId" character varying(32) NOT NULL,
        "Name" character varying(100),
        "Phone" character varying(20),
        "CreatedAt" timestamp with time zone NOT NULL,
        "LastActiveAt" timestamp with time zone,
        CONSTRAINT "PK_Customers" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "Carts" (
        "Id" uuid NOT NULL,
        "CustomerId" uuid NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Carts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Carts_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "CustomerAddresses" (
        "Id" uuid NOT NULL,
        "CustomerId" uuid NOT NULL,
        "Label" character varying(50) NOT NULL,
        "Address" character varying(500) NOT NULL,
        "Landmark" character varying(200),
        "Latitude" double precision,
        "Longitude" double precision,
        "IsDefault" boolean NOT NULL,
        CONSTRAINT "PK_CustomerAddresses" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CustomerAddresses_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "Orders" (
        "Id" uuid NOT NULL,
        "CustomerId" uuid NOT NULL,
        "OrderNumber" character varying(30) NOT NULL,
        "Status" character varying(30) NOT NULL,
        "Fulfillment" character varying(20) NOT NULL,
        "DeliveryAddress" character varying(500),
        "DeliveryLandmark" character varying(200),
        "SubtotalMinor" bigint NOT NULL,
        "DeliveryFeeMinor" bigint NOT NULL,
        "DiscountMinor" bigint NOT NULL,
        "TotalMinor" bigint NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "PaidAt" timestamp with time zone,
        "CompletedAt" timestamp with time zone,
        "Notes" character varying(1000),
        CONSTRAINT "PK_Orders" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Orders_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "CartItems" (
        "Id" uuid NOT NULL,
        "CartId" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(160) NOT NULL,
        "UnitPriceMinor" bigint NOT NULL,
        "Quantity" integer NOT NULL,
        "Instructions" character varying(500),
        CONSTRAINT "PK_CartItems" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CartItems_Carts_CartId" FOREIGN KEY ("CartId") REFERENCES "Carts" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_CartItems_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "ConversationSessions" (
        "Id" uuid NOT NULL,
        "CustomerId" uuid NOT NULL,
        "State" character varying(20) NOT NULL,
        "CurrentIntent" character varying(50),
        "ActiveCartId" uuid,
        "ActiveOrderId" uuid,
        "StartedAt" timestamp with time zone NOT NULL,
        "LastMessageAt" timestamp with time zone NOT NULL,
        "EndedAt" timestamp with time zone,
        "HandoffReason" character varying(500),
        CONSTRAINT "PK_ConversationSessions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ConversationSessions_Carts_ActiveCartId" FOREIGN KEY ("ActiveCartId") REFERENCES "Carts" ("Id") ON DELETE SET NULL,
        CONSTRAINT "FK_ConversationSessions_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_ConversationSessions_Orders_ActiveOrderId" FOREIGN KEY ("ActiveOrderId") REFERENCES "Orders" ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "OrderItems" (
        "Id" uuid NOT NULL,
        "OrderId" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(160) NOT NULL,
        "UnitPriceMinor" bigint NOT NULL,
        "Quantity" integer NOT NULL,
        "Instructions" character varying(500),
        CONSTRAINT "PK_OrderItems" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OrderItems_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_OrderItems_Orders_OrderId" FOREIGN KEY ("OrderId") REFERENCES "Orders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "OrderStatusHistories" (
        "Id" uuid NOT NULL,
        "OrderId" uuid NOT NULL,
        "FromStatus" character varying(30) NOT NULL,
        "ToStatus" character varying(30) NOT NULL,
        "Reason" character varying(500),
        "ChangedBy" character varying(100),
        "ChangedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_OrderStatusHistories" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OrderStatusHistories_Orders_OrderId" FOREIGN KEY ("OrderId") REFERENCES "Orders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "PaymentAttempts" (
        "Id" uuid NOT NULL,
        "OrderId" uuid NOT NULL,
        "Reference" character varying(100) NOT NULL,
        "Method" character varying(20) NOT NULL,
        "Status" character varying(20) NOT NULL,
        "AmountMinor" bigint NOT NULL,
        "Currency" character varying(3) NOT NULL,
        "ExternalReference" character varying(200),
        "CheckoutUrl" character varying(500),
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone,
        "VerifiedAt" timestamp with time zone,
        "FailureReason" character varying(500),
        CONSTRAINT "PK_PaymentAttempts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PaymentAttempts_Orders_OrderId" FOREIGN KEY ("OrderId") REFERENCES "Orders" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "ConversationMessages" (
        "Id" uuid NOT NULL,
        "SessionId" uuid NOT NULL,
        "Direction" character varying(10) NOT NULL,
        "Content" character varying(4000) NOT NULL,
        "Intent" character varying(50),
        "ExternalMessageId" character varying(200),
        "Timestamp" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ConversationMessages" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ConversationMessages_ConversationSessions_SessionId" FOREIGN KEY ("SessionId") REFERENCES "ConversationSessions" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "PaymentEvidences" (
        "Id" uuid NOT NULL,
        "PaymentAttemptId" uuid NOT NULL,
        "CloudinaryPublicId" character varying(200) NOT NULL,
        "CloudinaryAssetId" character varying(200) NOT NULL,
        "CloudinaryUrl" character varying(500) NOT NULL,
        "FileHash" character varying(128) NOT NULL,
        "OcrText" character varying(4000),
        "OcrTransactionRef" character varying(100),
        "OcrAmountMinor" bigint,
        "UploadedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PaymentEvidences" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PaymentEvidences_PaymentAttempts_PaymentAttemptId" FOREIGN KEY ("PaymentAttemptId") REFERENCES "PaymentAttempts" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE TABLE "PaymentReviews" (
        "Id" uuid NOT NULL,
        "PaymentAttemptId" uuid NOT NULL,
        "EvidenceId" uuid,
        "ReviewedBy" character varying(100),
        "Approved" boolean,
        "Notes" character varying(1000),
        "CreatedAt" timestamp with time zone NOT NULL,
        "ReviewedAt" timestamp with time zone,
        CONSTRAINT "PK_PaymentReviews" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PaymentReviews_PaymentAttempts_PaymentAttemptId" FOREIGN KEY ("PaymentAttemptId") REFERENCES "PaymentAttempts" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_PaymentReviews_PaymentEvidences_EvidenceId" FOREIGN KEY ("EvidenceId") REFERENCES "PaymentEvidences" ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_CartItems_CartId" ON "CartItems" ("CartId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_CartItems_MenuItemId" ON "CartItems" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE UNIQUE INDEX "IX_Carts_CustomerId" ON "Carts" ("CustomerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_ConversationMessages_ExternalMessageId" ON "ConversationMessages" ("ExternalMessageId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_ConversationMessages_SessionId" ON "ConversationMessages" ("SessionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_ConversationSessions_ActiveCartId" ON "ConversationSessions" ("ActiveCartId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_ConversationSessions_ActiveOrderId" ON "ConversationSessions" ("ActiveOrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_ConversationSessions_CustomerId_State" ON "ConversationSessions" ("CustomerId", "State");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_CustomerAddresses_CustomerId" ON "CustomerAddresses" ("CustomerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE UNIQUE INDEX "IX_Customers_WhatsAppId" ON "Customers" ("WhatsAppId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_OrderItems_MenuItemId" ON "OrderItems" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_OrderItems_OrderId" ON "OrderItems" ("OrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_Orders_CreatedAt" ON "Orders" ("CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_Orders_CustomerId" ON "Orders" ("CustomerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE UNIQUE INDEX "IX_Orders_OrderNumber" ON "Orders" ("OrderNumber");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_Orders_Status" ON "Orders" ("Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_OrderStatusHistories_OrderId" ON "OrderStatusHistories" ("OrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentAttempts_OrderId" ON "PaymentAttempts" ("OrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE UNIQUE INDEX "IX_PaymentAttempts_Reference" ON "PaymentAttempts" ("Reference");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentAttempts_Status" ON "PaymentAttempts" ("Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentEvidences_FileHash" ON "PaymentEvidences" ("FileHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentEvidences_PaymentAttemptId" ON "PaymentEvidences" ("PaymentAttemptId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentReviews_EvidenceId" ON "PaymentReviews" ("EvidenceId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    CREATE INDEX "IX_PaymentReviews_PaymentAttemptId" ON "PaymentReviews" ("PaymentAttemptId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031145925_OrderingSystem') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261031145925_OrderingSystem', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031153430_CartConcurrency') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261031153430_CartConcurrency', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261031155114_RemoveCartRowVersion') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261031155114_RemoveCartRowVersion', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE TABLE "AuditLogs" (
        "Id" uuid NOT NULL,
        "OccurredAt" timestamp with time zone NOT NULL,
        "ActorType" character varying(20) NOT NULL,
        "ActorId" uuid,
        "ActorName" character varying(100) NOT NULL,
        "Action" character varying(60) NOT NULL,
        "ResourceType" character varying(60) NOT NULL,
        "ResourceId" character varying(100) NOT NULL,
        "Detail" character varying(500),
        CONSTRAINT "PK_AuditLogs" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE TABLE "Roles" (
        "Id" uuid NOT NULL,
        "Name" character varying(30) NOT NULL,
        CONSTRAINT "PK_Roles" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE TABLE "StaffUsers" (
        "Id" uuid NOT NULL,
        "Email" character varying(254) NOT NULL,
        "DisplayName" character varying(100) NOT NULL,
        "PasswordHash" character varying(500) NOT NULL,
        "Active" boolean NOT NULL,
        "FailedLogins" integer NOT NULL,
        "LockedUntil" timestamp with time zone,
        "CreatedAt" timestamp with time zone NOT NULL,
        "LastLoginAt" timestamp with time zone,
        CONSTRAINT "PK_StaffUsers" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE TABLE "StaffSessions" (
        "Id" uuid NOT NULL,
        "StaffUserId" uuid NOT NULL,
        "TokenHash" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "RevokedAt" timestamp with time zone,
        CONSTRAINT "PK_StaffSessions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_StaffSessions_StaffUsers_StaffUserId" FOREIGN KEY ("StaffUserId") REFERENCES "StaffUsers" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE TABLE "StaffUserRoles" (
        "RoleId" uuid NOT NULL,
        "StaffUserId" uuid NOT NULL,
        CONSTRAINT "PK_StaffUserRoles" PRIMARY KEY ("RoleId", "StaffUserId"),
        CONSTRAINT "FK_StaffUserRoles_Roles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "Roles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_StaffUserRoles_StaffUsers_StaffUserId" FOREIGN KEY ("StaffUserId") REFERENCES "StaffUsers" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    INSERT INTO "Roles" ("Id", "Name")
    VALUES ('00000000-0000-0000-0000-000000000001', 'Owner');
    INSERT INTO "Roles" ("Id", "Name")
    VALUES ('00000000-0000-0000-0000-000000000002', 'Manager');
    INSERT INTO "Roles" ("Id", "Name")
    VALUES ('00000000-0000-0000-0000-000000000003', 'Finance');
    INSERT INTO "Roles" ("Id", "Name")
    VALUES ('00000000-0000-0000-0000-000000000004', 'Kitchen');
    INSERT INTO "Roles" ("Id", "Name")
    VALUES ('00000000-0000-0000-0000-000000000005', 'Support');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE INDEX "IX_AuditLogs_OccurredAt" ON "AuditLogs" ("OccurredAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE INDEX "IX_AuditLogs_ResourceId" ON "AuditLogs" ("ResourceId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE UNIQUE INDEX "IX_Roles_Name" ON "Roles" ("Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE INDEX "IX_StaffSessions_StaffUserId" ON "StaffSessions" ("StaffUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE UNIQUE INDEX "IX_StaffSessions_TokenHash" ON "StaffSessions" ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE INDEX "IX_StaffUserRoles_StaffUserId" ON "StaffUserRoles" ("StaffUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    CREATE UNIQUE INDEX "IX_StaffUsers_Email" ON "StaffUsers" ("Email");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220125455_StaffAccess') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261220125455_StaffAccess', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    DROP INDEX "IX_MenuItems_CategoryId_Name";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "Orders" ADD "PromotionName" character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "OrderItems" ADD "Options" character varying(2000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD "Allergens" character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD "Archived" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD "ImageAssetId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD "PreparationMinutes" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD "StockQuantity" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuCategories" ADD "SortOrder" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "CartItems" ADD "AddonIds" uuid[] NOT NULL DEFAULT ('{}');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "CartItems" ADD "Options" character varying(2000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "CartItems" ADD "VariantId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "InventoryReservations" (
        "Id" uuid NOT NULL,
        "OrderId" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Quantity" integer NOT NULL,
        "State" character varying(20) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_InventoryReservations" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_InventoryReservations_Quantity" CHECK ("Quantity" > 0),
        CONSTRAINT "FK_InventoryReservations_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_InventoryReservations_Orders_OrderId" FOREIGN KEY ("OrderId") REFERENCES "Orders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "MediaAssets" (
        "Id" uuid NOT NULL,
        "Kind" character varying(20) NOT NULL,
        "PublicId" character varying(200) NOT NULL,
        "AssetId" character varying(200) NOT NULL,
        "ResourceType" character varying(20) NOT NULL,
        "DeliveryType" character varying(20) NOT NULL,
        "Format" character varying(10) NOT NULL,
        "Bytes" bigint NOT NULL,
        "Sha256" character varying(64) NOT NULL,
        "PublicUrl" character varying(500),
        "CreatedAt" timestamp with time zone NOT NULL,
        "DeletedAt" timestamp with time zone,
        CONSTRAINT "PK_MediaAssets" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "MenuAddons" (
        "Id" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(60) NOT NULL,
        "PriceMinor" bigint NOT NULL,
        "Available" boolean NOT NULL,
        CONSTRAINT "PK_MenuAddons" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_MenuAddons_PriceMinor" CHECK ("PriceMinor" >= 0),
        CONSTRAINT "FK_MenuAddons_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "MenuVariants" (
        "Id" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(60) NOT NULL,
        "PriceMinor" bigint NOT NULL,
        "Available" boolean NOT NULL,
        CONSTRAINT "PK_MenuVariants" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_MenuVariants_PriceMinor" CHECK ("PriceMinor" > 0),
        CONSTRAINT "FK_MenuVariants_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "OrderNumberCounters" (
        "Day" date NOT NULL,
        "Last" integer NOT NULL,
        CONSTRAINT "PK_OrderNumberCounters" PRIMARY KEY ("Day")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "Promotions" (
        "Id" uuid NOT NULL,
        "Name" character varying(100) NOT NULL,
        "PercentOff" integer NOT NULL,
        "MinimumSubtotalMinor" bigint NOT NULL,
        "StartsAt" timestamp with time zone NOT NULL,
        "EndsAt" timestamp with time zone NOT NULL,
        "Active" boolean NOT NULL,
        CONSTRAINT "PK_Promotions" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE TABLE "RestaurantSettings" (
        "Id" uuid NOT NULL,
        "DeliveryFeeMinor" bigint NOT NULL,
        "DeliveryEnabled" boolean NOT NULL,
        "OrderingPaused" boolean NOT NULL,
        "PickupAddress" character varying(300) NOT NULL,
        "PaymentWindowMinutes" integer NOT NULL,
        "BankName" character varying(100) NOT NULL,
        "BankAccountNumber" character varying(100) NOT NULL,
        "BankAccountName" character varying(100) NOT NULL,
        "MoMoNumber" character varying(100) NOT NULL,
        "MoMoName" character varying(100) NOT NULL,
        "OpeningHours" jsonb NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_RestaurantSettings" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE UNIQUE INDEX "IX_MenuItems_CategoryId_Name" ON "MenuItems" ("CategoryId", "Name") WHERE NOT "Archived";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE INDEX "IX_MenuItems_ImageAssetId" ON "MenuItems" ("ImageAssetId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD CONSTRAINT "CK_MenuItems_StockQuantity" CHECK ("StockQuantity" IS NULL OR "StockQuantity" >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE INDEX "IX_InventoryReservations_MenuItemId" ON "InventoryReservations" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE UNIQUE INDEX "IX_InventoryReservations_OrderId_MenuItemId" ON "InventoryReservations" ("OrderId", "MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE UNIQUE INDEX "IX_MediaAssets_PublicId" ON "MediaAssets" ("PublicId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE INDEX "IX_MediaAssets_Sha256" ON "MediaAssets" ("Sha256");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE INDEX "IX_MenuAddons_MenuItemId" ON "MenuAddons" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    CREATE INDEX "IX_MenuVariants_MenuItemId" ON "MenuVariants" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    ALTER TABLE "MenuItems" ADD CONSTRAINT "FK_MenuItems_MediaAssets_ImageAssetId" FOREIGN KEY ("ImageAssetId") REFERENCES "MediaAssets" ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220130158_MenuAndCheckout') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261220130158_MenuAndCheckout', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" ADD "MediaAssetId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    INSERT INTO "MediaAssets" ("Id", "Kind", "PublicId", "AssetId", "ResourceType", "DeliveryType", "Format", "Bytes", "Sha256", "CreatedAt")
    SELECT "Id", 'Receipt', "CloudinaryPublicId", "CloudinaryAssetId", 'image', 'upload',
        COALESCE(substring("CloudinaryUrl" from '\.([A-Za-z0-9]{2,5})$'), 'jpg'), 0, left("FileHash", 64), "UploadedAt" FROM "PaymentEvidences";
    UPDATE "PaymentEvidences" SET "MediaAssetId" = "Id";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" ALTER COLUMN "MediaAssetId" SET NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    DROP INDEX "IX_PaymentEvidences_FileHash";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" DROP COLUMN "CloudinaryAssetId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" DROP COLUMN "CloudinaryPublicId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" DROP COLUMN "CloudinaryUrl";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" DROP COLUMN "FileHash";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentAttempts" ADD "CheckedAt" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "Orders" ADD "PaymentDueAt" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "MetaWebhookEvents" ADD "MediaId" character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "MetaWebhookEvents" ADD "MediaOutcome" character varying(30);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE TABLE "PaymentTransactions" (
        "Id" uuid NOT NULL,
        "PaymentAttemptId" uuid NOT NULL,
        "Kind" character varying(20) NOT NULL,
        "State" character varying(20) NOT NULL,
        "Provider" character varying(20) NOT NULL,
        "ExternalId" character varying(200) NOT NULL,
        "ProviderId" character varying(100),
        "AmountMinor" bigint NOT NULL,
        "Currency" character varying(3) NOT NULL,
        "Environment" character varying(20) NOT NULL,
        "Detail" character varying(500),
        "RecordedBy" character varying(100) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "ResolvedBy" character varying(100),
        "Resolution" character varying(500),
        CONSTRAINT "PK_PaymentTransactions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PaymentTransactions_PaymentAttempts_PaymentAttemptId" FOREIGN KEY ("PaymentAttemptId") REFERENCES "PaymentAttempts" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE TABLE "WebhookEvents" (
        "Id" uuid NOT NULL,
        "Source" character varying(20) NOT NULL,
        "EventKey" character varying(100) NOT NULL,
        "Type" character varying(60) NOT NULL,
        "Reference" character varying(100) NOT NULL,
        "State" character varying(20) NOT NULL,
        "Attempts" integer NOT NULL,
        "ReceivedAt" timestamp with time zone NOT NULL,
        "NextAttemptAt" timestamp with time zone NOT NULL,
        "LastError" character varying(200),
        CONSTRAINT "PK_WebhookEvents" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE INDEX "IX_PaymentEvidences_MediaAssetId" ON "PaymentEvidences" ("MediaAssetId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE INDEX "IX_PaymentTransactions_PaymentAttemptId" ON "PaymentTransactions" ("PaymentAttemptId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE UNIQUE INDEX "IX_PaymentTransactions_Provider_Kind_ExternalId" ON "PaymentTransactions" ("Provider", "Kind", "ExternalId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE INDEX "IX_PaymentTransactions_State" ON "PaymentTransactions" ("State");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE UNIQUE INDEX "IX_WebhookEvents_Source_EventKey" ON "WebhookEvents" ("Source", "EventKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    CREATE INDEX "IX_WebhookEvents_State_NextAttemptAt" ON "WebhookEvents" ("State", "NextAttemptAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    ALTER TABLE "PaymentEvidences" ADD CONSTRAINT "FK_PaymentEvidences_MediaAssets_MediaAssetId" FOREIGN KEY ("MediaAssetId") REFERENCES "MediaAssets" ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220131003_Payments') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261220131003_Payments', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    -- Keep the first copy of any WhatsApp message that was stored twice; the others lose only their id.
    UPDATE "ConversationMessages" m SET "ExternalMessageId" = NULL WHERE EXISTS (SELECT 1 FROM "ConversationMessages" o
        WHERE o."ExternalMessageId" = m."ExternalMessageId" AND (o."Timestamp", o."Id") < (m."Timestamp", m."Id"));
    -- Payments verified before the ledger existed must still count in reports.
    INSERT INTO "PaymentTransactions" ("Id", "PaymentAttemptId", "Kind", "State", "Provider", "ExternalId", "AmountMinor", "Currency", "Environment", "Detail", "RecordedBy", "CreatedAt", "UpdatedAt")
    SELECT a."Id", a."Id", 'Charge', 'Applied', a."Method", COALESCE(a."ExternalReference", 'LEGACY-' || a."Id"), a."AmountMinor", a."Currency", 'test', 'Recorded by upgrade', 'System', COALESCE(a."VerifiedAt", a."UpdatedAt"), COALESCE(a."VerifiedAt", a."UpdatedAt")
    FROM "PaymentAttempts" a WHERE a."Status" = 'Verified' AND NOT EXISTS (SELECT 1 FROM "PaymentTransactions" t WHERE t."PaymentAttemptId" = a."Id")
    ON CONFLICT DO NOTHING;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    DROP INDEX "IX_ConversationMessages_ExternalMessageId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE TABLE "OutboxEvents" (
        "Id" uuid NOT NULL,
        "Type" character varying(60) NOT NULL,
        "OrderId" uuid,
        "CustomerId" uuid,
        "Detail" character varying(500),
        "CreatedAt" timestamp with time zone NOT NULL,
        "ProcessedAt" timestamp with time zone,
        CONSTRAINT "PK_OutboxEvents" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OutboxEvents_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_OutboxEvents_Orders_OrderId" FOREIGN KEY ("OrderId") REFERENCES "Orders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE TABLE "NotificationDeliveries" (
        "Id" uuid NOT NULL,
        "EventId" uuid,
        "CustomerId" uuid,
        "Audience" character varying(20) NOT NULL,
        "Topic" character varying(60) NOT NULL,
        "Text" character varying(2000) NOT NULL,
        "State" character varying(20) NOT NULL,
        "Attempts" integer NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "NextAttemptAt" timestamp with time zone NOT NULL,
        "SentAt" timestamp with time zone,
        "ExternalMessageId" character varying(200),
        "LastError" character varying(200),
        CONSTRAINT "PK_NotificationDeliveries" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_NotificationDeliveries_Customers_CustomerId" FOREIGN KEY ("CustomerId") REFERENCES "Customers" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_NotificationDeliveries_OutboxEvents_EventId" FOREIGN KEY ("EventId") REFERENCES "OutboxEvents" ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE UNIQUE INDEX "IX_ConversationMessages_ExternalMessageId" ON "ConversationMessages" ("ExternalMessageId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE INDEX "IX_NotificationDeliveries_CustomerId" ON "NotificationDeliveries" ("CustomerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE UNIQUE INDEX "IX_NotificationDeliveries_EventId_Audience" ON "NotificationDeliveries" ("EventId", "Audience");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE INDEX "IX_NotificationDeliveries_State_NextAttemptAt" ON "NotificationDeliveries" ("State", "NextAttemptAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE INDEX "IX_OutboxEvents_CreatedAt" ON "OutboxEvents" ("CreatedAt") WHERE "ProcessedAt" IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE INDEX "IX_OutboxEvents_CustomerId" ON "OutboxEvents" ("CustomerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    CREATE INDEX "IX_OutboxEvents_OrderId" ON "OutboxEvents" ("OrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261220132041_EventsAndAssistant') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261220132041_EventsAndAssistant', '10.0.13');
    END IF;
END $EF$;
COMMIT;


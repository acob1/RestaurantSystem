using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Payments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MediaAssetId",
                table: "PaymentEvidences",
                type: "uuid",
                nullable: true);

            // Existing receipts keep their stored file. They were uploaded with ordinary delivery, so staff should delete them after review.
            migrationBuilder.Sql("""
                INSERT INTO "MediaAssets" ("Id", "Kind", "PublicId", "AssetId", "ResourceType", "DeliveryType", "Format", "Bytes", "Sha256", "CreatedAt")
                SELECT "Id", 'Receipt', "CloudinaryPublicId", "CloudinaryAssetId", 'image', 'upload',
                    COALESCE(substring("CloudinaryUrl" from '\.([A-Za-z0-9]{2,5})$'), 'jpg'), 0, left("FileHash", 64), "UploadedAt" FROM "PaymentEvidences";
                UPDATE "PaymentEvidences" SET "MediaAssetId" = "Id";
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "MediaAssetId",
                table: "PaymentEvidences",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "IX_PaymentEvidences_FileHash",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "CloudinaryAssetId",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "CloudinaryPublicId",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "CloudinaryUrl",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "FileHash",
                table: "PaymentEvidences");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckedAt",
                table: "PaymentAttempts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaymentDueAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaId",
                table: "MetaWebhookEvents",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaOutcome",
                table: "MetaWebhookEvents",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentAttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Environment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Resolution = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_PaymentAttempts_PaymentAttemptId",
                        column: x => x.PaymentAttemptId,
                        principalTable: "PaymentAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WebhookEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EventKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastError = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentEvidences_MediaAssetId",
                table: "PaymentEvidences",
                column: "MediaAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_PaymentAttemptId",
                table: "PaymentTransactions",
                column: "PaymentAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_Provider_Kind_ExternalId",
                table: "PaymentTransactions",
                columns: new[] { "Provider", "Kind", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_State",
                table: "PaymentTransactions",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_Source_EventKey",
                table: "WebhookEvents",
                columns: new[] { "Source", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_State_NextAttemptAt",
                table: "WebhookEvents",
                columns: new[] { "State", "NextAttemptAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PaymentEvidences_MediaAssets_MediaAssetId",
                table: "PaymentEvidences",
                column: "MediaAssetId",
                principalTable: "MediaAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PaymentEvidences_MediaAssets_MediaAssetId",
                table: "PaymentEvidences");

            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "WebhookEvents");

            migrationBuilder.DropIndex(
                name: "IX_PaymentEvidences_MediaAssetId",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "MediaAssetId",
                table: "PaymentEvidences");

            migrationBuilder.DropColumn(
                name: "CheckedAt",
                table: "PaymentAttempts");

            migrationBuilder.DropColumn(
                name: "PaymentDueAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "MediaId",
                table: "MetaWebhookEvents");

            migrationBuilder.DropColumn(
                name: "MediaOutcome",
                table: "MetaWebhookEvents");

            migrationBuilder.AddColumn<string>(
                name: "CloudinaryAssetId",
                table: "PaymentEvidences",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CloudinaryPublicId",
                table: "PaymentEvidences",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CloudinaryUrl",
                table: "PaymentEvidences",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "FileHash",
                table: "PaymentEvidences",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentEvidences_FileHash",
                table: "PaymentEvidences",
                column: "FileHash");
        }
    }
}

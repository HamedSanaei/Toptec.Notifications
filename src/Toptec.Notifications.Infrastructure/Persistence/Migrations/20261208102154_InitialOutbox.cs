using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toptec.Notifications.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Creates the initial notifications schema and persistence structures.
    /// </summary>
    /// <remarks>
    /// Apply externally using EF migration tooling or the reviewed idempotent SQL script. Runtime hosts must not apply migrations automatically.
    /// </remarks>
    public partial class InitialOutbox : Migration
    {
        /// <summary>
        /// Creates the schema, outbox table, indexes, constraints and initial schema-version marker.
        /// </summary>
        /// <param name="migrationBuilder">EF Core builder used to describe migration operations.</param>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "notifications");

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceSystem = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Channel = table.Column<byte>(type: "tinyint", nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadVersion = table.Column<int>(type: "int", nullable: false),
                    PayloadHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CorrelationId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false, defaultValue: (byte)1),
                    AttemptCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                    LockedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                    LockToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                    LastErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ProviderMessageId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                    table.CheckConstraint("CK_OutboxMessages_AttemptCount", "[AttemptCount] >= 0");
                    table.CheckConstraint("CK_OutboxMessages_Channel", "[Channel] BETWEEN 1 AND 4");
                    table.CheckConstraint(
                        "CK_OutboxMessages_Lease",
                        "([Status] = 2 AND [LockToken] IS NOT NULL AND [LockedUntil] IS NOT NULL) OR ([Status] <> 2 AND [LockToken] IS NULL AND [LockedUntil] IS NULL)");
                    table.CheckConstraint("CK_OutboxMessages_PayloadVersion", "[PayloadVersion] > 0");
                    table.CheckConstraint(
                        "CK_OutboxMessages_RetrySchedule",
                        "([Status] = 3 AND [NextAttemptAt] IS NOT NULL) OR ([Status] <> 3 AND [NextAttemptAt] IS NULL)");
                    table.CheckConstraint("CK_OutboxMessages_Status", "[Status] BETWEEN 1 AND 5");
                });

            migrationBuilder.CreateTable(
                name: "SchemaVersions",
                schema: "notifications",
                columns: table => new
                {
                    Component = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchemaVersions", x => x.Component);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO [notifications].[SchemaVersions]
                    ([Component], [Version], [UpdatedAt])
                VALUES
                    (N'Toptec.Notifications', 1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Claim",
                schema: "notifications",
                table: "OutboxMessages",
                columns: new[] { "Status", "NextAttemptAt", "LockedUntil", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_OutboxMessages_Idempotency",
                schema: "notifications",
                table: "OutboxMessages",
                columns: new[] { "SourceSystem", "Channel", "IdempotencyKey" },
                unique: true);
        }

        /// <summary>
        /// Reverses the initial migration by dropping its persistence objects.
        /// </summary>
        /// <remarks>
        /// Destructive: removing these tables deletes queued notifications and their history. Back up or drain data before rollback.
        /// </remarks>
        /// <param name="migrationBuilder">EF Core builder used to describe migration operations.</param>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "OutboxMessages", schema: "notifications");
            migrationBuilder.DropTable(name: "SchemaVersions", schema: "notifications");
        }
    }
}

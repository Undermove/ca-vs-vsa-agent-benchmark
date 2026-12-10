using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Database.Migrations;

/// <inheritdoc />
public partial class _20261209110647_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "public");

        migrationBuilder.CreateTable(
            name: "members",
            schema: "public",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_members", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "rooms",
            schema: "public",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                capacity = table.Column<int>(type: "integer", nullable: false),
                hourly_rate = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rooms", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "bookings",
            schema: "public",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                attendees = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                total_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_bookings", x => x.id);
                table.ForeignKey(
                    name: "fk_bookings_members_member_id",
                    column: x => x.member_id,
                    principalSchema: "public",
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_bookings_rooms_room_id",
                    column: x => x.room_id,
                    principalSchema: "public",
                    principalTable: "rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_bookings_member_id",
            schema: "public",
            table: "bookings",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_bookings_room_id_start",
            schema: "public",
            table: "bookings",
            columns: new[] { "room_id", "start" });

        migrationBuilder.CreateIndex(
            name: "ix_members_email",
            schema: "public",
            table: "members",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_rooms_name",
            schema: "public",
            table: "rooms",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "bookings",
            schema: "public");

        migrationBuilder.DropTable(
            name: "members",
            schema: "public");

        migrationBuilder.DropTable(
            name: "rooms",
            schema: "public");
    }
}

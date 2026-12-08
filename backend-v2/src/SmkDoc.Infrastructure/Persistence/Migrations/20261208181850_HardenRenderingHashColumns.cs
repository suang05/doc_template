using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmkDoc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenRenderingHashColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "payload_sha256hex",
                table: "generation_logs",
                newName: "payload_sha256_hex");

            migrationBuilder.RenameColumn(
                name: "sha256hex",
                table: "document_versions",
                newName: "sha256_hex");

            migrationBuilder.AlterColumn<string>(
                name: "payload_sha256_hex",
                table: "generation_logs",
                type: "character(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "sha256_hex",
                table: "document_versions",
                type: "character(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "payload_sha256_hex",
                table: "generation_logs",
                newName: "payload_sha256hex");

            migrationBuilder.RenameColumn(
                name: "sha256_hex",
                table: "document_versions",
                newName: "sha256hex");

            migrationBuilder.AlterColumn<string>(
                name: "payload_sha256hex",
                table: "generation_logs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "sha256hex",
                table: "document_versions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character(64)",
                oldMaxLength: 64);
        }
    }
}

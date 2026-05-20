using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MusicApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "saldo",
                table: "users",
                type: "DECIMAL(10,2)",
                nullable: false,
                defaultValue: 0.00m);

            migrationBuilder.AddColumn<int>(
                name: "numero_lezioni",
                table: "plans",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "tipo",
                table: "payments",
                type: "ENUM('abbonamento_pro','bundle_lezioni','lezione_singola','pro','ultra')",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "ENUM('abbonamento_pro','bundle_lezioni','lezione_singola')")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "saldo",
                table: "users");

            migrationBuilder.DropColumn(
                name: "numero_lezioni",
                table: "plans");

            migrationBuilder.AlterColumn<string>(
                name: "tipo",
                table: "payments",
                type: "ENUM('abbonamento_pro','bundle_lezioni','lezione_singola')",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "ENUM('abbonamento_pro','bundle_lezioni','lezione_singola','pro','ultra')")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
        }
    }
}

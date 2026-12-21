using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ListaMecanicos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "margen_mecanicos",
                table: "tramos_precio",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // Hasta que se carguen, los tramos de mecánicos arrancan igual que los de mayorista.
            migrationBuilder.Sql("UPDATE tramos_precio SET margen_mecanicos = margen_mayorista;");

            migrationBuilder.AddColumn<decimal>(
                name: "margen_mecanicos",
                table: "articulos",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "margen_mecanicos",
                table: "tramos_precio");

            migrationBuilder.DropColumn(
                name: "margen_mecanicos",
                table: "articulos");
        }
    }
}

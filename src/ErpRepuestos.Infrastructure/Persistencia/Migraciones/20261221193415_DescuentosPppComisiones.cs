using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DescuentosPppComisiones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "comision",
                table: "usuarios",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "costo_unitario",
                table: "movimientos_stock",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "costo_promedio",
                table: "articulos",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_comercial",
                table: "articulos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_maximo_mayorista",
                table: "articulos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_maximo_mecanicos",
                table: "articulos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_maximo_publico",
                table: "articulos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "comision",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "costo_unitario",
                table: "movimientos_stock");

            migrationBuilder.DropColumn(
                name: "costo_promedio",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "descuento_comercial",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "descuento_maximo_mayorista",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "descuento_maximo_mecanicos",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "descuento_maximo_publico",
                table: "articulos");
        }
    }
}

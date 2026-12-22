using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PreciosProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "moneda_precio",
                table: "articulos_proveedor",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "precio",
                table: "articulos_proveedor",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "vigencia_precio",
                table: "articulos_proveedor",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "moneda_precio",
                table: "articulos_proveedor");

            migrationBuilder.DropColumn(
                name: "precio",
                table: "articulos_proveedor");

            migrationBuilder.DropColumn(
                name: "vigencia_precio",
                table: "articulos_proveedor");
        }
    }
}

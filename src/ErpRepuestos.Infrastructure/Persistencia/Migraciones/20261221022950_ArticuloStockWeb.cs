using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ArticuloStockWeb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "costo_modificado_en",
                table: "articulos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descripcion_web",
                table: "articulos",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "destacado_web",
                table: "articulos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "permite_stock_negativo",
                table: "articulos",
                type: "boolean",
                nullable: false,
                // Los artículos que ya existen quedan como en el sistema anterior: se pueden vender sin stock.
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "publicar_web",
                table: "articulos",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "costo_modificado_en",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "descripcion_web",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "destacado_web",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "permite_stock_negativo",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "publicar_web",
                table: "articulos");
        }
    }
}

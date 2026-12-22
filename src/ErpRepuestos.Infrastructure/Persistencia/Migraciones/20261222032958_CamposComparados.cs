using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CamposComparados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "documento",
                table: "clientes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ingresos_brutos",
                table: "clientes",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transporte",
                table: "clientes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ultima_compra_anterior",
                table: "clientes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zona",
                table: "clientes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "stock_maximo",
                table: "articulos",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "stock_optimo",
                table: "articulos",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "documento",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "ingresos_brutos",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "transporte",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "ultima_compra_anterior",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "zona",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "stock_maximo",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "stock_optimo",
                table: "articulos");
        }
    }
}

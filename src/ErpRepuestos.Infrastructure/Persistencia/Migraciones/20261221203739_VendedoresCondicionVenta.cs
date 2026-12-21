using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VendedoresCondicionVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_vendedor",
                table: "usuarios",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "es_vendedor",
                table: "usuarios",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "bultos",
                table: "comprobantes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "condicion_venta",
                table: "comprobantes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Contado");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_vencimiento",
                table: "comprobantes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "flete",
                table: "comprobantes",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "vendedor",
                table: "clientes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuarios_codigo_vendedor",
                table: "usuarios",
                column: "codigo_vendedor",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_usuarios_codigo_vendedor",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "codigo_vendedor",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "es_vendedor",
                table: "usuarios");

            migrationBuilder.DropColumn(
                name: "bultos",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "condicion_venta",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "fecha_vencimiento",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "flete",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "vendedor",
                table: "clientes");
        }
    }
}

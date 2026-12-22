using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CamposFlexxus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "garantia_meses",
                table: "items_comprobante",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "impuesto_interno",
                table: "items_comprobante",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "campos_dinamicos",
                table: "comprobantes",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "clase_comprobante",
                table: "comprobantes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                table: "comprobantes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_entrega",
                table: "comprobantes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "impuestos_internos",
                table: "comprobantes",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "otras_cuentas",
                table: "comprobantes",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "prioridad",
                table: "comprobantes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transporte",
                table: "comprobantes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "garantia_meses",
                table: "articulos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "impuesto_interno",
                table: "articulos",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Los comprobantes que ya estaban quedan con las dos listas vacías.
            migrationBuilder.Sql("UPDATE comprobantes SET otras_cuentas = '[]', campos_dinamicos = '[]'");

            migrationBuilder.CreateTable(
                name: "tablas_auxiliares",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    por_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tablas_auxiliares", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tablas_auxiliares_tipo_nombre",
                table: "tablas_auxiliares",
                columns: new[] { "tipo", "nombre" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tablas_auxiliares");

            migrationBuilder.DropColumn(
                name: "garantia_meses",
                table: "items_comprobante");

            migrationBuilder.DropColumn(
                name: "impuesto_interno",
                table: "items_comprobante");

            migrationBuilder.DropColumn(
                name: "campos_dinamicos",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "clase_comprobante",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "fecha_entrega",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "impuestos_internos",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "otras_cuentas",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "prioridad",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "transporte",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "garantia_meses",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "impuesto_interno",
                table: "articulos");
        }
    }
}

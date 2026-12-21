using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ListasPrecios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // El margen que ya tenían los artículos queda como margen propio de la lista pública, así sus precios no cambian.
            migrationBuilder.RenameColumn(
                name: "margen",
                table: "articulos",
                newName: "margen_publico");

            migrationBuilder.AlterColumn<decimal>(
                name: "margen_publico",
                table: "articulos",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(9,4)",
                oldPrecision: 9,
                oldScale: 4);

            migrationBuilder.AddColumn<decimal>(
                name: "margen_mayorista",
                table: "articulos",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tramos_precio",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    costo_desde = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    margen_publico = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    margen_mayorista = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tramos_precio", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tramos_precio");

            migrationBuilder.DropColumn(
                name: "margen_mayorista",
                table: "articulos");

            migrationBuilder.Sql("UPDATE articulos SET margen_publico = 0 WHERE margen_publico IS NULL;");

            migrationBuilder.AlterColumn<decimal>(
                name: "margen_publico",
                table: "articulos",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(9,4)",
                oldPrecision: 9,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.RenameColumn(
                name: "margen_publico",
                table: "articulos",
                newName: "margen");
        }
    }
}

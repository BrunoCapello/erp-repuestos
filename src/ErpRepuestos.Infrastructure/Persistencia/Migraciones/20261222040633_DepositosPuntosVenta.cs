using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DepositosPuntosVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "principal",
                table: "depositos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // El que ya se proponía en ventas y compras pasa a ser el principal.
            migrationBuilder.Sql("""
                UPDATE depositos SET principal = true
                WHERE id = (SELECT id FROM depositos WHERE activo ORDER BY nombre = 'Depósito central' DESC, nombre LIMIT 1);
                """);

            migrationBuilder.CreateTable(
                name: "puntos_venta",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_puntos_venta", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_puntos_venta_circuito",
                table: "puntos_venta",
                column: "circuito",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "puntos_venta");

            migrationBuilder.DropColumn(
                name: "principal",
                table: "depositos");
        }
    }
}

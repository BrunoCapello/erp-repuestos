using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CantidadConfirmadaNotaPedido : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_confirmada",
                table: "items_comprobante",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            // Lo grabado antes de la planilla de notas de pedido queda confirmado, para no perder pendientes.
            migrationBuilder.Sql("UPDATE items_comprobante SET cantidad_confirmada = cantidad;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cantidad_confirmada",
                table: "items_comprobante");
        }
    }
}

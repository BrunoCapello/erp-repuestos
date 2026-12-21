using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PedidosRemitos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_facturada",
                table: "items_comprobante",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "item_origen_id",
                table: "items_comprobante",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "anulado",
                table: "comprobantes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_items_comprobante_item_origen_id",
                table: "items_comprobante",
                column: "item_origen_id");

            migrationBuilder.AddForeignKey(
                name: "fk_items_comprobante_items_comprobante_item_origen_id",
                table: "items_comprobante",
                column: "item_origen_id",
                principalTable: "items_comprobante",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_items_comprobante_items_comprobante_item_origen_id",
                table: "items_comprobante");

            migrationBuilder.DropIndex(
                name: "ix_items_comprobante_item_origen_id",
                table: "items_comprobante");

            migrationBuilder.DropColumn(
                name: "cantidad_facturada",
                table: "items_comprobante");

            migrationBuilder.DropColumn(
                name: "item_origen_id",
                table: "items_comprobante");

            migrationBuilder.DropColumn(
                name: "anulado",
                table: "comprobantes");
        }
    }
}

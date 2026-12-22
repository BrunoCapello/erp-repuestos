using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MonedaComprobante : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cotizacion",
                table: "comprobantes",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "moneda",
                table: "comprobantes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Pesos");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cotizacion",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "moneda",
                table: "comprobantes");
        }
    }
}

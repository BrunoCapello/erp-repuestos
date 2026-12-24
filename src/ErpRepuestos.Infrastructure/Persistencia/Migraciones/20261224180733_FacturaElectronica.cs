using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturaElectronica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "cae_pendiente",
                table: "comprobantes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "mensaje_arca",
                table: "comprobantes",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "configuracion_arca",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pide_cae = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_arca", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_cae_pendiente",
                table: "comprobantes",
                column: "cae_pendiente",
                filter: "cae_pendiente");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracion_arca");

            migrationBuilder.DropIndex(
                name: "ix_comprobantes_cae_pendiente",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "cae_pendiente",
                table: "comprobantes");

            migrationBuilder.DropColumn(
                name: "mensaje_arca",
                table: "comprobantes");
        }
    }
}

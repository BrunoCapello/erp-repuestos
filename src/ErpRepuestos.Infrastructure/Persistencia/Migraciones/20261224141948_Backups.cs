using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Backups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "configuracion_backups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carpeta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    segunda_carpeta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    hora = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    dias_conservar = table.Column<int>(type: "integer", nullable: false),
                    llave = table.Column<byte[]>(type: "bytea", nullable: false),
                    sal = table.Column<byte[]>(type: "bytea", nullable: false),
                    ultimo_intento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_correcto = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_backups", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracion_backups");
        }
    }
}

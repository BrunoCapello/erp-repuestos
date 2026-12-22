using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FormatoEtiquetas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "formato_etiquetas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    columnas = table.Column<int>(type: "integer", nullable: false),
                    filas = table.Column<int>(type: "integer", nullable: false),
                    ancho = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    alto = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    izquierda = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    arriba = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    entre_columnas = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    entre_filas = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    con_logo = table.Column<bool>(type: "boolean", nullable: false),
                    con_precio = table.Column<bool>(type: "boolean", nullable: false),
                    con_bordes = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_formato_etiquetas", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "formato_etiquetas");
        }
    }
}

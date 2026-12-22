using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Empresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "empresa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    condicion_iva = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ingresos_brutos = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    inicio_actividades = table.Column<DateOnly>(type: "date", nullable: true),
                    direccion = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    localidad = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    provincia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    codigo_postal = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    telefono = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    prefijo_codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    pie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    logo = table.Column<byte[]>(type: "bytea", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_empresa", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "empresa");
        }
    }
}

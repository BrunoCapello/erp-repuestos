using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Clientes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    codigo_numero = table.Column<long>(type: "bigint", nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nombre_fantasia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    condicion_iva = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    localidad = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    provincia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    codigo_postal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    telefono = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lista = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    recargo = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    cuenta_corriente = table.Column<bool>(type: "boolean", nullable: false),
                    limite_credito = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    observaciones = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clientes", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clientes_codigo",
                table: "clientes",
                column: "codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clientes_codigo_numero",
                table: "clientes",
                column: "codigo_numero");

            migrationBuilder.CreateIndex(
                name: "ix_clientes_cuit",
                table: "clientes",
                column: "cuit");

            migrationBuilder.CreateIndex(
                name: "ix_clientes_razon_social",
                table: "clientes",
                column: "razon_social")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "clientes");
        }
    }
}

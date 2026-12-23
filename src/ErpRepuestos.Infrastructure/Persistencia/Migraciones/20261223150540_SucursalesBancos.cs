using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SucursalesBancos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_banco",
                table: "cheques",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_sucursal",
                table: "cheques",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sucursales_bancos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    banco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    telefono = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sucursales_bancos", x => x.id);
                    table.ForeignKey(
                        name: "fk_sucursales_bancos_tablas_auxiliares_banco_id",
                        column: x => x.banco_id,
                        principalTable: "tablas_auxiliares",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sucursales_bancos_banco_id_codigo",
                table: "sucursales_bancos",
                columns: new[] { "banco_id", "codigo" },
                unique: true);

            // Los bancos tenían un código automático (1, 2, 3...). Pasan a tener el número que va impreso en el cheque.
            migrationBuilder.Sql("UPDATE tablas_auxiliares SET codigo = NULL WHERE tipo = 'Banco' AND codigo ~ '^[0-9]{1,2}$'");
            migrationBuilder.Sql("""
                UPDATE tablas_auxiliares t SET codigo = b.codigo
                FROM (VALUES ('011', 'Nación'), ('014', 'Provincia de Buenos Aires'), ('029', 'Ciudad'), ('007', 'Galicia'), ('072', 'Santander'), ('017', 'BBVA'),
                             ('285', 'Macro'), ('191', 'Credicoop'), ('015', 'ICBC'), ('034', 'Patagonia'), ('027', 'Supervielle'), ('299', 'Comafi'),
                             ('044', 'Hipotecario'), ('020', 'Bancor (Córdoba)')) AS b (codigo, nombre)
                WHERE t.tipo = 'Banco' AND t.codigo IS NULL AND t.nombre = b.nombre
                  AND NOT EXISTS (SELECT 1 FROM tablas_auxiliares o WHERE o.tipo = 'Banco' AND o.codigo = b.codigo)
                """);
            migrationBuilder.Sql("""
                UPDATE cheques c SET codigo_banco = t.codigo FROM tablas_auxiliares t
                WHERE t.tipo = 'Banco' AND t.codigo ~ '^[0-9]{3}$' AND lower(t.nombre) = lower(c.banco)
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sucursales_bancos");

            migrationBuilder.DropColumn(
                name: "codigo_banco",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "codigo_sucursal",
                table: "cheques");
        }
    }
}

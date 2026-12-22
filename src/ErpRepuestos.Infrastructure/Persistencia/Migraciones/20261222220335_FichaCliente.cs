using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FichaCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "alta_anterior",
                table: "clientes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "barrio",
                table: "clientes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "celular",
                table: "clientes",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "condicion_habitual",
                table: "clientes",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "CuentaCorriente");

            migrationBuilder.AddColumn<bool>(
                name: "cuenta_deshabilitada",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "dias_vencidos_maximo",
                table: "clientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "facturable",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_nacimiento",
                table: "clientes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "lista_fija",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "permisos_web",
                table: "clientes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "prioridad_pedido",
                table: "clientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "transporte_fijo",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "usuario_alta",
                table: "clientes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "vendedor_fijo",
                table: "clientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "descuentos_cliente",
                columns: table => new
                {
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    referencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    porcentaje = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_descuentos_cliente", x => new { x.cliente_id, x.tipo, x.referencia_id });
                    table.ForeignKey(
                        name: "fk_descuentos_cliente_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "descuentos_cliente");

            migrationBuilder.DropColumn(
                name: "alta_anterior",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "barrio",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "celular",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "condicion_habitual",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "cuenta_deshabilitada",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "dias_vencidos_maximo",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "facturable",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "fecha_nacimiento",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "lista_fija",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "permisos_web",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "prioridad_pedido",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "transporte_fijo",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "usuario_alta",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "vendedor_fijo",
                table: "clientes");
        }
    }
}

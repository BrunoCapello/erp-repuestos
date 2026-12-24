using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SaldosIniciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_aplicaciones_recibo_una_partida",
                table: "aplicaciones_recibo");

            migrationBuilder.DropCheckConstraint(
                name: "ck_aplicaciones_pago_una_partida",
                table: "aplicaciones_pago");

            migrationBuilder.AddColumn<string>(
                name: "clave_origen",
                table: "cheques",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "saldo_inicial_id",
                table: "aplicaciones_recibo",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "saldo_inicial_id",
                table: "aplicaciones_pago",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "saldos_iniciales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    clave_origen = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saldos_iniciales", x => x.id);
                    table.CheckConstraint("ck_saldos_iniciales_un_titular", "num_nonnulls(cliente_id, proveedor_id) = 1");
                    table.ForeignKey(
                        name: "fk_saldos_iniciales_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_saldos_iniciales_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_clave_origen",
                table: "cheques",
                column: "clave_origen",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_recibo_saldo_inicial_id",
                table: "aplicaciones_recibo",
                column: "saldo_inicial_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_aplicaciones_recibo_una_partida",
                table: "aplicaciones_recibo",
                sql: "num_nonnulls(comprobante_id, recibo_origen_id, cheque_id, saldo_inicial_id) = 1");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_saldo_inicial_id",
                table: "aplicaciones_pago",
                column: "saldo_inicial_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_aplicaciones_pago_una_partida",
                table: "aplicaciones_pago",
                sql: "num_nonnulls(compra_id, pago_origen_id, cheque_id, cheque_propio_id, saldo_inicial_id) = 1");

            migrationBuilder.CreateIndex(
                name: "ix_saldos_iniciales_clave_origen",
                table: "saldos_iniciales",
                column: "clave_origen",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_saldos_iniciales_cliente_id",
                table: "saldos_iniciales",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_saldos_iniciales_proveedor_id",
                table: "saldos_iniciales",
                column: "proveedor_id");

            migrationBuilder.AddForeignKey(
                name: "fk_aplicaciones_pago_saldos_iniciales_saldo_inicial_id",
                table: "aplicaciones_pago",
                column: "saldo_inicial_id",
                principalTable: "saldos_iniciales",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_aplicaciones_recibo_saldos_iniciales_saldo_inicial_id",
                table: "aplicaciones_recibo",
                column: "saldo_inicial_id",
                principalTable: "saldos_iniciales",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_aplicaciones_pago_saldos_iniciales_saldo_inicial_id",
                table: "aplicaciones_pago");

            migrationBuilder.DropForeignKey(
                name: "fk_aplicaciones_recibo_saldos_iniciales_saldo_inicial_id",
                table: "aplicaciones_recibo");

            migrationBuilder.DropTable(
                name: "saldos_iniciales");

            migrationBuilder.DropIndex(
                name: "ix_cheques_clave_origen",
                table: "cheques");

            migrationBuilder.DropIndex(
                name: "ix_aplicaciones_recibo_saldo_inicial_id",
                table: "aplicaciones_recibo");

            migrationBuilder.DropCheckConstraint(
                name: "ck_aplicaciones_recibo_una_partida",
                table: "aplicaciones_recibo");

            migrationBuilder.DropIndex(
                name: "ix_aplicaciones_pago_saldo_inicial_id",
                table: "aplicaciones_pago");

            migrationBuilder.DropCheckConstraint(
                name: "ck_aplicaciones_pago_una_partida",
                table: "aplicaciones_pago");

            migrationBuilder.DropColumn(
                name: "clave_origen",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "saldo_inicial_id",
                table: "aplicaciones_recibo");

            migrationBuilder.DropColumn(
                name: "saldo_inicial_id",
                table: "aplicaciones_pago");

            migrationBuilder.AddCheckConstraint(
                name: "ck_aplicaciones_recibo_una_partida",
                table: "aplicaciones_recibo",
                sql: "num_nonnulls(comprobante_id, recibo_origen_id, cheque_id) = 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_aplicaciones_pago_una_partida",
                table: "aplicaciones_pago",
                sql: "num_nonnulls(compra_id, pago_origen_id, cheque_id, cheque_propio_id) = 1");
        }
    }
}

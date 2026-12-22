using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Fondos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_id",
                table: "pagos_recibo",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_id",
                table: "pagos_comprobante",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_id",
                table: "cheques",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destino",
                table: "cheques",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_egreso",
                table: "cheques",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cuentas_bancarias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    banco = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sucursal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    numero = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    cbu = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    moneda = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cuenta_contable = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    emite_cheques = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cuentas_bancarias", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chequeras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    desde = table.Column<long>(type: "bigint", nullable: false),
                    hasta = table.Column<long>(type: "bigint", nullable: false),
                    electronica = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chequeras", x => x.id);
                    table.ForeignKey(
                        name: "fk_chequeras_cuentas_bancarias_cuenta_bancaria_id",
                        column: x => x.cuenta_bancaria_id,
                        principalTable: "cuentas_bancarias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cheques_propios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fecha_emision = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_cheque = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_debito = table.Column<DateOnly>(type: "date", nullable: true),
                    destinatario = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    electronico = table.Column<bool>(type: "boolean", nullable: false),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    motivo_baja = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cheques_propios", x => x.id);
                    table.ForeignKey(
                        name: "fk_cheques_propios_cuentas_bancarias_cuenta_bancaria_id",
                        column: x => x.cuenta_bancaria_id,
                        principalTable: "cuentas_bancarias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimientos_fondos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    concepto = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    detalle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    moneda = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    contrapartida_id = table.Column<Guid>(type: "uuid", nullable: true),
                    anulado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_movimientos_fondos", x => x.id);
                    table.ForeignKey(
                        name: "fk_movimientos_fondos_cuentas_bancarias_cuenta_bancaria_id",
                        column: x => x.cuenta_bancaria_id,
                        principalTable: "cuentas_bancarias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pagos_recibo_cuenta_bancaria_id",
                table: "pagos_recibo",
                column: "cuenta_bancaria_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_comprobante_cuenta_bancaria_id",
                table: "pagos_comprobante",
                column: "cuenta_bancaria_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_cuenta_bancaria_id",
                table: "cheques",
                column: "cuenta_bancaria_id");

            migrationBuilder.CreateIndex(
                name: "ix_chequeras_cuenta_bancaria_id",
                table: "chequeras",
                column: "cuenta_bancaria_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_propios_cuenta_bancaria_id_numero",
                table: "cheques_propios",
                columns: new[] { "cuenta_bancaria_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cheques_propios_estado_fecha_cheque",
                table: "cheques_propios",
                columns: new[] { "estado", "fecha_cheque" });

            migrationBuilder.CreateIndex(
                name: "ix_cuentas_bancarias_nombre",
                table: "cuentas_bancarias",
                column: "nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_fondos_cuenta_bancaria_id_fecha",
                table: "movimientos_fondos",
                columns: new[] { "cuenta_bancaria_id", "fecha" });

            migrationBuilder.AddForeignKey(
                name: "fk_cheques_cuentas_bancarias_cuenta_bancaria_id",
                table: "cheques",
                column: "cuenta_bancaria_id",
                principalTable: "cuentas_bancarias",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_pagos_comprobante_cuentas_bancarias_cuenta_bancaria_id",
                table: "pagos_comprobante",
                column: "cuenta_bancaria_id",
                principalTable: "cuentas_bancarias",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_pagos_recibo_cuentas_bancarias_cuenta_bancaria_id",
                table: "pagos_recibo",
                column: "cuenta_bancaria_id",
                principalTable: "cuentas_bancarias",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cheques_cuentas_bancarias_cuenta_bancaria_id",
                table: "cheques");

            migrationBuilder.DropForeignKey(
                name: "fk_pagos_comprobante_cuentas_bancarias_cuenta_bancaria_id",
                table: "pagos_comprobante");

            migrationBuilder.DropForeignKey(
                name: "fk_pagos_recibo_cuentas_bancarias_cuenta_bancaria_id",
                table: "pagos_recibo");

            migrationBuilder.DropTable(
                name: "chequeras");

            migrationBuilder.DropTable(
                name: "cheques_propios");

            migrationBuilder.DropTable(
                name: "movimientos_fondos");

            migrationBuilder.DropTable(
                name: "cuentas_bancarias");

            migrationBuilder.DropIndex(
                name: "ix_pagos_recibo_cuenta_bancaria_id",
                table: "pagos_recibo");

            migrationBuilder.DropIndex(
                name: "ix_pagos_comprobante_cuenta_bancaria_id",
                table: "pagos_comprobante");

            migrationBuilder.DropIndex(
                name: "ix_cheques_cuenta_bancaria_id",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_id",
                table: "pagos_recibo");

            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_id",
                table: "pagos_comprobante");

            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_id",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "destino",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "fecha_egreso",
                table: "cheques");
        }
    }
}

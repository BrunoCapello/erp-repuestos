using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Pagos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_rechazo",
                table: "cheques_propios",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pago_id",
                table: "cheques_propios",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                table: "cheques_propios",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pago_id",
                table: "cheques",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                table: "cheques",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "pagos_proveedor",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    punto_venta = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    responsable = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    a_cuenta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    anulado = table.Column<bool>(type: "boolean", nullable: false),
                    motivo_anulacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    anulado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    anulado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagos_proveedor", x => x.id);
                    table.ForeignKey(
                        name: "fk_pagos_proveedor_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "aplicaciones_pago",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    pago_id = table.Column<Guid>(type: "uuid", nullable: false),
                    compra_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pago_origen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cheque_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cheque_propio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aplicaciones_pago", x => x.id);
                    table.CheckConstraint("ck_aplicaciones_pago_una_partida", "num_nonnulls(compra_id, pago_origen_id, cheque_id, cheque_propio_id) = 1");
                    table.ForeignKey(
                        name: "fk_aplicaciones_pago_cheques_cheque_id",
                        column: x => x.cheque_id,
                        principalTable: "cheques",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aplicaciones_pago_cheques_propios_cheque_propio_id",
                        column: x => x.cheque_propio_id,
                        principalTable: "cheques_propios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aplicaciones_pago_compras_compra_id",
                        column: x => x.compra_id,
                        principalTable: "comprobantes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aplicaciones_pago_pagos_proveedor_pago_id",
                        column: x => x.pago_id,
                        principalTable: "pagos_proveedor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_aplicaciones_pago_pagos_proveedor_pago_origen_id",
                        column: x => x.pago_origen_id,
                        principalTable: "pagos_proveedor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "medios_pago_proveedor",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    pago_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cheque_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cheque_propio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    medio = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    monto_dolares = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    cotizacion = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    detalle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cuotas = table.Column<int>(type: "integer", nullable: true),
                    numero = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    fecha = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_medios_pago_proveedor", x => x.id);
                    table.ForeignKey(
                        name: "fk_medios_pago_proveedor_cheques_cheque_id",
                        column: x => x.cheque_id,
                        principalTable: "cheques",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_medios_pago_proveedor_cheques_propios_cheque_propio_id",
                        column: x => x.cheque_propio_id,
                        principalTable: "cheques_propios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_medios_pago_proveedor_cuentas_bancarias_cuenta_bancaria_id",
                        column: x => x.cuenta_bancaria_id,
                        principalTable: "cuentas_bancarias",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_medios_pago_proveedor_pagos_proveedor_pago_id",
                        column: x => x.pago_id,
                        principalTable: "pagos_proveedor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_propios_pago_id",
                table: "cheques_propios",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_propios_proveedor_id",
                table: "cheques_propios",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_pago_id",
                table: "cheques",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_proveedor_id",
                table: "cheques",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_cheque_id",
                table: "aplicaciones_pago",
                column: "cheque_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_cheque_propio_id",
                table: "aplicaciones_pago",
                column: "cheque_propio_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_compra_id",
                table: "aplicaciones_pago",
                column: "compra_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_pago_id",
                table: "aplicaciones_pago",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_pago_pago_origen_id",
                table: "aplicaciones_pago",
                column: "pago_origen_id");

            migrationBuilder.CreateIndex(
                name: "ix_medios_pago_proveedor_cheque_id",
                table: "medios_pago_proveedor",
                column: "cheque_id");

            migrationBuilder.CreateIndex(
                name: "ix_medios_pago_proveedor_cheque_propio_id",
                table: "medios_pago_proveedor",
                column: "cheque_propio_id");

            migrationBuilder.CreateIndex(
                name: "ix_medios_pago_proveedor_cuenta_bancaria_id",
                table: "medios_pago_proveedor",
                column: "cuenta_bancaria_id");

            migrationBuilder.CreateIndex(
                name: "ix_medios_pago_proveedor_pago_id",
                table: "medios_pago_proveedor",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_proveedor_circuito_punto_venta_numero",
                table: "pagos_proveedor",
                columns: new[] { "circuito", "punto_venta", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pagos_proveedor_fecha",
                table: "pagos_proveedor",
                column: "fecha");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_proveedor_proveedor_id_circuito",
                table: "pagos_proveedor",
                columns: new[] { "proveedor_id", "circuito" });

            migrationBuilder.AddForeignKey(
                name: "fk_cheques_pagos_proveedor_pago_id",
                table: "cheques",
                column: "pago_id",
                principalTable: "pagos_proveedor",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cheques_proveedores_proveedor_id",
                table: "cheques",
                column: "proveedor_id",
                principalTable: "proveedores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cheques_propios_pagos_proveedor_pago_id",
                table: "cheques_propios",
                column: "pago_id",
                principalTable: "pagos_proveedor",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_cheques_propios_proveedores_proveedor_id",
                table: "cheques_propios",
                column: "proveedor_id",
                principalTable: "proveedores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cheques_pagos_proveedor_pago_id",
                table: "cheques");

            migrationBuilder.DropForeignKey(
                name: "fk_cheques_proveedores_proveedor_id",
                table: "cheques");

            migrationBuilder.DropForeignKey(
                name: "fk_cheques_propios_pagos_proveedor_pago_id",
                table: "cheques_propios");

            migrationBuilder.DropForeignKey(
                name: "fk_cheques_propios_proveedores_proveedor_id",
                table: "cheques_propios");

            migrationBuilder.DropTable(
                name: "aplicaciones_pago");

            migrationBuilder.DropTable(
                name: "medios_pago_proveedor");

            migrationBuilder.DropTable(
                name: "pagos_proveedor");

            migrationBuilder.DropIndex(
                name: "ix_cheques_propios_pago_id",
                table: "cheques_propios");

            migrationBuilder.DropIndex(
                name: "ix_cheques_propios_proveedor_id",
                table: "cheques_propios");

            migrationBuilder.DropIndex(
                name: "ix_cheques_pago_id",
                table: "cheques");

            migrationBuilder.DropIndex(
                name: "ix_cheques_proveedor_id",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "fecha_rechazo",
                table: "cheques_propios");

            migrationBuilder.DropColumn(
                name: "pago_id",
                table: "cheques_propios");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                table: "cheques_propios");

            migrationBuilder.DropColumn(
                name: "pago_id",
                table: "cheques");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                table: "cheques");
        }
    }
}

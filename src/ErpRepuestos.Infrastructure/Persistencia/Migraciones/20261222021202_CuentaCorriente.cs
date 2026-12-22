using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CuentaCorriente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recibos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    punto_venta = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    cobrador = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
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
                    table.PrimaryKey("pk_recibos", x => x.id);
                    table.ForeignKey(
                        name: "fk_recibos_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cheques",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    banco = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sucursal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    numero = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fecha_ingreso = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_cheque = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_clearing = table.Column<DateOnly>(type: "date", nullable: true),
                    del_cliente = table.Column<bool>(type: "boolean", nullable: false),
                    electronico = table.Column<bool>(type: "boolean", nullable: false),
                    codigo_electronico = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    no_a_la_orden = table.Column<bool>(type: "boolean", nullable: false),
                    cruzado = table.Column<bool>(type: "boolean", nullable: false),
                    cuit = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    numero_cuenta = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    titular = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    comprobante_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recibo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    fecha_rechazo = table.Column<DateOnly>(type: "date", nullable: true),
                    motivo_rechazo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    entidad_rechazo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cheques", x => x.id);
                    table.ForeignKey(
                        name: "fk_cheques_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cheques_comprobantes_comprobante_id",
                        column: x => x.comprobante_id,
                        principalTable: "comprobantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cheques_recibos_recibo_id",
                        column: x => x.recibo_id,
                        principalTable: "recibos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagos_recibo",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    recibo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    medio = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    monto_dolares = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    cotizacion = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    detalle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cuotas = table.Column<int>(type: "integer", nullable: true),
                    numero = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    fecha = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagos_recibo", x => x.id);
                    table.ForeignKey(
                        name: "fk_pagos_recibo_recibos_recibo_id",
                        column: x => x.recibo_id,
                        principalTable: "recibos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "aplicaciones_recibo",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    recibo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    comprobante_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recibo_origen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cheque_id = table.Column<Guid>(type: "uuid", nullable: true),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aplicaciones_recibo", x => x.id);
                    table.CheckConstraint("ck_aplicaciones_recibo_una_partida", "num_nonnulls(comprobante_id, recibo_origen_id, cheque_id) = 1");
                    table.ForeignKey(
                        name: "fk_aplicaciones_recibo_cheques_cheque_id",
                        column: x => x.cheque_id,
                        principalTable: "cheques",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aplicaciones_recibo_comprobantes_comprobante_id",
                        column: x => x.comprobante_id,
                        principalTable: "comprobantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aplicaciones_recibo_recibos_recibo_id",
                        column: x => x.recibo_id,
                        principalTable: "recibos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_aplicaciones_recibo_recibos_recibo_origen_id",
                        column: x => x.recibo_origen_id,
                        principalTable: "recibos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_recibo_cheque_id",
                table: "aplicaciones_recibo",
                column: "cheque_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_recibo_comprobante_id",
                table: "aplicaciones_recibo",
                column: "comprobante_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_recibo_recibo_id",
                table: "aplicaciones_recibo",
                column: "recibo_id");

            migrationBuilder.CreateIndex(
                name: "ix_aplicaciones_recibo_recibo_origen_id",
                table: "aplicaciones_recibo",
                column: "recibo_origen_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_cliente_id",
                table: "cheques",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_comprobante_id",
                table: "cheques",
                column: "comprobante_id");

            migrationBuilder.CreateIndex(
                name: "ix_cheques_estado_fecha_cheque",
                table: "cheques",
                columns: new[] { "estado", "fecha_cheque" });

            migrationBuilder.CreateIndex(
                name: "ix_cheques_recibo_id",
                table: "cheques",
                column: "recibo_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_recibo_recibo_id",
                table: "pagos_recibo",
                column: "recibo_id");

            migrationBuilder.CreateIndex(
                name: "ix_recibos_circuito_punto_venta_numero",
                table: "recibos",
                columns: new[] { "circuito", "punto_venta", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recibos_cliente_id_circuito",
                table: "recibos",
                columns: new[] { "cliente_id", "circuito" });

            migrationBuilder.CreateIndex(
                name: "ix_recibos_fecha",
                table: "recibos",
                column: "fecha");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aplicaciones_recibo");

            migrationBuilder.DropTable(
                name: "pagos_recibo");

            migrationBuilder.DropTable(
                name: "cheques");

            migrationBuilder.DropTable(
                name: "recibos");
        }
    }
}

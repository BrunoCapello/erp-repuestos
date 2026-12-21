using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Comprobantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "comprobante_id",
                table: "movimientos_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "claves_modo",
                columns: table => new
                {
                    modo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    modificada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_claves_modo", x => x.modo);
                });

            migrationBuilder.CreateTable(
                name: "comprobantes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    letra = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    punto_venta = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    vendedor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    condicion_iva = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lista = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    deposito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descuento_porcentaje = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    neto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    iva21 = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    iva105 = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    exento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    importe_cuenta_corriente = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    comprobante_asociado_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    cae = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    cae_vencimiento = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comprobantes", x => x.id);
                    table.ForeignKey(
                        name: "fk_comprobantes_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_comprobantes_comprobantes_comprobante_asociado_id",
                        column: x => x.comprobante_asociado_id,
                        principalTable: "comprobantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_comprobantes_depositos_deposito_id",
                        column: x => x.deposito_id,
                        principalTable: "depositos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "numeradores",
                columns: table => new
                {
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    letra = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    punto_venta = table.Column<int>(type: "integer", nullable: false),
                    ultimo = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_numeradores", x => new { x.circuito, x.tipo, x.letra, x.punto_venta });
                });

            migrationBuilder.CreateTable(
                name: "items_comprobante",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    comprobante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea = table.Column<int>(type: "integer", nullable: false),
                    articulo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    precio_unitario_neto = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    precio_lista_neto = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    bonificacion = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    alicuota_iva = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total_neto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_items_comprobante", x => x.id);
                    table.ForeignKey(
                        name: "fk_items_comprobante_articulos_articulo_id",
                        column: x => x.articulo_id,
                        principalTable: "articulos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_comprobante_comprobantes_comprobante_id",
                        column: x => x.comprobante_id,
                        principalTable: "comprobantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pagos_comprobante",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    comprobante_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_pagos_comprobante", x => x.id);
                    table.ForeignKey(
                        name: "fk_pagos_comprobante_comprobantes_comprobante_id",
                        column: x => x.comprobante_id,
                        principalTable: "comprobantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_stock_comprobante_id",
                table: "movimientos_stock",
                column: "comprobante_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_circuito_tipo_letra_punto_venta_numero",
                table: "comprobantes",
                columns: new[] { "circuito", "tipo", "letra", "punto_venta", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_cliente_id_circuito",
                table: "comprobantes",
                columns: new[] { "cliente_id", "circuito" });

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_comprobante_asociado_id",
                table: "comprobantes",
                column: "comprobante_asociado_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_deposito_id",
                table: "comprobantes",
                column: "deposito_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_fecha",
                table: "comprobantes",
                column: "fecha");

            migrationBuilder.CreateIndex(
                name: "ix_items_comprobante_articulo_id",
                table: "items_comprobante",
                column: "articulo_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_comprobante_comprobante_id",
                table: "items_comprobante",
                column: "comprobante_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_comprobante_comprobante_id",
                table: "pagos_comprobante",
                column: "comprobante_id");

            migrationBuilder.AddForeignKey(
                name: "fk_movimientos_stock_comprobantes_comprobante_id",
                table: "movimientos_stock",
                column: "comprobante_id",
                principalTable: "comprobantes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_movimientos_stock_comprobantes_comprobante_id",
                table: "movimientos_stock");

            migrationBuilder.DropTable(
                name: "claves_modo");

            migrationBuilder.DropTable(
                name: "items_comprobante");

            migrationBuilder.DropTable(
                name: "numeradores");

            migrationBuilder.DropTable(
                name: "pagos_comprobante");

            migrationBuilder.DropTable(
                name: "comprobantes");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_stock_comprobante_id",
                table: "movimientos_stock");

            migrationBuilder.DropColumn(
                name: "comprobante_id",
                table: "movimientos_stock");
        }
    }
}

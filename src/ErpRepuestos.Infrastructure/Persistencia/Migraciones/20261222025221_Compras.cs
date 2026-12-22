using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Compras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "compra_id",
                table: "movimientos_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "comprobantes_compra",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    circuito = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    letra = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    punto_venta = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_recepcion = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_entrega = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_imputable = table.Column<DateOnly>(type: "date", nullable: true),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    razon_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    condicion_iva = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    deposito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    atencion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cuenta_corriente = table.Column<bool>(type: "boolean", nullable: false),
                    clase_comprobante = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cuenta_contable = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    transporte = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    moneda = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cotizacion = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    mueve_stock = table.Column<bool>(type: "boolean", nullable: false),
                    descuento_porcentaje = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    neto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    exento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    iva = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    impuestos_internos = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    percepcion_iva = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    percepcion_iibb = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    otros = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    importe_cuenta_corriente = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    comprobante_asociado_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    anulado = table.Column<bool>(type: "boolean", nullable: false),
                    motivo_anulacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    anulado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    anulado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comprobantes_compra", x => x.id);
                    table.ForeignKey(
                        name: "fk_comprobantes_compra_comprobantes_compra_comprobante_asociad",
                        column: x => x.comprobante_asociado_id,
                        principalTable: "comprobantes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_comprobantes_compra_depositos_deposito_id",
                        column: x => x.deposito_id,
                        principalTable: "depositos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_comprobantes_compra_proveedores_proveedor_id",
                        column: x => x.proveedor_id,
                        principalTable: "proveedores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "items_compra",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    comprobante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea = table.Column<int>(type: "integer", nullable: false),
                    articulo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    codigo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    precio_anterior = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    bonificacion = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    porcentaje_iva = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actualiza_costo = table.Column<bool>(type: "boolean", nullable: false),
                    costo_pesos = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    item_orden_id = table.Column<long>(type: "bigint", nullable: true),
                    cantidad_recibida = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_items_compra", x => x.id);
                    table.ForeignKey(
                        name: "fk_items_compra_articulos_articulo_id",
                        column: x => x.articulo_id,
                        principalTable: "articulos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_compra_compras_comprobante_id",
                        column: x => x.comprobante_id,
                        principalTable: "comprobantes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_items_compra_items_compra_item_orden_id",
                        column: x => x.item_orden_id,
                        principalTable: "items_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_stock_compra_id",
                table: "movimientos_stock",
                column: "compra_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_compra_circuito_numero",
                table: "comprobantes_compra",
                columns: new[] { "circuito", "numero" },
                unique: true,
                filter: "tipo = 'OrdenCompra'");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_compra_comprobante_asociado_id",
                table: "comprobantes_compra",
                column: "comprobante_asociado_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_compra_deposito_id",
                table: "comprobantes_compra",
                column: "deposito_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_compra_fecha",
                table: "comprobantes_compra",
                column: "fecha");

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_compra_proveedor_id_circuito_tipo_letra_punto_",
                table: "comprobantes_compra",
                columns: new[] { "proveedor_id", "circuito", "tipo", "letra", "punto_venta", "numero" },
                unique: true,
                filter: "not anulado and tipo <> 'OrdenCompra'");

            migrationBuilder.CreateIndex(
                name: "ix_items_compra_articulo_id",
                table: "items_compra",
                column: "articulo_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_compra_comprobante_id",
                table: "items_compra",
                column: "comprobante_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_compra_item_orden_id",
                table: "items_compra",
                column: "item_orden_id");

            migrationBuilder.AddForeignKey(
                name: "fk_movimientos_stock_comprobantes_compra_compra_id",
                table: "movimientos_stock",
                column: "compra_id",
                principalTable: "comprobantes_compra",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_movimientos_stock_comprobantes_compra_compra_id",
                table: "movimientos_stock");

            migrationBuilder.DropTable(
                name: "items_compra");

            migrationBuilder.DropTable(
                name: "comprobantes_compra");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_stock_compra_id",
                table: "movimientos_stock");

            migrationBuilder.DropColumn(
                name: "compra_id",
                table: "movimientos_stock");
        }
    }
}

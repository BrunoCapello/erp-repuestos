using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigoTextoYUbicacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "codigo",
                table: "articulos",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<long>(
                name: "codigo_numero",
                table: "articulos",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Los códigos que ya había eran números: su valor numérico es el mismo.
            migrationBuilder.Sql("UPDATE articulos SET codigo_numero = codigo::bigint;");

            migrationBuilder.AddColumn<string>(
                name: "ubicacion",
                table: "articulos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_articulos_codigo_numero",
                table: "articulos",
                column: "codigo_numero");

            migrationBuilder.CreateIndex(
                name: "ix_articulos_ubicacion",
                table: "articulos",
                column: "ubicacion");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_articulos_codigo_numero",
                table: "articulos");

            migrationBuilder.DropIndex(
                name: "ix_articulos_ubicacion",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "codigo_numero",
                table: "articulos");

            migrationBuilder.DropColumn(
                name: "ubicacion",
                table: "articulos");

            migrationBuilder.AlterColumn<int>(
                name: "codigo",
                table: "articulos",
                type: "integer",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15);
        }
    }
}

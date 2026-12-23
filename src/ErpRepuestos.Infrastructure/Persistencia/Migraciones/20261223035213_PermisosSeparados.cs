using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// Los permisos de compras, de bancos y de artículos se separan por parte: cada rol conserva todo lo que ya podía hacer.
    /// También completa los códigos vacíos de las tablas auxiliares.
    /// </summary>
    public partial class PermisosSeparados : Migration
    {
        private static readonly string[] Compras = ["proveedores.ver", "proveedores.editar", "compras.ordenes", "compras.comprobantes", "compras.pagos", "compras.libro-iva"];
        private static readonly string[] Bancos = ["cheques.terceros", "cheques.propios", "bancos.movimientos", "bancos.cuentas", "caja.diaria"];
        private static readonly string[] Articulos = ["articulos.ubicacion", "articulos.precios", "articulos.clasificaciones", "articulos.etiquetas"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            Agregar(migrationBuilder, ["compras.gestionar"], Compras);
            Agregar(migrationBuilder, ["bancos.gestionar"], Bancos);
            Agregar(migrationBuilder, ["articulos.editar"], Articulos);
            Quitar(migrationBuilder, ["compras.gestionar", "bancos.gestionar"]);

            // Sigue al número más alto de cada tabla, en orden alfabético.
            migrationBuilder.Sql("""
                UPDATE tablas_auxiliares t SET codigo = (n.ultimo + n.orden)::text
                FROM (
                    SELECT s.id, row_number() OVER (PARTITION BY s.tipo ORDER BY s.nombre) AS orden,
                        coalesce((SELECT max(c.codigo::bigint) FROM tablas_auxiliares c WHERE c.tipo = s.tipo AND c.codigo ~ '^[0-9]{1,9}$'), 0) AS ultimo
                    FROM tablas_auxiliares s WHERE coalesce(trim(s.codigo), '') = ''
                ) n
                WHERE n.id = t.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            Agregar(migrationBuilder, Compras, ["compras.gestionar"]);
            Agregar(migrationBuilder, Bancos, ["bancos.gestionar"]);
            Quitar(migrationBuilder, [.. Compras, .. Bancos, .. Articulos]);
        }

        /// <summary>Los roles que tienen alguno de los de antes reciben los nuevos que les falten.</summary>
        private static void Agregar(MigrationBuilder migrationBuilder, string[] antes, string[] nuevos) => migrationBuilder.Sql($"""
            INSERT INTO roles_permisos (role_id, claim_type, claim_value)
            SELECT DISTINCT r.role_id, 'permiso', nuevo
            FROM roles_permisos r CROSS JOIN unnest(ARRAY[{Lista(nuevos)}]) AS nuevo
            WHERE r.claim_type = 'permiso' AND r.claim_value IN ({Lista(antes)})
                AND NOT EXISTS (SELECT 1 FROM roles_permisos x WHERE x.role_id = r.role_id AND x.claim_type = 'permiso' AND x.claim_value = nuevo);
            """);

        private static void Quitar(MigrationBuilder migrationBuilder, string[] permisos) =>
            migrationBuilder.Sql($"DELETE FROM roles_permisos WHERE claim_type = 'permiso' AND claim_value IN ({Lista(permisos)});");

        private static string Lista(string[] valores) => string.Join(", ", valores.Select(v => $"'{v}'"));
    }
}

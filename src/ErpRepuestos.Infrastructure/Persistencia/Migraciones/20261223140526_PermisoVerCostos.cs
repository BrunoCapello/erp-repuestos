using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErpRepuestos.Infrastructure.Persistencia.Migraciones
{
    /// <summary>Ver los costos pasa a ser un permiso: lo reciben los roles que ven artículos, que hasta acá los veían.</summary>
    public partial class PermisoVerCostos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            INSERT INTO roles_permisos (role_id, claim_type, claim_value)
            SELECT DISTINCT r.role_id, 'permiso', 'articulos.costos'
            FROM roles_permisos r
            WHERE r.claim_type = 'permiso' AND r.claim_value = 'articulos.ver'
                AND NOT EXISTS (SELECT 1 FROM roles_permisos x WHERE x.role_id = r.role_id AND x.claim_type = 'permiso' AND x.claim_value = 'articulos.costos');
            """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("DELETE FROM roles_permisos WHERE claim_type = 'permiso' AND claim_value = 'articulos.costos';");
    }
}

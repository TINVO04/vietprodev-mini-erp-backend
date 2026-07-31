using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VietProDev.MiniERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedCanonicalSystemRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                DECLARE
                    role_definition RECORD;
                    target_role_id uuid;
                BEGIN
                    FOR role_definition IN
                        SELECT *
                        FROM (VALUES
                            ('10000000-0000-0000-0000-000000000001'::uuid, 'ADMIN', 'Toàn quyền hệ thống'),
                            ('10000000-0000-0000-0000-000000000002'::uuid, 'STAFF', 'Tạo đơn bán, nhập hàng và xem tồn kho'),
                            ('10000000-0000-0000-0000-000000000003'::uuid, 'ACCOUNTANT', 'Xem thanh toán, công nợ và báo cáo'),
                            ('10000000-0000-0000-0000-000000000004'::uuid, 'MANAGER', 'Xem báo cáo và duyệt đơn')
                        ) AS required_roles(id, name, description)
                    LOOP
                        SELECT role.id
                        INTO target_role_id
                        FROM roles AS role
                        WHERE upper(role.name) = role_definition.name
                        ORDER BY
                            CASE WHEN role.name = role_definition.name THEN 0 ELSE 1 END,
                            role.id
                        LIMIT 1;

                        IF target_role_id IS NULL THEN
                            INSERT INTO roles (id, name, description)
                            VALUES (
                                role_definition.id,
                                role_definition.name,
                                role_definition.description);

                            target_role_id := role_definition.id;
                        ELSE
                            UPDATE roles
                            SET
                                name = role_definition.name,
                                description = role_definition.description
                            WHERE id = target_role_id;
                        END IF;

                        INSERT INTO user_roles (user_id, role_id, assigned_at_utc)
                        SELECT
                            user_role.user_id,
                            target_role_id,
                            user_role.assigned_at_utc
                        FROM user_roles AS user_role
                        JOIN roles AS duplicate_role ON duplicate_role.id = user_role.role_id
                        WHERE upper(duplicate_role.name) = role_definition.name
                          AND duplicate_role.id <> target_role_id
                        ON CONFLICT (user_id, role_id) DO NOTHING;

                        DELETE FROM user_roles AS user_role
                        USING roles AS duplicate_role
                        WHERE user_role.role_id = duplicate_role.id
                          AND upper(duplicate_role.name) = role_definition.name
                          AND duplicate_role.id <> target_role_id;

                        DELETE FROM roles AS duplicate_role
                        WHERE upper(duplicate_role.name) = role_definition.name
                          AND duplicate_role.id <> target_role_id;

                        target_role_id := NULL;
                    END LOOP;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE roles
                SET name = CASE name
                    WHEN 'ADMIN' THEN 'Admin'
                    WHEN 'STAFF' THEN 'Staff'
                    WHEN 'ACCOUNTANT' THEN 'Accountant'
                    WHEN 'MANAGER' THEN 'Manager'
                END
                WHERE name IN ('ADMIN', 'STAFF', 'ACCOUNTANT', 'MANAGER');
                """);
        }
    }
}

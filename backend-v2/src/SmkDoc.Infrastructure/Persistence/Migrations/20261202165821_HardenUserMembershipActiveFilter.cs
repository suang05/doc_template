using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmkDoc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenUserMembershipActiveFilter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.fn_list_user_memberships(p_user_id uuid)
                RETURNS TABLE (
                    tenant_id uuid,
                    tenant_role varchar
                )
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    RETURN QUERY
                    SELECT
                        tm.tenant_id,
                        tm.tenant_role::varchar
                    FROM public.tenant_members tm
                    INNER JOIN public.users u ON u.id = tm.user_id
                    WHERE tm.user_id = p_user_id
                      AND u.is_active = true;
                END;
                $$;

                REVOKE ALL ON FUNCTION public.fn_list_user_memberships(uuid) FROM PUBLIC;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'smk_app') THEN
                        GRANT EXECUTE ON FUNCTION public.fn_list_user_memberships(uuid) TO smk_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.fn_list_user_memberships(p_user_id uuid)
                RETURNS TABLE (
                    tenant_id uuid,
                    tenant_role varchar
                )
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    RETURN QUERY
                    SELECT
                        tm.tenant_id,
                        tm.tenant_role::varchar
                    FROM public.tenant_members tm
                    WHERE tm.user_id = p_user_id;
                END;
                $$;
                """);
        }
    }
}

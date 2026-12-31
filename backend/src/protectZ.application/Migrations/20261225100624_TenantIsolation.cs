using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <summary>
    /// Row-level security and grants. Roles are created by deployment/database/bootstrap.sql.
    /// A missing setting gives NULL, so no rows match. See docs/03-database/04-multi-tenancy.md.
    /// </summary>
    public partial class TenantIsolation : Migration
    {
        private const string Tenant = "NULLIF(current_setting('app.tenant_id', true), '')::uuid";
        private const string User = "NULLIF(current_setting('app.user_id', true), '')::uuid";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                ALTER TABLE public.organizations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.organizations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.organizations
                  USING (id = {Tenant}) WITH CHECK (id = {Tenant});

                ALTER TABLE public.organization_members ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.organization_members FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.organization_members
                  USING (organization_id = {Tenant}) WITH CHECK (organization_id = {Tenant});

                -- System roles are visible to every tenant, custom roles only to their own.
                ALTER TABLE public.roles ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.roles FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.roles
                  USING (organization_id IS NULL OR organization_id = {Tenant})
                  WITH CHECK (organization_id = {Tenant});
                -- Lets later migrations maintain the seeded rows.
                CREATE POLICY system_roles ON public.roles TO sm_migrator
                  USING (organization_id IS NULL) WITH CHECK (organization_id IS NULL);

                -- The subqueries on roles obey the policy above. Foreign keys do not, so without them a tenant
                -- could point to another tenant's custom role.
                ALTER TABLE public.role_permissions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.role_permissions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.role_permissions
                  USING (EXISTS (SELECT 1 FROM public.roles r WHERE r.id = role_id));

                ALTER TABLE public.member_roles ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.member_roles FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.member_roles
                  USING (organization_id = {Tenant})
                  WITH CHECK (organization_id = {Tenant} AND EXISTS (SELECT 1 FROM public.roles r WHERE r.id = role_id));

                ALTER TABLE public.invitations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.invitations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON public.invitations
                  USING (organization_id = {Tenant})
                  WITH CHECK (organization_id = {Tenant} AND EXISTS (SELECT 1 FROM public.roles r WHERE r.id = role_id));

                -- Sign-in happens before a tenant is chosen: sm_auth sees one user's memberships and organizations,
                -- or the one invitation whose token hash it knows.
                CREATE POLICY own_memberships ON public.organization_members FOR SELECT TO sm_auth
                  USING (user_id = {User});
                CREATE POLICY own_organizations ON public.organizations FOR SELECT TO sm_auth
                  USING (EXISTS (SELECT 1 FROM public.organization_members m
                                 WHERE m.organization_id = organizations.id AND m.user_id = {User}));
                CREATE POLICY invitation_by_token ON public.invitations FOR SELECT TO sm_auth
                  USING (token_hash = decode(NULLIF(current_setting('app.invitation_token_hash', true), ''), 'hex'));

                -- Platform jobs list the tenants, then work on one tenant at a time.
                CREATE POLICY list_tenants ON public.organizations FOR SELECT TO sm_ops USING (true);

                GRANT SELECT, INSERT, UPDATE ON public.organizations TO sm_app;
                GRANT SELECT, INSERT, UPDATE, DELETE
                  ON public.organization_members, public.member_roles, public.invitations TO sm_app;
                GRANT SELECT ON public.roles, public.permissions, public.role_permissions TO sm_app;
                GRANT SELECT, INSERT, UPDATE ON public.users TO sm_auth;
                GRANT SELECT ON public.organizations, public.organization_members, public.invitations TO sm_auth;
                GRANT SELECT ON public.organizations TO sm_ops;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Grants go first: without row-level security the application roles must not reach the tables.
            migrationBuilder.Sql("""
                REVOKE ALL ON public.users, public.organizations, public.organization_members, public.member_roles,
                  public.invitations, public.roles, public.permissions, public.role_permissions
                  FROM sm_app, sm_auth, sm_ops;

                DROP POLICY list_tenants ON public.organizations;
                DROP POLICY invitation_by_token ON public.invitations;
                DROP POLICY own_organizations ON public.organizations;
                DROP POLICY own_memberships ON public.organization_members;
                DROP POLICY tenant_isolation ON public.invitations;
                DROP POLICY tenant_isolation ON public.member_roles;
                DROP POLICY tenant_isolation ON public.role_permissions;
                DROP POLICY system_roles ON public.roles;
                DROP POLICY tenant_isolation ON public.roles;
                DROP POLICY tenant_isolation ON public.organization_members;
                DROP POLICY tenant_isolation ON public.organizations;

                ALTER TABLE public.invitations NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.member_roles NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.role_permissions NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.roles NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.organization_members NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.organizations NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY;
                """);
        }
    }
}

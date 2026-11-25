using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    public partial class _0027_id_membership_user_id_uuid : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ChangeUserIdType("character varying", "uuid", "user_id::uuid", dropForeignKey: true));
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ChangeUserIdType("uuid", "character varying(64)", "user_id::text", dropForeignKey: false));
        }

        private static string ChangeUserIdType(string fromType, string toType, string conversion, bool dropForeignKey) => $$"""
            DO $m$
            DECLARE
                p record;
                saved jsonb := '[]'::jsonb;
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'id_membership' AND column_name = 'user_id' AND data_type = '{{fromType}}') THEN
                    RETURN;
                END IF;
                {{(dropForeignKey ? "ALTER TABLE id_membership DROP CONSTRAINT IF EXISTS fk_id_membership_user_id;" : "")}}
                FOR p IN
                    SELECT DISTINCT pol.schemaname, pol.tablename, pol.policyname, pol.permissive, pol.roles, pol.cmd, pol.qual, pol.with_check
                    FROM pg_policy po
                    JOIN pg_class c ON c.oid = po.polrelid
                    JOIN pg_policies pol ON pol.schemaname = c.relnamespace::regnamespace::text AND pol.tablename = c.relname AND pol.policyname = po.polname
                    JOIN pg_depend d ON d.classid = 'pg_policy'::regclass AND d.objid = po.oid
                    WHERE d.refclassid = 'pg_class'::regclass AND d.refobjid = 'id_membership'::regclass
                      AND d.refobjsubid = (SELECT attnum FROM pg_attribute WHERE attrelid = 'id_membership'::regclass AND attname = 'user_id')
                LOOP
                    saved := saved || jsonb_build_array(to_jsonb(p));
                    EXECUTE format('DROP POLICY %I ON %I.%I', p.policyname, p.schemaname, p.tablename);
                END LOOP;
                ALTER TABLE id_membership ALTER COLUMN user_id TYPE {{toType}} USING {{conversion}};
                FOR p IN SELECT * FROM jsonb_to_recordset(saved) AS x(schemaname text, tablename text, policyname text, permissive text, roles text[], cmd text, qual text, with_check text)
                LOOP
                    EXECUTE format('CREATE POLICY %I ON %I.%I AS %s FOR %s TO %s', p.policyname, p.schemaname, p.tablename, p.permissive, p.cmd,
                        (SELECT string_agg(CASE WHEN r = 'public' THEN 'public' ELSE quote_ident(r) END, ', ') FROM unnest(p.roles) r))
                        || CASE WHEN p.qual IS NULL THEN '' ELSE ' USING (' || p.qual || ')' END
                        || CASE WHEN p.with_check IS NULL THEN '' ELSE ' WITH CHECK (' || p.with_check || ')' END;
                END LOOP;
                {{(dropForeignKey ? "" : "IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'cmn_person' AND column_name = 'id' AND data_type = 'character varying') AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'id_membership'::regclass AND conname = 'fk_id_membership_user_id') THEN ALTER TABLE id_membership ADD CONSTRAINT fk_id_membership_user_id FOREIGN KEY (user_id) REFERENCES cmn_person (id) ON DELETE CASCADE; END IF;")}}
            END
            $m$;
            """;
    }
}

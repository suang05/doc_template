using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmkDoc.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRenderingModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "document_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_version_number = table.Column<int>(type: "integer", nullable: false),
                    output_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    total_count = table.Column<int>(type: "integer", nullable: false),
                    succeeded_count = table.Column<int>(type: "integer", nullable: false),
                    failed_count = table.Column<int>(type: "integer", nullable: false),
                    bundle_as_zip = table.Column<bool>(type: "boolean", nullable: false),
                    archive_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    manifest_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cancel_requested = table.Column<bool>(type: "boolean", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    next_available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_jobs", x => x.id);
                    table.ForeignKey(
                        name: "fk_document_jobs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_ref = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    latest_version_number = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_documents", x => x.id);
                    table.ForeignKey(
                        name: "fk_documents_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "generation_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    document_job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    template_slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    template_version_number = table.Column<int>(type: "integer", nullable: false),
                    pipeline = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    output_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    caller_identity = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    payload_sha256hex = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload_size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    payload_inline_json = table.Column<string>(type: "jsonb", nullable: true),
                    payload_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    render_duration_ms = table.Column<int>(type: "integer", nullable: false),
                    error_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_generation_logs", x => x.id);
                    table.CheckConstraint("ck_generation_logs_payload_storage", "(payload_size_bytes <= 16384 AND payload_inline_json IS NOT NULL AND payload_storage_key IS NULL) OR (payload_size_bytes > 16384 AND payload_inline_json IS NULL AND payload_storage_key IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_generation_logs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "document_job_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_index = table.Column<int>(type: "integer", nullable: false),
                    document_ref = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    variables_json = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error_code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    error_detail = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    render_duration_ms = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_job_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_document_job_items_document_jobs_document_job_id",
                        column: x => x.document_job_id,
                        principalTable: "document_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_document_job_items_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "document_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    template_version_number = table.Column<int>(type: "integer", nullable: false),
                    output_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    file_size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256hex = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_versions", x => x.id);
                    table.ForeignKey(
                        name: "fk_document_versions_documents_document_id",
                        column: x => x.document_id,
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_document_versions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_job_items_tenant_id",
                table: "document_job_items",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_document_job_items_job_id_item_index",
                table: "document_job_items",
                columns: new[] { "document_job_id", "item_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_document_jobs_status_next_available_at_lease_expires_at",
                table: "document_jobs",
                columns: new[] { "status", "next_available_at", "lease_expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_document_jobs_tenant_id_created_at_id",
                table: "document_jobs",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_documents_tenant_id_created_at",
                table: "documents",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "uq_documents_tenant_id_document_ref",
                table: "documents",
                columns: new[] { "tenant_id", "document_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_document_versions_tenant_id",
                table: "document_versions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_document_versions_document_id_version_number",
                table: "document_versions",
                columns: new[] { "document_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_generation_logs_tenant_id_created_at",
                table: "generation_logs",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.Sql(
                """
                ALTER TABLE documents
                    ADD CONSTRAINT fk_documents_templates_template_id
                    FOREIGN KEY (template_id) REFERENCES templates (id) ON DELETE RESTRICT;

                ALTER TABLE document_jobs
                    ADD CONSTRAINT fk_document_jobs_templates_template_id
                    FOREIGN KEY (template_id) REFERENCES templates (id) ON DELETE RESTRICT;

                ALTER TABLE documents ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation_documents ON documents
                    USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE document_versions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE document_versions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation_document_versions ON document_versions
                    USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE document_jobs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE document_jobs FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation_document_jobs ON document_jobs
                    USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE document_job_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE document_job_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation_document_job_items ON document_job_items
                    USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE generation_logs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE generation_logs FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation_generation_logs ON generation_logs
                    USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                CREATE OR REPLACE FUNCTION public.fn_claim_next_document_job(p_worker_id text, p_lease_seconds int)
                RETURNS TABLE (job_id uuid, tenant_id uuid)
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                BEGIN
                    RETURN QUERY
                    WITH next_job AS (
                        SELECT dj.id FROM public.document_jobs dj
                        WHERE (dj.status = 'Queued' AND dj.next_available_at <= NOW())
                           OR (dj.status = 'Running' AND dj.lease_expires_at < NOW())
                        ORDER BY dj.created_at ASC FOR UPDATE SKIP LOCKED LIMIT 1
                    )
                    UPDATE public.document_jobs dj
                    SET status = 'Running', lease_owner = p_worker_id,
                        lease_expires_at = NOW() + make_interval(secs => p_lease_seconds),
                        attempt_count = dj.attempt_count + 1, updated_at = NOW()
                    FROM next_job WHERE dj.id = next_job.id
                    RETURNING dj.id, dj.tenant_id;
                END;
                $$;

                REVOKE ALL ON FUNCTION public.fn_claim_next_document_job(text, int) FROM PUBLIC;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'smk_app') THEN
                        GRANT SELECT, INSERT, UPDATE, DELETE ON documents, document_versions, document_jobs, document_job_items TO smk_app;
                        GRANT SELECT, INSERT, DELETE ON generation_logs TO smk_app;
                        GRANT EXECUTE ON FUNCTION public.fn_claim_next_document_job(text, int) TO smk_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.fn_claim_next_document_job(text, int);");

            migrationBuilder.DropTable(
                name: "document_job_items");

            migrationBuilder.DropTable(
                name: "document_versions");

            migrationBuilder.DropTable(
                name: "generation_logs");

            migrationBuilder.DropTable(
                name: "document_jobs");

            migrationBuilder.DropTable(
                name: "documents");
        }
    }
}

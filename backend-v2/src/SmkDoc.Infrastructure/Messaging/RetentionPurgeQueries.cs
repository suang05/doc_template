namespace SmkDoc.Infrastructure.Messaging;

internal static class RetentionPurgeQueries
{
    public const string PurgeProcessedOutboxSql =
        """
        DELETE FROM outbox_messages
        WHERE id IN (
            SELECT id FROM outbox_messages
            WHERE processed_at IS NOT NULL AND processed_at < NOW() - interval '7 days'
            LIMIT 500
        );
        """;

    public const string SetLocalTenantSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', 'false', true);";

    public const string PurgeTenantIdempotencySql =
        "DELETE FROM idempotency_records WHERE expires_at < NOW();";

    public const string SelectExpiredLogsSql =
        """
        SELECT id AS Id, payload_storage_key AS StorageKey
        FROM generation_logs
        WHERE created_at < @Cutoff
        LIMIT 200;
        """;

    public const string DeleteLogsByIdsSql =
        "DELETE FROM generation_logs WHERE id = ANY(@Ids);";

    public const string SelectExpiredDocumentIdsSql =
        """
        SELECT id
        FROM documents
        WHERE created_at < @Cutoff
        LIMIT 200;
        """;

    public const string SelectDocumentVersionKeysSql =
        """
        SELECT storage_key
        FROM document_versions
        WHERE document_id = ANY(@Ids);
        """;

    public const string DeleteDocumentsByIdsSql =
        "DELETE FROM documents WHERE id = ANY(@Ids);";

    public const string SelectExpiredJobsSql =
        """
        SELECT id AS Id, archive_storage_key AS ArchiveKey, manifest_storage_key AS ManifestKey
        FROM document_jobs
        WHERE status IN ('Succeeded', 'PartiallySucceeded', 'Failed', 'Canceled')
          AND completed_at IS NOT NULL
          AND completed_at < @Cutoff
        LIMIT 200;
        """;

    public const string DeleteJobsByIdsSql =
        "DELETE FROM document_jobs WHERE id = ANY(@Ids);";
}

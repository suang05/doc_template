using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Tests.Common.Builders;
using Xunit;

namespace SmkDoc.Tests.Unit.Rendering;

public sealed class DocumentAndJobDomainTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Document_AppendRevision_Should_Increment_Version_When_Allowed_And_Throw_409_When_Disallowed()
    {
        var doc = new DocumentBuilder().At(FixedTime).Build();
        var nextInput = new DocumentVersionInput
        {
            TemplateVersionNumber = 2,
            OutputFormat = OutputFormat.Pdf,
            StorageKey = "tenants/t/documents/2026/12/doc-v2.pdf",
            FileSizeBytes = 2048,
            Sha256 = Sha256Hash.Create(new string('b', 64)),
        };

        var conflict = Assert.Throws<ConflictException>(() =>
            doc.AppendRevision(nextInput, allowRevision: false, FixedTime.AddMinutes(1)));
        Assert.Equal(ErrorCodes.DuplicateDocumentRef, conflict.ErrorCode);

        var v2 = doc.AppendRevision(nextInput, allowRevision: true, FixedTime.AddMinutes(2));
        Assert.Equal(2, v2.VersionNumber);
        Assert.Equal(2, doc.LatestVersionNumber);
        Assert.Equal(2, doc.Version);
        Assert.Equal(2, doc.DomainEvents.Count);
    }

    [Fact]
    public void DocumentJob_Complete_With_Mixed_Items_Should_Mark_PartiallySucceeded_And_Retry_Only_Failed_Items()
    {
        var job = new DocumentJobBuilder()
            .At(FixedTime)
            .WithItems(
                new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "RPT-1", VariablesJson = "{}" },
                new DocumentJobItemSpec { ItemIndex = 1, DocumentRef = "RPT-2", VariablesJson = "{}" },
                new DocumentJobItemSpec { ItemIndex = 2, DocumentRef = "RPT-3", VariablesJson = "{}" })
            .Build();

        var doc0 = Guid.CreateVersion7();
        var doc1 = Guid.CreateVersion7();
        job.RecordItemSucceeded(0, doc0, 120, FixedTime.AddSeconds(1));
        job.RecordItemSucceeded(1, doc1, 140, FixedTime.AddSeconds(2));
        job.RecordItemFailed(2, ErrorCodes.SchemaValidationFailed, "Missing taxId", 15, FixedTime.AddSeconds(3));
        job.Complete("tenants/t/jobs/j/archive.zip", "tenants/t/jobs/j/manifest.json", FixedTime.AddSeconds(4));

        Assert.Equal(DocumentJobStatus.PartiallySucceeded, job.Status);
        Assert.Equal(2, job.SucceededCount);
        Assert.Equal(1, job.FailedCount);
        Assert.Contains(job.DomainEvents, e => e is DocumentJobCompletedDomainEvent { Status: "PartiallySucceeded" });

        job.RequeueFailedItemsForRetry(FixedTime.AddMinutes(1));
        Assert.Equal(DocumentJobStatus.Queued, job.Status);
        Assert.Equal(2, job.SucceededCount);
        Assert.Equal(0, job.FailedCount);
        Assert.Equal(DocumentJobItemStatus.Succeeded, job.Items.Single(i => i.ItemIndex == 0).Status);
        Assert.Equal(DocumentJobItemStatus.Succeeded, job.Items.Single(i => i.ItemIndex == 1).Status);
        Assert.Equal(DocumentJobItemStatus.Pending, job.Items.Single(i => i.ItemIndex == 2).Status);
    }

    [Fact]
    public void DocumentJob_RequestCancel_Should_Cancel_Queued_And_Reject_Terminal_State()
    {
        var job = new DocumentJobBuilder().At(FixedTime).Build();
        job.RequestCancel(FixedTime.AddSeconds(5));

        Assert.Equal(DocumentJobStatus.Canceled, job.Status);
        Assert.True(job.CancelRequested);
        Assert.Throws<ConflictException>(() => job.RequestCancel(FixedTime.AddSeconds(10)));
    }

    [Fact]
    public void GenerationLog_Create_Should_Enforce_16KB_Inline_Vs_External_Payload_Invariant()
    {
        var validInline = GenerationLog.Create(
            new GenerationLogCreationInput
            {
                Id = GenerationLogId.New(),
                TenantId = TenantId.New(),
                TemplateSlug = "invoice",
                TemplateVersionNumber = 1,
                Pipeline = ExecutionPipeline.SyncSingle,
                OutputFormat = OutputFormat.Pdf,
                Status = GenerationLogStatus.Succeeded,
                CallerIdentity = "key:abc",
                PayloadSha256 = Sha256Hash.Create(new string('f', 64)),
                PayloadSizeBytes = 16_384,
                PayloadInlineJson = """{"a":1}""",
                PayloadStorageKey = null,
                RenderDurationMs = 95,
            },
            FixedTime);
        Assert.NotNull(validInline.PayloadInlineJson);
        Assert.Null(validInline.PayloadStorageKey);

        Assert.Throws<DomainValidationException>(() => GenerationLog.Create(
            new GenerationLogCreationInput
            {
                Id = GenerationLogId.New(),
                TenantId = TenantId.New(),
                TemplateSlug = "invoice",
                TemplateVersionNumber = 1,
                Pipeline = ExecutionPipeline.SyncSingle,
                OutputFormat = OutputFormat.Pdf,
                Status = GenerationLogStatus.Succeeded,
                CallerIdentity = "key:abc",
                PayloadSha256 = Sha256Hash.Create(new string('f', 64)),
                PayloadSizeBytes = 16_385,
                PayloadInlineJson = """{"too":"large"}""",
                PayloadStorageKey = null,
                RenderDurationMs = 95,
            },
            FixedTime));
    }
}

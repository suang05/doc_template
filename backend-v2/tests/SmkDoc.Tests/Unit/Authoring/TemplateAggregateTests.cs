using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Authoring.Events;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Tests.Common.Builders;
using Xunit;

namespace SmkDoc.Tests.Unit.Authoring;

public sealed class TemplateAggregateTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_Should_Initialize_Version_One_Draft_And_Active_Template()
    {
        var template = new TemplateBuilder().At(BaseTime).Build();

        Assert.Equal(1, template.Version);
        Assert.True(template.IsActive);
        Assert.Null(template.PublishedVersionNumber);
        var first = Assert.Single(template.Versions);
        Assert.Equal(1, first.VersionNumber);
        Assert.Equal(TemplateVersionStatus.Draft, first.Status);
    }

    [Fact]
    public void Publish_And_Rollback_Should_Maintain_Single_Published_Pointer_And_Emit_DomainEvents()
    {
        var template = new TemplateBuilder().At(BaseTime).Build();

        template.PublishVersion(1, expectedVersion: 1, BaseTime.AddMinutes(1));
        Assert.Equal(1, template.PublishedVersionNumber);
        Assert.Equal(2, template.Version);
        Assert.Equal(TemplateVersionStatus.Published, template.Versions.Single(v => v.VersionNumber == 1).Status);
        Assert.Contains(template.DomainEvents, e => e is TemplatePublishedDomainEvent ev && ev.VersionNumber == 1);

        var v2 = template.AddDraftVersion(
            new TemplateVersionCreationInput
            {
                Format = TemplateFormat.Html,
                StorageKey = "tenants/t1/templates/tpl1/v2.html",
                Sha256 = Sha256Hash.Create(new string('b', 64)),
                VariableSchemaJson = """{"type":"object","properties":{"title":{"type":"string"}}}""",
            },
            BaseTime.AddMinutes(2));

        Assert.Equal(2, v2.VersionNumber);
        Assert.Equal(3, template.Version);

        template.PublishVersion(2, expectedVersion: 3, BaseTime.AddMinutes(3));
        Assert.Equal(2, template.PublishedVersionNumber);
        Assert.Equal(TemplateVersionStatus.Archived, template.Versions.Single(v => v.VersionNumber == 1).Status);
        Assert.Equal(TemplateVersionStatus.Published, template.Versions.Single(v => v.VersionNumber == 2).Status);

        template.RollbackToVersion(1, expectedVersion: 4, BaseTime.AddMinutes(4));
        Assert.Equal(1, template.PublishedVersionNumber);
        Assert.Equal(TemplateVersionStatus.Published, template.Versions.Single(v => v.VersionNumber == 1).Status);
        Assert.Equal(TemplateVersionStatus.Archived, template.Versions.Single(v => v.VersionNumber == 2).Status);
    }

    [Fact]
    public void Update_With_Stale_ExpectedVersion_Should_Throw_ConcurrencyConflictException()
    {
        var template = new TemplateBuilder().At(BaseTime).Build();
        template.PublishVersion(1, expectedVersion: 1, BaseTime.AddMinutes(1));

        var ex = Assert.Throws<ConcurrencyVersionMismatchException>(() =>
            template.Update(
                new TemplateUpdateInput
                {
                    Name = "Stale Update",
                    ExpectedVersion = 1,
                },
                BaseTime.AddMinutes(2)));

        Assert.Equal(ErrorCodes.PreconditionFailed, ex.ErrorCode);
    }

    [Fact]
    public void Update_Published_Version_Should_Throw_BusinessRuleViolationException_Because_Published_Is_Immutable()
    {
        var template = new TemplateBuilder().At(BaseTime).Build();
        template.PublishVersion(1, expectedVersion: 1, BaseTime.AddMinutes(1));

        var ex = Assert.Throws<BusinessRuleViolationException>(() =>
            template.Update(
                new TemplateUpdateInput
                {
                    Name = "Invoice",
                    DraftVersionNumber = 1,
                    VariableSchemaJson = """{"type":"object"}""",
                    ExpectedVersion = 2,
                },
                BaseTime.AddMinutes(2)));

        Assert.Equal(ErrorCodes.ResourceConflict, ex.ErrorCode);
    }

    [Fact]
    public void Deactivate_Should_Clear_Published_Pointer_Archive_Version_And_Emit_Event()
    {
        var template = new TemplateBuilder().At(BaseTime).Build();
        template.PublishVersion(1, expectedVersion: 1, BaseTime.AddMinutes(1));
        template.ClearDomainEvents();

        template.Deactivate(BaseTime.AddMinutes(2));

        Assert.False(template.IsActive);
        Assert.Null(template.PublishedVersionNumber);
        Assert.Equal(TemplateVersionStatus.Archived, template.Versions.Single(v => v.VersionNumber == 1).Status);
        Assert.Contains(template.DomainEvents, e => e is TemplateDeactivatedDomainEvent);
    }

    [Theory]
    [InlineData("invalid_slug")]
    [InlineData("has space")]
    [InlineData("-leading-dash")]
    [InlineData("")]
    public void TemplateSlug_Create_Should_Reject_Invalid_Formats(string raw) =>
        Assert.Throws<DomainValidationException>(() => TemplateSlug.Create(raw));

    [Fact]
    public void TemplateSlug_Create_Should_Normalize_To_Lowercase() =>
        Assert.Equal("sales-report", TemplateSlug.Create("  SALES-REPORT ").Value);

    [Fact]
    public void RenderProfile_Validate_Should_Reject_Unsupported_PageSize_And_Negative_Margins()
    {
        Assert.Throws<DomainValidationException>(() => RenderProfile.Validate(new RenderProfile { PageSize = "Tabloid" }));
        Assert.Throws<DomainValidationException>(() => RenderProfile.Validate(new RenderProfile { MarginTopMm = -1 }));
    }
}

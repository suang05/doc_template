using System.Text;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.DownloadTemplateVersionSource;
using SmkDoc.Domain.Common.Exceptions;
using Xunit;

namespace SmkDoc.Tests.Unit.Authoring;

public sealed class DownloadTemplateVersionSourceQueryHandlerTests
{
    [Theory]
    [InlineData("Html", "text/html; charset=utf-8", "invoice-v2.html")]
    [InlineData("Docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "invoice-v2.docx")]
    [InlineData("Xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "invoice-v2.xlsx")]
    public async Task Handle_Should_Stream_Source_With_Expected_ContentType_And_FileName(
        string format,
        string expectedContentType,
        string expectedFileName)
    {
        var templateId = Guid.CreateVersion7();
        var readModel = Substitute.For<ITemplateReadModel>();
        var storage = Substitute.For<IStoragePort>();
        var expectedStream = new MemoryStream(Encoding.UTF8.GetBytes("<h1>Hello</h1>"));

        readModel.FindVersionSourceTargetAsync(templateId, 2, Arg.Any<CancellationToken>())
            .Returns(new TemplateVersionSourceTarget(
                "invoice",
                2,
                format,
                "tenants/t1/templates/tpl/v2/template.html",
                new string('a', 64)));
        storage.DownloadAsync("tenants/t1/templates/tpl/v2/template.html", Arg.Any<CancellationToken>())
            .Returns(expectedStream);

        var sut = new DownloadTemplateVersionSourceQueryHandler(readModel, storage);
        var result = await sut.Handle(new DownloadTemplateVersionSourceQuery(templateId, 2), CancellationToken.None);

        Assert.Same(expectedStream, result.Content);
        Assert.Equal(expectedContentType, result.ContentType);
        Assert.Equal(expectedFileName, result.FileName);
        Assert.Equal(new string('a', 64), result.Sha256Hex);
    }

    [Fact]
    public async Task Handle_Should_Throw_NotFoundException_When_Version_Or_Template_Missing()
    {
        var templateId = Guid.CreateVersion7();
        var readModel = Substitute.For<ITemplateReadModel>();
        var storage = Substitute.For<IStoragePort>();
        readModel.FindVersionSourceTargetAsync(templateId, 99, Arg.Any<CancellationToken>())
            .Returns((TemplateVersionSourceTarget?)null);

        var sut = new DownloadTemplateVersionSourceQueryHandler(readModel, storage);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            sut.Handle(new DownloadTemplateVersionSourceQuery(templateId, 99), CancellationToken.None));
    }
}

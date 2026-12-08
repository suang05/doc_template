using System.Data.Common;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.CommitStagedTemplate;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.ExternalData;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;
using Xunit;

namespace SmkDoc.Tests.Unit.Hardening;

public sealed class Phase5CHardeningUnitTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GotenbergPdfRenderer_RenderHtmlToPdfAsync_SendsMultipartParametersAndRewindsStream()
    {
        string? capturedPath = null;
        string? capturedBody = null;
        using var stubHandler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedPath = req.RequestUri?.AbsolutePath;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent("%PDF-1.7\n"u8.ToArray()),
            };
        });
        using var client = new HttpClient(stubHandler) { BaseAddress = new Uri("http://gotenberg.local:3000") };
        var renderer = new GotenbergPdfRenderer(
            client,
            new LocalFontCache(Substitute.For<IStoragePort>()),
            NullLogger<GotenbergPdfRenderer>.Instance);

        await using var htmlStream = new MemoryStream(Encoding.UTF8.GetBytes("<h1>สวัสดี</h1>"));
        htmlStream.Position = htmlStream.Length; // Deliberately at EOF to verify rewind

        await using var pdfStream = await renderer.RenderHtmlToPdfAsync(
            new HtmlPdfRenderRequest
            {
                HtmlStream = htmlStream,
                Profile = new RenderProfileDto
                {
                    PageSize = "A4",
                    Orientation = "Landscape",
                    HeaderHtml = "<div>Header</div>",
                    FooterHtml = "<div>Footer</div>",
                },
                TenantFonts = [],
            },
            CancellationToken.None);

        using var reader = new StreamReader(pdfStream, Encoding.ASCII);
        var pdfHeader = await reader.ReadToEndAsync();

        Assert.Equal("/forms/chromium/convert/html", capturedPath);
        Assert.Equal("%PDF-1.7\n", pdfHeader);
        Assert.Contains("index.html", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("header.html", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("footer.html", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("paperWidth", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("landscape", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("true", capturedBody!, StringComparison.Ordinal);
        Assert.Contains("<h1>สวัสดี</h1>", capturedBody!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GotenbergPdfRenderer_ConvertOfficeToPdfAsync_MapsPollyFaultsTo503And504()
    {
        using var timeoutHandler = new StubHttpMessageHandler((_, _) => throw new TimeoutRejectedException("timed out"));
        using var timeoutClient = new HttpClient(timeoutHandler) { BaseAddress = new Uri("http://gotenberg.local:3000") };
        var timeoutRenderer = new GotenbergPdfRenderer(
            timeoutClient,
            new LocalFontCache(Substitute.For<IStoragePort>()),
            NullLogger<GotenbergPdfRenderer>.Instance);

        await using var officeStream = new MemoryStream("docx-bytes"u8.ToArray());
        await Assert.ThrowsAsync<TimeoutException>(() => timeoutRenderer.ConvertOfficeToPdfAsync(
            new OfficePdfConvertRequest { OfficeDocumentStream = officeStream, SourceFileName = "doc.docx" },
            CancellationToken.None));

        using var circuitHandler = new StubHttpMessageHandler((_, _) => throw new BrokenCircuitException("open"));
        using var circuitClient = new HttpClient(circuitHandler) { BaseAddress = new Uri("http://gotenberg.local:3000") };
        var circuitRenderer = new GotenbergPdfRenderer(
            circuitClient,
            new LocalFontCache(Substitute.For<IStoragePort>()),
            NullLogger<GotenbergPdfRenderer>.Instance);

        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => circuitRenderer.ConvertOfficeToPdfAsync(
            new OfficePdfConvertRequest { OfficeDocumentStream = officeStream, SourceFileName = "doc.docx" },
            CancellationToken.None));
        Assert.Equal(ErrorCodes.RenderEngineUnavailable, ex.ErrorCode);

        using var bulkheadHandler = new StubHttpMessageHandler((_, _) => throw new RateLimiterRejectedException("full"));
        using var bulkheadClient = new HttpClient(bulkheadHandler) { BaseAddress = new Uri("http://gotenberg.local:3000") };
        var bulkheadRenderer = new GotenbergPdfRenderer(
            bulkheadClient,
            new LocalFontCache(Substitute.For<IStoragePort>()),
            NullLogger<GotenbergPdfRenderer>.Instance);

        var bulkheadEx = await Assert.ThrowsAsync<ExternalServiceException>(() => bulkheadRenderer.ConvertOfficeToPdfAsync(
            new OfficePdfConvertRequest { OfficeDocumentStream = officeStream, SourceFileName = "doc.docx" },
            CancellationToken.None));
        Assert.Equal(ErrorCodes.RenderEngineUnavailable, bulkheadEx.ErrorCode);
    }

    [Fact]
    public void ProblemDetailsWriter_MissingRequiredProperties_Returns422WithRfc6901Pointers()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/v1/auth/login";
        var modelState = new ModelStateDictionary();
        modelState.AddModelError(
            "$",
            "JSON deserialization for type 'LoginRequest' was missing required properties including: 'email', 'password'.");
        modelState.AddModelError("request", "The request field is required.");

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor(), modelState);
        var result = Assert.IsType<ObjectResult>(ProblemDetailsWriter.CreateModelStateProblemResult(actionContext));

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, result.StatusCode);
        Assert.Contains("application/problem+json", result.ContentTypes);

        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal("VALIDATION_FAILED", problem.Extensions["errorCode"]);
        var json = JsonSerializer.Serialize(problem.Extensions["errors"]);
        Assert.Contains("/email", json, StringComparison.Ordinal);
        Assert.Contains("/password", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("items[0].documentRef", "/items/0/documentRef")]
    [InlineData("$.Customer.Addresses[2].ZipCode", "/customer/addresses/2/zipCode")]
    [InlineData("$", "/")]
    [InlineData("", "/")]
    public void ProblemDetailsWriter_ToJsonPointer_ConvertsArrayIndexersPerRfc6901(string key, string expected)
    {
        Assert.Equal(expected, ProblemDetailsWriter.ToJsonPointer(key));
    }

    [Fact]
    public async Task GlobalExceptionHandler_InvalidDataException_MapsMultipartSizeExceededTo413AndMalformedTo400()
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);

        var tooLargeCtx = new DefaultHttpContext();
        tooLargeCtx.Request.Path = "/api/v1/templates/stage";
        tooLargeCtx.Response.Body = new MemoryStream();
        await handler.TryHandleAsync(
            tooLargeCtx,
            new InvalidDataException("Multipart body length limit 22020096 exceeded."),
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, tooLargeCtx.Response.StatusCode);
        tooLargeCtx.Response.Body.Position = 0;
        using var tooLargeDoc = await JsonDocument.ParseAsync(tooLargeCtx.Response.Body);
        Assert.Equal("PAYLOAD_TOO_LARGE", tooLargeDoc.RootElement.GetProperty("errorCode").GetString());

        var malformedCtx = new DefaultHttpContext();
        malformedCtx.Request.Path = "/api/v1/templates/stage";
        malformedCtx.Response.Body = new MemoryStream();
        await handler.TryHandleAsync(
            malformedCtx,
            new InvalidDataException("Unexpected end of Stream, the content may have already been read."),
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status400BadRequest, malformedCtx.Response.StatusCode);
        malformedCtx.Response.Body.Position = 0;
        using var malformedDoc = await JsonDocument.ParseAsync(malformedCtx.Response.Body);
        Assert.Equal("MALFORMED_REQUEST", malformedDoc.RootElement.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task DatasetExecutionAdapter_TranslatesExternalDbExceptionsTo503And504WithSocketRetry()
    {
        var input = new SqlQueryExecutionInput
        {
            PlainConnectionString = "Host=db.example.local;Database=test",
            Endpoint = new ValidatedEndpoint("db.example.local", IPAddress.Loopback, 5432),
            Sql = "SELECT 1",
            Parameters = new Dictionary<string, object?>(),
            MaxRows = 100,
        };

        // 1. Transient socket reset retries once and succeeds
        var retryStrategy = Substitute.For<ISqlDriverStrategy>();
        var attempts = 0;
        retryStrategy.ExecuteReadOnlyAsync(input, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                attempts++;
                if (attempts == 1)
                {
                    throw new IOException("Socket reset by peer", new SocketException((int)SocketError.ConnectionReset));
                }

                return Task.FromResult(new DatasetExecutionResult([]));
            });

        var result = await DatasetExecutionAdapter.ExecuteWithFaultTranslationAsync(
            DatabaseProvider.PostgreSql, retryStrategy, input, CancellationToken.None);
        Assert.Equal(2, attempts);
        Assert.Empty(result.Rows);

        // 2. Non-timeout external DbException maps to ExternalServiceException (503)
        var dbFailStrategy = Substitute.For<ISqlDriverStrategy>();
        dbFailStrategy.ExecuteReadOnlyAsync(input, Arg.Any<CancellationToken>())
            .Returns<Task<DatasetExecutionResult>>(_ => throw new FakeDbException("authentication failed for user", "28P01"));

        var svcEx = await Assert.ThrowsAsync<ExternalServiceException>(() =>
            DatasetExecutionAdapter.ExecuteWithFaultTranslationAsync(
                DatabaseProvider.PostgreSql, dbFailStrategy, input, CancellationToken.None));
        Assert.Equal(ErrorCodes.ExternalServiceUnavailable, svcEx.ErrorCode);

        // 3. Timeout DbException (SQLSTATE 57014) maps to TimeoutException (504)
        var timeoutStrategy = Substitute.For<ISqlDriverStrategy>();
        timeoutStrategy.ExecuteReadOnlyAsync(input, Arg.Any<CancellationToken>())
            .Returns<Task<DatasetExecutionResult>>(_ => throw new FakeDbException("canceling statement due to statement timeout", "57014"));

        await Assert.ThrowsAsync<TimeoutException>(() =>
            DatasetExecutionAdapter.ExecuteWithFaultTranslationAsync(
                DatabaseProvider.PostgreSql, timeoutStrategy, input, CancellationToken.None));
    }

    [Fact]
    public async Task CommitStagedTemplate_DeactivatedTemplate_FailsFastBeforePromotingMinioObject()
    {
        var tenantId = TenantId.New();
        var template = Template.CreateWithId(
            TemplateId.New(),
            new TemplateCreationInput
            {
                TenantId = tenantId,
                Slug = TemplateSlug.Create("deactivated-tpl"),
                Name = "Deactivated Template",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = "tenants/t/templates/a/v1/template.html",
                    Sha256 = Sha256Hash.Create(new string('1', 64)),
                    VariableSchemaJson = "{}",
                },
            },
            FixedTime);
        template.Deactivate(FixedTime.AddMinutes(1));

        var stagedId = Guid.CreateVersion7();
        var tenantCtx = Substitute.For<ITenantContext>();
        tenantCtx.GetRequiredTenantId().Returns(tenantId);
        var repo = Substitute.For<ITemplateRepository>();
        repo.FindByIdWithVersionsAsync(template.Id, Arg.Any<CancellationToken>()).Returns(template);
        var policy = Substitute.For<ITemplateAuthoringPolicy>();
        var ingestor = Substitute.For<ITemplateAssetIngestor>();
        ingestor.GetStagedAsync(tenantId.Value, stagedId, Arg.Any<CancellationToken>()).Returns(new StagedTemplateRecord
        {
            StagedId = stagedId,
            TenantId = tenantId.Value,
            FileName = "v2.html",
            FileExtension = ".html",
            ContentType = "text/html",
            Format = "Html",
            TempStorageKey = "staging/stg-1",
            FileSizeBytes = 100,
            Sha256Hex = new string('2', 64),
            DiscoveredVariables = [],
            SuggestedVariableSchema = "{}",
            CreatedAt = FixedTime,
            ExpiresAt = FixedTime.AddHours(1),
        });
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new CommitStagedTemplateCommandHandler(tenantCtx, repo, policy, ingestor, uow);

        var ex = await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
            handler.Handle(
                new CommitStagedTemplateCommand
                {
                    StagedId = stagedId,
                    TargetTemplateId = template.Id.Value,
                },
                CancellationToken.None));

        Assert.Equal(ErrorCodes.TemplateInactive, ex.ErrorCode);
        await ingestor.DidNotReceiveWithAnyArgs().PromoteStagedAsync(default!, default, default, default);
    }

    [Fact]
    public async Task XlsxRenderEngine_NonSeekableDestinationStream_RendersWithoutThrowing()
    {
        await using var templateStream = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Sheet1");
            ws.Cell(1, 1).Value = "Hello {{ name }}";
            wb.SaveAs(templateStream);
        }

        templateStream.Position = 0;
        await using var backing = new MemoryStream();
        await using var nonSeekable = new NonSeekableWriteStream(backing);

        var engine = new XlsxRenderEngine();
        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                OutputFormat = OutputFormat.Xlsx,
                BoundData = new BoundDataContext
                {
                    RootVariables = new Dictionary<string, object?> { ["name"] = "World" },
                    Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(),
                    StrictVariables = false,
                },
                EffectiveProfile = new RenderProfileDto(),
                TenantFonts = [],
            },
            nonSeekable,
            CancellationToken.None);

        Assert.True(backing.Length > 0);
        backing.Position = 0;
        using var rendered = new XLWorkbook(backing);
        Assert.Equal("Hello World", rendered.Worksheet(1).Cell(1, 1).GetString());
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    private sealed class FakeDbException(string message, string? sqlState) : DbException(message)
    {
        public override string? SqlState => sqlState;
    }

    private sealed class NonSeekableWriteStream(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }
}

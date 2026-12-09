using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Storage;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class GotenbergPdfRenderer(
    HttpClient httpClient,
    LocalFontCache localFontCache,
    ILogger<GotenbergPdfRenderer> logger) : IPdfRenderer
{
    private const int CopyBufferSize = 65_536;
    private const decimal MmPerInch = 25.4m;
    private const string MultipartFilesField = "files";

    public async Task<Stream> RenderHtmlToPdfAsync(HtmlPdfRenderRequest request, CancellationToken ct)
    {
        var cachedFonts = new List<(string FileName, string LocalPath)>(request.TenantFonts.Count);
        foreach (var font in request.TenantFonts)
        {
            var localPath = await localFontCache.EnsureLocalFileAsync(font.StorageKey, font.Sha256Hex, font.FileExt, ct);
            var safeName = $"{font.Sha256Hex}.{font.FileExt.TrimStart('.').ToLowerInvariant()}";
            cachedFonts.Add((safeName, localPath));
        }

        if (request.HtmlStream.CanSeek)
        {
            request.HtmlStream.Position = 0;
        }

        var ownedDisposables = new List<IDisposable>();
        var openFontStreams = new List<FileStream>(cachedFonts.Count);
        try
        {
            using var form = new MultipartFormDataContent();
            AddPart(form, ownedDisposables, RewindingStreamContent.Create(request.HtmlStream, "text/html"), MultipartFilesField, "index.html");
            AddOptionalHeaderFooter(form, ownedDisposables, request.Profile);
            AddChromiumPageParameters(form, ownedDisposables, request.Profile);

            foreach (var (fileName, localPath) in cachedFonts)
            {
                var fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBufferSize, useAsync: true);
                openFontStreams.Add(fs);
                AddPart(form, ownedDisposables, RewindingStreamContent.Create(fs, "application/octet-stream"), MultipartFilesField, fileName);
            }

            return await SendGotenbergRequestAsync("/forms/chromium/convert/html", form, ct);
        }
        finally
        {
            foreach (var d in ownedDisposables)
            {
                d.Dispose();
            }

            foreach (var fs in openFontStreams)
            {
                await fs.DisposeAsync();
            }
        }
    }

    public async Task<Stream> ConvertOfficeToPdfAsync(OfficePdfConvertRequest request, CancellationToken ct)
    {
        if (request.OfficeDocumentStream.CanSeek)
        {
            request.OfficeDocumentStream.Position = 0;
        }

        using var form = new MultipartFormDataContent();
        using var filePart = RewindingStreamContent.Create(request.OfficeDocumentStream, "application/octet-stream");
        form.Add(filePart, MultipartFilesField, request.SourceFileName);

        return await SendGotenbergRequestAsync("/forms/libreoffice/convert", form, ct);
    }

    private async Task<Stream> SendGotenbergRequestAsync(string endpoint, MultipartFormDataContent form, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = form };
        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (TimeoutRejectedException ex)
        {
            throw new TimeoutException("Gotenberg rendering request timed out.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Gotenberg rendering request timed out.", ex);
        }
        catch (BrokenCircuitException ex)
        {
            throw new ExternalServiceException("Gotenberg rendering circuit breaker is open.", ex, ErrorCodes.RenderEngineUnavailable);
        }
        catch (RateLimiterRejectedException ex)
        {
            throw new ExternalServiceException("Gotenberg rendering concurrency limit reached.", ex, ErrorCodes.RenderEngineUnavailable);
        }
        catch (HttpRequestException ex)
        {
            throw new ExternalServiceException("Gotenberg rendering engine is unavailable.", ex, ErrorCodes.RenderEngineUnavailable);
        }

        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            response.Dispose();
            RenderingLogEvents.GotenbergFailed(logger, status, endpoint);
            throw new ExternalServiceException(
                $"Gotenberg conversion failed with status {status}.",
                innerException: null,
                errorCode: ErrorCodes.RenderEngineUnavailable);
        }

        var responseStream = await response.Content.ReadAsStreamAsync(ct);
        return new ResponseDisposingStream(responseStream, response);
    }

    private static void AddPart(
        MultipartFormDataContent form,
        List<IDisposable> ownedDisposables,
        HttpContent content,
        string name,
        string? fileName = null)
    {
        ownedDisposables.Add(content);
        if (fileName is null)
        {
            form.Add(content, name);
        }
        else
        {
            form.Add(content, name, fileName);
        }
    }

    private static void AddOptionalHeaderFooter(
        MultipartFormDataContent form,
        List<IDisposable> ownedDisposables,
        RenderProfileDto profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.HeaderHtml))
        {
            AddPart(form, ownedDisposables, new StringContent(ThaiTextNormalizer.NormalizeToNfc(profile.HeaderHtml), Encoding.UTF8, "text/html"), MultipartFilesField, "header.html");
        }

        if (!string.IsNullOrWhiteSpace(profile.FooterHtml))
        {
            AddPart(form, ownedDisposables, new StringContent(ThaiTextNormalizer.NormalizeToNfc(profile.FooterHtml), Encoding.UTF8, "text/html"), MultipartFilesField, "footer.html");
        }
    }

    private static void AddChromiumPageParameters(
        MultipartFormDataContent form,
        List<IDisposable> ownedDisposables,
        RenderProfileDto profile)
    {
        var (widthMm, heightMm) = ResolvePaperDimensionsMm(profile);
        AddPart(form, ownedDisposables, new StringContent(ToInches(widthMm)), "paperWidth");
        AddPart(form, ownedDisposables, new StringContent(ToInches(heightMm)), "paperHeight");
        AddPart(form, ownedDisposables, new StringContent(ToInches(profile.MarginTopMm)), "marginTop");
        AddPart(form, ownedDisposables, new StringContent(ToInches(profile.MarginRightMm)), "marginRight");
        AddPart(form, ownedDisposables, new StringContent(ToInches(profile.MarginBottomMm)), "marginBottom");
        AddPart(form, ownedDisposables, new StringContent(ToInches(profile.MarginLeftMm)), "marginLeft");
        AddPart(form, ownedDisposables, new StringContent(string.Equals(profile.Orientation, "Landscape", StringComparison.OrdinalIgnoreCase) ? "true" : "false"), "landscape");
        AddPart(form, ownedDisposables, new StringContent("true"), "printBackground");
        AddPart(form, ownedDisposables, new StringContent("true"), "preferCssPageSize");
    }

    private static (decimal WidthMm, decimal HeightMm) ResolvePaperDimensionsMm(RenderProfileDto profile) =>
        profile.PageSize.Trim().ToUpperInvariant() switch
        {
            "A3" => (297.0m, 420.0m),
            "LETTER" => (215.9m, 279.4m),
            "LEGAL" => (215.9m, 355.6m),
            "CUSTOMMM" when profile.CustomWidthMm is > 0m && profile.CustomHeightMm is > 0m =>
                (profile.CustomWidthMm.Value, profile.CustomHeightMm.Value),
            _ => (210.0m, 297.0m),
        };

    private static string ToInches(decimal millimeters) =>
        (millimeters / MmPerInch).ToString("0.####", CultureInfo.InvariantCulture);
}

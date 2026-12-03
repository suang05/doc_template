using System.Net;

namespace SmkDoc.Infrastructure.Rendering;

internal sealed class RewindingStreamContent(Stream source) : HttpContent
{
    private const int CopyBufferSize = 65_536;

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        if (source.CanSeek)
        {
            source.Position = 0;
        }

        await source.CopyToAsync(stream, CopyBufferSize, cancellationToken);
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override bool TryComputeLength(out long length)
    {
        if (source.CanSeek)
        {
            length = source.Length;
            return true;
        }

        length = 0;
        return false;
    }

    internal static RewindingStreamContent Create(Stream source, string mediaType)
    {
        var content = new RewindingStreamContent(source);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        return content;
    }
}

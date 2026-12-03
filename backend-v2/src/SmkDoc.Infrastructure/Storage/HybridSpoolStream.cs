using System.Buffers;
using System.Security.Cryptography;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Storage;

public sealed class HybridSpoolStream : Stream
{
    public const int MemoryThresholdBytes = 65_536;
    private const int CopyBufferSize = 65_536;

    private byte[]? _memoryBuffer;
    private int _memoryLength;
    private int _memoryPosition;
    private FileStream? _diskStream;
    private bool _disposed;

    public HybridSpoolStream()
    {
        _memoryBuffer = ArrayPool<byte>.Shared.Rent(MemoryThresholdBytes);
    }

    public bool IsSpilledToDisk => _diskStream is not null;

    public string Sha256Hex { get; private set; } = string.Empty;

    public override bool CanRead => !_disposed;

    public override bool CanSeek => !_disposed;

    public override bool CanWrite => !_disposed;

    public override long Length => _diskStream?.Length ?? _memoryLength;

    public override long Position
    {
        get => _diskStream?.Position ?? _memoryPosition;
        set => Seek(value, SeekOrigin.Begin);
    }

    public async Task CopyFromAsync(Stream source, long maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long totalRead = 0;

        try
        {
            while (true)
            {
                var read = await source.ReadAsync(buffer.AsMemory(0, CopyBufferSize), ct);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
                if (totalRead > maxBytes)
                {
                    throw new DomainValidationException(
                        $"Uploaded file exceeds the maximum allowed size of {maxBytes} bytes.",
                        ErrorCodes.PayloadTooLarge);
                }

                hasher.AppendData(buffer, 0, read);
                await WriteAsync(buffer.AsMemory(0, read), ct);
            }

            Sha256Hex = Convert.ToHexStringLower(hasher.GetCurrentHash());
            Rewind();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public void Rewind() => Seek(0, SeekOrigin.Begin);

    public async Task<string> ComputeSha256Async(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Rewind();
        var hash = await SHA256.HashDataAsync(this, ct);
        Sha256Hex = Convert.ToHexStringLower(hash);
        Rewind();
        return Sha256Hex;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            return _diskStream.Read(buffer, offset, count);
        }

        var available = _memoryLength - _memoryPosition;
        var toCopy = Math.Min(count, available);
        if (toCopy <= 0)
        {
            return 0;
        }

        Buffer.BlockCopy(_memoryBuffer!, _memoryPosition, buffer, offset, toCopy);
        _memoryPosition += toCopy;
        return toCopy;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            return _diskStream.ReadAsync(buffer, cancellationToken);
        }

        var available = _memoryLength - _memoryPosition;
        var toCopy = Math.Min(buffer.Length, available);
        if (toCopy <= 0)
        {
            return ValueTask.FromResult(0);
        }

        _memoryBuffer.AsSpan(_memoryPosition, toCopy).CopyTo(buffer.Span);
        _memoryPosition += toCopy;
        return ValueTask.FromResult(toCopy);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            _diskStream.Write(buffer, offset, count);
            return;
        }

        if (_memoryPosition + count > MemoryThresholdBytes)
        {
            SpillToDisk();
            _diskStream!.Write(buffer, offset, count);
            return;
        }

        Buffer.BlockCopy(buffer, offset, _memoryBuffer!, _memoryPosition, count);
        _memoryPosition += count;
        if (_memoryPosition > _memoryLength)
        {
            _memoryLength = _memoryPosition;
        }
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            await _diskStream.WriteAsync(buffer, cancellationToken);
            return;
        }

        if (_memoryPosition + buffer.Length > MemoryThresholdBytes)
        {
            SpillToDisk();
            await _diskStream!.WriteAsync(buffer, cancellationToken);
            return;
        }

        buffer.Span.CopyTo(_memoryBuffer.AsSpan(_memoryPosition));
        _memoryPosition += buffer.Length;
        if (_memoryPosition > _memoryLength)
        {
            _memoryLength = _memoryPosition;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            return _diskStream.Seek(offset, origin);
        }

        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _memoryPosition + offset,
            SeekOrigin.End => _memoryLength + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        if (target < 0)
        {
            throw new IOException("Cannot seek before the beginning of the stream.");
        }

        _memoryPosition = (int)target;
        return _memoryPosition;
    }

    public override void SetLength(long value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_diskStream is not null)
        {
            _diskStream.SetLength(value);
            return;
        }

        if (value > MemoryThresholdBytes)
        {
            SpillToDisk();
            _diskStream!.SetLength(value);
            return;
        }

        _memoryLength = (int)value;
        if (_memoryPosition > _memoryLength)
        {
            _memoryPosition = _memoryLength;
        }
    }

    public override void Flush() => _diskStream?.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) =>
        _diskStream?.FlushAsync(cancellationToken) ?? Task.CompletedTask;

    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _disposed = true;
            _diskStream?.Dispose();
            _diskStream = null;

            if (_memoryBuffer is not null)
            {
                ArrayPool<byte>.Shared.Return(_memoryBuffer);
                _memoryBuffer = null;
            }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (_diskStream is not null)
            {
                await _diskStream.DisposeAsync();
                _diskStream = null;
            }

            if (_memoryBuffer is not null)
            {
                ArrayPool<byte>.Shared.Return(_memoryBuffer);
                _memoryBuffer = null;
            }
        }

        await base.DisposeAsync();
    }

    private void SpillToDisk()
    {
        var tempFilePath = Path.Combine(Path.GetTempPath(), $"smk-spool-{Guid.CreateVersion7():N}.tmp");
        _diskStream = new FileStream(
            tempFilePath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            CopyBufferSize,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);

        if (_memoryLength > 0 && _memoryBuffer is not null)
        {
            _diskStream.Write(_memoryBuffer, 0, _memoryLength);
            _diskStream.Seek(_memoryPosition, SeekOrigin.Begin);
        }

        if (_memoryBuffer is not null)
        {
            ArrayPool<byte>.Shared.Return(_memoryBuffer);
            _memoryBuffer = null;
        }
    }
}

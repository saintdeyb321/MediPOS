using System.Security.Cryptography;
using MediPOS.Application.Errors;

namespace MediPOS.Application.Modules.TenancyLicensing;

// Non-seekable ZIP output with asynchronous backpressure. At most one chunk is submitted at a time.
internal sealed class TenantExportPartStream(Func<int, byte[], CancellationToken, Task> persist) : Stream
{
    // ZipArchiveEntry emits its closing descriptor synchronously, even for async entry writes.
    private const int MetadataReserve = 128 * 1024;
    private readonly byte[] _buffer = new byte[TenantExportParts.PartBytes + MetadataReserve];
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly List<ExportPart> _parts = [];
    private int _used;
    private long _length;
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length > _buffer.Length - _used)
            throw new InvalidOperationException("ZIP synchronous metadata exceeded the reserved buffer.");
        Account(buffer);
        buffer.CopyTo(_buffer.AsSpan(_used));
        _used += buffer.Length;
    }
    public override void Flush() { }
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Account(buffer.Span);
        await PersistFullPartsAsync(cancellationToken).ConfigureAwait(false);
        while (!buffer.IsEmpty)
        {
            var length = Math.Min(TenantExportParts.PartBytes - _used, buffer.Length);
            buffer[..length].CopyTo(_buffer.AsMemory(_used));
            _used += length;
            buffer = buffer[length..];
            await PersistFullPartsAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal async Task<ExportPartManifest> FinishAsync(DateTimeOffset expiresAt, CancellationToken token)
    {
        await PersistFullPartsAsync(token).ConfigureAwait(false);
        if (_used != 0) await PersistAsync(_used, token).ConfigureAwait(false);
        return new(1, expiresAt, _length, Convert.ToHexString(_hash.GetHashAndReset()), _parts.ToArray());
    }

    private void Account(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > (long)TenantExportParts.MaxParts * TenantExportParts.PartBytes - _length)
            throw new ApplicationErrorException(new("export.too_large", ErrorCategory.Validation, "The multipart export exceeds its size limit."));
        _length += bytes.Length;
        _hash.AppendData(bytes);
    }

    private Task PersistFullPartsAsync(CancellationToken token) =>
        _used >= TenantExportParts.PartBytes ? PersistAsync(TenantExportParts.PartBytes, token) : Task.CompletedTask;

    private async Task PersistAsync(int length, CancellationToken token)
    {
        var bytes = _buffer.AsSpan(0, length).ToArray();
        var part = new ExportPart(_parts.Count + 1, bytes.Length, TenantExportParts.Digest(bytes));
        await persist(part.Number, bytes, token).ConfigureAwait(false);
        _parts.Add(part);
        _used -= length;
        _buffer.AsSpan(length, _used).CopyTo(_buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hash.Dispose();
        base.Dispose(disposing);
    }
}

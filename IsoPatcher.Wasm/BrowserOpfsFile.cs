using System;
using System.Buffers;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using RarcTools.Storage;

namespace RarcTools.Browser;

// Note: This file should be included in the browser host (AllowUnsafeBlocks=true), not sure if it would be needed for a desktop app.
[SupportedOSPlatform("browser")]
public sealed partial class BrowserOpfsFile : IOpfsFile
{
    private readonly int id;
    private bool closed;
    public bool Writable { get; }

    public BrowserOpfsFile(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
        this.id = id;
        // Claims enforce one managed owner per handle.
        Writable = Claim(id);
    }

    private void Open()
    {
        ObjectDisposedException.ThrowIf(closed, this);
    }

    public long Length
    {
        get
        {
            Open();
            return checked((long)GetSize(id));
        }
    }

    public int ReadAt(long offset, Span<byte> destination)
    {
        Open();
        return Read(id, offset, destination);
    }

    public int WriteAt(long offset, ReadOnlySpan<byte> source)
    {
        Open();
        if (!Writable)
        {
            throw new NotSupportedException("Read-only source.");
        }
        // ReadOnlySpan is not a supported JS marshal type; bounded pooled copy.
        int count = Math.Min(source.Length, OpfsStream.TransferSize);
        if (count == 0)
        {
            return 0;
        }
        byte[] temp = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            source[..count].CopyTo(temp);
            return Write(id, offset, temp.AsSpan(0, count));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(temp);
        }
    }

    public void SetLength(long length)
    {
        Open();
        if (!Writable)
        {
            throw new NotSupportedException();
        }
        Truncate(id, length);
    }

    public void Flush()
    {
        Open();
        if (Writable)
        {
            FlushHandle(id);
        }
    }

    public void Dispose()
    {
        if (closed)
        {
            return;
        }
        closed = true;
        Close(id);
    }

    [JSImport("claim", "tp-opfs")]
    private static partial bool Claim(int id);

    [JSImport("size", "tp-opfs")]
    private static partial double GetSize(int id);

    [JSImport("read", "tp-opfs")]
    private static partial int Read(
        int id,
        double offset,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> destination
    );

    [JSImport("write", "tp-opfs")]
    private static partial int Write(
        int id,
        double offset,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> source
    );

    [JSImport("truncate", "tp-opfs")]
    private static partial void Truncate(int id, double length);

    [JSImport("flush", "tp-opfs")]
    private static partial void FlushHandle(int id);

    [JSImport("close", "tp-opfs")]
    private static partial void Close(int id);
}

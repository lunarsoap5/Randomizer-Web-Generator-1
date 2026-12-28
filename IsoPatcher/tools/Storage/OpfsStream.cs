namespace RarcTools.Storage;

/// <summary>Exclusive positional storage, owned by one stream. Implementations must zero-fill
/// growth, return actual transfer counts, and never retain a span after returning.</summary>
public interface IOpfsFile : IDisposable
{
    bool Writable { get; }
    long Length { get; }
    int ReadAt(long offset, Span<byte> destination);
    int WriteAt(long offset, ReadOnlySpan<byte> source);
    void SetLength(long length);
    void Flush();
}

/// <summary>Bounded, synchronous, seekable adapter for a worker-local OPFS handle.
/// Single owner, no concurrent calls. Any backend failure poisons the stream; discard the job.</summary>
public sealed class OpfsStream : Stream
{
    public const int TransferSize = 1024 * 1024;
    public const long MaxOffset = 9007199254740991L; // exact JS Number integer
    private readonly IOpfsFile file;
    private readonly bool writable;
    private bool disposed,
        faulted;
    private long position;

    public OpfsStream(IOpfsFile file)
    {
        this.file = file ?? throw new ArgumentNullException(nameof(file));
        writable = file.Writable;
    }

    private void Open()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (faulted)
            throw new IOException("OPFS stream faulted; discard this working job.");
    }

    private void Writable()
    {
        Open();
        if (!writable)
            throw new NotSupportedException("Read-only source.");
    }

    private static long Valid(long n)
    {
        return n >= 0 && n <= MaxOffset ? n : throw new ArgumentOutOfRangeException(nameof(n));
    }

    public override bool CanRead
    {
        get { return !disposed && !faulted; }
    }
    public override bool CanSeek
    {
        get { return CanRead; }
    }
    public override bool CanWrite
    {
        get { return CanRead && writable; }
    }
    public override long Length
    {
        get
        {
            Open();
            try
            {
                return Valid(file.Length);
            }
            catch
            {
                faulted = true;
                throw;
            }
        }
    }
    public override long Position
    {
        get
        {
            Open();
            return position;
        }
        set
        {
            Open();
            position = Valid(value);
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Open();
        long start;
        switch (origin)
        {
            case SeekOrigin.Begin:
                start = 0;
                break;
            case SeekOrigin.Current:
                start = position;
                break;
            case SeekOrigin.End:
                start = Length;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(origin));
        }
        long next;
        try
        {
            next = checked(start + offset);
        }
        catch (OverflowException e)
        {
            throw new IOException("Seek overflow.", e);
        }
        if (next < 0 || next > MaxOffset)
            throw new IOException("Seek outside supported range.");
        return position = next;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        Open();
        if (buffer.IsEmpty)
            return 0;
        int requested = (int)Math.Min(Math.Min(buffer.Length, TransferSize), MaxOffset - position);
        if (requested == 0)
            return 0;
        try
        {
            int n = file.ReadAt(position, buffer[..requested]);
            if (n < 0 || n > requested || (n == 0 && position < file.Length))
                throw new IOException("Invalid or stalled OPFS read.");
            position += n;
            return n;
        }
        catch
        {
            faulted = true;
            throw;
        }
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Writable();
        Valid(checked(position + buffer.Length));
        try
        {
            while (!buffer.IsEmpty)
            {
                int requested = Math.Min(buffer.Length, TransferSize);
                int n = file.WriteAt(position, buffer[..requested]);
                if (n <= 0 || n > requested)
                    throw new IOException("Invalid or stalled OPFS write.");
                position += n;
                buffer = buffer[n..];
            }
        }
        catch
        {
            faulted = true;
            throw;
        }
    }

    public override void SetLength(long value)
    {
        Writable();
        Valid(value);
        try
        {
            file.SetLength(value);
            if (position > value)
                position = value;
        }
        catch
        {
            faulted = true;
            throw;
        }
    }

    public override void Flush()
    {
        Open();
        if (!writable)
            return;
        try
        {
            file.Flush();
        }
        catch
        {
            faulted = true;
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            try
            {
                file.Dispose();
            }
            finally
            {
                base.Dispose(disposing);
            }
        }
        else
            base.Dispose(disposing);
    }
}

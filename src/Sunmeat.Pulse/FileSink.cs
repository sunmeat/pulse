using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Sunmeat.Pulse;

internal sealed class FileSink : IPulseSink
{
    private readonly PulseFileFormat format;
    private readonly PulseFileOptions options;
    private readonly string path;
    private readonly string directory;
    private readonly string stem;
    private readonly string extension;
    private readonly string startupPeriod = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmssfffffff", CultureInfo.InvariantCulture);
    private readonly bool rolling;
    private readonly Regex owned;
    private FileStream? stream;
    private string? active;
    private string? period;
    private bool dirty;

    public FileSink(string path, PulseFileFormat format, PulseFileOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Enum.IsDefined(format) || !Enum.IsDefined(options.Rolling) || options.MaxFileSize is < 1 ||
            options.MaxFileCount is < 1 || options.MaxStorageBytes is < 1 || options.RetentionDays is < 0 or > 36_500)
            throw new ArgumentException("Invalid file destination options.");
        options.Export.Validate();
        this.options = options.Freeze();
        this.format = format;
        directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        extension = Path.GetExtension(path);
        stem = Path.GetFileNameWithoutExtension(path) + (options.UseProcessId ? $"-{Environment.ProcessId}" : "");
        this.path = Path.Combine(directory, stem + extension);
        rolling = options.Rolling != RollingInterval.None || options.MaxFileSize is not null || options.RollWhen is not null;
        if (!PulseFiles.IsAppend(format) && (rolling || options.CompressArchives || options.RetentionDays is not null ||
            options.MaxFileCount is not null || options.MaxStorageBytes is not null))
            throw new ArgumentException("Rotate an append format and export it separately to whole-document formats.");

        owned = new Regex(
            @"\A" + Regex.Escape(stem) + @"\.pulse\.(?:\d{6}|\d{4}W\d{2}|\d{8}|\d{8}T\d{2}|\d{8}T\d{13}|size)\.(?<sequence>\d{4,9})" +
            Regex.Escape(extension) + @"(?:\.gz)?\z",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        VerifyBoundary(this.path, options.AllowedDirectory);
    }

    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);
        return ValueTask.CompletedTask;
    }

    public async ValueTask WriteAsync(PulseEvent logEvent, CancellationToken cancellationToken)
    {
        if (!PulseFiles.IsAppend(format))
        {
            stream ??= Open(Journal, PulseFileFormat.JsonLines);
            await stream.WriteAsync(PulseFiles.Utf8.GetBytes(PulseFiles.Record(PulseFileFormat.JsonLines, logEvent)), cancellationToken)
                .ConfigureAwait(false);
            dirty = true;
            return;
        }

        var bytes = PulseFiles.Utf8.GetBytes(PulseFiles.Record(format, logEvent));
        if (options.MaxFileSize is { } cap && bytes.Length + PulseFiles.Utf8.GetByteCount(PulseFiles.Header(format)) > cap)
            throw new InvalidOperationException("The event exceeds the configured file size limit.");

        var currentPeriod = Period(DateTimeOffset.UtcNow);
        if (stream is null)
            OpenCurrent(currentPeriod, bytes.Length);

        if (rolling && (period != currentPeriod || options.MaxFileSize is { } maximum && stream!.Length + bytes.Length > maximum ||
                        options.RollWhen?.Invoke(logEvent) == true && stream!.Length > PulseFiles.Utf8.GetByteCount(PulseFiles.Header(format))))
            await Rotate(currentPeriod, cancellationToken).ConfigureAwait(false);

        await stream!.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask FlushAsync(CancellationToken cancellationToken)
    {
        if (stream is null)
            return;
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        if (!PulseFiles.IsAppend(format) && dirty)
        {
            VerifyBoundary(path, options.AllowedDirectory);
            await Pulse.ExportAsync(Journal, path, format, options.Export, cancellationToken).ConfigureAwait(false);
            dirty = false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (stream is not null)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            stream = null;
        }
    }

    private string Journal => path + ".pulse.jsonl";

    private FileStream Open(string file, PulseFileFormat fileFormat)
    {
        VerifyBoundary(file, options.AllowedDirectory);
        if (fileFormat == PulseFileFormat.JsonLines && File.Exists(file))
            RepairTail(file);
        var result = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read, 8192, FileOptions.Asynchronous);
        try
        {
            if (result.Length == 0)
                result.Write(PulseFiles.Utf8.GetBytes(PulseFiles.Header(fileFormat)));
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private void OpenCurrent(string currentPeriod, int bytes)
    {
        period = currentPeriod;
        if (!rolling)
        {
            active = path;
        }
        else
        {
            var (latest, sequence) = LastSegment(currentPeriod);
            active = latest is not null && !File.Exists(latest + ".gz") &&
                     (options.MaxFileSize is not { } max || new FileInfo(latest).Length + bytes <= max)
                ? latest : Segment(currentPeriod, checked(sequence + 1));
        }
        stream = Open(active, format);
    }

    private async Task Rotate(string currentPeriod, CancellationToken token)
    {
        var previous = active!;
        await stream!.DisposeAsync().ConfigureAwait(false);
        stream = null;
        var (_, sequence) = LastSegment(currentPeriod);
        period = currentPeriod;
        active = Segment(currentPeriod, checked(sequence + 1));
        stream = Open(active, format);
        if (options.CompressArchives)
            await Compress(previous, token).ConfigureAwait(false);
        Cleanup();
    }

    private (string? Path, int Sequence) LastSegment(string currentPeriod)
    {
        string? latest = null;
        var sequence = -1;
        var prefix = stem + ".pulse." + currentPeriod + ".";
        foreach (var file in Segments())
        {
            if (!file.Name.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            var segment = owned.Match(file.Name);
            var number = int.Parse(segment.Groups["sequence"].ValueSpan, CultureInfo.InvariantCulture);
            if (number >= sequence)
            {
                latest = file.Name.EndsWith(".gz", StringComparison.Ordinal) ? null : file.FullName;
                sequence = number;
            }
        }
        return (latest, sequence);
    }

    private string Segment(string currentPeriod, int sequence)
    {
        if (sequence > 999_999_999)
            throw new IOException("Too many Pulse log segments exist for this period.");
        return Path.Combine(directory, FormattableString.Invariant($"{stem}.pulse.{currentPeriod}.{sequence:D4}{extension}"));
    }

    private IEnumerable<FileInfo> Segments() => new DirectoryInfo(directory).EnumerateFiles()
        .Where(item => owned.IsMatch(item.Name) && (item.Attributes & FileAttributes.ReparsePoint) == 0);

    private string Period(DateTimeOffset utc) => options.Rolling switch
    {
        RollingInterval.Hour => utc.ToString("yyyyMMdd'T'HH", CultureInfo.InvariantCulture),
        RollingInterval.Day => utc.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
        RollingInterval.Week => FormattableString.Invariant($"{ISOWeek.GetYear(utc.UtcDateTime):0000}W{ISOWeek.GetWeekOfYear(utc.UtcDateTime):00}"),
        RollingInterval.Month => utc.ToString("yyyyMM", CultureInfo.InvariantCulture),
        RollingInterval.Startup => startupPeriod,
        _ => "size"
    };

    private async Task Compress(string file, CancellationToken token)
    {
        VerifyBoundary(file, options.AllowedDirectory);
        var archive = file + ".gz";
        VerifyBoundary(archive, options.AllowedDirectory);
        var temporary = archive + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.Asynchronous))
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.Asynchronous))
            await using (var compressor = new GZipStream(target, CompressionLevel.Fastest))
                await source.CopyToAsync(compressor, token).ConfigureAwait(false);
            File.Move(temporary, archive, overwrite: false);
            File.Delete(file);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void Cleanup()
    {
        if (options.MaxFileCount is null && options.MaxStorageBytes is null && options.RetentionDays is null)
            return;

        var now = DateTime.UtcNow;
        long size = stream?.Length ?? 0;
        var files = 1;
        foreach (var file in Segments().Where(item => item.FullName != active).OrderByDescending(item => item.LastWriteTimeUtc))
        {
            if (options.RetentionDays is { } days && file.LastWriteTimeUtc < now.AddDays(-days) ||
                options.MaxFileCount is { } count && files >= count ||
                options.MaxStorageBytes is { } bytes && file.Length > bytes - size)
            {
                file.Delete();
                continue;
            }
            files++;
            size += file.Length;
        }
    }

    private static void RepairTail(string file)
    {
        using var input = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (input.Length == 0)
            return;
        // A final newline is the commit delimiter. Recover a truncated tail in bounded chunks.
        Span<byte> block = stackalloc byte[4096];
        for (var end = input.Length; end > 0;)
        {
            var start = Math.Max(0, end - block.Length);
            var length = (int)(end - start);
            input.Position = start;
            input.ReadExactly(block[..length]);
            var last = block[..length].LastIndexOf((byte)'\n');
            if (last >= 0)
            {
                if (start + last + 1 != input.Length)
                    input.SetLength(start + last + 1);
                return;
            }
            end = start;
        }
        input.SetLength(0);
    }

    private static void VerifyBoundary(string path, string? boundary)
    {
        if (boundary is null)
            return;
        var root = Path.GetFullPath(boundary);
        var relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("The log path lies outside the configured directory.");
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Symbolic links are not allowed in a bounded log path.");
        }
    }
}

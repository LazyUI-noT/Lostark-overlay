namespace GaugeOverlay.Core.Data;

/// <summary>Writes a file through "&lt;path&gt;.tmp" and a move, so a crash mid-write never leaves a torn file: the old file
/// stays until the new one is whole. The temp is written through to the disk before the move, so a power cut right after
/// can't leave the new name pointing at data still in the cache (a zeroed file). A failed write removes the temp and rethrows. The folder must exist.
/// (SettingsStore keeps its own File.Replace with a .bak.)</summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string text) => Write(path, s => { using var w = new StreamWriter(s); w.Write(text); });

    public static void WriteAllBytes(string path, byte[] bytes) => Write(path, s => s.Write(bytes));

    /// <summary>&lt;paramref name="write"/&gt; fills the temp file's stream; it may dispose it.</summary>
    public static void Write(string path, Action<Stream> write)
    {
        var tmp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                write(stream);
                if (stream.CanWrite) stream.Flush(flushToDisk: true);   // write may have disposed it (a StreamWriter), flushed then
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}

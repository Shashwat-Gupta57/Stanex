using System.Diagnostics.Eventing.Reader;
using System.IO;

namespace Stanex;

/// <summary>
/// Whether this is a real power-on. Each start that goes through Windows' boot manager writes Kernel-Boot event 27: from shutdown (type 0),
/// with Fast Startup (1), or waking from hibernation (2). Waking from sleep writes none. Each start is played once.
/// </summary>
static class Boot
{
    /// <summary>Long after a start, a sign-in isn't the power-on any more. Each start is played once, so this can be generous.</summary>
    static readonly TimeSpan Fresh = TimeSpan.FromHours(3);
    internal static string State { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stanex", "played.txt");

    /// <summary>The newest start of Windows, or null when the log can't be read.</summary>
    public static (long Record, DateTime At)? Newest()
    {
        try
        {
            var query = new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]") { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            using var newest = reader.ReadEvent();
            return newest is { RecordId: { } record, TimeCreated: { } at } ? (record, at.ToUniversalTime()) : null;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The start that is to be played now, or null.</summary>
    public static long? ToPlay() => Choose(Newest(), Played(), DateTime.UtcNow);

    internal static long? Choose((long Record, DateTime At)? newest, long played, DateTime now) =>
        newest is { } start && start.Record > played && now - start.At < Fresh ? start.Record : null;

    static long Played()
    {
        try { return long.TryParse(File.ReadAllText(State).Trim(), out long record) ? record : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Before playing, so that a start is never played twice, whatever happens during it.</summary>
    public static void Played(long record)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(State)!);
            File.WriteAllText(State, record.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

using System.Text;
using System.Text.Json;
using Chet.QuartzNet.Models.Entities;

namespace Chet.QuartzNet.Core.Helpers;

/// <summary>
/// 文件日志追加文件（journal）读写辅助。
/// logs.json 作为增量快照，logs.journal.jsonl 按行追加写入日志新增/更新记录；
/// 读取时按 LogId 以最后一条记录覆盖快照，避免每次写入都全量反序列化并重写整份日志文件。
/// </summary>
public static class FileLogJournal
{
    /// <summary>
    /// 追加日志文件名
    /// </summary>
    public const string FileName = "logs.journal.jsonl";

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    /// <summary>
    /// 根据日志目录获取追加日志文件路径
    /// </summary>
    public static string GetPathByDirectory(string basePath) => Path.Combine(basePath, FileName);

    /// <summary>
    /// 根据 logs.json 路径获取同目录下的追加日志文件路径
    /// </summary>
    public static string GetPath(string logsFilePath)
    {
        var directory = Path.GetDirectoryName(logsFilePath);
        return string.IsNullOrEmpty(directory)
            ? FileName
            : Path.Combine(directory, FileName);
    }

    /// <summary>
    /// 读取追加日志中的记录，跳过进程中断可能留下不完整行
    /// </summary>
    public static IEnumerable<QuartzJobLog> ReadEntries(
        string journalPath,
        JsonSerializerOptions options
    )
    {
        if (!File.Exists(journalPath))
        {
            yield break;
        }

        using var stream = new FileStream(
            journalPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            QuartzJobLog? entry;
            try
            {
                entry = JsonSerializer.Deserialize<QuartzJobLog>(line, options);
            }
            catch (JsonException)
            {
                continue;
            }

            if (entry != null)
            {
                yield return entry;
            }
        }
    }

    /// <summary>
    /// 把追加日志合并进快照列表：同一 LogId 以后写入的记录覆盖之前的记录，新增记录追加到末尾
    /// </summary>
    public static void Apply(
        List<QuartzJobLog> logs,
        string journalPath,
        JsonSerializerOptions options
    )
    {
        if (!File.Exists(journalPath))
        {
            return;
        }

        var index = new Dictionary<Guid, int>(logs.Count);
        for (var i = 0; i < logs.Count; i++)
        {
            index[logs[i].LogId] = i;
        }

        foreach (var entry in ReadEntries(journalPath, options))
        {
            if (index.TryGetValue(entry.LogId, out var existingIndex))
            {
                logs[existingIndex] = entry;
            }
            else
            {
                index[entry.LogId] = logs.Count;
                logs.Add(entry);
            }
        }
    }

    /// <summary>
    /// 按行追加写入日志记录，一次打开文件写入一批记录
    /// </summary>
    public static void Append(
        string journalPath,
        IEnumerable<QuartzJobLog> entries,
        JsonSerializerOptions options
    )
    {
        var builder = new StringBuilder();
        foreach (var entry in entries)
        {
            builder.Append(JsonSerializer.Serialize(entry, options));
            builder.Append('\n');
        }

        if (builder.Length == 0)
        {
            return;
        }

        var directory = Path.GetDirectoryName(journalPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = new FileStream(
            journalPath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete
        );
        var bytes = Utf8NoBom.GetBytes(builder.ToString());
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }
}

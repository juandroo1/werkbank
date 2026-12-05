using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Werkbank.Core.Agent;
using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Replay;

namespace Werkbank.Core.Sessions;

/// <summary>A session or its transcript cannot be used; the message is for the person.</summary>
public sealed class SessionException(string message) : Exception(message);

/// <summary>Session IDs: UTC time plus six random hex digits, e.g. <c>20261203-142501-a1b2c3</c>.</summary>
public static partial class SessionId
{
    public static string New(TimeProvider? time = null) =>
        $"{(time ?? TimeProvider.System).GetUtcNow().UtcDateTime:yyyyMMdd-HHmmss}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3))}";

    /// <summary>Only this exact form is accepted, so an ID can never name a path outside the sessions directory.</summary>
    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^[0-9]{8}-[0-9]{6}-[0-9a-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

/// <summary>
/// Transcripts in <c>~/.werkbank/sessions/</c>, one JSONL file per session. Deliberately outside the workspace: the
/// workspace is mounted into the sandbox, and a transcript changed from there would inject a system prompt or
/// history on <c>resume</c>.
/// </summary>
public sealed class SessionStore
{
    public SessionStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = Path.GetFullPath(directory);
    }

    public string Directory { get; }

    public static SessionStore ForUser(string userHome) => new(Path.Combine(userHome, ".werkbank", "sessions"));

    /// <exception cref="SessionException">The ID does not have the form of a session ID.</exception>
    public string PathOf(string sessionId)
    {
        if (!SessionId.IsValid(sessionId))
        {
            throw new SessionException($"«{sessionId}» ist keine gültige Session-ID (Format 20261203-142501-a1b2c3).");
        }

        return Path.Combine(Directory, sessionId + ".jsonl");
    }

    /// <summary>Starts the transcript of a new session and writes its first line.</summary>
    /// <param name="networkAllowed">The sandbox of the session has network (spec AK-3.3).</param>
    /// <param name="sandboxImage">The image the system prompt names, for <c>resume</c>.</param>
    /// <param name="sessionId">A new ID from <see cref="SessionId.New"/>, if the sandbox had to start first; otherwise null.</param>
    public TranscriptWriter Create(
        LlmBackend backend,
        string workspace,
        AgentOptions options,
        IReadOnlyList<ToolDefinition> tools,
        TimeProvider? time = null,
        bool networkAllowed = false,
        string? sandboxImage = null,
        string? sessionId = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tools);

        time ??= TimeProvider.System;
        EnsureDirectory();
        if (sessionId is not null && !SessionId.IsValid(sessionId))
        {
            throw new ArgumentException($"Ungültige Session-ID {sessionId}.", nameof(sessionId));
        }

        sessionId ??= SessionId.New(time);
        if (File.Exists(PathOf(sessionId)))
        {
            throw new SessionException($"Session {sessionId} gibt es schon.");
        }

        var writer = TranscriptWriter.Open(sessionId, PathOf(sessionId), resume: false, time);
        try
        {
            writer.Write(new SessionStartEvent
            {
                Format = SessionStartEvent.CurrentFormat,
                SessionId = sessionId,
                Backend = backend,
                Model = options.Model,
                Effort = options.Effort,
                RefusalFallback = options.RefusalFallback,
                Workspace = workspace,
                SystemPrompt = options.SystemPrompt,
                Tools = tools,
                NetworkAllowed = networkAllowed,
                SandboxImage = sandboxImage,
                PromptCaching = options.PromptCaching,
            });
            return writer;
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    /// <summary>Reads a transcript, e.g. for <c>record</c>.</summary>
    public Transcript Load(string sessionId)
    {
        var path = ExistingPath(sessionId);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Transcript.Parse(sessionId, ReadAll(stream));
    }

    /// <summary>
    /// Opens a transcript to continue it: takes the session's lock, drops a line cut off by a crash, reads the rest
    /// and records the resume.
    /// </summary>
    public (Transcript Transcript, TranscriptWriter Writer) OpenForResume(string sessionId, TimeProvider? time = null)
    {
        var path = ExistingPath(sessionId);
        var writer = TranscriptWriter.Open(sessionId, path, resume: true, time ?? TimeProvider.System);
        try
        {
            var transcript = Transcript.Parse(sessionId, writer.ReadAllAndDropIncompleteLine());
            writer.Write(new SessionResumedEvent());
            return (transcript, writer);
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    /// <summary>Replay file of a session (spec AK-8.2): all model responses in the order they arrived.</summary>
    public ReplayScript Record(string sessionId) => new(Load(sessionId).Responses.Select(entry => entry.Response).ToList());

    private string ExistingPath(string sessionId)
    {
        var path = PathOf(sessionId);
        return File.Exists(path) ? path : throw new SessionException($"Session {sessionId} nicht gefunden (gesucht in {Directory}).");
    }

    private void EnsureDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            System.IO.Directory.CreateDirectory(Directory);
        }
        else
        {
            System.IO.Directory.CreateDirectory(Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static string ReadAll(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

/// <summary>
/// Appends events to a transcript, one JSON line each, flushed at once so a crash loses at most the line being
/// written. Holds the session's lock file: only one writer per session, also across processes.
/// </summary>
public sealed class TranscriptWriter : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly FileStream lockFile;
    private readonly FileStream file;
    private readonly TimeProvider time;
    private readonly Lock gate = new();

    private TranscriptWriter(string sessionId, string path, FileStream lockFile, FileStream file, TimeProvider time)
    {
        SessionId = sessionId;
        Path = path;
        this.lockFile = lockFile;
        this.file = file;
        this.time = time;
    }

    public string SessionId { get; }

    public string Path { get; }

    internal static TranscriptWriter Open(string sessionId, string path, bool resume, TimeProvider time)
    {
        FileStream lockFile;
        try
        {
            lockFile = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SessionException($"Session {sessionId} ist bereits in einem anderen Werkbank-Prozess offen.");
        }

        try
        {
            var file = new FileStream(path, resume ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            return new TranscriptWriter(sessionId, path, lockFile, file, time);
        }
        catch
        {
            lockFile.Dispose();
            throw;
        }
    }

    public void Write(TranscriptEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var line = JsonSerializer.Serialize(entry with { Time = time.GetUtcNow() }, entry.GetType(), TranscriptJson.Options);
        var bytes = Utf8.GetBytes(line + "\n");
        lock (gate)
        {
            file.Write(bytes);
            file.Flush();
        }
    }

    /// <summary>Content up to the last complete line; a line cut off by a crash is removed from the file.</summary>
    internal string ReadAllAndDropIncompleteLine()
    {
        file.Position = 0;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
        file.SetLength(end);
        file.Position = end;
        return Utf8.GetString(bytes, 0, end);
    }

    public void Dispose()
    {
        file.Dispose();
        lockFile.Dispose();
    }
}

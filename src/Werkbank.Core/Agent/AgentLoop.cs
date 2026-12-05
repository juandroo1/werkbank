using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;
using Werkbank.Core.Sessions;

namespace Werkbank.Core.Agent;

/// <summary>
/// History sent to the model. Append-only (plan.md, section 5): nothing is removed or changed, so thinking blocks stay
/// valid and the prompt cache warm. Compaction (task 3.1) is the only exception.
/// </summary>
public sealed class Conversation
{
    private readonly List<ChatMessage> messages = [];

    public IReadOnlyList<ChatMessage> Messages => messages.ToArray();

    public int Count => messages.Count;

    public void Append(ChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        messages.Add(message);
    }

    /// <summary>Only for a compaction, the one exception to append-only (spec AK-5.4).</summary>
    internal void Clear() => messages.Clear();
}

/// <summary>Fixed settings of a session.</summary>
public sealed record AgentOptions
{
    public required string Model { get; init; }

    /// <summary>System prompt, frozen at session start (plan.md, section 3).</summary>
    public required string SystemPrompt { get; init; }

    public Effort Effort { get; init; } = Effort.Medium;

    public bool RefusalFallback { get; init; }

    /// <summary>Model requests per run (per user input).</summary>
    public int MaxTurns { get; init; } = 50;

    /// <summary>Cost limit in USD for the whole session; null means no limit.</summary>
    public decimal? MaxCostUsd { get; init; }

    /// <summary>What happens when the context reaches the threshold (plan.md, section 5).</summary>
    public CompactionSettings Compaction { get; init; } = CompactionSettings.Default;

    /// <summary>The current todo list for the summary of a compaction; null or empty for none.</summary>
    public Func<string?>? TodoState { get; init; }

    /// <summary>Cache breakpoints in every request; off only for the control run of the caching evaluation.</summary>
    public bool PromptCaching { get; init; } = true;
}

/// <param name="Mode">client, server or off.</param>
/// <param name="ThresholdTokens">Input + cache read + cache write of the last request.</param>
/// <param name="Model">Model of the summary in mode client; null for the model of the session.</param>
public sealed record CompactionSettings(CompactionMode Mode, int ThresholdTokens, string? Model = null)
{
    public const int DefaultThresholdTokens = 150_000;

    public static CompactionSettings Default { get; } = new(CompactionMode.Client, DefaultThresholdTokens);
}

public enum AgentRunStatus
{
    /// <summary>The model gave a final answer.</summary>
    Completed,

    /// <summary>Stopped after <see cref="AgentOptions.MaxTurns"/> model requests.</summary>
    MaxTurns,

    /// <summary>Stopped because the session reached <see cref="AgentOptions.MaxCostUsd"/>.</summary>
    Budget,

    /// <summary>The model declined (stop reason <c>refusal</c>).</summary>
    Refused,

    /// <summary>Cancelled by the person (Ctrl+C); the session goes on.</summary>
    Cancelled,

    /// <summary>The context reached the threshold and compaction is off or failed.</summary>
    ContextLimit,

    Error,
}

/// <summary>Outcome of one run, i.e. one user input until the final answer or a stop.</summary>
public sealed record AgentRunResult
{
    public required AgentRunStatus Status { get; init; }

    /// <summary>Text of the last model response.</summary>
    public string FinalText { get; init; } = "";

    /// <summary>The final answer was cut off at max_tokens.</summary>
    public bool Truncated { get; init; }

    public StopDetails? StopDetails { get; init; }

    public string? Error { get; init; }

    public required int Turns { get; init; }

    public required int ToolCalls { get; init; }

    public required TokenUsage Usage { get; init; }

    /// <summary>Cost of this run in USD; null if a model has no price.</summary>
    public required decimal? CostUsd { get; init; }

    /// <summary>The cost is an estimate (backend <c>claude-code</c>, spec AK-5.2).</summary>
    public bool CostIsEstimate { get; init; }

    public required TimeSpan Duration { get; init; }

    /// <summary>Compactions during this run, client or server side.</summary>
    public int Compactions { get; init; }
}

/// <summary>Tokens and cost of the whole session (spec AK-5.2, <c>/cost</c>).</summary>
public sealed class SessionUsage
{
    public int ModelCalls { get; private set; }

    public TokenUsage Tokens { get; private set; } = TokenUsage.Zero;

    /// <summary>Cumulative cost in USD; null as soon as one call had no price.</summary>
    public decimal? CostUsd { get; private set; } = 0m;

    /// <summary>At least one call reported estimated tokens (backend <c>claude-code</c>, spec AK-5.2).</summary>
    public bool CostIsEstimate { get; private set; }

    internal void Add(ModelResponse response, decimal? cost)
    {
        ModelCalls++;
        CostIsEstimate |= response.UsageIsEstimate;
        Tokens = Tokens.Add(response.TotalUsage);
        CostUsd = CostUsd is { } sum && cost is { } add ? sum + add : null;
    }
}

/// <summary>Follows a session, e.g. for the terminal. All methods are optional.</summary>
public interface IAgentObserver : IModelStreamObserver
{
    void OnToolCallStarted(ToolUseBlock call)
    {
    }

    void OnToolCallFinished(ToolUseBlock call, ToolResultBlock result)
    {
    }

    void OnTurnCompleted(ModelResponse response, decimal? costUsd)
    {
    }

    /// <summary>The history was replaced by a summary (compaction in mode client).</summary>
    void OnCompacted(long tokensBefore, string summary)
    {
    }
}

/// <summary>
/// The agent loop (plan.md, section 3): send the history, append the response unchanged, run the requested tools and
/// send all results back in one message, until a final answer or a stop condition.
/// </summary>
public sealed class AgentLoop
{
    public const string CancelledResult = "Cancelled by the user before completion.";
    public const string BudgetResult = "Not executed: the cost budget of this session is used up.";
    public const string InterruptedResult = "Interrupted: the session ended before this call finished. Its effects are unknown.";
    public const string ResumeNotice =
        "This session was resumed in a new sandbox container. Files in the workspace are kept, but everything else in the sandbox "
        + "(installed packages, files outside the workspace, running processes) is lost. Files may have changed since; read them again before editing.";

    /// <summary>Tool results longer than this are cut when appended (plan.md, section 5).</summary>
    public const int MaxToolResultChars = 40_000;

    /// <summary>The summarization prompt of both compaction modes, from <c>prompts/compact.md</c>.</summary>
    public static string CompactPrompt { get; } = LoadPrompt("compact.md");

    private readonly IModelClient model;
    private readonly ToolDispatcher tools;
    private readonly AgentOptions options;
    private readonly ModelPricing pricing;
    private readonly TimeProvider time;
    private readonly TranscriptWriter? transcript;
    private readonly List<string> notices = [];
    private int sentNotices;
    private long contextTokens;

    /// <param name="model">Model backend.</param>
    /// <param name="tools">Tools of the session, fixed from the start.</param>
    /// <param name="options">Session settings.</param>
    /// <param name="pricing">Prices for cost and budget.</param>
    /// <param name="transcript">Receives every event of the session (spec AK-7.4); the caller disposes it.</param>
    /// <param name="time">Clock; tests pass a fake one.</param>
    public AgentLoop(
        IModelClient model,
        ToolDispatcher tools,
        AgentOptions options,
        ModelPricing pricing,
        TranscriptWriter? transcript = null,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxTurns, 1);

        if (options.MaxCostUsd is not null && pricing.Cost(options.Model, TokenUsage.Zero) is null)
        {
            throw new ArgumentException(
                $"Für das Modell «{options.Model}» ist kein Preis bekannt; ein Budget lässt sich so nicht prüfen. Preis über WERKBANK_MODEL_PRICES ergänzen.",
                nameof(options));
        }

        this.model = model;
        this.tools = tools;
        this.options = options;
        this.pricing = pricing;
        this.time = time ?? TimeProvider.System;
        this.transcript = transcript;
    }

    /// <summary>
    /// Continues a session from its transcript (spec AK-7.4): same system prompt, model and tools, the history as it
    /// was sent, and the cost so far counting towards the budget. Tool calls without a result (the session ended while
    /// they ran) get «interrupted»; with the next input a system message tells the model that the sandbox is new.
    /// </summary>
    /// <exception cref="SessionException">The tools differ from those of the session.</exception>
    public static AgentLoop Resume(
        Transcript saved,
        TranscriptWriter transcript,
        IModelClient model,
        ToolDispatcher tools,
        ModelPricing pricing,
        int maxTurns,
        decimal? maxCostUsd,
        TimeProvider? time = null,
        CompactionSettings? compaction = null,
        Func<string?>? todoState = null)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(transcript);
        ArgumentNullException.ThrowIfNull(tools);

        if (!SameTools(saved.Header.Tools, tools.Definitions))
        {
            throw new SessionException(
                $"Session {saved.Header.SessionId} wurde mit anderen Tool-Definitionen begonnen; sie lässt sich mit dieser Werkbank-Version nicht fortsetzen.");
        }

        var options = new AgentOptions
        {
            Model = saved.Header.Model,
            SystemPrompt = saved.Header.SystemPrompt,
            Effort = saved.Header.Effort,
            RefusalFallback = saved.Header.RefusalFallback,
            MaxTurns = maxTurns,
            MaxCostUsd = maxCostUsd,
            Compaction = compaction ?? CompactionSettings.Default,
            TodoState = todoState,
        };
        var loop = new AgentLoop(model, tools, options, pricing, transcript, time);
        foreach (var message in saved.Messages)
        {
            loop.Conversation.Append(message);
        }

        loop.contextTokens = saved.ContextTokens;

        foreach (var response in saved.Responses)
        {
            loop.Usage.Add(response.Response, response.CostUsd);
        }

        if (saved.Messages.Count > 0 && saved.Messages[^1] is { Role: ChatRole.Assistant } last && last.Content.OfType<ToolUseBlock>().Any())
        {
            loop.Append(new ChatMessage(
                ChatRole.User,
                [.. last.Content.OfType<ToolUseBlock>().Select(call => new ToolResultBlock(call.Id, InterruptedResult, IsError: true))]));
        }

        loop.Notify(ResumeNotice);
        return loop;
    }

    public Conversation Conversation { get; } = new();

    /// <summary>
    /// Queues a notice for the model, such as a mode change (plan.md, section 3). The next request whose history ends
    /// with a user message carries all queued notices as one system message at its end: the API wants a system message
    /// to follow a user message and to be last or followed by an assistant turn. The message goes into the history only
    /// together with the response; without one (refusal, error, cancel) the notices wait for the next request.
    /// System prompt and tools stay unchanged.
    /// </summary>
    public void Notify(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        lock (notices)
        {
            notices.Add(text.Trim());
        }
    }

    public SessionUsage Usage { get; } = new();

    /// <summary>Compactions of the session so far, client or server side.</summary>
    public int Compactions { get; private set; }

    /// <summary>
    /// Runs one user input. Cancelling <paramref name="cancellationToken"/> (Ctrl+C) stops only this run: a model
    /// call in progress is discarded, running and remaining tool calls get the result «cancelled».
    /// </summary>
    public async Task<AgentRunResult> RunAsync(string userText, IAgentObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userText);

        var run = new RunState(time.GetTimestamp());

        // Before the input: the history ends with a complete turn, so a summary can replace it.
        if (await CompactIfNeededAsync(run, observer, null, cancellationToken) is { } stoppedBefore)
        {
            return stoppedBefore;
        }

        Append(ChatMessage.User(userText));

        while (true)
        {
            if (Usage.CostUsd >= options.MaxCostUsd)
            {
                return Finish(run, AgentRunStatus.Budget);
            }

            ModelResponse response;
            try
            {
                response = await model.SendAsync(Request(withNotices: true), observer, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return Finish(run, AgentRunStatus.Cancelled);
            }
            catch (Exception exception) when (IsModelFailure(exception))
            {
                return Finish(run, AgentRunStatus.Error, error: exception.Message);
            }

            run.Turns++;
            var cost = pricing.Cost(response);
            run.Add(response, cost);
            Usage.Add(response, cost);
            var appended = response.StopReason != StopReason.Refusal;
            if (appended)
            {
                // The notices sent with this request go into the history right before the response.
                CommitNotices();
            }
            else
            {
                ForgetSentNotices();
            }

            transcript?.Write(new ModelResponseEvent(response, cost, Appended: appended));
            observer?.OnTurnCompleted(response, cost);

            if (!appended)
            {
                // Not appended: a declined response may end in an unfinished tool call.
                return Finish(run, AgentRunStatus.Refused, response, stopDetails: response.StopDetails);
            }

            Conversation.Append(response.ToMessage());
            contextTokens = response.ContextTokens;
            run.Compactions += response.ServerCompactions;
            Compactions += response.ServerCompactions;
            var calls = response.ToolUses.ToList();

            if (calls.Count == 0)
            {
                return response.StopReason is StopReason.EndTurn or StopReason.StopSequence or StopReason.MaxTokens
                    ? Finish(run, AgentRunStatus.Completed, response, truncated: response.StopReason == StopReason.MaxTokens)
                    : Finish(run, AgentRunStatus.Error, response, error: $"Unerwarteter Stop-Grund {response.StopReason} ohne Tool-Aufruf.");
            }

            if (Usage.CostUsd >= options.MaxCostUsd)
            {
                AppendResults(calls.Select(call => Finished(call, ToolOutcome.Error(BudgetResult), observer, executed: false, started: null)));
                return Finish(run, AgentRunStatus.Budget, response);
            }

            var cancelled = await RunToolsAsync(calls, run, observer, cancellationToken);
            if (cancelled)
            {
                return Finish(run, AgentRunStatus.Cancelled, response);
            }

            if (run.Turns >= options.MaxTurns)
            {
                return Finish(run, AgentRunStatus.MaxTurns, response);
            }

            // Between tool rounds: every call has its result, so a summary can replace the history.
            if (await CompactIfNeededAsync(run, observer, response, cancellationToken) is { } stoppedBetween)
            {
                return stoppedBetween;
            }
        }
    }

    /// <summary>
    /// Compaction in mode client (spec AK-5.3), or the stop in mode off, once the last request reached the threshold.
    /// The summary comes from a fork of the current request (same system prompt, tools and settings, plus
    /// <c>prompts/compact.md</c> as a user message), so it reads the prompt cache. Null if the run goes on.
    /// </summary>
    /// <summary>
    /// Compacts the history now, whatever the threshold (slash command <c>/compact</c>). Works in the modes client and
    /// off; in mode server only the API compacts. With an empty history nothing happens.
    /// </summary>
    /// <exception cref="InvalidOperationException">The compaction mode is server.</exception>
    public async Task<AgentRunResult> CompactAsync(IAgentObserver? observer = null, CancellationToken cancellationToken = default)
    {
        if (options.Compaction.Mode == CompactionMode.Server)
        {
            throw new InvalidOperationException("Im Modus server kompaktiert die API selbst.");
        }

        var run = new RunState(time.GetTimestamp());
        return await CompactIfNeededAsync(run, observer, null, cancellationToken, force: true) ?? Finish(run, AgentRunStatus.Completed);
    }

    private async Task<AgentRunResult?> CompactIfNeededAsync(
        RunState run, IAgentObserver? observer, ModelResponse? last, CancellationToken cancellationToken, bool force = false)
    {
        var settings = options.Compaction;
        if (settings.Mode == CompactionMode.Server || (!force && contextTokens < settings.ThresholdTokens) || Conversation.Count == 0)
        {
            return null;
        }

        if (settings.Mode == CompactionMode.Off && !force)
        {
            return Finish(run, AgentRunStatus.ContextLimit, last,
                error: $"Der Kontext hat {contextTokens} Tokens erreicht (Schwellwert {settings.ThresholdTokens}); die Kompaktierung ist aus.");
        }

        var request = Request(withNotices: false) with
        {
            Model = settings.Model ?? options.Model,
            Messages = [.. Conversation.Messages, ChatMessage.User(CompactPrompt)],
        };

        ModelResponse response;
        try
        {
            response = await model.SendAsync(request, null, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Finish(run, AgentRunStatus.Cancelled, last);
        }
        catch (Exception exception) when (IsModelFailure(exception))
        {
            return Finish(run, AgentRunStatus.ContextLimit, last, error: $"Die Kompaktierung ist fehlgeschlagen: {exception.Message}");
        }

        var cost = pricing.Cost(response);
        run.Add(response, cost);
        Usage.Add(response, cost);
        transcript?.Write(new ModelResponseEvent(response, cost, Appended: false) { Compaction = true });

        var summary = string.Concat(response.Content.OfType<TextBlock>().Select(block => block.Text)).Trim();
        if (response.StopReason == StopReason.Refusal || summary.Length == 0)
        {
            return Finish(run, AgentRunStatus.ContextLimit, last,
                error: $"Die Kompaktierung ist fehlgeschlagen: keine Zusammenfassung (Stop-Grund {response.StopReason}).");
        }

        var tokensBefore = contextTokens;
        transcript?.Write(new CompactionEvent { TokensBefore = tokensBefore, Summary = summary });
        Conversation.Clear();
        Append(ChatMessage.User(SummaryMessage(summary, options.TodoState?.Invoke())));
        contextTokens = 0;
        run.Compactions++;
        Compactions++;
        observer?.OnCompacted(tokensBefore, summary);
        return null;
    }

    /// <summary>The first message of the history after a compaction.</summary>
    public static string SummaryMessage(string summary, string? todos)
    {
        var text = new StringBuilder("This session was compacted to save context. The earlier conversation is replaced by this summary:\n\n<summary>\n")
            .Append(summary.Trim())
            .Append("\n</summary>\n\n");
        if (!string.IsNullOrWhiteSpace(todos))
        {
            text.Append("Current todo list:\n").Append(todos.Trim()).Append("\n\n");
        }

        return text.Append("Continue the work from here.").ToString();
    }

    /// <summary>Cuts a long tool result to its start and end, with a note how to get less (plan.md, section 5).</summary>
    public static string TruncateResult(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length <= MaxToolResultChars)
        {
            return content;
        }

        const int keep = MaxToolResultChars / 2;
        var cut = content.Length - (2 * keep);
        return string.Create(CultureInfo.InvariantCulture,
            $"{content[..keep]}\n\n[… {cut} characters cut. The result was too long; narrow the request, e.g. read a line range or filter the command output.]\n\n{content[^keep..]}");
    }

    /// <summary>Runs the calls in order and appends all results in one message. True if cancelled.</summary>
    private async Task<bool> RunToolsAsync(List<ToolUseBlock> calls, RunState run, IAgentObserver? observer, CancellationToken cancellationToken)
    {
        var results = new List<ToolResultBlock>(calls.Count);
        var cancelled = false;
        foreach (var call in calls)
        {
            ToolOutcome outcome;
            long? started = null;
            if (cancelled || cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                outcome = ToolOutcome.Error(CancelledResult);
            }
            else
            {
                started = time.GetTimestamp();
                observer?.OnToolCallStarted(call);
                run.ToolCalls++;
                try
                {
                    outcome = await tools.ExecuteAsync(call, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    outcome = ToolOutcome.Error(CancelledResult);
                }
            }

            results.Add(Finished(call, outcome, observer, executed: started is not null, started));
        }

        AppendResults(results);
        return cancelled;
    }

    /// <summary>All results of one model response go back together, one per call (plan.md, section 3).</summary>
    private void AppendResults(IEnumerable<ToolResultBlock> results) =>
        Append(new ChatMessage(ChatRole.User, [.. results]));

    /// <summary>Appends a user or system message to the history and the transcript.</summary>
    private void Append(ChatMessage message)
    {
        Conversation.Append(message);
        transcript?.Write(new MessageEvent(message));
    }

    private ToolResultBlock Finished(ToolUseBlock call, ToolOutcome outcome, IAgentObserver? observer, bool executed, long? started)
    {
        // Cut when appended, never later: the history stays append-only (spec AK-5.3).
        var result = new ToolResultBlock(call.Id, TruncateResult(outcome.Content), outcome.IsError);
        var duration = started is { } start ? (long)time.GetElapsedTime(start).TotalMilliseconds : 0;
        transcript?.Write(new ToolCallEvent(call.Id, call.Name, executed, outcome.IsError, duration));
        observer?.OnToolCallFinished(call, result);
        return result;
    }

    private static bool SameTools(IReadOnlyList<ToolDefinition> saved, IReadOnlyList<ToolDefinition> current) =>
        JsonNode.DeepEquals(
            JsonSerializer.SerializeToNode(saved, ModelJson.Options),
            JsonSerializer.SerializeToNode(current, ModelJson.Options));

    /// <param name="withNotices">Carry the queued notices if the history ends with a user message.</param>
    private ModelRequest Request(bool withNotices)
    {
        var messages = Conversation.Messages;
        lock (notices)
        {
            sentNotices = 0;
            if (withNotices && notices.Count > 0 && messages.Count > 0 && messages[^1].Role == ChatRole.User)
            {
                sentNotices = notices.Count;
                messages = [.. messages, ChatMessage.System(string.Join("\n\n", notices))];
            }
        }

        return new()
        {
            Model = options.Model,
            System = options.SystemPrompt,
            Tools = tools.Definitions,
            Messages = messages,
            Effort = options.Effort,
            RefusalFallback = options.RefusalFallback,
            PromptCaching = options.PromptCaching,
            ServerCompaction = options.Compaction.Mode == CompactionMode.Server
                ? new ServerCompaction(options.Compaction.ThresholdTokens, CompactPrompt)
                : null,
        };
    }

    /// <summary>Appends the notices the last request carried, exactly as sent.</summary>
    private void CommitNotices()
    {
        string text;
        lock (notices)
        {
            if (sentNotices == 0)
            {
                return;
            }

            text = string.Join("\n\n", notices.Take(sentNotices));
            notices.RemoveRange(0, sentNotices);
            sentNotices = 0;
        }

        Append(ChatMessage.System(text));
    }

    private void ForgetSentNotices()
    {
        lock (notices)
        {
            sentNotices = 0;
        }
    }

    private static string LoadPrompt(string file)
    {
        var name = $"Werkbank.Prompts.{file}";
        using var stream = typeof(AgentLoop).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Prompt {name} fehlt.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }

    private static bool IsModelFailure(Exception exception) => exception is not (OutOfMemoryException or StackOverflowException);

    private AgentRunResult Finish(
        RunState run,
        AgentRunStatus status,
        ModelResponse? last = null,
        bool truncated = false,
        StopDetails? stopDetails = null,
        string? error = null)
    {
        var result = new AgentRunResult
        {
            Status = status,
            FinalText = last is null ? "" : string.Concat(last.Content.OfType<TextBlock>().Select(block => block.Text)),
            Truncated = truncated,
            StopDetails = stopDetails,
            Error = error,
            Turns = run.Turns,
            ToolCalls = run.ToolCalls,
            Usage = run.Tokens,
            CostUsd = run.Cost,
            CostIsEstimate = run.CostIsEstimate,
            Duration = time.GetElapsedTime(run.Started),
            Compactions = run.Compactions,
        };
        transcript?.Write(new RunEndEvent
        {
            Status = result.Status,
            Turns = result.Turns,
            ToolCalls = result.ToolCalls,
            Usage = result.Usage,
            CostUsd = result.CostUsd,
            CostIsEstimate = result.CostIsEstimate,
            DurationMs = (long)result.Duration.TotalMilliseconds,
            Truncated = result.Truncated,
            StopDetails = result.StopDetails,
            Error = result.Error,
            Compactions = result.Compactions,
        });
        return result;
    }

    private sealed class RunState(long started)
    {
        public long Started { get; } = started;

        public int Turns { get; set; }

        public int ToolCalls { get; set; }

        public int Compactions { get; set; }

        public TokenUsage Tokens { get; private set; } = TokenUsage.Zero;

        public decimal? Cost { get; private set; } = 0m;

        public bool CostIsEstimate { get; private set; }

        public void Add(ModelResponse response, decimal? cost)
        {
            CostIsEstimate |= response.UsageIsEstimate;
            Tokens = Tokens.Add(response.TotalUsage);
            Cost = Cost is { } sum && cost is { } add ? sum + add : null;
        }
    }
}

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

    private readonly IModelClient model;
    private readonly ToolDispatcher tools;
    private readonly AgentOptions options;
    private readonly ModelPricing pricing;
    private readonly TimeProvider time;
    private readonly TranscriptWriter? transcript;
    private readonly List<string> notices = [];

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
        TimeProvider? time = null)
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
        };
        var loop = new AgentLoop(model, tools, options, pricing, transcript, time);
        foreach (var message in saved.Messages)
        {
            loop.Conversation.Append(message);
        }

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
    /// Queues a notice for the model, such as a mode change (plan.md, section 3). With the next input, all queued notices
    /// go into the history as one system message right after the user message: the API wants a system message to follow
    /// a user message and to be last or followed by an assistant turn. System prompt and tools stay unchanged.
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

    /// <summary>
    /// Runs one user input. Cancelling <paramref name="cancellationToken"/> (Ctrl+C) stops only this run: a model
    /// call in progress is discarded, running and remaining tool calls get the result «cancelled».
    /// </summary>
    public async Task<AgentRunResult> RunAsync(string userText, IAgentObserver? observer = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userText);

        var run = new RunState(time.GetTimestamp());
        Append(ChatMessage.User(userText));
        lock (notices)
        {
            if (notices.Count > 0)
            {
                Append(ChatMessage.System(string.Join("\n\n", notices)));
                notices.Clear();
            }
        }

        while (true)
        {
            if (Usage.CostUsd >= options.MaxCostUsd)
            {
                return Finish(run, AgentRunStatus.Budget);
            }

            ModelResponse response;
            try
            {
                response = await model.SendAsync(Request(), observer, cancellationToken);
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
            transcript?.Write(new ModelResponseEvent(response, cost, Appended: response.StopReason != StopReason.Refusal));
            observer?.OnTurnCompleted(response, cost);

            if (response.StopReason == StopReason.Refusal)
            {
                // Not appended: a declined response may end in an unfinished tool call.
                return Finish(run, AgentRunStatus.Refused, response, stopDetails: response.StopDetails);
            }

            Conversation.Append(response.ToMessage());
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
        }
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
        var result = new ToolResultBlock(call.Id, outcome.Content, outcome.IsError);
        var duration = started is { } start ? (long)time.GetElapsedTime(start).TotalMilliseconds : 0;
        transcript?.Write(new ToolCallEvent(call.Id, call.Name, executed, outcome.IsError, duration));
        observer?.OnToolCallFinished(call, result);
        return result;
    }

    private static bool SameTools(IReadOnlyList<ToolDefinition> saved, IReadOnlyList<ToolDefinition> current) =>
        JsonNode.DeepEquals(
            JsonSerializer.SerializeToNode(saved, ModelJson.Options),
            JsonSerializer.SerializeToNode(current, ModelJson.Options));

    private ModelRequest Request() => new()
    {
        Model = options.Model,
        System = options.SystemPrompt,
        Tools = tools.Definitions,
        Messages = Conversation.Messages,
        Effort = options.Effort,
        RefusalFallback = options.RefusalFallback,
    };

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
        });
        return result;
    }

    private sealed class RunState(long started)
    {
        public long Started { get; } = started;

        public int Turns { get; set; }

        public int ToolCalls { get; set; }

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

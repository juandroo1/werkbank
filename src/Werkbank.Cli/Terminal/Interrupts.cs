namespace Werkbank.Cli.Terminal;

/// <summary>
/// Ctrl+C stops the current step, not the session (spec AK-7.5): <c>Program</c> sends every Ctrl+C here, and it cancels
/// the innermost open scope only. The session opens a scope for each input, each run of the agent and each slash
/// command; around them the scope of the whole command remains, so Ctrl+C while starting still ends the program.
/// If the innermost scope is already cancelled and still open, because stopping takes a while, the next Ctrl+C goes to
/// the scope around it; when all are cancelled, Ctrl+C ends the process.
/// </summary>
public sealed class Interrupts
{
    private readonly Lock gate = new();
    private readonly List<CancellationTokenSource> scopes = [];

    /// <summary>Opens a scope; its token is cancelled by the next Ctrl+C while it is the innermost one.</summary>
    public Scope Begin(CancellationToken outer = default)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(outer);
        lock (gate)
        {
            scopes.Add(source);
        }

        return new Scope(this, source);
    }

    /// <returns>False if no scope was left to cancel; then the process may end.</returns>
    public bool Interrupt()
    {
        lock (gate)
        {
            for (var index = scopes.Count - 1; index >= 0; index--)
            {
                if (!scopes[index].IsCancellationRequested)
                {
                    scopes[index].Cancel();
                    return true;
                }
            }

            return false;
        }
    }

    private void End(CancellationTokenSource source)
    {
        lock (gate)
        {
            scopes.Remove(source);
        }

        source.Dispose();
    }

    public sealed class Scope(Interrupts owner, CancellationTokenSource source) : IDisposable
    {
        public CancellationToken Token { get; } = source.Token;

        public void Dispose() => owner.End(source);
    }
}

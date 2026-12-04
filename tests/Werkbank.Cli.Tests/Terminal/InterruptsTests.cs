using Werkbank.Cli.Terminal;

namespace Werkbank.Cli.Tests.Terminal;

public sealed class InterruptsTests
{
    [Fact]
    public void Ctrl_c_cancels_the_innermost_scope_only()
    {
        var interrupts = new Interrupts();
        using var command = interrupts.Begin(TestContext.Current.CancellationToken);
        using (var run = interrupts.Begin(command.Token))
        {
            Assert.True(interrupts.Interrupt());

            Assert.True(run.Token.IsCancellationRequested);
            Assert.False(command.Token.IsCancellationRequested);
        }

        using var next = interrupts.Begin(command.Token);
        Assert.False(next.Token.IsCancellationRequested);
    }

    [Fact]
    public void A_second_ctrl_c_while_stopping_reaches_the_scope_around_and_then_ends_the_process()
    {
        var interrupts = new Interrupts();
        using var command = interrupts.Begin(TestContext.Current.CancellationToken);
        using var run = interrupts.Begin(command.Token);

        Assert.True(interrupts.Interrupt());
        Assert.True(interrupts.Interrupt());
        Assert.True(command.Token.IsCancellationRequested);
        Assert.False(interrupts.Interrupt());
    }

    [Fact]
    public void Without_a_scope_nothing_is_cancelled()
    {
        Assert.False(new Interrupts().Interrupt());
    }
}

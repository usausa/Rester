namespace Rester;

using Rester.Internal;

public sealed class BodyTimeoutReuseTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMinutes(1);

    [Fact]
    public void DisposedTimeoutIsReused()
    {
        // Arrange
        var first = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);
        first.Dispose();

        // Act
        using var second = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(first, second);
        Assert.False(second.Token.IsCancellationRequested);
    }

    [Fact]
    public void RunningTimeoutIsNotShared()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        using var first = BodyTimeout.Start(Delay, cts.Token);

        // Act
        using var second = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);
        cts.Cancel();

        // Assert
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(second.Token.IsCancellationRequested);
    }

    [Fact]
    public void CancelAfterDisposeDoesNotCancelNext()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        BodyTimeout.Start(Delay, cts.Token).Dispose();
        using var next = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);

        // Act
        cts.Cancel();

        // Assert
        Assert.False(next.Token.IsCancellationRequested);
    }

    [Fact]
    public void CanceledTimeoutIsNotReused()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var first = BodyTimeout.Start(Delay, cts.Token);
        cts.Cancel();
        first.Dispose();

        // Act
        using var second = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(second.Token.IsCancellationRequested);
    }

    [Fact]
    public void ExpiredTimeoutIsNotReused()
    {
        // Arrange
        var first = BodyTimeout.Start(TimeSpan.Zero, TestContext.Current.CancellationToken);
        Assert.True(first.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)));
        first.Dispose();

        // Act
        using var second = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(second.Token.IsCancellationRequested);
    }

    [Fact]
    public void RegistrationIsClearedOnReuse()
    {
        // Arrange
        var called = false;
        var first = BodyTimeout.Start(Delay, TestContext.Current.CancellationToken);
        first.Token.Register(() => called = true);
        first.Dispose();
        using var cts = new CancellationTokenSource();
        using var second = BodyTimeout.Start(Delay, cts.Token);

        // Act
        cts.Cancel();

        // Assert
        Assert.True(second.Token.IsCancellationRequested);
        Assert.False(called);
    }
}

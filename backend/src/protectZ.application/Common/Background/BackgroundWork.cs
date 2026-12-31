using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace protectZ.application.Common.Background;

/// <summary>
/// Work that must not delay or influence a response. It is kept in memory only and lost when the process stops, so use
/// it only for things the user can request again. Work that must not be lost is a message in the outbox (Common/Messaging).
/// </summary>
public interface IBackgroundWork
{
    void Enqueue(Func<IServiceProvider, CancellationToken, Task> work);
}

public sealed partial class BackgroundWork(IServiceScopeFactory scopes, ILogger<BackgroundWork> logger) : BackgroundService, IBackgroundWork
{
    private const int Capacity = 1000;
    private readonly Channel<Func<IServiceProvider, CancellationToken, Task>> _channel =
        Channel.CreateBounded<Func<IServiceProvider, CancellationToken, Task>>(Capacity);

    public void Enqueue(Func<IServiceProvider, CancellationToken, Task> work)
    {
        if (!_channel.Writer.TryWrite(work)) LogFull();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await work(scope.ServiceProvider, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Background work failed")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Background queue is full; work was dropped")]
    private partial void LogFull();
}

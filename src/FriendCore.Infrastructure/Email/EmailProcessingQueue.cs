using System.Threading.Channels;
using FriendCore.Application.Common.Interfaces;

namespace FriendCore.Infrastructure.Email;

public sealed class EmailProcessingQueue : IEmailQueue
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateUnbounded<EmailMessage>();

    public ChannelReader<EmailMessage> Reader => _channel.Reader;
    
    private readonly Lock _sync = new();
    private int _pending;
    private TaskCompletionSource? _idle;

    public async Task EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_pending++ == 0)
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            await _channel.Writer.WriteAsync(message, cancellationToken);
        }
        catch
        {
            MarkProcessed();
            throw;
        }
    }

    public void MarkProcessed()
    {
        lock (_sync)
        {
            if (--_pending == 0)
                _idle?.TrySetResult();
        }
    }

    public Task WaitForIdleAsync()
    {
        lock (_sync)
            return _pending == 0 ? Task.CompletedTask : _idle!.Task;
    }
}
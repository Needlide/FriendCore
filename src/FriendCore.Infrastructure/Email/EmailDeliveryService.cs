using FriendCore.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FriendCore.Infrastructure.Email;

/// <summary>Single consumer of the email channel; one scope per message.</summary>
internal sealed class EmailDeliveryService(
    EmailProcessingQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<EmailDeliveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var emailMessage in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEmailService>()
                    .SendAsync(emailMessage, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Email processing loop error for message to {To}", emailMessage.To);
            }
            finally
            {
                queue.MarkProcessed();
            }
        }
    }
}
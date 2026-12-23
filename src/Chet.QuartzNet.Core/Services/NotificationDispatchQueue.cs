using System.Threading.Channels;
using Chet.QuartzNet.Core.Helpers;
using Chet.QuartzNet.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace Chet.QuartzNet.Core.Services;

/// <summary>
/// 后台发送作业执行通知时传递的消息
/// </summary>
public sealed record JobExecutionNotificationMessage(
    string JobName,
    string JobGroup,
    bool Success,
    string Message,
    long Duration,
    string? ErrorMessage
);

/// <summary>
/// 通知发送队列抽象
/// </summary>
public interface INotificationQueue
{
    /// <summary>
    /// 异步入队一条作业执行通知，队列满时返回 false（不阻塞调用方）
    /// </summary>
    bool EnqueueJobExecution(
        string jobName,
        string jobGroup,
        bool success,
        string message,
        long duration,
        string? errorMessage
    );

    /// <summary>
    /// 取出下一条待发送通知
    /// </summary>
    ValueTask<JobExecutionNotificationMessage> DequeueAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 有界内存通知队列：避免通知发送较慢或失败时拖住 Quartz 执行线程
/// </summary>
public sealed class NotificationDispatchQueue : INotificationQueue
{
    private const int Capacity = 1000;

    private readonly Channel<JobExecutionNotificationMessage> _channel;
    private readonly ILogger<NotificationDispatchQueue> _logger;

    public NotificationDispatchQueue(ILogger<NotificationDispatchQueue> logger)
    {
        _logger = logger;
        _channel = Channel.CreateBounded<JobExecutionNotificationMessage>(
            new BoundedChannelOptions(Capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
            }
        );
    }

    public bool EnqueueJobExecution(
        string jobName,
        string jobGroup,
        bool success,
        string message,
        long duration,
        string? errorMessage
    )
    {
        var item = new JobExecutionNotificationMessage(
            jobName,
            jobGroup,
            success,
            message,
            duration,
            errorMessage
        );

        if (_channel.Writer.TryWrite(item))
        {
            return true;
        }

        _logger.LogWarn(
            "通知队列",
            $"通知队列已满，丢弃作业执行通知: {jobGroup}.{jobName}"
        );
        return false;
    }

    public ValueTask<JobExecutionNotificationMessage> DequeueAsync(
        CancellationToken cancellationToken
    )
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }
}

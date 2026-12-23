using Chet.QuartzNet.Models.Entities;

namespace Chet.QuartzNet.Models.DTOs;

/// <summary>
/// Quartz作业日志列表项DTO
/// 仅包含列表页表格列所需字段，消息、异常、结果、参数等正文类字段由详情接口单独返回
/// </summary>
public class QuartzJobLogDto
{
    /// <summary>
    /// 日志ID
    /// </summary>
    public Guid LogId { get; set; }

    /// <summary>
    /// 作业名称
    /// </summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// 作业分组
    /// </summary>
    public string JobGroup { get; set; } = string.Empty;

    /// <summary>
    /// 执行状态
    /// </summary>
    public LogStatus Status { get; set; }

    /// <summary>
    /// 触发来源
    /// </summary>
    public TriggerType TriggerType { get; set; }

    /// <summary>
    /// 执行开始时间
    /// </summary>
    public DateTime StartTime { get; set; }

    /// <summary>
    /// 执行结束时间
    /// </summary>
    public DateTime? EndTime { get; set; }

    /// <summary>
    /// 执行耗时（毫秒）
    /// </summary>
    public long? Duration { get; set; }

    /// <summary>
    /// 补偿状态（列表「重新执行」按钮的可用性依赖该字段）
    /// </summary>
    public CompensationStatus CompensationStatus { get; set; }

    /// <summary>
    /// 第几次尝试（列表「触发来源」气泡展示）
    /// </summary>
    public int RecoveryAttempt { get; set; }

    /// <summary>
    /// 补偿来源日志ID（列表「触发来源」气泡按需加载源记录）
    /// </summary>
    public Guid? RecoverySourceLogId { get; set; }

    /// <summary>
    /// 跳过补偿的原因（列表「中断」状态悬浮说明依赖手动中断前缀）
    /// </summary>
    public string? SkipReason { get; set; }
}

/// <summary>
/// 作业日志列表项映射
/// </summary>
public static class QuartzJobLogDtoMapper
{
    /// <summary>
    /// 将作业日志实体映射为列表项DTO，丢弃正文类大字段
    /// </summary>
    public static QuartzJobLogDto ToListItemDto(this QuartzJobLog log)
    {
        return new QuartzJobLogDto
        {
            LogId = log.LogId,
            JobName = log.JobName,
            JobGroup = log.JobGroup,
            Status = log.Status,
            TriggerType = log.TriggerType,
            StartTime = log.StartTime,
            EndTime = log.EndTime,
            Duration = log.Duration,
            CompensationStatus = log.CompensationStatus,
            RecoveryAttempt = log.RecoveryAttempt,
            RecoverySourceLogId = log.RecoverySourceLogId,
            SkipReason = log.SkipReason,
        };
    }
}

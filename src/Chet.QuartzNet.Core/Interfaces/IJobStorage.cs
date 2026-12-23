using Chet.QuartzNet.Models.DTOs;
using Chet.QuartzNet.Models.Entities;

namespace Chet.QuartzNet.Core.Interfaces;

/// <summary>
/// 作业存储接口
/// </summary>
public interface IJobStorage
{
    /// <summary>
    /// 添加作业
    /// </summary>
    /// <param name="jobInfo">作业信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> AddJobAsync(QuartzJobInfo jobInfo, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新作业
    /// </summary>
    /// <param name="jobInfo">作业信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> UpdateJobAsync(QuartzJobInfo jobInfo, CancellationToken cancellationToken = default);

    /// <summary>
    /// 仅更新作业的执行时间字段（NextRunTime/PreviousRunTime/UpdateTime），
    /// 避免并发执行时整实体覆盖导致其他字段丢失更新。
    /// </summary>
    Task<bool> UpdateJobExecutionTimesAsync(
        string jobName,
        string jobGroup,
        DateTime? nextRunTime,
        DateTime? previousRunTime,
        DateTime? updateTime,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除作业
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> DeleteJobAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取作业
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业信息</returns>
    Task<QuartzJobInfo?> GetJobAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取作业列表
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业列表</returns>
    Task<PagedResponseDto<QuartzJobInfo>> GetJobsAsync(
        QuartzJobQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取所有作业
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业列表</returns>
    Task<List<QuartzJobInfo>> GetAllJobsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新作业状态
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="status">状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> UpdateJobStatusAsync(
        string jobName,
        string jobGroup,
        JobStatus status,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加作业日志
    /// </summary>
    /// <param name="jobLog">作业日志</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> AddJobLogAsync(QuartzJobLog jobLog, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取作业日志列表
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业日志列表</returns>
    Task<PagedResponseDto<QuartzJobLog>> GetJobLogsAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取作业日志列表（仅列表字段，不读取消息/异常/结果等大字段）
    /// </summary>
    Task<PagedResponseDto<QuartzJobLogDto>> GetJobLogListAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定作业最近一次执行日志
    /// </summary>
    /// <param name="jobName">作业名称</param>
    /// <param name="jobGroup">作业分组</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最近一次日志，不存在返回null</returns>
    Task<QuartzJobLog?> GetLatestJobLogAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清除过期日志
    /// </summary>
    /// <param name="daysToKeep">保留天数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清除的日志数量</returns>
    Task<int> ClearExpiredLogsAsync(int daysToKeep, CancellationToken cancellationToken = default);

    /// <summary>
    /// 清除超出最大保留条数的日志（仅保留最新的 maxCount 条）
    /// </summary>
    /// <param name="maxCount">最大保留条数，&lt;=0 时不处理</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清除的日志数量</returns>
    Task<int> ClearOverflowLogsAsync(int maxCount, CancellationToken cancellationToken = default);

    /// <summary>
    /// 清空作业日志
    /// </summary>
    /// <param name="queryDto">查询条件，用于指定清空哪些日志</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> ClearJobLogsAsync(
        QuartzJobLogQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    #region 中断恢复支撑

    /// <summary>
    /// 按 LogId 获取单条日志
    /// </summary>
    Task<QuartzJobLog?> GetJobLogAsync(Guid logId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新日志（收尾/补偿状态回写）
    /// </summary>
    Task<bool> UpdateJobLogAsync(
        QuartzJobLog jobLog,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量更新运行中日志的心跳时间
    /// </summary>
    /// <returns>实际更新的条数</returns>
    Task<int> UpdateJobLogHeartbeatsAsync(
        IReadOnlyCollection<Guid> logIds,
        DateTime heartbeatTime,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取可恢复的日志：运行中且心跳过期，或已中断但补偿仍待处理
    /// </summary>
    Task<List<QuartzJobLog>> GetRecoverableLogsAsync(
        DateTime staleBefore,
        int limit,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 原子认领并标记中断：仅当状态仍为 Running 时成功
    /// </summary>
    Task<bool> TryMarkInterruptedAsync(
        Guid logId,
        string instanceId,
        DateTime interruptedAt,
        string reason,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 原子抢占补偿权：仅当已被判定中断且尚未触发补偿时成功
    /// </summary>
    Task<bool> TryClaimCompensationAsync(Guid logId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 回写补偿结果
    /// </summary>
    Task<bool> MarkCompensationResultAsync(
        Guid logId,
        CompensationStatus status,
        Guid? compensationLogId,
        string? reason,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清除过期日志（带中断日志独立保留天数，保护待补偿记录）
    /// </summary>
    Task<int> ClearExpiredLogsAsync(
        int daysToKeep,
        int interruptedDaysToKeep,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清除超出最大保留条数的日志（可选择保护待补偿记录）
    /// </summary>
    Task<int> ClearOverflowLogsAsync(
        int maxCount,
        bool keepRecoveryChain,
        CancellationToken cancellationToken = default
    );

    #endregion

    /// <summary>
    /// 初始化存储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    Task<bool> InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 检查存储是否已初始化
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否已初始化</returns>
    Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取统计分析概览聚合数据（合并作业统计+状态分布+执行趋势+热力图）
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>统计分析概览聚合数据</returns>
    Task<AnalyticsOverviewDto> GetAnalyticsOverviewAsync(
        StatsQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取作业性能分析聚合数据（合并健康概览+耗时排行）
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="topCount">耗时排行取前N条，默认10</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业性能分析聚合数据</returns>
    Task<AnalyticsJobPerformanceDto> GetAnalyticsJobPerformanceAsync(
        StatsQueryDto queryDto,
        int topCount = 10,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量添加作业（跳过已存在的作业）
    /// </summary>
    /// <param name="jobs">作业信息列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    Task<int> AddJobsBatchAsync(
        List<QuartzJobInfo> jobs,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量添加作业日志（跳过已存在的日志）
    /// </summary>
    /// <param name="logs">作业日志列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    Task<int> AddJobLogsBatchAsync(
        List<QuartzJobLog> logs,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量保存设置（存在则更新，不存在则添加）
    /// </summary>
    /// <param name="settings">设置列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功保存的数量</returns>
    Task<int> SaveSettingsBatchAsync(
        List<QuartzSetting> settings,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量添加通知消息（跳过已存在的通知）
    /// </summary>
    /// <param name="notifications">通知消息列表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功插入的数量</returns>
    Task<int> AddNotificationsBatchAsync(
        List<QuartzNotification> notifications,
        CancellationToken cancellationToken = default
    );

    #region 通知管理

    /// <summary>
    /// 保存设置
    /// </summary>
    /// <param name="setting">设置信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>保存成功返回true，失败返回false</returns>
    Task<bool> SaveSettingAsync(
        QuartzSetting setting,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取设置
    /// </summary>
    /// <param name="key">设置键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>设置信息，不存在返回null</returns>
    Task<QuartzSetting?> GetSettingAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取所有设置
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>设置列表</returns>
    Task<List<QuartzSetting>> GetAllSettingsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 添加通知消息
    /// </summary>
    /// <param name="notification">通知消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>添加成功返回true，失败返回false</returns>
    Task<bool> AddNotificationAsync(
        QuartzNotification notification,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 更新通知消息
    /// </summary>
    /// <param name="notification">通知消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回true，失败返回false</returns>
    Task<bool> UpdateNotificationAsync(
        QuartzNotification notification,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取通知消息
    /// </summary>
    /// <param name="notificationId">通知ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>通知消息，不存在返回null</returns>
    Task<QuartzNotification?> GetNotificationAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取通知消息列表，支持分页、过滤和排序
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分页通知消息列表</returns>
    Task<PagedResponseDto<QuartzNotification>> GetNotificationsAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取通知消息列表（仅列表字段，不读取通知正文/错误信息等大字段）
    /// </summary>
    Task<PagedResponseDto<QuartzNotificationListItemDto>> GetNotificationListAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除通知消息
    /// </summary>
    /// <param name="notificationId">通知ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回true，失败返回false</returns>
    Task<bool> DeleteNotificationAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 根据查询条件清空通知消息
    /// </summary>
    /// <param name="queryDto">查询条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>清空成功返回true，失败返回false</returns>
    Task<bool> ClearNotificationsAsync(
        NotificationQueryDto queryDto,
        CancellationToken cancellationToken = default
    );

    #endregion
}
<script setup lang="ts">
import {
  ref,
  computed,
  onActivated,
  onDeactivated,
  onMounted,
  onUnmounted,
  watch,
} from 'vue';
import { useRoute } from 'vue-router';
// 导入日期格式化工具
import { formatDateTime } from '@vben/utils';
import dayjs from 'dayjs';
import { Page } from '@vben/common-ui';
// 导入 vbenadmin 的 Vxe Table 适配器
import { useVbenVxeGrid } from '@vben/plugins/vxe-table';
import type { VxeTableGridOptions } from '@vben/plugins/vxe-table';
import {
  Button,
  Descriptions,
  DescriptionsItem,
  InputNumber,
  Modal,
  Popover,
  Spin,
  Switch,
  Tag,
  Tooltip,
  message,
} from 'ant-design-vue';

// 导入i18n
import { $t } from '#/locales';
import { useI18n } from '@vben/locales';

// 导入日志相关类型和API
import {
  LogStatusEnum,
  getLogList,
  getJobLog,
  clearLogs,
  rerunInterruptedLog,
  interruptRunningLog,
  isManualInterrupt,
  manualInterruptText,
} from '../../api/quartz/log';
import type {
  CompensationStatus,
  LogListItemDto,
  LogQueryParams,
  LogResponseDto,
  TriggerType,
} from '../../api/quartz/log';
// 日志自动清理配置沿用系统配置接口
import {
  getSystemConfig,
  saveSystemConfig,
} from '../../api/quartz/system-config';
import type { SystemConfigDto } from '../../api/quartz/system-config';
// 导入可拖动 Modal 组合式函数
import { useDraggableModal } from './composables/use-draggable-modal';
// 导入表头排序标识恢复逻辑
import { applyGridSortIndicator } from './composables/grid-sort-indicator';

const { locale } = useI18n();
const route = useRoute();

// 与 RecoveryNotice.vue 约定的一次性筛选标记
const LOG_PENDING_FILTER_KEY = 'quartz-log-pending-filter';

// 日志状态映射（列表/筛选/详情共用）
const logStatusMap = {
  [LogStatusEnum.SUCCESS]: { text: () => $t('page.quartz.logPage.statusSuccess'), status: 'success' },
  [LogStatusEnum.ERROR]: { text: () => $t('page.quartz.logPage.statusError'), status: 'error' },
  [LogStatusEnum.RUNNING]: { text: () => $t('page.quartz.logPage.statusRunning'), status: 'processing' },
  [LogStatusEnum.SKIPPED]: { text: () => $t('page.quartz.logPage.statusSkipped'), status: 'warning' },
  [LogStatusEnum.INTERRUPTED]: { text: () => $t('page.quartz.logPage.statusInterrupted'), status: 'magenta' },
};

const statusOptions = computed(() => [
  { label: $t('page.quartz.logPage.statusSuccess'), value: LogStatusEnum.SUCCESS },
  { label: $t('page.quartz.logPage.statusError'), value: LogStatusEnum.ERROR },
  { label: $t('page.quartz.logPage.statusRunning'), value: LogStatusEnum.RUNNING },
  { label: $t('page.quartz.logPage.statusSkipped'), value: LogStatusEnum.SKIPPED },
  { label: $t('page.quartz.logPage.statusInterrupted'), value: LogStatusEnum.INTERRUPTED },
]);

const triggerTypeMap: Record<TriggerType, { text: () => string; color: string }> = {
  Cron: { text: () => $t('page.quartz.logPage.triggerCron'), color: 'default' },
  Manual: { text: () => $t('page.quartz.logPage.triggerManual'), color: 'blue' },
  Recovery: { text: () => $t('page.quartz.logPage.triggerRecovery'), color: 'cyan' },
  Unknown: { text: () => $t('page.quartz.logPage.triggerUnknown'), color: 'default' },
};

const compensationStatusText = (status?: CompensationStatus) => {
  switch (status) {
    case 'Pending':
      return $t('page.quartz.logPage.compensationPending');
    case 'Triggered':
      return $t('page.quartz.logPage.compensationTriggered');
    case 'Skipped':
      return $t('page.quartz.logPage.compensationSkipped');
    case 'Failed':
      return $t('page.quartz.logPage.compensationFailed');
    default:
      return $t('page.quartz.logPage.compensationNone');
  }
};

// 行级重跑 / 中断 loading、补偿来源、运行中计时
const rerunningIds = ref<Set<string>>(new Set());
const interruptingIds = ref<Set<string>>(new Set());
const sourceLoading = ref(false);
const sourceDetail = ref<LogResponseDto | null>(null);
const nowTick = ref(Date.now());
const hasRunningRows = ref(false);
// 当前页数据快照，用于只探测运行中行的最终状态，不做整表反复刷新
const currentRows = ref<LogListItemDto[]>([]);
let tickerTimer: ReturnType<typeof setInterval> | null = null;
let statusTimer: ReturnType<typeof setInterval> | null = null;

// 「仅看需要处理」= 同时筛选失败 + 中断两类日志，放在工具栏即时生效
const needsAttentionOnly = ref(false);
const handleNeedsAttentionChange = async () => {
  if (needsAttentionOnly.value) {
    await gridApi.formApi.setValues({ status: undefined });
  }
  await gridApi.query();
};

const toggleNeedsAttention = async () => {
  needsAttentionOnly.value = !needsAttentionOnly.value;
  await handleNeedsAttentionChange();
};

// 响应式数据

// 详情对话框
const detailModalVisible = ref(false);
const logDetail = ref<LogResponseDto | null>(null);
// 详情正文按需加载：加载完成前不渲染正文区，避免先闪一屏空内容
const detailLoading = ref(false);

// 执行时长格式化：根据毫秒数自动选择合适单位（ms/s/min/h）
const formatDuration = (ms?: number | null) => {
  if (ms == null) return '-';
  if (ms < 1000) return `${ms} ms`;
  if (ms < 60_000) return `${parseFloat((ms / 1000).toFixed(2))} s`;
  if (ms < 3_600_000) return `${parseFloat((ms / 60_000).toFixed(2))} min`;
  return `${parseFloat((ms / 3_600_000).toFixed(2))} h`;
};

// 列表耗时展示：运行中按当前时间动态计算
const displayDuration = (row: LogResponseDto) => {
  if (row.status === LogStatusEnum.RUNNING) {
    const start = dayjs(row.startTime).valueOf();
    return formatDuration(Math.max(0, nowTick.value - start));
  }
  return formatDuration(row.duration);
};

// JSON 字段格式化：字符串可能是被转义过的 JSON 字符串，先 parse 一次解层转义，再美化输出
const formatJsonField = (value: any): string => {
  if (value == null) return '';
  let result = value;
  if (typeof value === 'string') {
    try {
      result = JSON.parse(value);
    } catch {
      return value;
    }
  }
  // 兼容历史日志格式：{ JobData: "<json字符串>", IsManualTrigger: "True" }，解包内层 JobData
  if (
    result &&
    typeof result === 'object' &&
    !Array.isArray(result) &&
    typeof result.JobData === 'string'
  ) {
    try {
      result = JSON.parse(result.JobData);
    } catch {
      // 内层不是合法 JSON 时保持原样
    }
  }
  try {
    return JSON.stringify(result, null, 2);
  } catch {
    return String(value);
  }
};

// 复制文本：优先 Clipboard API，非 https 内网等场景降级为 execCommand
const copyText = async (text: string): Promise<boolean> => {
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch {
    // 忽略异常，走降级方案
  }

  try {
    const textarea = document.createElement('textarea');
    textarea.value = text;
    textarea.setAttribute('readonly', '');
    textarea.style.position = 'fixed';
    textarea.style.opacity = '0';
    document.body.appendChild(textarea);
    textarea.select();
    const copied = document.execCommand('copy');
    document.body.removeChild(textarea);
    return copied;
  } catch {
    return false;
  }
};

// 详情内容复制：与通知详情页保持一致的交互反馈
const handleCopyDetailContent = async (text?: string | null) => {
  if (!text) return;
  const copied = await copyText(text);
  if (copied) {
    message.success($t('page.quartz.logPage.copySuccess'));
  } else {
    message.error($t('page.quartz.logPage.copyFailed'));
  }
};

// 搜索条件由 VbenForm 自动注入到 query 的 formValues



// 列配置
const columns = computed(() => [
  { type: 'seq', width: 60, title: '#', fixed: 'left' },
  {
    field: 'jobName',
    title: $t('page.quartz.logPage.jobName'),
    minWidth: 160,
    showOverflow: true,
  },
  {
    field: 'jobGroup',
    title: $t('page.quartz.logPage.jobGroup'),
    minWidth: 120,
    showOverflow: true,
  },
  {
    field: 'status',
    title: $t('page.quartz.logPage.status'),
    width: 100,
    align: 'center' as const,
    slots: { default: 'status' },
  },
  {
    field: 'triggerType',
    title: $t('page.quartz.logPage.triggerSource'),
    width: 130,
    align: 'center' as const,
    slots: { default: 'triggerType' },
  },
  {
    field: 'startTime',
    title: $t('page.quartz.logPage.startTime'),
    width: 170,
    align: 'center' as const,
    sortable: true,
    slots: { default: 'datetime' },
  },
  {
    field: 'endTime',
    title: $t('page.quartz.logPage.endTime'),
    width: 170,
    align: 'center' as const,
    sortable: true,
    slots: { default: 'datetime' },
  },
  {
    field: 'duration',
    title: $t('page.quartz.logPage.duration'),
    width: 130,
    align: 'center' as const,
    sortable: true,
    slots: { default: 'duration' },
  },
  {
    field: 'action',
    title: $t('page.quartz.logPage.action'),
    width: 130,
    align: 'center' as const,
    fixed: 'right',
    slots: { default: 'action' },
  },
]);

// 排序持久化：读取上次排序列
const SORT_KEY = 'quartz-log-sort';
// 搜索条件持久化 key（保存表单输入值，日期范围用 ISO 字符串保存）
const SEARCH_KEY = 'quartz-log-search';
const savedSort = (() => {
  try {
    const raw = localStorage.getItem(SORT_KEY);
    return raw ? JSON.parse(raw) : undefined;
  } catch {
    return undefined;
  }
})();
// 默认排序：日志按开始时间倒序，保证首次进入也有排序标识
const DEFAULT_SORT = { field: 'startTime', order: 'desc' as const };
const initialSort = savedSort ?? DEFAULT_SORT;
// 当前生效的排序：点击表头后会同步更新，搜索/刷新后据此恢复列头标识与查询参数
const currentSort = { field: initialSort.field, order: initialSort.order };
const savedSearch = (() => {
  try {
    const raw = localStorage.getItem(SEARCH_KEY);
    return raw ? JSON.parse(raw) : undefined;
  } catch {
    return undefined;
  }
})();

// 查询序号与最近总数：并发查询（快速切页签/切页）时丢弃过期响应，
// 避免旧请求晚到把新数据覆盖回去，表现为「切回页签表格没有刷新」
let querySeq = 0;
let lastQueryTotal = 0;

// 构造 Vxe Grid 配置
const gridOptions: VxeTableGridOptions<LogListItemDto> = {
  id: 'quartz-log-grid',
  columns: columns.value as any,
  height: 'auto',
  showOverflow: true,
  rowConfig: { keyField: 'logId', isHover: true },
  sortConfig: {
    trigger: 'cell',
    remote: true,
    defaultSort: initialSort,
  },
  customConfig: { storage: true },
  columnConfig: { resizable: true },
  pagerConfig: { enabled: true },
  proxyConfig: {
    enabled: true,
    autoLoad: false,
    ajax: {
      query: async ({ page, sort }: any, formValues: any) => {
        const seq = ++querySeq;
        // 代理 reload（搜索/刷新）会清空列头排序，回退到当前生效的排序
        const sortField = sort?.field ?? currentSort.field;
        const sortOrderRaw = sort?.order ?? currentSort.order;
        // 保持原有行为：sortOrder 使用 asc/desc 形式
        const sortOrder =
          sortOrderRaw === 'asc' ? 'asc' : sortOrderRaw === 'desc' ? 'desc' : '';
        // 主动从 formApi 获取表单值（避开 vxe-table reload 路径下 wrapper 注入 formValues 为空的问题）
        let currentValues: any = formValues || {};
        try {
          const formApiValues = await gridApi.formApi.getValues();
          if (formApiValues && Object.keys(formApiValues).length > 0) {
            currentValues = formApiValues;
          }
        } catch {}
        // RangePicker 返回 Day.js 数组 [begin, end]，拆分为后端范围参数
        // startTimeRange 查 StartTime 字段范围，endTimeRange 查 EndTime 字段范围
        const startTimeRange = currentValues?.startTimeRange;
        const endTimeRange = currentValues?.endTimeRange;
        // 持久化搜索条件（日期范围用 ISO 字符串保存，回填时用 dayjs 反序列化）
        try {
          const persisted: Record<string, any> = {};
          for (const k of ['jobName', 'jobGroup', 'status']) {
            if (currentValues[k] != null && currentValues[k] !== '') {
              persisted[k] = currentValues[k];
            }
          }
          if (Array.isArray(startTimeRange) && startTimeRange.length === 2) {
            persisted.startTimeRange = [
              startTimeRange[0]?.format('YYYY-MM-DDTHH:mm:ss') ?? null,
              startTimeRange[1]?.format('YYYY-MM-DDTHH:mm:ss') ?? null,
            ];
          }
          if (Array.isArray(endTimeRange) && endTimeRange.length === 2) {
            persisted.endTimeRange = [
              endTimeRange[0]?.format('YYYY-MM-DDTHH:mm:ss') ?? null,
              endTimeRange[1]?.format('YYYY-MM-DDTHH:mm:ss') ?? null,
            ];
          }
          localStorage.setItem(SEARCH_KEY, JSON.stringify(persisted));
        } catch {}
        const needsAttention = needsAttentionOnly.value;
        const params = {
          jobName: currentValues?.jobName,
          jobGroup: currentValues?.jobGroup,
          status: needsAttention ? undefined : currentValues?.status,
          statuses: needsAttention
            ? [LogStatusEnum.ERROR, LogStatusEnum.INTERRUPTED]
            : undefined,
          startStartTime: startTimeRange?.[0]?.format('YYYY-MM-DDTHH:mm:ss'),
          endStartTime: startTimeRange?.[1]?.format('YYYY-MM-DDTHH:mm:ss'),
          startEndTime: endTimeRange?.[0]?.format('YYYY-MM-DDTHH:mm:ss'),
          endEndTime: endTimeRange?.[1]?.format('YYYY-MM-DDTHH:mm:ss'),
          pageIndex: page.currentPage || 1,
          pageSize: page.pageSize || 10,
          sortBy: sortField ?? '',
          sortOrder,
        } as LogQueryParams;

        try {
          const response = await getLogList(params);
          // 已有更新的查询时丢弃本次过期响应，保留表格现有数据，避免旧数据覆盖新数据
          if (seq !== querySeq) {
            return {
              result: currentRows.value,
              page: { total: lastQueryTotal },
            };
          }
          if (response.success) {
            // 根据API定义，响应数据应该包含data字段，其中包含items和totalCount，现在还包含totalPages
            if (
              response.data &&
              response.data.items &&
              Array.isArray(response.data.items)
            ) {
              currentRows.value = response.data.items;
              hasRunningRows.value = response.data.items.some(
                (item) => item.status === LogStatusEnum.RUNNING,
              );
              lastQueryTotal = response.data.totalCount || 0;
              return {
                result: response.data.items,
                page: {
                  total: lastQueryTotal,
                },
              };
            }
            currentRows.value = [];
            hasRunningRows.value = false;
            lastQueryTotal = 0;
            return { result: [], page: { total: 0 } };
          }
          // 处理错误情况，包括可能的errorCode
          const errorMsg = response.errorCode
            ? `${response.message || $t('page.quartz.logPage.loadListFailed')} (${$t('page.quartz.logPage.errorCode')}: ${response.errorCode})`
            : response.message || $t('page.quartz.logPage.loadListFailed');
          message.error(errorMsg);
          return { result: [], page: { total: 0 } };
        } catch (error) {
          // 过期请求的失败静默处理：不弹错、不清空表格
          if (seq !== querySeq) {
            return {
              result: currentRows.value,
              page: { total: lastQueryTotal },
            };
          }
          console.log($t('page.quartz.logPage.loadListFailed'), error);
          message.error(
            typeof error === 'object' && error !== null && 'message' in error
              ? String((error as any).message)
              : $t('page.quartz.logPage.loadListFailed'),
          );
          return { result: [], page: { total: 0 } };
        }
      },
      // 搜索/刷新走的是代理 reload，vxe 在 reload 前会 clearSort 清空列头排序状态，
      // 数据仍按 initialSort 排序，这里把列头标识补回来，避免标识与数据不一致
      querySuccess: () => {
        restoreSortIndicator();
      },
    },
    sort: true,
  },
  toolbarConfig: {
    custom: true,
    refresh: true,
    zoom: true,
  },
};

const [Grid, gridApi] = useVbenVxeGrid({
  gridOptions,
  formOptions: {
    schema: [
      {
        component: 'Input',
        componentProps: { placeholder: $t('page.quartz.logPage.placeholderJobName') },
        fieldName: 'jobName',
        label: $t('page.quartz.logPage.jobName'),
      },
      {
        component: 'Input',
        componentProps: { placeholder: $t('page.quartz.logPage.placeholderJobGroup') },
        fieldName: 'jobGroup',
        label: $t('page.quartz.logPage.jobGroup'),
      },
      {
        component: 'Select',
        componentProps: {
          allowClear: true,
          placeholder: $t('page.quartz.logPage.placeholderStatus'),
          options: statusOptions.value,
        },
        fieldName: 'status',
        label: $t('page.quartz.logPage.executionStatus'),
      },
      {
        component: 'RangePicker',
        componentProps: { showTime: true },
        fieldName: 'startTimeRange',
        label: $t('page.quartz.logPage.startTime'),
      },
      {
        component: 'RangePicker',
        componentProps: { showTime: true },
        fieldName: 'endTimeRange',
        label: $t('page.quartz.logPage.endTime'),
      },
    ],
    commonConfig: {
      // 关闭浏览器对搜索框的自动填充/历史建议
      componentProps: { autocomplete: 'off' },
    },
    showCollapseButton: true,
    collapsed: true,
    submitOnChange: false,
    submitOnEnter: true,
  },
  gridEvents: {
    sortChange: ({ property, field, order }: any) => {
      const sortField = property || field;
      if (sortField && order) {
        currentSort.field = sortField;
        currentSort.order = order;
        localStorage.setItem(
          SORT_KEY,
          JSON.stringify({ field: sortField, order }),
        );
      } else {
        // 取消排序后回退到默认排序，保证列头标识与查询参数始终一致
        currentSort.field = DEFAULT_SORT.field;
        currentSort.order = DEFAULT_SORT.order;
        localStorage.removeItem(SORT_KEY);
      }
    },
  },
});

// 详情对话框支持拖动
useDraggableModal(detailModalVisible, 'quartz-log-detail-modal');

// 监听语言切换，更新表格列头和搜索表单
watch(locale, () => {
  gridApi.setGridOptions({ columns: columns.value as any });
  gridApi.formApi.updateSchema([
    {
      fieldName: 'jobName',
      label: $t('page.quartz.logPage.jobName'),
      componentProps: { placeholder: $t('page.quartz.logPage.placeholderJobName') },
    },
    {
      fieldName: 'jobGroup',
      label: $t('page.quartz.logPage.jobGroup'),
      componentProps: { placeholder: $t('page.quartz.logPage.placeholderJobGroup') },
    },
    {
      fieldName: 'status',
      label: $t('page.quartz.logPage.executionStatus'),
      componentProps: {
        allowClear: true,
        placeholder: $t('page.quartz.logPage.placeholderStatus'),
        options: statusOptions.value,
      },
    },
    {
      fieldName: 'startTimeRange',
      label: $t('page.quartz.logPage.startTime'),
    },
    {
      fieldName: 'endTimeRange',
      label: $t('page.quartz.logPage.endTime'),
    },
  ]);
});

// 恢复表头排序标识：仅在当前排序与期望不一致时设置，避免触发多余查询
const restoreSortIndicator = () => applyGridSortIndicator(gridApi, currentSort);

// 搜索/重置由 VbenForm 内置提交按钮触发，无需手动处理

// ============ 日志自动清理配置（自系统设置页迁移） ============
const cleanupModalVisible = ref(false);
const cleanupLoading = ref(false);
const cleanupSaving = ref(false);
const cleanupEnabled = ref(true);
const cleanupRetentionDays = ref(30);
const cleanupMaxCount = ref(0);
const cleanupIntervalHours = ref(6);
// 完整配置快照：保存时需连带其它配置一起提交，避免覆盖系统设置
const cleanupBaseConfig = ref<null | Record<string, any>>(null);
const logTotal = ref<null | number>(null);

const logTotalText = computed(() =>
  logTotal.value === null
    ? '—'
    : new Intl.NumberFormat().format(logTotal.value),
);

const loadLogTotal = async () => {
  try {
    const response: any = await getLogList({ pageIndex: 1, pageSize: 1 });
    logTotal.value = response?.success
      ? (response.data?.totalCount ?? null)
      : null;
  } catch {
    logTotal.value = null;
  }
};

const handleCleanupToggle = (checked: any) => {
  const enabled = checked === true;
  cleanupEnabled.value = enabled;
  // 重新打开时若两条限制都为 0，给一个合理默认值，避免「开着但不清理」
  if (
    enabled &&
    (cleanupRetentionDays.value ?? 0) <= 0 &&
    (cleanupMaxCount.value ?? 0) <= 0
  ) {
    cleanupRetentionDays.value = 30;
  }
};

const handleOpenCleanupModal = async () => {
  cleanupLoading.value = true;
  try {
    const response: any = await getSystemConfig();
    const data = response?.data ?? response;
    cleanupBaseConfig.value = data ?? null;
    cleanupRetentionDays.value = data?.logRetentionDays ?? 0;
    cleanupMaxCount.value = data?.logMaxCount ?? 0;
    cleanupIntervalHours.value = data?.logCleanupIntervalHours ?? 6;
    cleanupEnabled.value =
      (cleanupRetentionDays.value ?? 0) > 0 || (cleanupMaxCount.value ?? 0) > 0;
    cleanupModalVisible.value = true;
    loadLogTotal();
  } catch (error) {
    message.error($t('page.quartz.logPage.cleanupGetConfigFailed'));
    console.error($t('page.quartz.logPage.cleanupGetConfigFailed'), error);
  } finally {
    cleanupLoading.value = false;
  }
};

const handleSaveCleanup = async () => {
  cleanupSaving.value = true;
  try {
    // 只保留可写字段，避免把生效快照等只读信息回传给后端
    const payload: any = { ...(cleanupBaseConfig.value ?? {}) };
    delete payload.effectiveConfig;
    delete payload.restartRequired;
    delete payload.bootTime;
    payload.serviceName = payload.serviceName ?? '';
    payload.environment = payload.environment ?? 'DEV';
    payload.serviceDescription = payload.serviceDescription ?? '';
    payload.logRetentionDays = cleanupEnabled.value
      ? (cleanupRetentionDays.value ?? 0)
      : 0;
    payload.logMaxCount = cleanupEnabled.value
      ? (cleanupMaxCount.value ?? 0)
      : 0;
    payload.logCleanupIntervalHours = cleanupIntervalHours.value ?? 6;

    const response = await saveSystemConfig(payload as SystemConfigDto);
    if (response.success) {
      message.success(
        response.message || $t('page.quartz.logPage.cleanupSaveSuccess'),
      );
      cleanupModalVisible.value = false;
      await loadLogTotal();
    } else {
      message.error(
        response.message || $t('page.quartz.logPage.cleanupSaveFailed'),
      );
    }
  } catch (error: any) {
    message.error(error?.message || $t('page.quartz.logPage.cleanupSaveFailed'));
    console.error($t('page.quartz.logPage.cleanupSaveFailed'), error);
  } finally {
    cleanupSaving.value = false;
  }
};

// 清空日志
const handleClear = () => {
  Modal.confirm({
    title: $t('page.quartz.logPage.confirmClear'),
    content: `${$t('page.quartz.logPage.confirmClearContent')} ${$t('page.quartz.logPage.clearInterruptHint')}`,
    onOk: async () => {
      try {
        // 传递空的查询参数，清空所有日志，而不是使用当前搜索条件
        const response = await clearLogs({
          jobName: '',
          jobGroup: '',
          status: undefined,
          startTime: undefined,
          endTime: undefined,
        });
        if (response.success) {
          message.success($t('page.quartz.logPage.clearSuccess'));
          // 清空后重新加载日志列表
          await gridApi.query();
        } else {
          message.error(response.message || $t('page.quartz.logPage.clearFailed'));
        }
      } catch (error: any) {
        console.error($t('page.quartz.logPage.clearFailed'), error);
        message.error(error.message || $t('page.quartz.logPage.clearFailed'));
      }
    },
  });
};

// 查看详情：列表只带表格列字段，消息/异常/结果/参数等正文内容在打开详情时单独拉取
const handleDetail = async (log: LogListItemDto) => {
  // 先用列表行数据占位，避免弹窗空白
  logDetail.value = { ...log };
  detailModalVisible.value = true;
  detailLoading.value = true;

  try {
    const response = await getJobLog(log.logId);
    // 期间切换了详情对象则丢弃本次响应
    if (
      response.success &&
      response.data &&
      logDetail.value?.logId === log.logId
    ) {
      logDetail.value = response.data;
    }
  } catch (error) {
    message.error($t('page.quartz.logPage.showDetailFailed'));
    console.log($t('page.quartz.logPage.showDetailFailed'), error);
  } finally {
    if (logDetail.value?.logId === log.logId) {
      detailLoading.value = false;
    }
  }

  // 补偿记录：按需拉取源记录的开始时间，用于「补偿自 ...」说明
  if (log.triggerType === 'Recovery' && log.recoverySourceLogId) {
    try {
      const response = await getJobLog(log.recoverySourceLogId);
      const current = logDetail.value;
      if (
        response.success &&
        response.data &&
        current &&
        current.logId === log.logId
      ) {
        logDetail.value = {
          ...current,
          recoverySourceStartTime: response.data.startTime,
        };
      }
    } catch {
      // 源记录不可用时保留原样
    }
  }
};

// 重新执行 / 中断
const isRerunning = (logId: string) => rerunningIds.value.has(logId);
const isInterrupting = (logId: string) => interruptingIds.value.has(logId);

// 中断状态悬浮说明：手动中断与不可预期中断共用「中断」状态，靠跳过原因前缀区分
const interruptTip = (log: LogResponseDto) => {
  if (log.status !== LogStatusEnum.INTERRUPTED) return '';
  return isManualInterrupt(log)
    ? $t('page.quartz.logPage.interruptManual')
    : $t('page.quartz.logPage.interruptUnexpected');
};

// 详情页「中断方式」：跳过原因被后续重跑覆盖时不做猜测
const interruptModeText = (log: LogResponseDto) => {
  if (isManualInterrupt(log)) return $t('page.quartz.logPage.interruptManual');
  if (log.compensationStatus === 'Triggered') return '';
  return $t('page.quartz.logPage.interruptUnexpected');
};

// 已认领过补偿（Triggered）的中断记录不允许再次重试，与后端补偿认领口径保持一致
const canRerun = (row: LogResponseDto) =>
  row.status === LogStatusEnum.INTERRUPTED &&
  row.compensationStatus !== 'Triggered';

const canClickRerun = (row: LogResponseDto) =>
  canRerun(row) && !isRerunning(row.logId);

// 不可重跑的原因：补偿重跑/手动重跑都走同一条补偿认领，触发后不再允许重复执行
const rerunDisabledReason = (row: LogResponseDto) => {
  if (isRerunning(row.logId)) {
    return $t('page.quartz.logPage.rerunSubmitting');
  }
  if (row.compensationStatus === 'Triggered') {
    return $t('page.quartz.logPage.rerunTriggered');
  }
  return '';
};

// 提示文案始终可读：不可点击时说明原因，避免出现"灰掉但没有解释"的按钮
const rerunTip = (row: LogResponseDto) =>
  canClickRerun(row)
    ? $t('page.quartz.logPage.rerun')
    : rerunDisabledReason(row);

const refreshDetailIfNeeded = async (logId: string) => {
  if (!detailModalVisible.value || logDetail.value?.logId !== logId) return;
  try {
    const response = await getJobLog(logId);
    if (
      response.success &&
      response.data &&
      logDetail.value?.logId === logId
    ) {
      logDetail.value = {
        ...response.data,
        recoverySourceStartTime: logDetail.value.recoverySourceStartTime,
      };
    }
  } catch {
    // 详情刷新失败时保留原样，按钮状态由下次列表刷新兜底
  }
};

const handleRerun = (row: LogResponseDto) => {
  if (!canRerun(row)) {
    message.warning(
      rerunDisabledReason(row) || $t('page.quartz.logPage.rerunTriggered'),
    );
    return;
  }
  Modal.confirm({
    title: $t('page.quartz.logPage.confirmRerun'),
    content: `${row.jobName} · ${row.jobGroup}\n${$t('page.quartz.logPage.rerunStartTime')}: ${formatDateTime(row.startTime)}\n${$t('page.quartz.logPage.rerunWarning')}`,
    okText: $t('page.quartz.logPage.rerunOk'),
    cancelText: $t('page.quartz.logPage.cancel'),
    onOk: async () => {
      const next = new Set(rerunningIds.value);
      next.add(row.logId);
      rerunningIds.value = next;
      try {
        const response = await rerunInterruptedLog(row.logId);
        if (response.success) {
          message.success($t('page.quartz.logPage.rerunSubmitted'));
        } else {
          message.warning(
            response.message || $t('page.quartz.logPage.rerunFailed'),
          );
        }
        await gridApi.query();
        await refreshDetailIfNeeded(row.logId);
      } catch (error: any) {
        message.error(error?.message || $t('page.quartz.logPage.rerunFailed'));
      } finally {
        const current = new Set(rerunningIds.value);
        current.delete(row.logId);
        rerunningIds.value = current;
      }
    },
  });
};

// 中断运行中的作业：会标记为中断且不自动补偿，需二次确认
const handleInterrupt = (row: LogResponseDto) => {
  if (isInterrupting(row.logId)) return;
  Modal.confirm({
    title: $t('page.quartz.logPage.confirmInterrupt'),
    content: `${row.jobName} · ${row.jobGroup}\n${$t('page.quartz.logPage.interruptWarning')}`,
    okText: $t('page.quartz.logPage.interruptOk'),
    okType: 'danger',
    cancelText: $t('page.quartz.logPage.cancel'),
    onOk: async () => {
      const next = new Set(interruptingIds.value);
      next.add(row.logId);
      interruptingIds.value = next;
      try {
        const response = await interruptRunningLog(row.logId);
        if (response.success) {
          message.success(
            response.message || $t('page.quartz.logPage.interruptSubmitted'),
          );
        } else {
          message.warning(
            response.message || $t('page.quartz.logPage.interruptFailed'),
          );
        }
        await gridApi.query();
        await refreshDetailIfNeeded(row.logId);
      } catch (error: any) {
        message.error(
          error?.message || $t('page.quartz.logPage.interruptFailed'),
        );
      } finally {
        const current = new Set(interruptingIds.value);
        current.delete(row.logId);
        interruptingIds.value = current;
      }
    },
  });
};

// 补偿来源详情：点击角标时按需加载
const loadSourceDetail = async (row: LogResponseDto) => {
  const sourceLogId = row.recoverySourceLogId;
  if (!sourceLogId) return;
  sourceLoading.value = true;
  sourceDetail.value = null;
  try {
    const response = await getJobLog(sourceLogId);
    if (response.success && response.data) {
      sourceDetail.value = response.data;
    }
  } catch {
    sourceDetail.value = null;
  } finally {
    sourceLoading.value = false;
  }
};

// 运行中耗时：本地每秒计算，不请求后端
const startTicker = () => {
  if (tickerTimer) return;
  tickerTimer = setInterval(() => {
    nowTick.value = Date.now();
  }, 1000);
};
const stopTicker = () => {
  if (tickerTimer) {
    clearInterval(tickerTimer);
    tickerTimer = null;
  }
};

// 只探测当前页运行中行的最终状态；有行结束/失败时才整表刷新一次，
// 避免运行中期间反复重新加载列表，也避免完成后一直停留在「运行中」。
let checkingRunning = false;
async function checkRunningRows() {
  if (checkingRunning || document.visibilityState !== 'visible') return;
  const running = currentRows.value.filter(
    (item) => item.status === LogStatusEnum.RUNNING,
  );
  if (running.length === 0) {
    stopStatusPolling();
    return;
  }

  checkingRunning = true;
  try {
    const results = await Promise.all(
      running.map((row) => getJobLog(row.logId).catch(() => null)),
    );
    const changed = results.some(
      (res) =>
        res?.success &&
        res.data &&
        res.data.status !== LogStatusEnum.RUNNING,
    );
    if (changed) {
      await gridApi.query();
    }
  } catch {
    // 单次探测失败不影响下一轮
  } finally {
    checkingRunning = false;
  }
}

const startStatusPolling = () => {
  if (statusTimer) return;
  statusTimer = setInterval(checkRunningRows, 5000);
};
const stopStatusPolling = () => {
  if (statusTimer) {
    clearInterval(statusTimer);
    statusTimer = null;
  }
};
const stopLiveUpdates = () => {
  stopTicker();
  stopStatusPolling();
};

watch(hasRunningRows, (hasRunning) => {
  if (hasRunning) {
    startTicker();
    startStatusPolling();
  } else {
    stopLiveUpdates();
  }
});

onDeactivated(stopLiveUpdates);
onUnmounted(stopLiveUpdates);

// 启动提示 / 深链筛选：优先消费一次性标记，兼容旧的 URL query
const applyRouteFilter = async (): Promise<boolean> => {
  const pending = sessionStorage.getItem(LOG_PENDING_FILTER_KEY);
  const query = route.query;
  const hasStatus = typeof query.status === 'string' && query.status !== '';
  const needsAttention =
    pending === 'needsAttention' ||
    query.needsAttention === '1' ||
    query.needsAttention === 'true';
  if (!hasStatus && !needsAttention) {
    return false;
  }

  if (pending) {
    sessionStorage.removeItem(LOG_PENDING_FILTER_KEY);
  }

  const values: Record<string, any> = {};
  if (needsAttention) {
    needsAttentionOnly.value = true;
    values.status = undefined;
  } else {
    values.status = Number(query.status);
    needsAttentionOnly.value = false;
  }

  await gridApi.formApi.setValues(values);
  await gridApi.query();
  return true;
};

// 首次挂载加载流程的 Promise：onActivated 等它完成后再决定是否刷新，
// 避免首次加载（含排序标识恢复的轮询等待）未结束就切走再切回时，onActivated 被标记挡住而漏刷新
let mountPromise: Promise<void> = Promise.resolve();
// 是否已完成首次激活（首次激活的数据由 onMounted 加载，跳过重复刷新）
let pageActivated = false;

onActivated(async () => {
  // 等首次加载完成；若加载期间切走又切回，这里结束后照样刷新
  await mountPromise;
  if (!pageActivated) {
    pageActivated = true;
    return;
  }
  try {
    const applied = await applyRouteFilter();
    if (!applied) {
      // 切回页面时只刷新一次
      await gridApi.query();
    }
  } catch {
    // 筛选应用异常时仍兜底刷新列表，避免停留在旧数据
    await gridApi.query();
  }
  await restoreSortIndicator();
  if (hasRunningRows.value) {
    startTicker();
    startStatusPolling();
  }
});

// 恢复表格排序视觉状态（列头箭头）
onMounted(() => {
  mountPromise = (async () => {
    try {
      const routeFilterApplied = await applyRouteFilter();
      // 恢复搜索条件到表单（日期范围从 ISO 字符串反序列化为 Day.js 对象）
      if (!routeFilterApplied && savedSearch) {
        try {
          const restored: Record<string, any> = { ...savedSearch };
          if (Array.isArray(savedSearch.startTimeRange)) {
            restored.startTimeRange = savedSearch.startTimeRange.map(
              (s: string) => (s ? dayjs(s) : null),
            );
          }
          if (Array.isArray(savedSearch.endTimeRange)) {
            restored.endTimeRange = savedSearch.endTimeRange.map(
              (s: string) => (s ? dayjs(s) : null),
            );
          }
          await gridApi.formApi.setValues(restored);
        } catch {}
      }
      // 手动触发首次查询（autoLoad: false，此时 formApi 已回填搜索条件）
      if (!routeFilterApplied) {
        await gridApi.query();
      }
      // defaultSort 未生效时兜底恢复排序标识
      await restoreSortIndicator();
    } catch {
      // 首次加载异常不阻塞激活流程，切回时 onActivated 会兜底刷新
    }
  })();
});
</script>

<template>
  <Page auto-content-height>
    <template #default>
      <!-- 日志列表 -->
      <Grid>
        <!-- 工具栏：清理配置 + 快捷筛选 + 清空日志 -->
        <template #toolbar-actions>
          <div class="log-toolbar">
            <Button
              type="primary"
              :loading="cleanupLoading"
              @click="handleOpenCleanupModal"
            >
              {{ $t('page.quartz.logPage.cleanupConfig') }}
            </Button>
            <div class="flex items-center gap-2">
              <Tooltip
                :title="$t('page.quartz.logPage.needsAttentionHint')"
                placement="bottomLeft"
                :mouse-enter-delay="0.35"
              >
                <button
                  type="button"
                  class="log-attention-btn"
                  :class="{ 'is-active': needsAttentionOnly }"
                  :aria-pressed="needsAttentionOnly"
                  @click="toggleNeedsAttention"
                >
                  {{ $t('page.quartz.logPage.needsAttention') }}
                </button>
              </Tooltip>
              <Button danger @click="handleClear">
                {{ $t('page.quartz.logPage.clearLogs') }}
              </Button>
            </div>
          </div>
        </template>

        <!-- 日志状态：中断记录补充「手动/异常」说明，文案统一为「中断」 -->
        <template #status="{ row }">
          <Tooltip :title="interruptTip(row)" :mouse-enter-delay="0.2">
            <Tag :color="logStatusMap[row.status as LogStatusEnum]?.status || 'default'">
              {{ logStatusMap[row.status as LogStatusEnum]?.text?.() || $t('page.quartz.logPage.unknown') }}
            </Tag>
          </Tooltip>
        </template>

        <!-- 触发来源 -->
        <template #triggerType="{ row }">
          <template v-if="row.triggerType === 'Recovery'">
            <Popover trigger="click" @openChange="(open) => open && loadSourceDetail(row)">
              <template #content>
                <div v-if="sourceLoading" class="text-xs">
                  {{ $t('page.quartz.logPage.sourceLoading') }}
                </div>
                <div v-else-if="sourceDetail" class="text-xs leading-6">
                  <div>
                    {{ $t('page.quartz.logPage.sourceOriginalTime') }}:
                    {{ formatDateTime(sourceDetail.startTime) }}
                  </div>
                  <div>
                    {{ $t('page.quartz.logPage.sourceAttempt') }}:
                    {{ row.recoveryAttempt ?? 2 }}
                  </div>
                  <div v-if="sourceDetail.triggeredBy">
                    {{ $t('page.quartz.logPage.sourceOperator') }}:
                    {{ sourceDetail.triggeredBy }}
                  </div>
                </div>
                <div v-else class="text-xs text-muted-foreground">
                  {{ $t('page.quartz.logPage.sourceUnavailable') }}
                </div>
              </template>
              <Tag color="cyan" class="cursor-pointer">
                {{ $t('page.quartz.logPage.triggerRecovery') }}
              </Tag>
            </Popover>
          </template>
          <Tag v-else-if="row.triggerType === 'Manual'" color="blue">
            {{ $t('page.quartz.logPage.triggerManual') }}
          </Tag>
          <span
            v-else-if="!row.triggerType || row.triggerType === 'Cron'"
            class="text-xs text-muted-foreground"
          >
            {{ $t('page.quartz.logPage.triggerCron') }}
          </span>
          <span v-else class="text-xs text-muted-foreground">—</span>
        </template>

        <!-- 通用日期时间渲染 -->
        <template #datetime="{ row, column }">
          {{ (row as any)[column.field] ? formatDateTime((row as any)[column.field]) : '-' }}
        </template>

        <!-- 执行时长 -->
        <template #duration="{ row }">
          {{ displayDuration(row) }}
        </template>

        <!-- 操作列 -->
        <template #action="{ row }">
          <div class="flex items-center justify-center gap-1">
            <Tooltip :title="$t('page.quartz.logPage.detail')">
              <i class="vxe-icon-info-circle-fill text-primary cursor-pointer hover:opacity-80 px-1" @click="handleDetail(row)"></i>
            </Tooltip>
            <!-- 操作列紧贴表格右边界，用 topRight 让气泡向左展开：
                 居中对齐会被 antd 向左挤以避开右边界，导致箭头不再指向图标 -->
            <Tooltip
              v-if="row.status === LogStatusEnum.INTERRUPTED"
              :title="rerunTip(row)"
              placement="topRight"
            >
              <!-- 不可重跑时保留 hover 事件，否则灰掉的图标没有任何提示 -->
              <i
                class="vxe-icon-refresh text-warning px-1"
                :class="
                  canClickRerun(row)
                    ? 'cursor-pointer hover:opacity-80'
                    : 'cursor-not-allowed opacity-50'
                "
                @click="canClickRerun(row) && handleRerun(row)"
              ></i>
            </Tooltip>
            <!-- 中断：仅运行中可操作，终止当前执行 -->
            <Tooltip
              v-if="row.status === LogStatusEnum.RUNNING"
              :title="
                isInterrupting(row.logId)
                  ? $t('page.quartz.logPage.interrupting')
                  : $t('page.quartz.logPage.interrupt')
              "
              placement="topRight"
            >
              <!-- 用 vxe 字体图标：与详情图标同一 em 盒，大小天然一致；描边样式避免实心块过重 -->
              <i
                class="vxe-icon-no-drop px-1"
                :style="{ color: 'hsl(var(--destructive))' }"
                :class="
                  isInterrupting(row.logId)
                    ? 'cursor-not-allowed opacity-50'
                    : 'cursor-pointer hover:opacity-80'
                "
                @click="!isInterrupting(row.logId) && handleInterrupt(row)"
              ></i>
            </Tooltip>
          </div>
        </template>
      </Grid>

      <!-- 日志清理配置对话框 -->
      <Modal
        v-model:open="cleanupModalVisible"
        :title="$t('page.quartz.logPage.cleanupConfigTitle')"
        :width="640"
        centered
        destroyOnClose
        :confirm-loading="cleanupSaving"
        :ok-text="$t('page.quartz.logPage.cleanupSave')"
        :cancel-text="$t('page.quartz.logPage.cancel')"
        wrapClassName="quartz-log-cleanup-modal"
        @ok="handleSaveCleanup"
      >
        <div class="space-y-4">
          <!-- 概览：当前日志总量 + 自动清理主开关 -->
          <div
            class="flex items-center justify-between gap-3 rounded-lg bg-muted/40 px-3 py-2.5"
          >
            <span class="text-xs text-muted-foreground">
              {{ $t('page.quartz.logPage.cleanupCurrentTotal') }}
              <span class="ml-1 text-sm font-semibold tabular-nums text-foreground">
                {{ logTotalText }}
              </span>
              <span class="ml-0.5">
                {{ $t('page.quartz.logPage.unitCount') }}
              </span>
            </span>
            <span class="flex items-center gap-2">
              <span class="text-xs text-muted-foreground">
                {{ $t('page.quartz.logPage.cleanupEnable') }}
              </span>
              <Switch
                :checked="cleanupEnabled"
                size="small"
                @change="handleCleanupToggle"
              />
            </span>
          </div>

          <!-- 开关关闭时说明「不做任何自动清理」，行内参数同步置灰 -->
          <p
            v-if="!cleanupEnabled"
            class="rounded-md bg-muted/40 px-3 py-2 text-xs leading-5 text-muted-foreground"
          >
            {{ $t('page.quartz.logPage.cleanupEnableHint') }}
          </p>

          <div class="overflow-hidden rounded-lg border border-border/60">
            <div
              class="grid grid-cols-[88px_140px_minmax(0,1fr)] items-center gap-x-4 px-3 py-2.5"
            >
              <span class="text-[13px]">
                {{ $t('page.quartz.logPage.cleanupRetentionDays') }}
              </span>
              <InputNumber
                v-model:value="cleanupRetentionDays"
                :min="0"
                :max="3650"
                :disabled="!cleanupEnabled"
                :addon-after="$t('page.quartz.logPage.unitDays')"
                class="w-full"
                size="middle"
              />
              <span class="text-xs leading-5 text-muted-foreground">
                {{ $t('page.quartz.logPage.cleanupRetentionDaysHint') }}
              </span>
            </div>
            <div
              class="grid grid-cols-[88px_140px_minmax(0,1fr)] items-center gap-x-4 border-t border-border/60 px-3 py-2.5"
            >
              <span class="text-[13px]">
                {{ $t('page.quartz.logPage.cleanupMaxCount') }}
              </span>
              <InputNumber
                v-model:value="cleanupMaxCount"
                :min="0"
                :max="10000000"
                :disabled="!cleanupEnabled"
                :addon-after="$t('page.quartz.logPage.unitCount')"
                class="w-full"
                size="middle"
              />
              <span class="text-xs leading-5 text-muted-foreground">
                {{ $t('page.quartz.logPage.cleanupMaxCountHint') }}
              </span>
            </div>
            <div
              class="grid grid-cols-[88px_140px_minmax(0,1fr)] items-center gap-x-4 border-t border-border/60 px-3 py-2.5"
            >
              <span class="text-[13px]">
                {{ $t('page.quartz.logPage.cleanupInterval') }}
              </span>
              <InputNumber
                v-model:value="cleanupIntervalHours"
                :min="1"
                :max="168"
                :disabled="!cleanupEnabled"
                :addon-after="$t('page.quartz.logPage.unitHours')"
                class="w-full"
                size="middle"
              />
              <span class="text-xs leading-5 text-muted-foreground">
                {{ $t('page.quartz.logPage.cleanupIntervalHint') }}
              </span>
            </div>
          </div>
        </div>
      </Modal>

      <!-- 详情对话框 -->
      <Modal v-model:open="detailModalVisible" :title="$t('page.quartz.logPage.logDetail')" width="800px"
        :body-style="{ padding: '24px' }" :footer="null" :destroyOnClose="true" centered
        wrapClassName="quartz-log-detail-modal">
        <div v-if="logDetail" class="log-detail">
          <!-- 顶部：标题 + 状态标签 -->
          <div class="detail-header">
            <span class="header-title">{{ logDetail.jobName }} · {{ logDetail.jobGroup }}</span>
            <div class="flex items-center gap-2">
              <Tag v-if="logDetail.triggerType === 'Recovery'" color="cyan">
                {{ $t('page.quartz.logPage.triggerRecovery') }}
              </Tag>
              <Tag :color="logStatusMap[logDetail.status]?.status || 'default'">
                {{ logStatusMap[logDetail.status]?.text?.() || $t('page.quartz.logPage.unknown') }}
              </Tag>
            </div>
          </div>

          <!-- 正文按需加载中：避免先用列表字段渲染出空内容 -->
          <div v-if="detailLoading" class="py-10 text-center">
            <Spin />
          </div>

          <template v-else>
          <!-- 基础元数据 -->
          <Descriptions :column="3" size="small" bordered class="detail-desc">
            <DescriptionsItem :label="$t('page.quartz.logPage.executionDuration')" :span="1">
              {{ formatDuration(logDetail.duration) }}
            </DescriptionsItem>
            <DescriptionsItem :label="$t('page.quartz.logPage.startTime')">
              {{ formatDateTime(logDetail.startTime) }}
            </DescriptionsItem>
            <DescriptionsItem :label="$t('page.quartz.logPage.endTime')">
              {{ logDetail.endTime ? formatDateTime(logDetail.endTime) : '—' }}
            </DescriptionsItem>
          </Descriptions>

          <!-- 恢复信息：仅中断记录或补偿记录展示 -->
          <div
            v-if="logDetail.status === LogStatusEnum.INTERRUPTED || logDetail.triggerType === 'Recovery'"
            class="recovery-panel"
          >
            <div class="recovery-panel__header">
              <span>{{ $t('page.quartz.logPage.recoveryInfo') }}</span>
              <Tag v-if="logDetail.triggerType === 'Recovery'" color="cyan">
                {{ $t('page.quartz.logPage.triggerRecovery') }}
              </Tag>
            </div>
            <div class="recovery-panel__grid">
              <div class="recovery-item">
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.triggerSource') }}
                </span>
                <span class="recovery-item__value">
                  {{ triggerTypeMap[(logDetail.triggerType || 'Unknown') as TriggerType]?.text?.() || $t('page.quartz.logPage.triggerUnknown') }}
                </span>
              </div>
              <div v-if="logDetail.triggerType === 'Recovery'" class="recovery-item">
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.sourceOriginalTime') }}
                </span>
                <span class="recovery-item__value">
                  {{ formatDateTime(logDetail.recoverySourceStartTime || logDetail.startTime) }}
                </span>
              </div>
              <div v-if="logDetail.triggerType === 'Recovery'" class="recovery-item">
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.sourceAttempt') }}
                </span>
                <span class="recovery-item__value">
                  {{ logDetail.recoveryAttempt ?? 2 }}
                </span>
              </div>
              <div v-if="logDetail.heartbeatTime" class="recovery-item">
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.lastHeartbeat') }}
                </span>
                <span class="recovery-item__value">
                  {{ formatDateTime(logDetail.heartbeatTime) }}
                </span>
              </div>
              <div
                v-if="logDetail.status === LogStatusEnum.INTERRUPTED"
                class="recovery-item"
              >
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.compensationStatus') }}
                </span>
                <span class="recovery-item__value">
                  {{ compensationStatusText(logDetail.compensationStatus) }}
                </span>
              </div>
              <div
                v-if="
                  logDetail.status === LogStatusEnum.INTERRUPTED &&
                  interruptModeText(logDetail)
                "
                class="recovery-item"
              >
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.interruptMode') }}
                </span>
                <span class="recovery-item__value">
                  {{ interruptModeText(logDetail) }}
                </span>
              </div>
              <div v-if="logDetail.skipReason" class="recovery-item recovery-item--wide">
                <span class="recovery-item__label">
                  {{ $t('page.quartz.logPage.skipReason') }}
                </span>
                <span class="recovery-item__value">
                  {{ manualInterruptText(logDetail.skipReason) }}
                </span>
              </div>
            </div>
          </div>

          <!-- 内容区 -->
          <div class="detail-body">
            <section class="detail-section">
              <div class="section-title">{{ $t('page.quartz.logPage.executionInfo') }}</div>
              <pre class="code-panel">{{ logDetail.message || $t('page.quartz.logPage.noExecutionInfo') }}</pre>
            </section>

            <section v-if="logDetail.errorMessage" class="detail-section">
              <div class="section-title">
                {{ $t('page.quartz.logPage.errorInfo') }}
                <span class="section-tag section-tag--error">Error</span>
              </div>
              <pre class="code-panel code-panel--error">{{ logDetail.errorMessage }}</pre>
            </section>

            <section v-if="logDetail.exception" class="detail-section">
              <div class="section-title">
                {{ $t('page.quartz.logPage.exceptionInfo') }}
                <span class="section-tag section-tag--error">Exception</span>
                <span class="section-actions">
                  <Button type="link" size="small" @click="handleCopyDetailContent(logDetail?.exception)">
                    {{ $t('page.quartz.logPage.copyContent') }}
                  </Button>
                </span>
              </div>
              <pre class="code-panel code-panel--error">{{ logDetail.exception }}</pre>
            </section>

            <section v-if="logDetail.result" class="detail-section">
              <div class="section-title">
                {{ $t('page.quartz.logPage.executionResult') }}
                <span class="section-tag section-tag--success">Result</span>
              </div>
              <pre class="code-panel">{{ formatJsonField(logDetail.result) }}</pre>
            </section>

            <section v-if="logDetail.jobData" class="detail-section">
              <div class="section-title">
                <span>{{ $t('page.quartz.logPage.jobData') }}</span>
                <span class="section-actions">
                  <Button type="link" size="small" @click="handleCopyDetailContent(formatJsonField(logDetail?.jobData))">
                    {{ $t('page.quartz.logPage.copyContent') }}
                  </Button>
                </span>
              </div>
              <pre class="code-panel">{{ formatJsonField(logDetail.jobData) }}</pre>
            </section>
          </div>
          </template>

          <!-- 底部按钮 -->
          <div class="detail-footer">
            <Tooltip
              v-if="logDetail.status === LogStatusEnum.INTERRUPTED"
              :title="rerunDisabledReason(logDetail)"
            >
              <span class="mr-2 inline-flex">
                <Button
                  :loading="isRerunning(logDetail.logId)"
                  :disabled="!canClickRerun(logDetail)"
                  @click="handleRerun(logDetail)"
                >
                  {{ $t('page.quartz.logPage.rerun') }}
                </Button>
              </span>
            </Tooltip>
            <Button @click="detailModalVisible = false" type="primary">
              {{ $t('page.quartz.logPage.close') }}
            </Button>
          </div>
        </div>
      </Modal>
    </template>
  </Page>
</template>

<style scoped>
/* 工具栏：左侧配置入口，右侧快捷筛选与清空 */
.log-toolbar {
  display: flex;
  width: 100%;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

/* 「仅看异常」是开关型按钮：hover 只做轻提示，选中态常驻高亮，点击有下沉反馈 */
.log-attention-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  height: 32px;
  padding: 0 15px;
  font-family: inherit;
  font-size: 14px;
  line-height: 1;
  color: hsl(var(--foreground));
  white-space: nowrap;
  cursor: pointer;
  background: hsl(var(--card));
  border: 1px solid hsl(var(--border));
  border-radius: 6px;
  transition:
    color 0.18s ease,
    border-color 0.18s ease,
    background 0.18s ease,
    box-shadow 0.18s ease,
    transform 0.1s ease;
}

.log-attention-btn:hover {
  color: hsl(var(--destructive));
  background: hsl(var(--destructive) / 0.06);
  border-color: hsl(var(--destructive) / 0.45);
}

/* 按下瞬间轻微下沉，松开立即回弹，避免「点了没反应」的错觉 */
.log-attention-btn:active {
  background: hsl(var(--destructive) / 0.12);
  transform: scale(0.97);
}

.log-attention-btn:focus-visible {
  outline: 2px solid hsl(var(--destructive) / 0.35);
  outline-offset: 2px;
}

/* 选中态：浅红底 + 红色描边常驻，hover 再加深一档 */
.log-attention-btn.is-active {
  font-weight: 500;
  color: hsl(var(--destructive));
  background: hsl(var(--destructive) / 0.1);
  border-color: hsl(var(--destructive) / 0.55);
  box-shadow: inset 0 0 0 1px hsl(var(--destructive) / 0.12);
}

.log-attention-btn.is-active:hover {
  background: hsl(var(--destructive) / 0.16);
}

.log-attention-btn.is-active:active {
  background: hsl(var(--destructive) / 0.22);
}

/* ============ 详情对话框 ============ */
.log-detail {
  --space-lg: 20px;
}

/* 顶部：标题 + 状态标签 */
.detail-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  margin-bottom: var(--space-lg);
}

.header-title {
  font-size: 16px;
  font-weight: 600;
  color: hsl(var(--foreground));
  line-height: 1.4;
  word-break: break-word;
}

/* 恢复信息面板 */
.recovery-panel {
  margin-bottom: var(--space-lg);
  overflow: hidden;
  border: 1px solid hsl(var(--border));
  border-radius: 8px;
}

.recovery-panel__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding: 8px 12px;
  border-bottom: 1px solid hsl(var(--border));
  background: hsl(var(--muted) / 0.4);
  font-size: 12px;
  font-weight: 600;
}

.recovery-panel__grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 8px 20px;
  padding: 12px;
}

.recovery-item {
  display: flex;
  min-width: 0;
  align-items: baseline;
  gap: 8px;
  font-size: 12px;
  line-height: 1.6;
}

.recovery-item--wide {
  grid-column: 1 / -1;
}

.recovery-item__label {
  flex-shrink: 0;
  color: hsl(var(--muted-foreground));
}

.recovery-item__value {
  color: hsl(var(--foreground));
  word-break: break-all;
}

@media (max-width: 640px) {
  .recovery-panel__grid {
    grid-template-columns: 1fr;
  }
}

/* Descriptions 元数据 */
.detail-desc {
  margin-bottom: var(--space-lg);
}

/* 列宽按内容自适应，避免「执行时长」「时间」等短值被固定列宽挤到换行 */
.detail-desc :deep(.ant-descriptions-view table) {
  table-layout: auto;
}

.detail-desc :deep(.ant-descriptions-item-label) {
  min-width: 84px;
  white-space: nowrap;
}

.detail-desc :deep(.ant-descriptions-item-content) {
  white-space: nowrap;
}

@media (max-width: 640px) {
  .detail-desc :deep(.ant-descriptions-item-content) {
    white-space: normal;
  }
}

/* 内容区 */
.detail-body {
  display: flex;
  flex-direction: column;
  gap: var(--space-lg);
}

.detail-section {
  min-width: 0;
}

/* section 标题 */
.section-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  font-weight: 600;
  color: hsl(var(--foreground));
  margin-bottom: 8px;
}

.section-tag {
  font-size: 10px;
  font-weight: 700;
  padding: 1px 7px;
  border-radius: 3px;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  line-height: 1.5;
}

.section-tag--error {
  background: rgba(255, 77, 79, 0.1);
  color: #ff4d4f;
}

.section-tag--success {
  background: rgba(82, 196, 26, 0.1);
  color: #52c41a;
}

/* 内容区操作：复制按钮靠右，缩小为标题辅助操作 */
.section-actions {
  display: inline-flex;
  gap: 2px;
  align-items: center;
  margin-left: auto;
}

.section-actions :deep(.ant-btn) {
  padding: 0 4px;
  font-size: 12px;
}

/* 代码面板 */
.code-panel {
  margin: 0;
  padding: 12px 14px;
  background: hsl(var(--accent) / 0.5);
  border: 1px solid hsl(var(--border));
  border-radius: 6px;
  color: hsl(var(--foreground));
  font-family: 'SFMono-Regular', Consolas, 'Liberation Mono', Menlo, monospace;
  font-size: 12.5px;
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-word;
  overflow-x: auto;
  max-height: 360px;
  overflow-y: auto;
}

.code-panel--error {
  border-left: 3px solid #ff4d4f;
  background: rgba(255, 77, 79, 0.04);
}

/* 底部按钮 */
.detail-footer {
  margin-top: var(--space-lg);
  display: flex;
  justify-content: flex-end;
}
</style>
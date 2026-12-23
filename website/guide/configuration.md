---
description: 完整配置参考：存储、JWT 认证、文件路径、数据库迁移配置与配置优先级。
---

# 配置说明

## 1. 配置文件位置

Chet.QuartzNet.UI 读取宿主应用的 ASP.NET Core 配置系统，因此可以使用：

- `appsettings.json`
- `appsettings.{Environment}.json`
- 环境变量
- 命令行参数

所有配置集中在 `QuartzUI` 节下；数据库连接字符串放在 `ConnectionStrings` 节。后加载的配置源覆盖先加载的，优先级从低到高为：`appsettings.json` → `appsettings.{Environment}.json` → 环境变量 → 命令行参数。

## 2. 最小配置

```json
{
  "QuartzUI": {
    "JwtSecret": "Y2V0aFF1YXJ6TmV0VUlBdXRoZW50aWNhdGlvblNlY3JldA==",
    "JwtExpiresInMinutes": 360,
    "JwtIssuer": "Chet.QuartzNet.UI",
    "JwtAudience": "Chet.QuartzNet.UI",
    "UserName": "Admin",
    "Password": "123456"
  }
}
```

## 3. 配置项说明

### 3.1 认证

| 配置项 | 类型 | 说明 |
| --- | --- | --- |
| `JwtSecret` | string | JWT 签名密钥，生产环境务必替换 |
| `JwtExpiresInMinutes` | int | Token 有效期（分钟），默认 30 |
| `JwtIssuer` | string | JWT 签发者，默认 `Chet` |
| `JwtAudience` | string | JWT 接收方，默认 `Chet.QuartzNet.UI` |
| `UserName` | string | 登录用户名，默认 `Admin` |
| `Password` | string | 登录密码，默认 `123456` |

::: warning 安全提示
内置认证是单账号的轻量方案，用于保护管理界面，不等同于完整的用户体系。若需要多用户、角色、审计等能力，应在网关或宿主应用中接入统一的身份认证。

`JwtSecret` 还用于派生 PushPlus Token 的加密密钥；修改 `JwtSecret` 后，需要重新保存 PushPlus Token。
:::

### 3.2 存储

| 配置项 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `StorageType` | string | `File` | 存储类型：`File` / `Database` |
| `DatabaseProvider` | string | `SqlServer` | 数据库提供程序：`mysql`、`postgresql`、`sqlserver`、`sqlite` |
| `FileStoragePath` | string | `App_Data/QuartzJobs` | 文件存储目录；数据库模式下仍作为文件迁移的默认路径 |
| `EnableFileBackup` | bool | `true` | 是否启用文件存储自动备份 |
| `FileBackupPath` | string | `App_Data/QuartzJobs/Backup` | 文件备份目录 |
| `MaxBackupFiles` | int | `10` | 最大备份文件数 |
| `BackupIntervalSeconds` | int | `300` | 备份最小间隔（秒），小于等于 0 表示每次保存都备份 |
| `SchedulerName` | string | `QuartzUI_Scheduler` | 调度器名称 |
| `ThreadPoolSize` | int | `10` | Quartz 线程池大小 |

数据库存储还需要：

```json
{
  "ConnectionStrings": {
    "QuartzUI": "你的数据库连接字符串"
  }
}
```

### 3.3 API 作业安全配置

| 配置项 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `AllowPrivateNetwork` | bool | `true` | 是否允许 API 作业访问私有网络地址及 `.local` / `.internal` 主机名 |

默认允许访问私有网络地址，以兼容旧版本创建的内网 API 作业（例如 `http://172.30.5.76/...`），无需额外配置。如果应用只需要访问公网接口，建议关闭该选项以降低 SSRF 风险：

```json
{
  "QuartzUI": {
    "AllowPrivateNetwork": false
  }
}
```

开启（默认）时允许 RFC1918 私有网段（`10.0.0.0/8`、`172.16.0.0/12`、`192.168.0.0/16`）、共享地址空间（`100.64.0.0/10`）、IPv6 唯一本地地址（`fc00::/7`）以及 `.local` / `.internal` 主机名。无论该配置如何，回环地址、链路本地与云元数据地址（`169.254.0.0/16`、`fe80::/10`）、组播和保留地址始终禁止访问。API 作业仍强制校验 TLS 证书、禁止自动重定向并限制响应体 1 MB。修改配置后需重启应用生效。

### 3.4 数据迁移

`QuartzUI:Migration` 用于配置迁移面板中可选的数据库与文件来源：

```json
{
  "QuartzUI": {
    "Migration": {
      "BatchSize": 500,
      "ContinueOnError": false,
      "MaxErrorSamples": 20,
      "PauseSchedulerDuringMigration": false,
      "AllowReplace": false,
      "AllowAdHocConnectionString": false,
      "AdditionalStore": {
        "Provider": "MySQL",
        "ConnectionString": "Server=127.0.0.1;Port=3306;Database=quartzui;User=root;Password=***;"
      },
      "FileSources": [
        {
          "Name": "历史文件数据",
          "Path": "D:\\QuartzBackup\\QuartzJobs"
        }
      ]
    }
  }
}
```

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `AdditionalStore` | 空 | 可选，配置后可在当前存储与该数据库之间双向迁移 |
| `Profiles` | 空 | 旧版数据库配置档，仍然兼容，推荐改用 `AdditionalStore` |
| `FileSources` | 空 | 额外允许迁移的文件源目录 |
| `BatchSize` | 500 | 每批读写条数（1–2000） |
| `ContinueOnError` | false | 写入失败时是否继续后续批次 |
| `MaxErrorSamples` | 20 | 错误样本上限（1–200） |
| `PauseSchedulerDuringMigration` | false | 迁移期间是否暂停调度器 |
| `AllowReplace` | false | 是否允许「替换」写入模式 |
| `AllowAdHocConnectionString` | false | 是否允许 API 直接提交连接字符串 |

迁移的完整操作与安全建议见 [数据迁移](/guide/migration)。

## 4. 文件存储配置

```json
{
  "QuartzUI": {
    "StorageType": "File",
    "FileStoragePath": "App_Data/QuartzJobs",
    "JwtSecret": "Y2V0aFF1YXJ6TmV0VUlBdXRoZW50aWNhdGlvblNlY3JldA==",
    "JwtExpiresInMinutes": 360,
    "UserName": "Admin",
    "Password": "123456"
  }
}
```

- 相对路径按应用工作目录解析；
- 目录不存在时自动创建；
- 作业、日志、通知、系统设置分别以 JSON 文件形式保存。

## 5. 数据库存储配置

```json
{
  "ConnectionStrings": {
    "QuartzUI": "Server=localhost;Database=quartzui;User=root;Password=123456;"
  },
  "QuartzUI": {
    "StorageType": "Database",
    "DatabaseProvider": "mysql",
    "JwtSecret": "Y2V0aFF1YXJ6TmV0VUlBdXRoZW50aWNhdGlvblNlY3JldA==",
    "JwtExpiresInMinutes": 360,
    "UserName": "Admin",
    "Password": "123456"
  }
}
```

| 提供程序 | `DatabaseProvider` | 连接字符串示例 |
| --- | --- | --- |
| MySQL | `mysql` | `Server=localhost;Database=quartzui;User=root;Password=123456;` |
| PostgreSQL | `postgresql` | `Host=localhost;Port=5432;Database=quartzui;Username=postgres;Password=123456;` |
| SQL Server | `sqlserver` | `Data Source=localhost;Initial Catalog=quartzui;User Id=sa;Password=123456;TrustServerCertificate=true;` |
| SQLite | `sqlite` | `Data Source=quartzui.db` |

存储选型建议见 [存储模式](/guide/storage)。

## 6. 界面中的系统配置

以下内容不在 `appsettings.json` 中，而是保存在存储里，可在「系统配置」页修改：

- 服务名称、环境标识、服务描述；
- 停机策略：停机模式、排水超时；
- 中断恢复：补偿开关与延迟、心跳间隔、租约时长、补偿策略、最大执行次数、中断日志保留；
- 数据迁移入口。

日志清理配置（保留天数 / 最大条数 / 清理间隔）已迁移到「日志管理」页的「日志配置」。

其中停机与中断恢复属于**启动期配置**，保存后需重启应用生效；租约时长必须不小于心跳间隔的 2 倍。详见 [中断恢复与排水调度](/guide/recovery)。

这些配置会随数据迁移一起复制，详见 [系统配置](/modules/system-config)。

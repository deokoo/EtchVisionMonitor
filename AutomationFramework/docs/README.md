# AutomationFramework 工程文档索引

本目录收录 .NET 8 + WPF 通用半导体 / 自动化设备上位机框架的工程文档。框架版本 `1.0.0`，目标框架 `net8.0-windows`。

## 文档清单

| 文档 | 内容 | 适合读者 |
| --- | --- | --- |
| [01-架构设计.md](01-架构设计.md) | 分层架构、依赖方向、运行时数据流、模块边界、模拟/真实双模式、插件机制、主题/语言切换、状态与事件模型、关键设计决策 | 架构师、技术负责人 |
| [02-软件设计说明书.md](02-软件设计说明书.md) | 需求追踪、模块设计、关键类职责、设备模型、协议适配、相机/运动/工艺/SECS-GEM/E84、数据与报警、配置设计、用户权限、测试设计 | 详细设计评审、开发 |
| [03-接口API手册.md](03-接口API手册.md) | Core 主要接口、`Result` 约定、常用调用示例（C#）、扩展新设备/协议/插件的步骤 | 二次开发、集成工程师 |
| [04-部署与运维手册.md](04-部署与运维手册.md) | 环境要求、构建与运行命令、`appsettings.json` 说明、SQLite 数据库、日志、常见配置、无硬件演示步骤、FAQ | 部署、运维、测试 |
| [05-二次开发指南.md](05-二次开发指南.md) | 目录结构、开发规范、零 code-behind 约定、DependencyProperty 控件开发、新增设备/协议/ViewModel/视图/主题语言/插件的步骤与示例 | 项目交付开发者 |

## Mermaid 图示

| 图 | 内容 | 对应文档 |
| --- | --- | --- |
| [diagrams/architecture.mmd](diagrams/architecture.mmd) | 分层架构图：8 个项目的依赖方向与运行时关键数据流 | 01 第 2、3 章 |
| [diagrams/device-lifecycle.mmd](diagrams/device-lifecycle.mmd) | 设备生命周期状态图：连接状态、运行状态迁移、模式覆盖 | 01 第 8 章、02 第 5.5 节 |
| [diagrams/plugin-flow.mmd](diagrams/plugin-flow.mmd) | 插件加载流程图：Discover → Initialize → Start → Stop | 01 第 6 章、03 第 9 章 |

> `.mmd` 文件为 Mermaid 源码，可用 Mermaid Live Editor、VS Code Mermaid 插件或支持 Mermaid 的 Markdown 渲染器查看。

## 快速导航

- **想了解整体结构** → 从 [01-架构设计](01-架构设计.md) 开始，配合 [架构图](diagrams/architecture.mmd)。
- **想查某个接口怎么用** → [03-接口API手册](03-接口API手册.md) 的"常用调用示例"章节。
- **想无硬件跑起来看看** → [04-部署与运维手册](04-部署与运维手册.md) 的"无硬件演示步骤"。
- **想加一种设备 / 协议 / 插件 / 页面** → [05-二次开发指南](05-二次开发指南.md) 的对应章节。
- **想确认某个错误码 / 数据表 / 配置项** → [02-软件设计说明书](02-软件设计说明书.md) 与 [04-部署与运维手册](04-部署与运维手册.md)。

## 源码锚点

- 解决方案与构建：`AutomationFramework.sln`、`Directory.Build.props`、`Directory.Packages.props`
- Core 契约：`src/AutomationFramework.Core/Abstractions/`、`Enums/DeviceEnums.cs`、`Results/Result.cs`
- 业务编排：`src/AutomationFramework.Application/Services/`
- 设备与协议实现：`src/AutomationFramework.Infrastructure/Devices/`、`Communication/`、`Data/`、`Services/`
- UI：`src/AutomationFramework.Controls/`、`src/AutomationFramework.Presentation/`
- 入口：`src/AutomationFramework.App/App.xaml.cs`、`appsettings.json`
- 插件示例：`plugins/AutomationFramework.Plugins.Sample/`
- 单元测试：`tests/AutomationFramework.Tests/`

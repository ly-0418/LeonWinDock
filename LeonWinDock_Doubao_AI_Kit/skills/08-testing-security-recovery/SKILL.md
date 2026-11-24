---
name: windows-desktop-testing-security
description: Testing, security, compatibility, and recovery practices for LeonWinDock Windows desktop software.
---

# Windows 桌面测试、安全与恢复

## 目标
确保桌面工具在异常、升级、退出和系统环境变化时可恢复。

## 测试范围
- 单元测试：配置、状态转换、动画参数和业务逻辑。
- 集成测试：Win32 封装、系统服务和进程生命周期。
- UI 测试：Dock、TopBar、设置中心、焦点和键盘交互。
- 兼容性：Windows 11 版本、DPI、刷新率、多显示器、睡眠唤醒和 Explorer 重启。
- 故障测试：进程崩溃、强制退出、启动失败、配置损坏和升级中断。

## 安全要求
- 默认最小权限。
- 文件写入采用备份/原子替换策略。
- 高风险系统操作必须用户确认。
- 不将任意命令执行接口开放给不可信远程服务。
- 记录必要诊断信息，但不记录密钥和敏感数据。

## 任务栏恢复
在实现隐藏功能前，先实现并测试恢复机制。验证正常退出、崩溃、启动失败、更新失败、Explorer 重启等路径。恢复机制不能只依赖设置窗口或 Dock UI 正常运行。

## 交付
输出测试矩阵、复现步骤、通过/失败结果、已知限制和回滚方案。

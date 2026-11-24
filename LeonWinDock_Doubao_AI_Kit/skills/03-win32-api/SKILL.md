---
name: Win32 与 Windows Shell 工程
description: 实现窗口句柄、消息循环、Shell、任务栏、托盘和系统交互；要求核实 API 和恢复路径。
---

# 目标
安全使用公开 Win32 API 实现 Windows 桌面集成。

## 重点领域
HWND 生命周期、窗口样式、消息循环、DPI、显示器变化、焦点与激活、Shell 通知、任务栏和 AppBar 行为。

## 强制规则
- 核实 P/Invoke 签名、结构体布局、字符集、CallingConvention 和句柄类型。
- 优先使用 Microsoft Learn / Windows SDK 官方文档。
- 明确 API 的最低系统版本、返回值、错误码和权限要求。
- 正确处理 WM_DISPLAYCHANGE、DPI 变化、会话切换、Explorer 重启等相关事件（仅在适用时）。
- 不使用未公开 Shell 接口作为关键功能的唯一实现。
- 不注入其他进程，不修改系统文件。
- 任务栏隐藏/恢复必须先设计故障恢复，再实现隐藏；默认不启用破坏性行为。

## 输出
列出 API、用途、兼容性、错误处理、资源释放、恢复方案和测试矩阵。对不确定的系统行为明确标注待实测。

---
name: Windows Composition 动画工程
description: 设计 Dock、TopBar、弹出面板的高质量 GPU 合成动画和性能策略。
---

# 目标
使用 Windows Composition 实现自然、连续、低延迟的桌面动画。

## 重点
Visual、Compositor、CompositionAnimation、KeyFrameAnimation、ExpressionAnimation、ImplicitAnimation、弹簧/缓动、阴影、裁剪、透明度和缩放。

## 动画规范
- 优先让动画由 Composition 合成系统驱动，避免逐帧回调 UI 线程。
- Dock 放大需考虑鼠标位置、邻近图标衰减、边缘空间和快速移动时的连续性。
- 动画必须可中断、可反向、可重复触发，且状态最终一致。
- 对 Visual、动画对象、事件和互操作资源定义清晰生命周期。
- 避免每帧创建对象、分配大量内存或执行同步 I/O。
- 模糊和透明效果需提供性能降级选项。

## 验证
在目标刷新率和不同 DPI/多显示器环境下测试帧时间、输入响应、CPU/GPU、内存和动画中断行为。
不要仅凭代码推断“60 FPS”或“零卡顿”；必须实测。

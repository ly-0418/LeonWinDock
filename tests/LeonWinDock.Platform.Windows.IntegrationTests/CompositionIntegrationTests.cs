using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>Composition 绑定、视觉树与失败清理路径。</summary>
[Trait("Category", "DesktopIntegration")]
public class CompositionIntegrationTests
{
    [DesktopFact]
    public void AttachesVisualTreeAndDetaches()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();

            Assert.True(composition.IsSupported);
            composition.Attach(host.Window.Handle);
            Assert.True(composition.IsAttached);

            composition.Resize(320f, 200f);

            var sprite = composition.CreateSpriteVisual(new RgbaColor(0, 120, 215, 200));
            sprite.SetBounds(16f, 16f, 120f, 80f);
            sprite.SetOpacity(0.6f);

            composition.Root.AddChild(sprite);
            Assert.Equal(1, composition.Root.ChildCount);

            Assert.True(composition.Root.RemoveChild(sprite));
            Assert.Equal(0, composition.Root.ChildCount);
            sprite.Dispose();

            composition.Detach();
            Assert.False(composition.IsAttached);
        });
    }

    [DesktopFact]
    public void RepeatedAttachToSameWindowIsIdempotent()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();

            composition.Attach(host.Window.Handle);

            var sprite = composition.CreateSpriteVisual(new RgbaColor(0, 120, 215, 200));
            sprite.SetBounds(8f, 8f, 64f, 48f);
            composition.Root.AddChild(sprite);

            // 重复绑定同一窗口不应重建视觉树，已有子节点必须保留。
            composition.Attach(host.Window.Handle);

            Assert.True(composition.IsAttached);
            Assert.Equal(1, composition.Root.ChildCount);
        });
    }

    [DesktopFact]
    public void InvalidHandleFailsAndLeavesHostReusable()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();

            Assert.Throws<CompositionInitializationException>(() => composition.Attach(new nint(1)));
            Assert.False(composition.IsAttached);

            // 失败清理后应能重新绑定真实窗口。
            composition.Attach(host.Window.Handle);
            Assert.True(composition.IsAttached);

            composition.Detach();
        });
    }

    [DesktopFact]
    public void ZeroHandleIsRejected()
    {
        DesktopTestRunner.Run(() =>
        {
            using var composition = new CompositionHost();
            Assert.Throws<CompositionInitializationException>(() => composition.Attach(0));
            Assert.False(composition.IsAttached);
        });
    }
}

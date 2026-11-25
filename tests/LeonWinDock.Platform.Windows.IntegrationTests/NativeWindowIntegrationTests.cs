using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>原生窗口宿主的创建、显示、关闭与线程约束。</summary>
[Trait("Category", "DesktopIntegration")]
public class NativeWindowIntegrationTests
{
    [DesktopFact]
    public void HostCreatesWindowAndClosesThroughMessageLoop()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions
            {
                Title = "LeonWinDock 窗口宿主测试",
                Width = 320,
                Height = 200,
            });

            var window = host.Window;
            Assert.NotEqual(0, window.Handle);
            Assert.False(window.IsVisible);

            host.Show();
            Assert.True(window.IsVisible);

            Assert.True(host.RequestClose());
            Assert.Equal(0, host.RunMessageLoop());

            Assert.False(window.IsCreated);
        });
    }

    [DesktopFact]
    public void DestroyIsIdempotent()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            var window = host.Window;

            window.Destroy();
            window.Destroy();
            window.Destroy();

            Assert.False(window.IsCreated);
            Assert.False(window.IsVisible);
        });
    }

    [DesktopFact]
    public void WindowRejectsAccessFromAnotherThread()
    {
        NativeWindowHost? host = null;
        using var ready = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);

        var thread = new Thread(() =>
        {
            using var ownedHost = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            host = ownedHost;
            ready.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        try
        {
            Assert.True(ready.Wait(TimeSpan.FromSeconds(10)), "窗口线程未在限定时间内就绪。");
            var window = host!.Window;

            Assert.Throws<InvalidOperationException>(() => window.SetTitle("跨线程调用"));
            Assert.Throws<InvalidOperationException>(() => window.Show());
        }
        finally
        {
            release.Set();
            thread.Join(TimeSpan.FromSeconds(10));
        }
    }
}

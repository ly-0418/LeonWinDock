using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class CompositionIconNodeIntegrationTests
{
    [DesktopFact]
    public void RendererCreatesAttachesUpdatesAndDisposesIconNode()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(320f, 200f);
                var renderer = composition.CreateIconRenderer();
                Assert.Throws<InvalidOperationException>(() => composition.CreateIconRenderer());

                var asset = provider.GetIconAsync(new AppIconRequest
                {
                    ItemKind = AppItemKind.Win32Application,
                    Icon = new AppIconDescriptor(),
                    LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
                    TargetPixelSize = 64,
                }).GetAwaiter().GetResult().Asset;
                Assert.NotNull(asset);

                var node = renderer.CreateIconNode(asset!.EncodedImage, 64, 64, 48f);
                Assert.True(node.IsReady);
                node.AttachTo(composition.Root);
                Assert.Equal(1, composition.Root.ChildCount);
                Assert.Equal(1, composition.ActiveIconNodeCount);
                Assert.Equal(64, node.PixelWidth);
                Assert.Equal(48f, node.DisplaySizeDip);
                node.SetOpacity(1f);
                Assert.Equal(1f, node.Opacity);

                node.SetDisplaySizeDip(64f);
                Assert.Equal(64f, node.DisplaySizeDip);
                node.Dispose();
                Assert.Equal(0, composition.Root.ChildCount);
                Assert.Equal(0, composition.ActiveIconNodeCount);
                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void RendererCreatesOneGraphicsDevicePerLiveNodeAndReleasesThem()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 480, Height = 200 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            var nodes = new List<CompositionIconNode>(4);
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(480f, 200f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 64);
                for (var i = 0; i < 4; i++)
                {
                    var node = renderer.CreateIconNode(asset.EncodedImage, 64, 64, 48f);
                    Assert.True(node.IsReady);
                    node.AttachTo(composition.Root);
                    nodes.Add(node);
                }

                Assert.Equal(4, composition.ActiveIconNodeCount);
                Assert.Equal(4, GetNonPublicProperty<int>(renderer, "GraphicsDeviceCount"));

                foreach (var node in nodes)
                {
                    node.Dispose();
                }

                nodes.Clear();
                Assert.Equal(0, composition.ActiveIconNodeCount);
                Assert.Equal(0, GetNonPublicProperty<int>(renderer, "GraphicsDeviceCount"));

                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                foreach (var node in nodes)
                {
                    node.Dispose();
                }

                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void InvalidPngFailsTransactionallyWithoutAttachingNode()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(240f, 160f);
            var renderer = composition.CreateIconRenderer();

            Assert.ThrowsAny<Exception>(() =>
                renderer.CreateIconNode(new byte[] { 1, 2, 3, 4 }, 64, 64, 48f));
            Assert.Equal(0, composition.Root.ChildCount);

            composition.ReleaseIconRenderer();
            composition.Detach();
        });
    }

    [DesktopFact]
    public void DisposeDuringDrawDefersReleaseUntilEndDraw()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = provider.GetIconAsync(new AppIconRequest
                {
                    ItemKind = AppItemKind.Win32Application,
                    Icon = new AppIconDescriptor(),
                    LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
                    TargetPixelSize = 64,
                }).GetAwaiter().GetResult().Asset;
                var node = renderer.CreateIconNode(asset!.EncodedImage, 64, 64, 48f);

                InvokeNonPublic(node, "BeginDraw");
                node.Dispose();
                Assert.False(node.IsDisposed);
                InvokeNonPublic(node, "EndDraw");
                Assert.True(node.IsDisposed);
                Assert.Equal(0, composition.ActiveIconNodeCount);

                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void DisposeFromAnotherThreadIsRejectedWithoutReleasingNode()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = provider.GetIconAsync(new AppIconRequest
                {
                    ItemKind = AppItemKind.Win32Application,
                    Icon = new AppIconDescriptor(),
                    LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
                    TargetPixelSize = 64,
                }).GetAwaiter().GetResult().Asset;
                Assert.NotNull(asset);
                Assert.Equal(64, asset!.PixelWidth);
                var node = renderer.CreateIconNode(asset!.EncodedImage, 64, 64, 48f);

                Exception? crossThreadError = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        node.Dispose();
                    }
                    catch (Exception exception)
                    {
                        crossThreadError = exception;
                    }
                });
                thread.Start();
                thread.Join();
                Assert.IsType<InvalidOperationException>(crossThreadError);
                Assert.False(node.IsDisposed);
                Assert.Equal(1, composition.ActiveIconNodeCount);

                node.Dispose();
                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void EndDrawFailureWithPendingDisposeReleasesNode()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 64);
                var node = renderer.CreateIconNode(asset.EncodedImage, 64, 64, 48f);

                InvokeNonPublic(node, "BeginDraw");
                SetNonPublicProperty(node, "EndDrawFailureHResultForTest", unchecked((int)0x80004005));
                node.Dispose();
                Assert.False(node.IsDisposed);

                var invocation = Assert.Throws<System.Reflection.TargetInvocationException>(
                    () => InvokeNonPublic(node, "EndDraw"));
                Assert.IsType<InvalidOperationException>(invocation.InnerException);
                Assert.True(node.IsDisposed);
                Assert.Equal(0, composition.ActiveIconNodeCount);

                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void HostDisposeDuringActiveDrawFailsControlledWithoutAv()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 64);
                var node = renderer.CreateIconNode(asset.EncodedImage, 64, 64, 48f);
                InvokeNonPublic(node, "BeginDraw");

                var error = Assert.Throws<InvalidOperationException>(() => composition.Dispose());
                Assert.Contains("图标节点", error.Message);
                Assert.False(node.IsDisposed);

                InvokeNonPublic(node, "EndDraw");
                node.Dispose();
                composition.ReleaseIconRenderer();
                composition.Detach();
                composition.Dispose();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void DisposeIsIdempotentAndRejectsPostDisposeOperations()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 64);
                var node = renderer.CreateIconNode(asset.EncodedImage, 64, 64, 48f);
                node.AttachTo(composition.Root);

                node.Dispose();
                node.Dispose();
                Assert.True(node.IsDisposed);
                Assert.Equal(0, composition.ActiveIconNodeCount);
                Assert.Throws<ObjectDisposedException>(() => node.AttachTo(composition.Root));
                Assert.Throws<ObjectDisposedException>(() => node.SetDisplaySizeDip(80f));
                Assert.Throws<ObjectDisposedException>(() => node.SetOpacity(1f));

                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void InjectedDeviceLostIsReportedAndRendererCanBeRebuilt()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 160 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(240f, 160f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 64);

                SetNonPublicProperty(renderer, "ForcedCreateNodeFailureHResultForTest", unchecked((int)0x887A0005));
                var lost = Assert.Throws<CompositionDeviceLostException>(
                    () => renderer.CreateIconNode(asset.EncodedImage, 64, 64, 48f));
                Assert.True(renderer.IsDeviceLost);
                Assert.Equal(1, renderer.Generation);

                composition.ReleaseIconRenderer();
                var rebuilt = composition.CreateIconRenderer();
                Assert.False(rebuilt.IsDeviceLost);
                var node = rebuilt.CreateIconNode(asset.EncodedImage, 64, 64, 48f);
                Assert.True(node.IsReady);
                node.AttachTo(composition.Root);
                Assert.Equal(1, composition.ActiveIconNodeCount);

                node.Dispose();
                composition.ReleaseIconRenderer();
                composition.Detach();
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    private static AppIconAsset LoadNotepadAsset(WindowsAppIconProvider provider, int size)
    {
        var asset = provider.GetIconAsync(new AppIconRequest
        {
            ItemKind = AppItemKind.Win32Application,
            Icon = new AppIconDescriptor(),
            LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
            TargetPixelSize = size,
        }).GetAwaiter().GetResult().Asset;
        Assert.NotNull(asset);
        return asset!;
    }

    private static void InvokeNonPublic(object target, string methodName)
    {
        var method = target.GetType().GetMethod(
            methodName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(method);
        method!.Invoke(target, null);
    }

    private static void SetNonPublicProperty(object target, string propertyName, object? value)
    {
        var property = target.GetType().GetProperty(
            propertyName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(property);
        property!.SetValue(target, value);
    }

    private static T GetNonPublicProperty<T>(object target, string propertyName)
    {
        var property = target.GetType().GetProperty(
            propertyName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(property);
        object? value = property!.GetValue(target);
        Assert.NotNull(value);
        return Assert.IsType<T>(value);
    }
}

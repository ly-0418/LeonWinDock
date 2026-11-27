using System.Runtime.InteropServices;
using Windows.Foundation;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>Composition/D2D 原始 vtable 方法签名。</summary>
internal static class CompositionDelegates
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int CreateGraphicsDeviceDelegate(
        IntPtr self,
        IntPtr renderingDevice,
        out IntPtr result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int BeginDrawDelegate(
        IntPtr self,
        IntPtr updateRect,
        ref Guid iid,
        out IntPtr updateObject,
        out Point updateOffset);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int EndDrawDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate void ClearDelegate(IntPtr self, ref D2DColorF color);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate void SetDpiDelegate(IntPtr self, float dpiX, float dpiY);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int CreateBitmapFromWicBitmapDelegate(
        IntPtr self,
        IntPtr wicSource,
        IntPtr bitmapProperties,
        out IntPtr bitmap);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate void DrawBitmapDelegate(
        IntPtr self,
        IntPtr bitmap,
        ref D2DRectF destination,
        float opacity,
        int interpolationMode,
        IntPtr sourceRectangle);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct D2DColorF
    {
        public D2DColorF(float r, float g, float b, float a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public readonly float R;
        public readonly float G;
        public readonly float B;
        public readonly float A;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct D2DRectF
    {
        public D2DRectF(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public readonly float Left;
        public readonly float Top;
        public readonly float Right;
        public readonly float Bottom;
    }
}

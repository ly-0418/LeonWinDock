using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 把 Win32、Shell、COM/HRESULT 错误映射为稳定的 Core 失败分类。
/// Message 只保留操作类别和错误码，不拼接目标路径或参数 token。
/// </summary>
internal static class LaunchFailureMapper
{
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorBadFormat = 11;
    private const int ErrorInvalidParameter = 87;
    private const int ErrorExeMachineTypeMismatch = 216;
    private const int ErrorExeMachineTypeMismatch2 = 193;
    private const int ErrorSharingViolation = 32;
    private const int ErrorNoAssociation = 1155;

    private const int SeErrFileNotFound = 2;
    private const int SeErrPathNotFound = 3;
    private const int SeErrAccessDenied = 5;
    private const int SeErrOutOfMemory = 8;
    private const int SeErrShare = 26;
    private const int SeErrAssocIncomplete = 27;
    private const int SeErrDdeTimeout = 28;
    private const int SeErrDdeFail = 29;
    private const int SeErrDdeBusy = 30;
    private const int SeErrNoAssoc = 31;
    private const int SeErrDllNotFound = 32;

    private const int ErrorInstallPackageNotFound = unchecked((int)0x80073CF1);
    private const int ErrorPackageNotRegistered = unchecked((int)0x80270254);
    private const int ErrorPackageNotFoundLegacy = unchecked((int)0x80070490);
    private const int ErrorFileNotFoundHResult = unchecked((int)0x80070002);
    private const int ErrorAccessDeniedHResult = unchecked((int)0x80070005);
    private const int ErrorInvalidArgumentHResult = unchecked((int)0x80070057);
    private const int RpcChangedMode = unchecked((int)0x80010106);
    private const int RpcWrongThread = unchecked((int)0x8001010E);
    private const int ComNotInitialized = unchecked((int)0x800401F0);
    private const int EFail = unchecked((int)0x80004005);

    internal static AppLaunchResult MapException(Exception exception, AppLaunchKind kind)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is Win32Exception win32Exception)
        {
            return MapWin32(win32Exception.NativeErrorCode, kind);
        }

        if (exception is UnauthorizedAccessException)
        {
            return Failure(AppLaunchFailureKind.AccessDenied, "Access denied while launching.");
        }

        if (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Failure(AppLaunchFailureKind.SourceNotFound, "Launch source was not found.");
        }

        if (exception is ArgumentException)
        {
            return Failure(AppLaunchFailureKind.InvalidRequest, "Launch request was invalid.");
        }

        if (exception is COMException comException)
        {
            return kind == AppLaunchKind.PackagedApplication
                ? MapActivation(comException.HResult)
                : MapCom(comException.HResult, "COM launch");
        }

        if (exception is IOException)
        {
            return Failure(AppLaunchFailureKind.ProcessStartFailed, "Launch failed with an I/O error.");
        }

        return Failure(AppLaunchFailureKind.Unknown, "Launch failed with an unexpected error.");
    }

    internal static AppLaunchResult MapWin32(int nativeErrorCode, AppLaunchKind kind)
    {
        var transient = nativeErrorCode == ErrorSharingViolation;
        var failureKind = nativeErrorCode switch
        {
            ErrorFileNotFound or ErrorPathNotFound => AppLaunchFailureKind.SourceNotFound,
            ErrorAccessDenied => AppLaunchFailureKind.AccessDenied,
            ErrorBadFormat or ErrorExeMachineTypeMismatch or ErrorExeMachineTypeMismatch2 =>
                AppLaunchFailureKind.InvalidExecutable,
            ErrorInvalidParameter => AppLaunchFailureKind.InvalidRequest,
            ErrorSharingViolation => AppLaunchFailureKind.ProcessStartFailed,
            _ => AppLaunchFailureKind.ProcessStartFailed,
        };

        return Failure(
            failureKind,
            $"Win32 launch failed (error {nativeErrorCode}).",
            transient);
    }

    internal static AppLaunchResult MapShell(int lastError, int instApp, AppLaunchKind kind)
    {
        var effectiveError = lastError != 0 ? lastError : instApp;
        var transient = effectiveError is SeErrDdeTimeout or SeErrDdeBusy;
        var failureKind = effectiveError switch
        {
            ErrorFileNotFound or ErrorPathNotFound or SeErrFileNotFound or SeErrPathNotFound =>
                AppLaunchFailureKind.SourceNotFound,
            ErrorAccessDenied or SeErrAccessDenied => AppLaunchFailureKind.AccessDenied,
            ErrorBadFormat or ErrorExeMachineTypeMismatch or ErrorExeMachineTypeMismatch2
                when kind == AppLaunchKind.ShortcutFile => AppLaunchFailureKind.InvalidShortcut,
            ErrorNoAssociation or SeErrNoAssoc => AppLaunchFailureKind.ShellFailure,
            SeErrShare or SeErrAssocIncomplete or SeErrDdeTimeout or SeErrDdeFail or SeErrDdeBusy
                or SeErrDllNotFound or SeErrOutOfMemory => AppLaunchFailureKind.ShellFailure,
            _ => AppLaunchFailureKind.ShellFailure,
        };

        return Failure(
            failureKind,
            $"Shell launch failed (last error {lastError}, hInstApp {instApp}).",
            transient);
    }

    internal static AppLaunchResult MapActivation(int hresult)
    {
        var failureKind = hresult switch
        {
            ErrorInstallPackageNotFound or ErrorPackageNotRegistered or ErrorPackageNotFoundLegacy =>
                AppLaunchFailureKind.PackageNotFound,
            ErrorFileNotFoundHResult => AppLaunchFailureKind.SourceNotFound,
            ErrorAccessDeniedHResult => AppLaunchFailureKind.AccessDenied,
            ErrorInvalidArgumentHResult => AppLaunchFailureKind.InvalidRequest,
            RpcChangedMode or RpcWrongThread or ComNotInitialized or EFail =>
                AppLaunchFailureKind.ComFailure,
            _ when hresult < 0 => AppLaunchFailureKind.Unknown,
            _ => AppLaunchFailureKind.Unknown,
        };

        return Failure(
            failureKind,
            $"Package activation failed (HRESULT=0x{hresult:X8}).");
    }

    internal static AppLaunchResult MapCom(int hresult, string operation)
    {
        var failureKind = hresult switch
        {
            RpcChangedMode or RpcWrongThread or ComNotInitialized or EFail =>
                AppLaunchFailureKind.ComFailure,
            _ when hresult < 0 => AppLaunchFailureKind.ComFailure,
            _ => AppLaunchFailureKind.Unknown,
        };

        return Failure(
            failureKind,
            $"{operation} failed (HRESULT=0x{hresult:X8}).");
    }

    internal static AppLaunchResult MapUnexpected(Exception exception, AppLaunchKind kind)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Failure(
            kind == AppLaunchKind.PackagedApplication ? AppLaunchFailureKind.ComFailure : AppLaunchFailureKind.Unknown,
            "Launch failed with an unexpected error.");
    }

    private static AppLaunchResult Failure(
        AppLaunchFailureKind kind,
        string message,
        bool isTransient = false) =>
        AppLaunchResult.Failed(new AppLaunchFailure
        {
            Kind = kind,
            Message = message,
            IsTransient = isTransient,
        });
}

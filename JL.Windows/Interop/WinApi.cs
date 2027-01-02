using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using JL.Core.Utilities;
using JL.Windows.Config;
using JL.Windows.External.Magpie;
using JL.Windows.GUI;
using JL.Windows.GUI.Popup;
using JL.Windows.Utilities;
using static JL.Windows.Interop.WinApi.NativeMethods;

namespace JL.Windows.Interop;

internal static partial class WinApi
{
#pragma warning disable IDE1006 // Naming rule violation
    internal static partial class NativeMethods
    {
        // ReSharper disable InconsistentNaming

        internal const uint SRCCOPY = 0x00CC0020;
        internal const uint DIB_RGB_COLORS = 0;
        internal const int GWL_EXSTYLE = -20;
        internal const nint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
        internal const nint WS_EX_COMPOSITED = 0x02000000;
        internal const nint WS_EX_TRANSPARENT = 0x00000020;
        internal const nint HWND_TOPMOST = -1;
        // internal const nint HWND_TOP = 0;
        // internal const nint HWND_NOTOPMOST = -2;
        internal const int SWP_NOACTIVATE = 0x0010;
        internal const int SWP_NOMOVE = 0x0002;
        internal const int SWP_NOSIZE = 0x0001;
        internal const int SWP_NOZORDER = 0x0004;
        internal const int SW_SHOWNOACTIVATE = 4;
        internal const int SW_SHOWMINNOACTIVE = 7;
        internal const int WM_CLIPBOARDUPDATE = 0x031D;
        internal const int WM_NCACTIVATE = 0x0086;
        // internal const int WM_ERASEBKGND = 0x0014;
        internal const int WM_HOTKEY = 0x0312;
        internal const int WM_SYSCOMMAND = 0x0112;
        internal const int WS_EX_NOACTIVATE = 0x08000000;
        internal const int MOD_NOREPEAT = 0x4000;

        internal const uint EVENT_OBJECT_REORDER = 0x8004;
        internal const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        // ReSharper disable UnusedMember.Global
        internal enum ChangeWindowMessageFilterExAction
        {
            Reset = 0,
            Allow = 1,
            Disallow = 2
        }
        // ReSharper restore UnusedMember.Global

        [LibraryImport("kernel32.dll", EntryPoint = "WaitForSingleObject", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial uint WaitForSingleObject(nint handle, uint milliseconds);

        [LibraryImport("kernel32.dll", EntryPoint = "WaitForMultipleObjects", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static unsafe partial uint WaitForMultipleObjects(uint count, nint* handles, [MarshalAs(UnmanagedType.Bool)] bool waitAll, uint milliseconds);

        [LibraryImport("shlwapi.dll", EntryPoint = "SHCreateMemStream")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SHCreateMemStream(nint initialData, uint length);

        [LibraryImport("mfplat.dll", EntryPoint = "MFStartup")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFStartup(uint version, uint flags);

        [LibraryImport("mfplat.dll", EntryPoint = "MFShutdown")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFShutdown();

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateAttributes")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateAttributes(out nint attributes, uint size);

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateMediaType")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateMediaType(out nint mediaType);

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateSample")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateSample(out nint sample);

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateMemoryBuffer")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateMemoryBuffer(uint length, out nint buffer);

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateAlignedMemoryBuffer")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateAlignedMemoryBuffer(uint length, uint alignmentMask, out nint buffer);

        [LibraryImport("mf.dll", EntryPoint = "MFTranscodeGetAudioOutputAvailableTypes")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFTranscodeGetAudioOutputAvailableTypes(in Guid subtype, uint flags, nint attributes, out nint types);

        [LibraryImport("mfplat.dll", EntryPoint = "MFCreateMFByteStreamOnStreamEx")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateMFByteStreamOnStreamEx(nint stream, out nint byteStream);

        [LibraryImport("mfreadwrite.dll", EntryPoint = "MFCreateSinkWriterFromURL")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int MFCreateSinkWriterFromURL(nint url, nint byteStream, nint attributes, out nint writer);

        [LibraryImport("ole32.dll", EntryPoint = "CoInitializeEx")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int InitializeCom(nint reserved, uint flags);

        [LibraryImport("ole32.dll", EntryPoint = "CoUninitialize")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial void CoUninitialize();

        [LibraryImport("user32.dll", EntryPoint = "GetDC")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GetDC(nint hWnd);

        [LibraryImport("user32.dll", EntryPoint = "ReleaseDC")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int ReleaseDC(nint hWnd, nint hDC);

        [LibraryImport("gdi32.dll", EntryPoint = "CreateCompatibleDC")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint CreateCompatibleDC(nint hDC);

        [LibraryImport("gdi32.dll", EntryPoint = "CreateDIBSection")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint CreateDIBSection(nint hDC, in BitmapInfoHeader bitmapInfo, uint usage, out nint bits, nint section, uint offset);

        [LibraryImport("gdi32.dll", EntryPoint = "SelectObject")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SelectObject(nint hDC, nint hObject);

        [LibraryImport("gdi32.dll", EntryPoint = "DeleteObject")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DeleteObject(nint hObject);

        [LibraryImport("gdi32.dll", EntryPoint = "DeleteDC")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool DeleteDC(nint hDC);

        [LibraryImport("gdi32.dll", EntryPoint = "BitBlt")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

        [LibraryImport("gdi32.dll", EntryPoint = "GdiFlush")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GdiFlush();

        [LibraryImport("user32.dll", EntryPoint = "AddClipboardFormatListener", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool AddClipboardFormatListener(nint hwnd);

        [LibraryImport("user32.dll", EntryPoint = "RemoveClipboardFormatListener", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool RemoveClipboardFormatListener(nint hwnd);

        [LibraryImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial uint GetClipboardSequenceNumber();

        [LibraryImport("user32.dll", EntryPoint = "SendMessageW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

        [LibraryImport("user32.dll", EntryPoint = "SetWindowPos", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

#if X86
        [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int SetWindowLongPtr32(nint hWnd, int nIndex, int dwNewLong);

        internal static nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong)
        {
            return SetWindowLongPtr32(hWnd, nIndex, (int)dwNewLong);
        }

        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int GetWindowLongPtr(nint hWnd, int nIndex);

#elif X64 || ARM64
        [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint GetWindowLongPtr(nint hWnd, int nIndex);
#endif

        [LibraryImport("user32.dll", EntryPoint = "RegisterHotKey", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

        [LibraryImport("user32.dll", EntryPoint = "UnregisterHotKey", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool UnregisterHotKey(nint hWnd, int id);

        [LibraryImport("user32.dll", EntryPoint = "ShowWindow")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool ShowWindow(nint hWnd, int nCmdShow);

        [LibraryImport("user32.dll", EntryPoint = "SetActiveWindow")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint SetActiveWindow(nint hWnd);

        [LibraryImport("user32.dll", EntryPoint = "GetCursorPos", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetCursorPos(out Point pt);

        [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int RegisterWindowMessage(string lpString);

        [LibraryImport("user32.dll", EntryPoint = "ChangeWindowMessageFilterEx", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool ChangeWindowMessageFilterEx(nint hWnd, int msg, ChangeWindowMessageFilterExAction action, nint changeInfo);

        [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint GetPropW(nint hWnd, string lpString);

        [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint FindWindowW(string? lpClassName, string? lpWindowName);

        [LibraryImport("user32.dll", EntryPoint = "WindowFromPoint", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint WindowFromPoint(Point point);

        [LibraryImport("user32.dll", EntryPoint = "GetForegroundWindow")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial nint GetForegroundWindow();

        [LibraryImport("user32.dll", EntryPoint = "SetForegroundWindow")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SetForegroundWindow(nint hwnd);

        [LibraryImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial uint GetCurrentThreadId();

        [LibraryImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

        [LibraryImport("user32.dll", EntryPoint = "GetAsyncKeyState")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial short GetAsyncKeyState(int vKey);

        [LibraryImport("user32.dll", EntryPoint = "AttachThreadInput")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

        internal delegate void WinEventCallback(
            nint hWinEventHook,
            uint eventType,
            nint hwnd,
            int idObject,
            int idChild,
            uint idEventThread,
            uint dwmsEventTime);

        [LibraryImport("user32.dll", EntryPoint = "SetWinEventHook", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SetWinEventHook(
            uint eventMin,
            uint eventMax,
            nint hmodWinEventProc,
            WinEventCallback lpfnWinEventProc,
            uint idProcess,
            uint idThread,
            uint dwFlags);

        [LibraryImport("user32.dll", EntryPoint = "UnhookWinEvent", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool UnhookWinEvent(nint hWinEventHook);
    }
#pragma warning restore IDE1006 // Naming rule violation

    private static uint s_clipboardSequenceNo;
    private static nint s_windowReorderEventHook;
    private static readonly WinEventCallback s_winEventProc = WinEventProc;

    public static void SubscribeToWndProc(Window windowSource)
    {
        if (PresentationSource.FromVisual(windowSource) is not HwndSource source)
        {
            throw new ArgumentException(
                "Window source MUST be initialized first, such as in the Window's OnSourceInitialized handler.",
                nameof(windowSource));
        }

        source.AddHook(ActivationWndProc);
        if (windowSource is MainWindow)
        {
            source.AddHook(WndProc);
        }
    }

    public static void UnsubscribeFromWndProc(Window windowSource)
    {
        if (PresentationSource.FromVisual(windowSource) is HwndSource source)
        {
            source.RemoveHook(ActivationWndProc);
            if (windowSource is MainWindow)
            {
                source.RemoveHook(WndProc);
            }
        }
    }

    public static void SubscribeToClipboardChanged(nint windowHandle)
    {
        s_clipboardSequenceNo = GetClipboardSequenceNumber();
        _ = AddClipboardFormatListener(windowHandle);
    }

    public static void UnsubscribeFromClipboardChanged(nint windowHandle)
    {
        _ = RemoveClipboardFormatListener(windowHandle);
    }

    public static void AddHotKeyToGlobalKeyGestureDict(string hotkeyName, KeyGesture keyGesture)
    {
        ModifierKeys modifierKeys = keyGesture.Modifiers is ModifierKeys.Windows
            ? ModifierKeys.None
            : keyGesture.Modifiers;

        if (modifierKeys is not ModifierKeys.None || KeyGestureUtils.ValidGlobalKeys.Contains(keyGesture.Key))
        {
            KeyGesture newKeyGesture = keyGesture;

            if (modifierKeys is ModifierKeys.None)
            {
                newKeyGesture = new KeyGesture(keyGesture.Key, ModifierKeys.None);
            }

            KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.Add(hotkeyName, newKeyGesture);
        }
    }

    public static void RegisterAllGlobalHotKeys(nint windowHandle)
    {
        OrderedDictionary<string, KeyGesture> globalKeyGestureNameToKeyGestureDict = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict;
        if (ConfigManager.Instance.DisableHotkeys)
        {
            int id = globalKeyGestureNameToKeyGestureDict.IndexOf(nameof(ConfigManager.DisableHotkeysKeyGesture));
            if (id >= 0)
            {
                KeyGesture keyGesture = globalKeyGestureNameToKeyGestureDict.GetAt(id).Value;
                _ = RegisterHotKey(windowHandle, id, (uint)keyGesture.Modifiers | MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(keyGesture.Key));
            }
        }
        else
        {
            int count = globalKeyGestureNameToKeyGestureDict.Count;
            for (int id = 0; id < count; id++)
            {
                KeyGesture keyGesture = globalKeyGestureNameToKeyGestureDict.GetAt(id).Value;
                _ = RegisterHotKey(windowHandle, id, (uint)keyGesture.Modifiers | MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(keyGesture.Key));
            }
        }
    }

    public static void UnregisterAllGlobalHotKeys(nint windowHandle)
    {
        int count = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.Count;
        for (int id = 0; id < count; id++)
        {
            _ = UnregisterHotKey(windowHandle, id);
        }
    }

    public static void UnregisterAllGlobalHotKeys(nint windowHandle, params ReadOnlySpan<int> keyGestureIdsToIgnore)
    {
        int count = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.Count;
        for (int id = 0; id < count; id++)
        {
            if (keyGestureIdsToIgnore.Contains(id))
            {
                continue;
            }

            _ = UnregisterHotKey(windowHandle, id);
        }
    }

    public static void ResizeWindow(nint windowHandle, nint wParam)
    {
        _ = SendMessage(windowHandle, WM_SYSCOMMAND, wParam, 0);
    }

    public static void BringToFront(nint windowHandle)
    {
        _ = SetWindowPos(windowHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static void MinimizeWindow(nint windowHandle)
    {
        _ = ShowWindow(windowHandle, SW_SHOWMINNOACTIVE);
    }

    public static void RestoreWindow(nint windowHandle)
    {
        _ = ShowWindow(windowHandle, SW_SHOWNOACTIVATE);
    }

    public static void SetNoRedirectionBitmapStyle(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) | WS_EX_NOREDIRECTIONBITMAP);
    }

    public static void SetCompositedAndNoRedirectionBitmapStyle(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) | WS_EX_NOREDIRECTIONBITMAP | WS_EX_COMPOSITED);
    }

    public static void SetTransparentStyle(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) | WS_EX_TRANSPARENT);
    }

    public static void UnsetTransparentStyle(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) & ~WS_EX_TRANSPARENT);
    }

    public static void PreventActivation(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
    }

    public static void AllowActivation(nint windowHandle)
    {
        _ = SetWindowLongPtr(windowHandle, GWL_EXSTYLE, GetWindowLongPtr(windowHandle, GWL_EXSTYLE) & ~WS_EX_NOACTIVATE);
    }

    public static void ActivateWindow(nint windowHandle)
    {
        _ = SetActiveWindow(windowHandle);
    }

    public static Point GetMousePosition()
    {
        _ = GetCursorPos(out Point lpPoint);
        return lpPoint;
    }

    public static int RegisterToWindowMessage(string messageName)
    {
        return RegisterWindowMessage(messageName);
    }

    private static bool ChangeWindowMessageFilter(nint windowHandle, int message, ChangeWindowMessageFilterExAction filterAction)
    {
        return ChangeWindowMessageFilterEx(windowHandle, message, filterAction, 0);
    }

    public static bool AllowWindowMessage(nint windowHandle, int message)
    {
        return ChangeWindowMessageFilter(windowHandle, message, ChangeWindowMessageFilterExAction.Allow);
    }

    public static nint GetProp(nint windowHandle, string lpString)
    {
        return GetPropW(windowHandle, lpString);
    }

    public static nint FindWindow(string lpClassName)
    {
        return FindWindowW(lpClassName, null);
    }

    public static nint GetWindowFromPoint(Point point)
    {
        return WindowFromPoint(point);
    }

    public static void MoveWindowToPosition(nint windowHandle, double x, double y)
    {
        _ = SetWindowPos(windowHandle, 0, double.ConvertToIntegerNative<int>(x), double.ConvertToIntegerNative<int>(y), 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public static void MoveWindowToPositionAndBringToFront(nint windowHandle, double x, double y)
    {
        _ = SetWindowPos(windowHandle, HWND_TOPMOST, double.ConvertToIntegerNative<int>(x), double.ConvertToIntegerNative<int>(y), 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static nint GetActiveWindowHandle()
    {
        return GetForegroundWindow();
    }

    public static bool IsJLForeground()
    {
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint processId);
        return processId == Environment.ProcessId;
    }

    public static void GiveFocusToWindow(nint windowHandle)
    {
        if (!SetForegroundWindow(windowHandle))
        {
            uint currentThreadId = GetCurrentThreadId();
            uint foregroundThread = GetWindowThreadProcessId(windowHandle, out _);
            if (AttachThreadInput(currentThreadId, foregroundThread, true))
            {
                _ = SetForegroundWindow(windowHandle);
                _ = AttachThreadInput(currentThreadId, foregroundThread, false);
            }
        }
    }

    public static void StealFocus(nint windowHandle)
    {
        uint currentThreadId = GetCurrentThreadId();
        uint foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        if (AttachThreadInput(currentThreadId, foregroundThread, true))
        {
            _ = SetForegroundWindow(windowHandle);
            _ = AttachThreadInput(currentThreadId, foregroundThread, false);
        }
    }

    public static bool IsPressed(this MouseButton button)
    {
        int virtualKey = button switch
        {
            MouseButton.Left => 0x01, // VK_LBUTTON
            MouseButton.Right => 0x02, // VK_RBUTTON
            MouseButton.Middle => 0x04, // VK_MBUTTON
            MouseButton.XButton1 => 0x05, // VK_XBUTTON1
            MouseButton.XButton2 => 0x06, // VK_XBUTTON2
            _ => 0
        };

        const int keyDownMask = 0x8000;
        return virtualKey is not 0 && (GetAsyncKeyState(virtualKey) & keyDownMask) is not 0;
    }

    public static void SubscribeToWindowReorder()
    {
        if (s_windowReorderEventHook is 0)
        {
            s_windowReorderEventHook = SetWinEventHook(
                EVENT_OBJECT_REORDER,
                EVENT_OBJECT_REORDER,
                0,
                s_winEventProc,
                0,
                0,
                WINEVENT_SKIPOWNPROCESS);
        }
    }

    public static void UnsubscribeFromWindowReorder()
    {
        if (s_windowReorderEventHook is not 0)
        {
            _ = UnhookWinEvent(s_windowReorderEventHook);
            s_windowReorderEventHook = 0;
        }
    }

    private static void WinEventProc(
        nint hWinEventHook,
        uint eventType,
        nint hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime)
    {
        PopupWindow firstPopupWindow = MainWindow.Instance.FirstPopupWindow;
        if (!firstPopupWindow.MiningMode)
        {
            return;
        }

        if (!IsJLForeground())
        {
            firstPopupWindow.HidePopup();
        }
    }

    private static nint ActivationWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        // Bringing an already focused lookup or main window to the foreground
        // after a hover lookup may not raise another WPF keyboard focus event.
        if (msg is WM_NCACTIVATE)
        {
            MainWindow.Instance.UpdateFocusBorder();
        }

        return 0;
    }

    private static nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg is WM_CLIPBOARDUPDATE)
        {
            uint clipboardSequenceNo = GetClipboardSequenceNumber();
            if (s_clipboardSequenceNo != clipboardSequenceNo)
            {
                s_clipboardSequenceNo = clipboardSequenceNo;

                _ = Application.Current?.Dispatcher.BeginInvoke(static () =>
                {
                    MainWindow.Instance.ClipboardChanged().SafeFireAndForget("ClipboardChanged failed unexpectedly");
                }, DispatcherPriority.Send);

                handled = true;
            }
        }

        else if (msg is WM_HOTKEY)
        {
            int keyGestureId = (int)wParam;
            if (KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.Count > keyGestureId)
            {
                KeyGesture keyGesture = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.GetAt(keyGestureId).Value;

                _ = Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    ConfigManager configManager = ConfigManager.Instance;
                    if (!configManager.DisableHotkeys || keyGesture.IsEqual(configManager.DisableHotkeysKeyGesture))
                    {
                        KeyGestureUtils.HandleHotKey(keyGesture).SafeFireAndForget("HandleHotKey failed unexpectedly");
                    }
                }, DispatcherPriority.Input);

                handled = true;
            }
        }

        else if (msg == MagpieUtils.MagpieScalingChangedWindowMessage)
        {
            MagpieUtils.SetMagpieInfo(wParam, lParam);
            if (ConfigManager.Instance.AlwaysOnTop && wParam is 1 or 2)
            {
                MainWindow.Instance.BringToFront();
            }

            handled = true;
        }

        return 0;
    }
}

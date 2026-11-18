using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace SideCompare.Interop;

/// <summary>
/// Shows the Windows Explorer context menu for a file or directory.
/// </summary>
internal static class ShellContextMenu
{
    private const uint CmfNormal = 0x0000;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmRightButton = 0x0002;
    private const uint CmicMaskUnicode = 0x00004000;
    private const uint CmicMaskPtInvoke = 0x20000000;
    private const int SwShowNormal = 1;
    private const int WmDrawItem = 0x002B;
    private const int WmMeasureItem = 0x002C;
    private const int WmInitMenuPopup = 0x0117;
    private const int WmMenuChar = 0x0120;
    private const uint IdCmdFirst = 1;
    private const uint IdCmdLast = 0x7FFF;

    private static readonly Guid IidShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IidContextMenu = new("000214E4-0000-0000-C000-000000000046");

    public static bool Show(IntPtr ownerHwnd, string path, int screenX, int screenY)
    {
        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            return false;
        }

        int hr = SHParseDisplayName(fullPath, IntPtr.Zero, out IntPtr pidl, 0, out _);
        if (hr != 0 || pidl == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            Guid shellFolderId = IidShellFolder;
            hr = SHBindToParent(pidl, ref shellFolderId, out IShellFolder? parent, out IntPtr childPidl);
            if (hr != 0 || parent == null || childPidl == IntPtr.Zero)
            {
                return false;
            }

            Guid contextMenuId = IidContextMenu;
            IntPtr[] children = [childPidl];
            hr = parent.GetUIObjectOf(
                ownerHwnd,
                1,
                children,
                ref contextMenuId,
                IntPtr.Zero,
                out IntPtr contextMenuPtr);
            if (hr != 0 || contextMenuPtr == IntPtr.Zero)
            {
                return false;
            }

            object comObject;
            try
            {
                comObject = Marshal.GetObjectForIUnknown(contextMenuPtr);
            }
            finally
            {
                Marshal.Release(contextMenuPtr);
            }

            var contextMenu = (IContextMenu)comObject;
            var contextMenu2 = comObject as IContextMenu2;
            var contextMenu3 = comObject as IContextMenu3;

            IntPtr menu = CreatePopupMenu();
            if (menu == IntPtr.Zero)
            {
                return false;
            }

            HwndSource? source = HwndSource.FromHwnd(ownerHwnd);
            using var hook = source == null ? null : new MenuMessageHook(source, contextMenu2, contextMenu3);
            try
            {
                hr = contextMenu.QueryContextMenu(menu, 0, IdCmdFirst, IdCmdLast, CmfNormal);
                if (hr < 0 || (hr & 0xFFFF) == 0)
                {
                    return false;
                }

                _ = SetForegroundWindow(ownerHwnd);
                int command = TrackPopupMenuEx(
                    menu,
                    TpmReturnCmd | TpmRightButton,
                    screenX,
                    screenY,
                    ownerHwnd,
                    IntPtr.Zero);

                if (command <= 0)
                {
                    return true;
                }

                var invoke = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                    fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                    hwnd = ownerHwnd,
                    lpVerb = (IntPtr)(command - IdCmdFirst),
                    lpVerbW = (IntPtr)(command - IdCmdFirst),
                    nShow = SwShowNormal,
                    ptInvoke = new POINT { X = screenX, Y = screenY }
                };

                _ = contextMenu.InvokeCommand(ref invoke);
                return true;
            }
            finally
            {
                _ = DestroyMenu(menu);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(pidl);
        }
    }

    private sealed class MenuMessageHook : IDisposable
    {
        private readonly HwndSource _source;
        private readonly IContextMenu2? _menu2;
        private readonly IContextMenu3? _menu3;

        public MenuMessageHook(HwndSource source, IContextMenu2? menu2, IContextMenu3? menu3)
        {
            _source = source;
            _menu2 = menu2;
            _menu3 = menu3;
            _source.AddHook(Hook);
        }

        public void Dispose()
        {
            _source.RemoveHook(Hook);
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg is not (WmInitMenuPopup or WmDrawItem or WmMeasureItem or WmMenuChar))
            {
                return IntPtr.Zero;
            }

            if (_menu3 != null && _menu3.HandleMenuMsg2((uint)msg, wParam, lParam, out IntPtr result) == 0)
            {
                handled = true;
                return result;
            }

            if (_menu2 != null && _menu2.HandleMenuMsg((uint)msg, wParam, lParam) == 0)
            {
                handled = true;
            }

            return IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public POINT ptInvoke;
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig]
        int ParseDisplayName(
            IntPtr hwnd,
            IntPtr pbc,
            [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            out uint pchEaten,
            out IntPtr ppidl,
            ref uint pdwAttributes);

        [PreserveSig]
        int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);

        [PreserveSig]
        int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);

        [PreserveSig]
        int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int GetAttributesOf(
            uint cidl,
            [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl,
            ref uint rgfInOut);

        [PreserveSig]
        int GetUIObjectOf(
            IntPtr hwndOwner,
            uint cidl,
            [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl,
            ref Guid riid,
            IntPtr rgfReserved,
            out IntPtr ppv);

        [PreserveSig]
        int GetDisplayNameOf(IntPtr pidl, uint uFlags, out IntPtr pName);

        [PreserveSig]
        int SetNameOf(
            IntPtr hwnd,
            IntPtr pidl,
            [MarshalAs(UnmanagedType.LPWStr)] string pszName,
            uint uFlags,
            out IntPtr ppidlOut);
    }

    [ComImport]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(
            IntPtr hMenu,
            uint indexMenu,
            uint idCmdFirst,
            uint idCmdLast,
            uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        [PreserveSig]
        int GetCommandString(IntPtr idCmd, uint uFlags, IntPtr reserved, IntPtr commandString, uint cch);
    }

    [ComImport]
    [Guid("000214F4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig]
        int QueryContextMenu(
            IntPtr hMenu,
            uint indexMenu,
            uint idCmdFirst,
            uint idCmdLast,
            uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        [PreserveSig]
        int GetCommandString(IntPtr idCmd, uint uFlags, IntPtr reserved, IntPtr commandString, uint cch);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport]
    [Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig]
        int QueryContextMenu(
            IntPtr hMenu,
            uint indexMenu,
            uint idCmdFirst,
            uint idCmdLast,
            uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);

        [PreserveSig]
        int GetCommandString(IntPtr idCmd, uint uFlags, IntPtr reserved, IntPtr commandString, uint cch);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);

        [PreserveSig]
        int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHBindToParent(
        IntPtr pidl,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder? ppv,
        out IntPtr ppidlLast);

    [DllImport("user32.dll", PreserveSig = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", PreserveSig = true)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll", PreserveSig = true)]
    private static extern int TrackPopupMenuEx(
        IntPtr hMenu,
        uint uFlags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr lptpm);

    [DllImport("user32.dll", PreserveSig = true)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}

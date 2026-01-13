using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AlbionSniffer;

// Global keyboard hook - captures key presses even when another app has focus
// Used for F9 calibration and shortcuts while Albion is active
public class GlobalKeyboardHook : IDisposable
{
    #region Win32
    
    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
    
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    
    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);
    
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    
    #endregion
    
    private IntPtr _hookId = IntPtr.Zero;
    private LowLevelKeyboardProc _proc;
    private bool _disposed;
    
    public event Action<ConsoleKey>? KeyPressed;
    public event Action<ConsoleKey>? KeyReleased;
    
    public GlobalKeyboardHook()
    {
        _proc = HookCallback;
    }
    
    // Activate the hook
    public void Start()
    {
        if (_hookId != IntPtr.Zero) return;
        
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        
        if (curModule != null)
        {
            _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
        }
    }
    
    // Deactivate the hook
    public void Stop()
    {
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }
    
    // Windows calls this on every keypress
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vkCode = Marshal.ReadInt32(lParam);
            var key = (ConsoleKey)vkCode;
            
            if (wParam == (IntPtr)WM_KEYDOWN)
            {
                KeyPressed?.Invoke(key);
            }
            else if (wParam == (IntPtr)WM_KEYUP)
            {
                KeyReleased?.Invoke(key);
            }
        }
        
        // Must call next hook or keyboard stops working
        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }
    
    public void Dispose()
    {
        if (!_disposed)
        {
            Stop();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
    
    ~GlobalKeyboardHook()
    {
        Dispose();
    }
}

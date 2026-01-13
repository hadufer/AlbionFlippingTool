using System.Runtime.InteropServices;

namespace AlbionSniffer;

// Handles mouse clicks and keyboard input via Windows API
// Used to automate searches in Albion market
public static class InputSimulator
{
    #region Win32 imports
    
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
    
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, int dwExtraInfo);
    
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);
    
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);
    
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    
    [DllImport("user32.dll")]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
    
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    
    [DllImport("user32.dll")]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);
    
    [DllImport("user32.dll")]
    private static extern short VkKeyScan(char ch);
    
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }
    
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    
    private const uint KEYEVENTF_KEYDOWN = 0x0000;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    
    private const byte VK_BACK = 0x08;
    private const byte VK_RETURN = 0x0D;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_A = 0x41;
    
    #endregion
    
    // Returns current cursor position
    public static (int X, int Y) GetMousePosition()
    {
        GetCursorPos(out POINT point);
        return (point.X, point.Y);
    }
    
    // Moves cursor to given position
    public static void MoveMouse(int x, int y)
    {
        SetCursorPos(x, y);
    }
    
    // Left click at current cursor position
    public static void LeftClick()
    {
        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0);
        Thread.Sleep(50); // delay needed for game to register
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, 0);
    }
    
    // Move and click at position
    public static void LeftClickAt(int x, int y)
    {
        MoveMouse(x, y);
        Thread.Sleep(50);
        LeftClick();
    }
    
    // Returns title of foreground window
    public static string GetActiveWindowTitle()
    {
        const int nChars = 256;
        var buff = new System.Text.StringBuilder(nChars);
        var handle = GetForegroundWindow();
        return GetWindowText(handle, buff, nChars) > 0 ? buff.ToString() : "";
    }
    
    // Check if Albion window is active
    public static bool IsAlbionActive()
    {
        var title = GetActiveWindowTitle();
        return title.Contains("Albion", StringComparison.OrdinalIgnoreCase);
    }
    
    // Bring Albion window to foreground, returns false if not found
    public static bool FocusAlbion()
    {
        var hwnd = FindWindow(null, "Albion Online Client");
        if (hwnd == IntPtr.Zero)
            hwnd = FindWindow(null, "Albion Online");
            
        if (hwnd != IntPtr.Zero)
        {
            SetForegroundWindow(hwnd);
            Thread.Sleep(100);
            return true;
        }
        return false;
    }

    // Press and release a key
    private static void SimulateKeyPress(byte vkCode)
    {
        keybd_event(vkCode, 0, KEYEVENTF_KEYDOWN, 0);
        Thread.Sleep(20);
        keybd_event(vkCode, 0, KEYEVENTF_KEYUP, 0);
        Thread.Sleep(20);
    }

    // Type text char by char, handles shift automatically
    public static void TypeText(string text)
    {
        foreach (char c in text)
        {
            short vk = VkKeyScan(c);
            if (vk == -1) continue;

            byte key = (byte)(vk & 0xff);
            bool shift = (vk & 0x100) != 0;

            if (shift) keybd_event(0x10, 0, KEYEVENTF_KEYDOWN, 0);
            
            keybd_event(key, 0, KEYEVENTF_KEYDOWN, 0);
            Thread.Sleep(10);
            keybd_event(key, 0, KEYEVENTF_KEYUP, 0);
            
            if (shift) keybd_event(0x10, 0, KEYEVENTF_KEYUP, 0);
            
            Thread.Sleep(20);
        }
    }

    // Ctrl+A to select all
    public static void SendCtrlA()
    {
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, 0);
        keybd_event(VK_A, 0, KEYEVENTF_KEYDOWN, 0);
        Thread.Sleep(20);
        keybd_event(VK_A, 0, KEYEVENTF_KEYUP, 0);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, 0);
        Thread.Sleep(20);
    }

    // Press Enter
    public static void SendEnter()
    {
        SimulateKeyPress(VK_RETURN);
    }

    // Press Backspace
    public static void SendBackspace()
    {
        SimulateKeyPress(VK_BACK);
    }
}

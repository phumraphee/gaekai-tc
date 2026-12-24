using System;
using System.Runtime.InteropServices;
using System.Threading;

// GaeKai-TC addition: trigger = tap Ctrl twice.
// Everything that sees the keyboard is in this one file, so it can be reviewed on its own.
//  - The hook looks at one thing only: "is this key a Ctrl key, down or up, and when".
//  - It never stores, logs or copies any key. It keeps no list or buffer: just a few numbers
//    (when Ctrl went down, when the last tap ended, how many taps).
//  - Every key, Ctrl included, is always passed on (CallNextHookEx). Nothing is swallowed.
//  - GaeKai's own Ctrl+C / Ctrl+V carry a marker (OwnInputMarker) and are always ignored.
//  - Keys sent by other programs (LLKHF_INJECTED) are ignored too, unless AcceptInjected=true
//    (needed when the PC is used through a remote-desktop tool that sends keys as software input).
//  - The hook lives on its own small thread that does nothing else. Windows makes every key of the
//    session wait for the thread that owns the hook, so it must never be the UI thread
//    (clipboard work, dialogs). The UI thread only gets a posted message after a double tap.

namespace GaeKai
{
    /// <summary>Which Ctrl key counts as a tap.</summary>
    internal enum CtrlSide { Both, Left, Right }

    /// <summary>
    /// Pure state machine for "Ctrl tapped twice" (no Windows calls, unit-tested).
    /// A tap = Ctrl down then up within MaxHoldMs with no other key in between.
    /// Two taps where the second press starts within IntervalMs of the first release = fire.
    /// Times are milliseconds from the hook (uint, wraps after 49 days: unchecked maths).
    /// </summary>
    internal sealed class DoubleTapDetector
    {
        public uint IntervalMs = 300;
        public uint MaxHoldMs = 250;

        private bool ctrlDown;      // a counted Ctrl key is down now
        private bool spoiled;       // another key was pressed while Ctrl was down
        private uint downAt;        // when that Ctrl went down
        private bool haveTap;       // one good tap finished
        private uint tapUpAt;       // when it finished

        /// <summary>Ctrl (the side we count) went down. Auto-repeat downs are ignored.</summary>
        public void CtrlDown(uint time)
        {
            if (ctrlDown) return; // auto-repeat while held
            ctrlDown = true;
            spoiled = false;
            downAt = time;
            if (haveTap && unchecked(time - tapUpAt) > IntervalMs) haveTap = false;
        }

        /// <summary>Ctrl went up. Returns true when this completes a double tap.</summary>
        public bool CtrlUp(uint time)
        {
            if (!ctrlDown) return false;
            ctrlDown = false;
            bool goodTap = !spoiled && unchecked(time - downAt) <= MaxHoldMs;
            if (!goodTap)
            {
                haveTap = false;
                return false;
            }
            if (haveTap)
            {
                haveTap = false;
                return true;
            }
            haveTap = true;
            tapUpAt = time;
            return false;
        }

        /// <summary>Any other key went down (also the Ctrl side we do not count). Cancels everything.</summary>
        public void OtherKey()
        {
            haveTap = false;
            if (ctrlDown) spoiled = true;
        }

        public void Reset()
        {
            ctrlDown = false;
            spoiled = false;
            haveTap = false;
        }
    }

    /// <summary>
    /// Low-level keyboard hook that feeds <see cref="DoubleTapDetector"/>, on its own thread.
    /// Install, Uninstall and Dispose are called from one thread (the UI thread).
    /// </summary>
    internal sealed class DoubleCtrlHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_QUIT = 0x0012;
        private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        private const uint PM_NOREMOVE = 0;
        private const uint LLKHF_INJECTED = 0x10;
        private const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
        private const int StopTimeoutMs = 2000;

        // KBDLLHOOKSTRUCT { DWORD vkCode, scanCode, flags, time; ULONG_PTR dwExtraInfo; }
        // Read field by field: Marshal.PtrToStructure would allocate on every key.
        // The offsets are the same in 32-bit and 64-bit processes.
        private const int OffsetVkCode = 0, OffsetFlags = 8, OffsetTime = 12, OffsetExtraInfo = 16;

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int x;
            public int y;
        }

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetMessage(out MSG msg, IntPtr hWnd, uint filterMin, uint filterMax);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint filterMin, uint filterMax, uint remove);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool PostThreadMessage(uint threadId, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        /// <summary>Put in dwExtraInfo of every key GaeKai sends itself ("GKTC").</summary>
        internal static readonly IntPtr OwnInputMarker = new IntPtr(0x474B5443);

        private readonly DoubleTapDetector detector = new DoubleTapDetector(); // used by the hook thread only
        private readonly bool acceptInjected;
        private readonly HookProc proc; // kept in a field so the GC does not collect it
        private readonly CtrlSide side;
        private readonly Action fired;
        private Thread thread;          // null = not installed
        private uint threadId;          // written by the hook thread before Install returns
        private bool installed;         // same

        /// <param name="fired">Called on the hook thread, inside the hook.
        /// Must return at once: post a message, do no work and wait for nothing.</param>
        public DoubleCtrlHook(CtrlSide side, uint intervalMs, uint maxHoldMs, bool acceptInjected, Action fired)
        {
            this.side = side;
            this.acceptInjected = acceptInjected;
            this.fired = fired;
            detector.IntervalMs = intervalMs;
            detector.MaxHoldMs = maxHoldMs;
            proc = Callback;
        }

        /// <summary>Starts the hook thread. Returns false if Windows refused the hook.</summary>
        public bool Install()
        {
            if (thread != null) return true;

            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                Thread t = new Thread(delegate() { Run(ready); });
                t.Name = "GaeKai Ctrl hook";
                t.IsBackground = true; // never keeps the program alive
                t.Priority = ThreadPriority.AboveNormal;
                t.Start();
                ready.WaitOne();
                if (installed) thread = t;
                else t.Join();
            }
            return installed;
        }

        /// <summary>Removes the hook and ends its thread. Install may be called again afterwards.</summary>
        public void Uninstall()
        {
            if (thread == null) return;
            PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(StopTimeoutMs);
            thread = null;
            installed = false;
        }

        /// <summary>The hook thread: install, wait for messages (Windows calls the hook meanwhile), remove.</summary>
        private void Run(ManualResetEvent ready)
        {
            MSG msg;
            PeekMessage(out msg, IntPtr.Zero, 0, 0, PM_NOREMOVE); // creates the message queue, so WM_QUIT cannot be lost
            threadId = GetCurrentThreadId();
            detector.Reset();
            IntPtr hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(null), 0);
            installed = hook != IntPtr.Zero;
            ready.Set(); // not touched after this: Install disposes it
            if (hook == IntPtr.Zero) return;

            // No windows here, so nothing to dispatch. 0 = WM_QUIT, -1 = error.
            while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { }
            UnhookWindowsHookEx(hook);
        }

        private bool Counts(uint vk)
        {
            if (vk == VK_CONTROL) return true; // side unknown: count it
            if (vk == VK_LCONTROL) return side != CtrlSide.Right;
            if (vk == VK_RCONTROL) return side != CtrlSide.Left;
            return false;
        }

        /// <summary>One key event, no Windows calls (unit-tested). Returns true on a double tap.</summary>
        internal bool OnKey(int msg, uint vk, uint flags, uint time, IntPtr extraInfo)
        {
            if (extraInfo == OwnInputMarker) return false;
            if ((flags & LLKHF_INJECTED) != 0 && !acceptInjected) return false;

            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
            if (Counts(vk))
            {
                if (down) detector.CtrlDown(time);
                else if (up) return detector.CtrlUp(time);
            }
            else if (down)
            {
                detector.OtherKey(); // which key it was is not looked at
            }
            return false;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && OnKey(wParam.ToInt32(),
                unchecked((uint)Marshal.ReadInt32(lParam, OffsetVkCode)),
                unchecked((uint)Marshal.ReadInt32(lParam, OffsetFlags)),
                unchecked((uint)Marshal.ReadInt32(lParam, OffsetTime)),
                Marshal.ReadIntPtr(lParam, OffsetExtraInfo)))
            {
                fired();
            }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam); // the handle is ignored by Windows
        }

        public void Dispose()
        {
            Uninstall();
        }
    }
}

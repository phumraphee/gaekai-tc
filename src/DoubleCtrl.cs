using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// GaeKai-TC addition: trigger = tap Ctrl twice.
// Everything that sees the keyboard is in this one file, so it can be reviewed on its own.
//  - The hook looks at one thing only: "is this key a Ctrl key, down or up, and when".
//  - It never stores, logs or copies any key. It keeps no list or buffer: just a few numbers
//    (when Ctrl went down, when the last tap ended, how many taps).
//  - Every key, Ctrl included, is always passed on (CallNextHookEx). Nothing is swallowed.
//  - GaeKai's own Ctrl+C / Ctrl+V carry a marker (OwnInputMarker) and are always ignored.
//  - Keys sent by other programs (LLKHF_INJECTED) are ignored too, unless AcceptInjected=true
//    (needed when the PC is used through a remote-desktop tool that sends keys as software input).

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

    /// <summary>Low-level keyboard hook that feeds <see cref="DoubleTapDetector"/>.</summary>
    internal sealed class DoubleCtrlHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        private const uint LLKHF_INJECTED = 0x10;
        private const int VK_CONTROL = 0x11, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        /// <summary>Put in dwExtraInfo of every key GaeKai sends itself ("GKTC").</summary>
        internal static readonly IntPtr OwnInputMarker = new IntPtr(0x474B5443);

        private readonly DoubleTapDetector detector = new DoubleTapDetector();
        private readonly bool acceptInjected;
        private readonly HookProc proc; // kept in a field so the GC does not collect it
        private readonly CtrlSide side;
        private readonly Action fired;
        private IntPtr hook;

        /// <param name="fired">Called on the UI thread (the hook runs on the thread that installed it).
        /// Must return fast: post work, do not run it inside the hook.</param>
        public DoubleCtrlHook(CtrlSide side, uint intervalMs, uint maxHoldMs, bool acceptInjected, Action fired)
        {
            this.side = side;
            this.acceptInjected = acceptInjected;
            this.fired = fired;
            detector.IntervalMs = intervalMs;
            detector.MaxHoldMs = maxHoldMs;
            proc = Callback;
        }

        public bool Install()
        {
            if (hook != IntPtr.Zero) return true;
            using (Process p = Process.GetCurrentProcess())
            using (ProcessModule m = p.MainModule)
            {
                hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(m.ModuleName), 0);
            }
            detector.Reset();
            return hook != IntPtr.Zero;
        }

        public void Uninstall()
        {
            if (hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        private bool Counts(uint vk)
        {
            if (vk == VK_CONTROL) return true; // side unknown: count it
            if (vk == VK_LCONTROL) return side != CtrlSide.Right;
            if (vk == VK_RCONTROL) return side != CtrlSide.Left;
            return false;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                bool injected = (k.flags & LLKHF_INJECTED) != 0;
                if (k.dwExtraInfo != OwnInputMarker && (!injected || acceptInjected))
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    if (Counts(k.vkCode))
                    {
                        if (down) detector.CtrlDown(k.time);
                        else if (up && detector.CtrlUp(k.time)) fired();
                    }
                    else if (down)
                    {
                        detector.OtherKey(); // which key it was is not looked at
                    }
                }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            Uninstall();
        }
    }
}

// ชุดทดสอบเล็กๆ ไม่ต้องพึ่ง framework ภายนอก — สั่งรัน: build.bat test
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GaeKai.Tests
{
    internal static class Tests
    {
        private static int passed, failed;

        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            // ---- แปลงอังกฤษ → ไทย ----
            ExpectFix("l;ylfu;yoouh;yo0yomiN", "สวัสดีวันนี้วันจันทร์");
            ExpectFix("8iy[", "ครับ");
            ExpectFix("-v[86I", "ขอบคุณ");
            ExpectFix("123", "ๅ/-");
            ExpectFix("wmp\r\nl;ylfu", "ไทย\r\nสวัสดี");

            // ---- แปลงไทย → อังกฤษ ----
            ExpectFix("เนนก", "good");
            ExpectFix("เนนก ทนพืรืเ", "good morning");
            ExpectFix("้ำสสน ไนพสก", "hello world");
            ExpectFix("ๅ/-", "123");
            ExpectFix("ฉันชอบ", "Cyo=v[");

            // ---- ผิดสลับกันในข้อความเดียว: แปลงแต่ละช่วงไปคนละทาง ----
            ExpectFix("py',u ฺีเ vp^j =j;p9i;0lv[.shsojvp", "ยังมี Bug อยู่ ช่วยตรวจสอบให้หน่อย");
            ExpectFix("ฺีเvp^j", "Bugอยู่");
            ExpectFix("l;ylfu ้ำสสน", "สวัสดี hello");

            // ---- คลุมเกินมาถึงส่วนที่พิมพ์ถูกแล้ว: ส่วนที่ถูกอยู่แล้วไม่ถูกแปลง ----
            ExpectFix("l;ylfu;yoouh ครับ", "สวัสดีวันนี้ ครับ");
            ExpectFix("Hello l;ylfu", "Hello สวัสดี");
            ExpectFix("สวัสดีครับ ้ำสสน", "สวัสดีครับ hello");

            // ---- ไม่มีอะไรต้องแปลง ----
            ExpectFix("", "");
            ExpectFix("   \r\n\t", "   \r\n\t");

            // ---- ตรวจรูปแบบภาษา ----
            foreach (string word in new[] { "สวัสดี", "ครับ", "ค่ะ", "น้ำ", "ข้าว", "เกาะ", "จ๊ะ", "เก็บ", "สิทธิ์", "ฤๅษี",
                                            "ไม่", "ใช่", "เป็น", "กิ่ง", "แล้ว", "ทั้งนี้", "เดี๋ยว", "เกี๊ยะ", "อำนาจ", "ทํา",
                                            "จันทร์", "ดีๆ", "ฯลฯ", "พ.ศ.", "๑๒๓", "คน" })
            {
                Expect(LayoutConverter.IsPlausibleThai(word), "plausible Thai: " + word);
            }
            foreach (string garbage in new[] { "ฺีเ", "้ำสสน", "ทนพืรืเ", "ๅ/-", "ะำหะ", "บสรืาล" })
            {
                Expect(!LayoutConverter.IsPlausibleThai(garbage), "implausible Thai: " + garbage);
            }
            foreach (string word in new[] { "Bug", "hello", "don't", "it's", "students'", "e.g.", "3rd", "C++", "v1.0", "a/b",
                                            "well-known", "user@example.com", "(note)", "Hello," })
            {
                Expect(LayoutConverter.IsPlausibleEnglish(word), "plausible English: " + word);
            }
            foreach (string garbage in new[] { "l;ylfu", "py',u", "vp^j", "8iy[", ".sh", "w,j", "8o", "py'", "=j;p9i" })
            {
                Expect(!LayoutConverter.IsPlausibleEnglish(garbage), "implausible English: " + garbage);
            }

            // ---- ภาษาท้ายข้อความ (ใช้เลือกแป้นพิมพ์หลังแปลง) ----
            Expect(LayoutConverter.LanguageAtEnd("ยังมี Bug อยู่") == TextLanguage.Thai, "language at end: Thai");
            Expect(LayoutConverter.LanguageAtEnd("อยู่ Bug!") == TextLanguage.English, "language at end: English");
            Expect(LayoutConverter.LanguageAtEnd("123 ...") == TextLanguage.None, "language at end: none");

            // ---- ตารางแป้นต้องจับคู่กันครบ 1:1 และแปลงไป-กลับแล้วได้ค่าเดิม ----
            Expect(LayoutConverter.KeyCount == 94, "keyboard table has 94 entries");
            string ascii = "";
            for (char c = '!'; c <= '~'; c++) ascii += c;
            string thai = LayoutConverter.Convert(ascii, ConversionDirection.EnglishToThai);
            Expect(LayoutConverter.Convert(thai, ConversionDirection.ThaiToEnglish) == ascii, "round trip of every printable ASCII char");
            Expect(LayoutConverter.Fix(thai) == ascii && LayoutConverter.Fix(ascii) == thai, "Fix flips the full table both ways");
            Expect(LayoutConverter.Convert("The quick brown fox!", ConversionDirection.EnglishToThai) != "The quick brown fox!",
                "English sentence changes");

            // ---- ข้อความที่จะวางใน Terminal: ห้ามมีการขึ้นบรรทัด (ไม่อย่างนั้นคำสั่งจะถูกรันทันที) ----
            Expect(TerminalWindows.PrepareForPaste("l;ylfu") == "l;ylfu", "terminal: single line unchanged");
            Expect(TerminalWindows.PrepareForPaste("สห -ฟ\r\n") == "สห -ฟ", "terminal: trailing CRLF removed");
            Expect(TerminalWindows.PrepareForPaste("สห\n\n") == "สห", "terminal: trailing LFs removed");
            Expect(TerminalWindows.PrepareForPaste("  สห  ") == "  สห  ", "terminal: spaces kept");
            Expect(TerminalWindows.PrepareForPaste("สห\r\nแก") == null, "terminal: multi-line refused");
            Expect(TerminalWindows.PrepareForPaste("\r\n") == "", "terminal: line break only -> empty");

            // ---- จำนวน Backspace ที่ใช้ลบคำเดิม: cmd/PowerShell ลบทีละตัว, bash ลบสระบน-ล่างไปพร้อมพยัญชนะ ----
            Expect(TerminalWindows.BackspaceCount("l;ylfu", TerminalKind.WindowsShell) == 6, "backspaces: ASCII in cmd");
            Expect(TerminalWindows.BackspaceCount("l;ylfu", TerminalKind.UnixShell) == 6, "backspaces: ASCII in bash");
            Expect(TerminalWindows.BackspaceCount("abสวัสดี", TerminalKind.WindowsShell) == 8, "backspaces: Thai in cmd counts marks");
            Expect(TerminalWindows.BackspaceCount("abสวัสดี", TerminalKind.UnixShell) == 6, "backspaces: Thai in bash skips marks");
            Expect(TerminalWindows.BackspaceCount("้ำสสน", TerminalKind.UnixShell) == 4, "backspaces: leading mark in bash is not counted");
            Expect(TerminalWindows.BackspaceCount("", TerminalKind.WindowsShell) == 0, "backspaces: empty");

            // ---- ชื่อหน้าต่างของ bash / WSL / ssh ----
            foreach (string title in new[] { "MINGW64:/c/Users/me", "user@laptop: ~/src", "Ubuntu", "wsl", "bash" })
            {
                Expect(TerminalWindows.LooksLikeUnixShell(title), "unix shell title: " + title);
            }
            foreach (string title in new[] { "Command Prompt", "Administrator: Command Prompt", "Windows PowerShell",
                                             "Administrator: Windows PowerShell", "C:\\WINDOWS\\system32\\cmd.exe", "", null })
            {
                Expect(!TerminalWindows.LooksLikeUnixShell(title), "windows shell title: " + (title ?? "(null)"));
            }

            // ---- คีย์ลัด ----
            ExpectHotkey("Ctrl+Shift+Space", "Ctrl + Shift + Space");
            ExpectHotkey("ctrl + alt + k", "Ctrl + Alt + K");
            ExpectHotkey("Win+Shift+;", "Shift + Win + ;");
            ExpectHotkey("Alt+1", "Alt + 1");
            ExpectHotkey("Ctrl+Num5", "Ctrl + Num5");
            ExpectHotkey("Ctrl+=", "Ctrl + =");
            ExpectHotkey("Ctrl+Shift+Enter", "Ctrl + Shift + Enter");
            ExpectHotkey("F9", "F9");
            ExpectHotkey("Pause", "Pause");
            ExpectHotkey("A", null);              // ต้องมีปุ่มกดร่วม
            ExpectHotkey("Ctrl+Shift", null);     // ไม่มีปุ่มหลัก
            ExpectHotkey("Ctrl+Foo", null);
            ExpectHotkey("Hyper+K", null);
            ExpectHotkey("", null);
            Expect(Hotkey.Parse(Hotkey.Default.ToString()).ToString() == Hotkey.Default.ToString(), "default hotkey round trip");
            Expect(new Hotkey(NativeMethods.MOD_CONTROL, Keys.ShiftKey).IsValid == false, "modifier-only key is invalid");

            // ---- GaeKai-TC: กด Ctrl สองครั้ง ----
            {
                DoubleTapDetector d = new DoubleTapDetector();
                d.CtrlDown(1000); Expect(!d.CtrlUp(1080), "tap 1 alone does not fire");
                d.CtrlDown(1200); Expect(d.CtrlUp(1270), "double tap fires");
                d.CtrlDown(1400); Expect(!d.CtrlUp(1450), "third tap starts over");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlUp(80); d.CtrlDown(500); Expect(!d.CtrlUp(560), "gap over 300 ms: no fire");
                d.CtrlDown(700); Expect(d.CtrlUp(760), "…but that tap counts as a new first tap");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlUp(80); d.CtrlDown(200); Expect(!d.CtrlUp(500), "second press held 300 ms: no fire");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlUp(400); d.CtrlDown(500); Expect(!d.CtrlUp(560), "first press held 400 ms: no fire");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.OtherKey(); d.CtrlUp(80); d.CtrlDown(200); Expect(!d.CtrlUp(260), "Ctrl+C then Ctrl: no fire");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlUp(80); d.OtherKey(); d.CtrlDown(200); Expect(!d.CtrlUp(260), "key between the taps: no fire");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlUp(80); d.CtrlDown(150); d.OtherKey(); Expect(!d.CtrlUp(200), "Ctrl, then Ctrl+V: no fire");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlDown(30); d.CtrlDown(60); d.CtrlUp(90); d.CtrlDown(200);
                Expect(d.CtrlUp(260), "auto-repeat downs ignored (hold measured from the first down)");

                d = new DoubleTapDetector();
                d.CtrlDown(0); d.CtrlDown(500); Expect(!d.CtrlUp(600), "long hold with auto-repeat: no fire");

                d = new DoubleTapDetector();
                Expect(!d.CtrlUp(10), "up without down: no fire");

                d = new DoubleTapDetector();
                uint t = uint.MaxValue - 100;
                d.CtrlDown(t); d.CtrlUp(t + 50); d.CtrlDown(unchecked(t + 150)); Expect(d.CtrlUp(unchecked(t + 200)), "clock wrap");

                d = new DoubleTapDetector();
                d.IntervalMs = 500;
                d.CtrlDown(0); d.CtrlUp(80); d.CtrlDown(500); Expect(d.CtrlUp(560), "interval is configurable");
            }

            TestKeyFilter();
            TestHookThread();
            TestClipboardWait();

            Console.WriteLine();
            Console.WriteLine("{0} passed, {1} failed", passed, failed);
            return failed == 0 ? 0 : 1;
        }

        // ---- GaeKai-TC: which key events reach the detector ----
        private const int Down = 0x0100, Up = 0x0101;
        private const uint LCtrl = 0xA2, RCtrl = 0xA3, KeyA = 0x41, Injected = 0x10;

        private static bool DoubleTap(DoubleCtrlHook h, uint vk, uint flags, IntPtr extra)
        {
            bool early = h.OnKey(Down, vk, flags, 1000, extra) | h.OnKey(Up, vk, flags, 1050, extra)
                | h.OnKey(Down, vk, flags, 1150, extra);
            return h.OnKey(Up, vk, flags, 1200, extra) && !early;
        }

        private static DoubleCtrlHook NewHook(CtrlSide side, bool acceptInjected, Action fired)
        {
            return new DoubleCtrlHook(side, 300, 250, acceptInjected, fired);
        }

        private static void TestKeyFilter()
        {
            Action none = delegate { };
            Expect(DoubleTap(NewHook(CtrlSide.Both, false, none), LCtrl, 0, IntPtr.Zero), "filter: left Ctrl, Both");
            Expect(DoubleTap(NewHook(CtrlSide.Both, false, none), RCtrl, 0, IntPtr.Zero), "filter: right Ctrl, Both");
            Expect(!DoubleTap(NewHook(CtrlSide.Left, false, none), RCtrl, 0, IntPtr.Zero), "filter: right Ctrl, Left only");
            Expect(!DoubleTap(NewHook(CtrlSide.Right, false, none), LCtrl, 0, IntPtr.Zero), "filter: left Ctrl, Right only");
            Expect(!DoubleTap(NewHook(CtrlSide.Both, false, none), KeyA, 0, IntPtr.Zero), "filter: another key");
            Expect(!DoubleTap(NewHook(CtrlSide.Both, false, none), LCtrl, Injected, IntPtr.Zero), "filter: injected ignored");
            Expect(DoubleTap(NewHook(CtrlSide.Both, true, none), LCtrl, Injected, IntPtr.Zero), "filter: injected accepted");
            Expect(!DoubleTap(NewHook(CtrlSide.Both, true, none), LCtrl, Injected, DoubleCtrlHook.OwnInputMarker),
                "filter: own keys always ignored");

            DoubleCtrlHook h = NewHook(CtrlSide.Both, false, none);
            h.OnKey(Down, LCtrl, 0, 0, IntPtr.Zero); h.OnKey(Up, LCtrl, 0, 50, IntPtr.Zero);
            h.OnKey(Down, KeyA, 0, 80, IntPtr.Zero); h.OnKey(Up, KeyA, 0, 100, IntPtr.Zero);
            h.OnKey(Down, LCtrl, 0, 150, IntPtr.Zero);
            Expect(!h.OnKey(Up, LCtrl, 0, 200, IntPtr.Zero), "filter: key between the taps");
        }

        // ---- GaeKai-TC: the real hook on its own thread ----
        private static void TestHookThread()
        {
            int firedOn = 0;
            using (AutoResetEvent fired = new AutoResetEvent(false))
            using (DoubleCtrlHook h = NewHook(CtrlSide.Both, true,
                delegate { firedOn = Thread.CurrentThread.ManagedThreadId; fired.Set(); }))
            {
                Expect(h.Install(), "hook thread: installs");
                Expect(h.Install(), "hook thread: second Install is harmless");

                // This thread has no message loop and is blocked in WaitOne, like a busy UI thread:
                // a hook installed here would never be called.
                if (SendCtrlTaps())
                {
                    Expect(fired.WaitOne(3000), "hook thread: double tap seen while the installing thread is blocked");
                    Expect(firedOn != 0 && firedOn != Thread.CurrentThread.ManagedThreadId, "hook thread: is another thread");
                }
                else Console.WriteLine("  SKIP  hook thread: no input desktop here, SendInput refused");

                h.Uninstall();
                h.Uninstall();
                if (SendCtrlTaps()) Expect(!fired.WaitOne(500), "hook thread: silent after Uninstall");

                bool cycles = true;
                int slowest = 0;
                for (int i = 0; i < 50; i++)
                {
                    int t0 = Environment.TickCount;
                    cycles &= h.Install();
                    h.Uninstall();
                    slowest = Math.Max(slowest, unchecked(Environment.TickCount - t0));
                }
                Expect(cycles, "hook thread: 50 x install + uninstall");
                Expect(slowest < 1500, "hook thread: stops when asked, not by timeout (slowest " + slowest + " ms)");

                Expect(h.Install(), "hook thread: installs again");
                if (SendCtrlTaps()) Expect(fired.WaitOne(3000), "hook thread: works after a restart");
            }
        }

        private static bool SendCtrlTaps()
        {
            for (int i = 0; i < 4; i++)
            {
                NativeMethods.INPUT[] input = new NativeMethods.INPUT[1];
                input[0].type = NativeMethods.INPUT_KEYBOARD;
                input[0].U.ki.wVk = (ushort)LCtrl;
                input[0].U.ki.dwFlags = i % 2 == 0 ? 0 : NativeMethods.KEYEVENTF_KEYUP;
                if (NativeMethods.SendInput(1, input, Marshal.SizeOf(typeof(NativeMethods.INPUT))) != 1) return false;
            }
            return true;
        }

        // ---- GaeKai-TC: a clipboard held by another program does not block the caller ----
        private static void TestClipboardWait()
        {
            using (ManualResetEvent held = new ManualResetEvent(false))
            using (ManualResetEvent release = new ManualResetEvent(false))
            {
                bool opened = false;
                Thread holder = new Thread(delegate()
                {
                    // With a window of its own: two opens without a window in one process do not exclude each other.
                    NativeWindow window = new NativeWindow();
                    window.CreateHandle(new CreateParams());
                    opened = NativeMethods.OpenClipboard(window.Handle);
                    held.Set();
                    release.WaitOne();
                    if (opened) NativeMethods.CloseClipboard();
                    window.DestroyHandle();
                });
                holder.Start();
                held.WaitOne();
                Expect(opened, "clipboard: test thread holds it");
                bool blocked = !NativeMethods.OpenClipboard(IntPtr.Zero);
                if (!blocked) NativeMethods.CloseClipboard();
                Expect(blocked, "clipboard: nobody else can open it meanwhile");

                Task<string> text = ClipboardHelper.GetTextAsync(IntPtr.Zero);
                Expect(!text.IsCompleted, "clipboard: caller gets control back while it is held");
                release.Set();
                holder.Join();
                Expect(text.Wait(3000) && text.Result != null, "clipboard: read once it is free");
            }
        }

        private static void ExpectFix(string input, string expected)
        {
            string actual = LayoutConverter.Fix(input);
            Expect(actual == expected,
                string.Format("fix \"{0}\" -> \"{1}\", got \"{2}\"", Escape(input), Escape(expected), Escape(actual)));
        }

        private static void ExpectHotkey(string text, string expected)
        {
            Hotkey hotkey = Hotkey.Parse(text);
            string actual = hotkey == null ? null : hotkey.ToString();
            Expect(actual == expected,
                string.Format("hotkey \"{0}\" -> \"{1}\", got \"{2}\"", text, expected ?? "(invalid)", actual ?? "(invalid)"));
        }

        private static void Expect(bool condition, string description)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine("  ok    " + description);
            }
            else
            {
                failed++;
                Console.WriteLine("  FAIL  " + description);
            }
        }

        private static string Escape(string s)
        {
            return s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }
    }
}

using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle(Program.Title)]
[assembly: AssemblyProduct(Program.Title)]
[assembly: AssemblyVersion(Program.Version)]
[assembly: AssemblyInformationalVersion(Program.Version)]

internal static class Program
{
    internal const string Title = "双屏鼠标对齐 · Dual Screen Cursor Alignment";
    internal const string Version = "1.0.1";

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool startInTray = Array.IndexOf(args, "--startup") >= 0;
        bool first;
        using (var instance = new Mutex(true, @"Local\DualScreenCursorAlignment", out first))
        {
            if (!first)
            {
                if (!startInTray)
                    MessageBox.Show("工具已在运行，请在任务栏通知区域打开。\nAlready running. Look for it in the notification area.", Title);
                return;
            }

            using (var window = new AlignmentWindow())
            {
                window.FormClosed += delegate { Application.ExitThread(); };
                window.Initialize();
                if (!startInTray) window.Show();
                Application.Run();
            }
        }
    }
}

internal sealed class AlignmentWindow : Form
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName = "DualScreenCursorAlignment";
    private const int CaptureHotkey = 1;
    private const int ToggleHotkey = 2;
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DualScreenCursorAlignment", "calibration.txt");

    private static readonly string LanguagePath = Path.Combine(Path.GetDirectoryName(SettingsPath), "language.txt");

    private readonly Label status = new Label();
    private readonly Label instructions = new Label();
    private readonly Button calibrate = new Button();
    private readonly Button toggle = new Button();
    private readonly Button language = new Button();
    private readonly CheckBox startup = new CheckBox();
    private readonly ToolStripMenuItem trayStartup = new ToolStripMenuItem();
    private readonly ToolStripMenuItem trayOpen = new ToolStripMenuItem();
    private readonly ToolStripMenuItem trayExit = new ToolStripMenuItem();
    private readonly Icon appIcon;
    private readonly ToolStripMenuItem trayToggle = new ToolStripMenuItem();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly NotifyIcon tray;
    private readonly int[] samples = new int[4];
    private int sampleIndex = -1;
    private bool exiting, toggleRegistered, wasEnabled, english;
    private bool enableWhenDisplaysReady;

    private static string StartupCommand
    {
        get { return "\"" + Application.ExecutablePath + "\" --startup"; }
    }
    private DisplayPair pair;
    private Alignment alignment;
    private MouseHook hook;

    internal AlignmentWindow()
    {
        Text = Program.Title + " " + Program.Version;
        appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Icon = appIcon ?? SystemIcons.Application;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(640, 350);
        MinimumSize = new Size(620, 365);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), RowCount = 4, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        status.AutoSize = true;
        instructions.Dock = DockStyle.Fill;
        instructions.Padding = new Padding(0, 12, 0, 0);
        layout.Controls.Add(status, 0, 0);
        layout.Controls.Add(instructions, 0, 1);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        calibrate.AutoSize = toggle.AutoSize = true;
        calibrate.Padding = toggle.Padding = new Padding(8, 2, 8, 2);
        calibrate.Click += delegate { StartOrCancel(); };
        toggle.Click += delegate { Toggle(); };
        language.AutoSize = true;
        language.Text = "EN / CN";
        language.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        language.Padding = new Padding(8, 2, 8, 2);
        language.Click += delegate { ChangeLanguage(); };
        buttons.Controls.Add(calibrate);
        buttons.Controls.Add(toggle);
        var footer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(buttons, 0, 0);
        footer.Controls.Add(language, 1, 0);
        startup.AutoSize = true;
        startup.Margin = new Padding(3, 0, 3, 8);
        startup.Click += delegate { SetStartup(startup.Checked); };
        layout.Controls.Add(startup, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);

        trayOpen.Click += delegate { ShowWindow(); };
        trayToggle.Click += delegate { Toggle(); };
        trayExit.Click += delegate { exiting = true; Close(); };
        trayStartup.Click += delegate { SetStartup(!trayStartup.Checked); };
        trayMenu.Items.AddRange(new ToolStripItem[] { trayOpen, trayToggle, trayStartup, trayExit });
        tray = new NotifyIcon { Icon = Icon, ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += delegate { ShowWindow(); };
    }

    internal void Initialize()
    {
        english = !Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.Ordinal);
        try { english = File.ReadAllText(LanguagePath).Trim() == "en"; }
        catch (Exception error) { if (!IsFileError(error)) throw; }
        toggleRegistered = Native.RegisterHotKey(Handle, ToggleHotkey, 0x4003, (uint)Keys.F9);
        pair = DisplayPair.Read();
        enableWhenDisplaysReady = pair == null;
        alignment = ReadAlignment(pair);
        ReadStartup();
        if (alignment != null) Enable();
        else UpdateUi();
    }

    private void ShowWindow()
    {
        ReadStartup();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private string TextFor(string chinese, string englishText) { return english ? englishText : chinese; }

    private void ChangeLanguage()
    {
        english = !english;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LanguagePath));
            File.WriteAllText(LanguagePath, english ? "en" : "zh");
        }
        catch (Exception error) { if (!IsFileError(error)) throw; }

        if (sampleIndex >= 0) PromptCapture();
        else UpdateUi();
    }

    private void UpdateUi(string message = null)
    {
        status.Text = hook != null ? TextFor("状态：已启用", "Status: Enabled") : TextFor("状态：已暂停", "Status: Paused");
        tray.Text = TextFor("双屏鼠标对齐", "Dual Screen Cursor Alignment") + " · " + status.Text;
        trayOpen.Text = TextFor("打开 / 校准", "Open / Calibrate");
        trayExit.Text = TextFor("退出", "Exit");
        startup.Text = trayStartup.Text = TextFor("登录 Windows 时启动", "Start when I sign in to Windows");
        language.AccessibleName = TextFor("切换到英文", "Switch to Chinese");
        calibrate.Text = sampleIndex < 0 ? TextFor("开始校准", "Start calibration") : TextFor("取消校准", "Cancel calibration");
        toggle.Text = trayToggle.Text = hook == null ? TextFor("启用鼠标对齐", "Enable alignment") : TextFor("暂停鼠标对齐", "Pause alignment");
        calibrate.Enabled = pair != null;
        toggle.Enabled = trayToggle.Enabled = alignment != null && sampleIndex < 0;
        string shortcut = toggleRegistered
            ? TextFor("\n按 Ctrl + Alt + F9 暂停或恢复。", "\nPress Ctrl + Alt + F9 to pause or resume.")
            : TextFor("\n可用托盘菜单暂停或恢复。", "\nUse the tray menu to pause or resume.");
        instructions.Text = message ?? (pair == null
            ? TextFor("请在 Windows 显示设置中使用扩展模式，让两块屏左右相邻，且边缘有重叠。",
                "In Windows Display settings, extend the desktop and place exactly two displays side by side with overlapping edges.")
            : alignment == null
                ? TextFor("校准需要两条穿过两块屏幕的水平线。请在两块屏实际重叠的高度范围内，选一条靠上、一条靠下的线。每条线将在左右屏各取一个点。",
                    "Calibration uses two horizontal lines across the screens. Pick one high line and one low line within their shared physical height. You’ll mark one point per screen on each line.")
                : TextFor("从左屏不同高度水平划到右屏，再反向试一次。", "Move across the screen boundary at different heights, then test in the other direction.") + shortcut);
    }

    private void ReadStartup()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(StartupKey))
                startup.Checked = trayStartup.Checked = key != null &&
                    string.Equals(key.GetValue(StartupName) as string, StartupCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) { if (!IsFileError(error)) throw; }
    }

    private void SetStartup(bool enabled)
    {
        try
        {
            if (enabled && StartupCommand.Length > 260)
                throw new IOException(TextFor("程序路径过长。请将 EXE 移到路径更短的位置。", "The executable path is too long. Move the EXE to a shorter path."));
            using (var key = Registry.CurrentUser.CreateSubKey(StartupKey))
            {
                if (enabled) key.SetValue(StartupName, StartupCommand, RegistryValueKind.String);
                else key.DeleteValue(StartupName, false);
            }
            startup.Checked = trayStartup.Checked = enabled;
        }
        catch (Exception error)
        {
            if (!IsFileError(error)) throw;
            startup.Checked = trayStartup.Checked;
            MessageBox.Show(TextFor("无法更改登录时启动设置。", "Could not change the sign-in startup setting.") +
                Environment.NewLine + error.Message, Program.Title);
        }
    }

    private void Enable()
    {
        if (hook == null && alignment != null)
        {
            try { hook = new MouseHook(alignment); }
            catch (System.ComponentModel.Win32Exception error)
            {
                UpdateUi(TextFor("无法启用鼠标对齐。Windows 错误：", "Could not enable alignment. Windows error: ") + error.Message);
                return;
            }
        }
        UpdateUi();
    }

    private void Disable()
    {
        if (hook == null) return;
        hook.Dispose();
        hook = null;
    }

    private void Toggle()
    {
        if (sampleIndex >= 0 || alignment == null) return;
        if (hook == null) Enable();
        else
        {
            Disable();
            UpdateUi();
        }
    }

    private void StartOrCancel()
    {
        if (sampleIndex >= 0)
        {
            StopCapture();
            if (wasEnabled) Enable();
            else UpdateUi();
            return;
        }

        if (pair == null) { UpdateUi(); return; }
        if (!Native.RegisterHotKey(Handle, CaptureHotkey, 0x4003, (uint)Keys.F8))
        {
            UpdateUi(TextFor("Ctrl + Alt + F8 注册失败。请释放这个快捷键后再开始校准。",
                "Ctrl + Alt + F8 is unavailable. Free the shortcut and start calibration again."));
            return;
        }

        wasEnabled = hook != null;
        Disable();
        sampleIndex = 0;
        PromptCapture();
    }

    private void StopCapture()
    {
        if (sampleIndex < 0) return;
        Native.UnregisterHotKey(Handle, CaptureHotkey);
        sampleIndex = -1;
    }

    private void PromptCapture(string note = "")
    {
        string position;
        switch (sampleIndex)
        {
            case 0:
                position = TextFor("左屏 · 上方参考线\n把鼠标放在左屏靠近右边框处，选一个右屏也覆盖得到的较高位置。",
                    "Left screen · upper line\nNear the left screen’s right bezel, pick a high point whose physical height also falls within the right screen.");
                break;
            case 1:
                position = TextFor("右屏 · 同一条上方参考线\n想象从第 1 步的点向右画一条水平线，在它到达右屏左边框的位置放鼠标。",
                    "Right screen · same upper line\nImagine a horizontal line from the point in step 1. Place the pointer where that line meets the right screen’s left bezel.");
                break;
            case 2:
                position = TextFor("左屏 · 下方参考线\n回到左屏右边框附近，在两块屏都覆盖得到的范围内选一个明显更低的位置。",
                    "Left screen · lower line\nReturn to the left screen’s right bezel and choose a clearly lower point within the height shared by both screens.");
                break;
            default:
                position = TextFor("右屏 · 同一条下方参考线\n想象从第 3 步的点向右画一条水平线，在它到达右屏左边框的位置放鼠标。",
                    "Right screen · same lower line\nImagine a horizontal line from the point in step 3. Place the pointer where that line meets the right screen’s left bezel.");
                break;
        }
        string step = (sampleIndex + 1).ToString();
        UpdateUi(note + TextFor("第 " + step + " 步，共 4 步", "Step " + step + " of 4") + "\n" + position +
            TextFor("\n\n左右点要离桌面一样高。横向离边框多远不影响校准。到位后按 Ctrl + Alt + F8。",
                "\n\nMatch the height above your desk. The horizontal distance from the bezel is irrelevant. Press Ctrl + Alt + F8 to mark the point."));
    }

    private void CaptureSample()
    {
        if (sampleIndex < 0) return;
        Rectangle screen = sampleIndex % 2 == 0 ? pair.Left : pair.Right;
        Point cursor;
        if (!Native.GetCursorPos(out cursor) || !screen.Contains(cursor))
        {
            PromptCapture(TextFor("请先把鼠标移到这一步指定的屏幕。\n", "Move the pointer to the screen named in this step first.\n"));
            return;
        }

        samples[sampleIndex++] = cursor.Y - screen.Top;
        if (sampleIndex < 4)
        {
            PromptCapture();
            return;
        }

        StopCapture();
        Alignment next;
        try { next = new Alignment(pair, samples[0], samples[1], samples[2], samples[3]); }
        catch (ArgumentException)
        {
            if (wasEnabled) Enable();
            UpdateUi(TextFor("下方参考线需要在两块屏上都明显低于上方参考线。点「开始校准」重试。",
                "The lower line must be clearly below the upper line on both screens. Select Start calibration to try again."));
            return;
        }

        enableWhenDisplaysReady = false;
        alignment = next;
        Enable();
        try { SaveAlignment(next); }
        catch (Exception error)
        {
            if (!IsFileError(error)) throw;
            UpdateUi(TextFor("校准结果写入失败。本次设置仍可使用。\n",
                "Calibration could not be saved. It still applies for this session.\n") + error.Message);
        }
    }

    private static bool IsFileError(Exception error)
    {
        return error is IOException || error is UnauthorizedAccessException || error is SecurityException;
    }

    private static Alignment ReadAlignment(DisplayPair displayPair)
    {
        if (displayPair == null) return null;
        try
        {
            string[] lines = File.ReadAllLines(SettingsPath);
            int a, b, c, d;
            if (lines.Length != 5 || lines[0] != displayPair.Signature ||
                !int.TryParse(lines[1], out a) || !int.TryParse(lines[2], out b) ||
                !int.TryParse(lines[3], out c) || !int.TryParse(lines[4], out d)) return null;
            return new Alignment(displayPair, a, b, c, d);
        }
        catch (Exception error) { if (IsFileError(error) || error is ArgumentException) return null; throw; }
    }

    private static void SaveAlignment(Alignment settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
        string pending = SettingsPath + ".tmp";
        File.WriteAllLines(pending, new[] { settings.Pair.Signature, settings.LeftUpper.ToString(),
            settings.RightUpper.ToString(), settings.LeftLower.ToString(), settings.RightLower.ToString() });
        if (File.Exists(SettingsPath)) File.Replace(pending, SettingsPath, null);
        else File.Move(pending, SettingsPath);
    }

    private void RefreshDisplays()
    {
        var next = DisplayPair.Read();
        if (pair == null && next == null) return;
        if (pair != null && next != null && pair.Signature == next.Signature &&
            pair.Left == next.Left && pair.Right == next.Right) return;

        bool resume = hook != null;
        Disable();
        StopCapture();
        pair = next;
        alignment = ReadAlignment(pair);
        if ((resume || enableWhenDisplaysReady) && alignment != null)
        {
            enableWhenDisplaysReady = false;
            Enable();
        }
        else UpdateUi();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312)
        {
            if (message.WParam.ToInt32() == CaptureHotkey) CaptureSample();
            if (message.WParam.ToInt32() == ToggleHotkey) Toggle();
        }
        base.WndProc(ref message);
        if (message.Msg == 0x007E && IsHandleCreated)
            BeginInvoke((MethodInvoker)RefreshDisplays);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            if (sampleIndex >= 0) StartOrCancel();
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopCapture();
        Disable();
        if (toggleRegistered) Native.UnregisterHotKey(Handle, ToggleHotkey);
        tray.Dispose();
        trayMenu.Dispose();
        if (appIcon != null) appIcon.Dispose();
        base.OnFormClosed(e);
    }
}

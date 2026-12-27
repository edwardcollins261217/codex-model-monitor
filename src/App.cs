using System;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Reflection;
using Forms = System.Windows.Forms;
using Draw = System.Drawing;

namespace LocalCheck
{
    internal class App
    {
        const string DefaultM = "gpt-6.3-astra", DefaultE = "xhigh";
        static string Root = AppDomain.CurrentDomain.BaseDirectory, PrefFile = Path.Combine(Root, "baselines.json");
        static EventWaitHandle again;
        Window win;
        Forms.NotifyIcon tray;
        HwndSource hwnd;
        IntPtr handle;
        DispatcherTimer clock = new DispatcherTimer();
        Library data;
        string locked = null;
        List<Session> sessions = new List<Session>();
        Session selected;
        string[] fg =
        {
            "#526876",
            "#086149",
            "#9B5A0D",
            "#AB2D35"
        }, bg =
        {
            "#E8EEF2",
            "#E0F4EB",
            "#FEF1D9",
            "#FCE7E7"
        };
        Draw.Icon[] icons = new Draw.Icon[4];
        bool closing, selecting, busy, rerun, hotkey, testing, loaded;
        Dictionary<string, string[]> baselines = new Dictionary<string, string[]>();
        Notices notices = new Notices();
        string log, checkId, scanSummary, scanId;
        int cycles;
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr w, int id);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);
        static readonly int hotId = 2423;
        static Draw.Icon Mark(string color, int mode)
        {
            using (var b = new Draw.Bitmap(32, 32))
            using (var g = Draw.Graphics.FromImage(b))
            {
                g.SmoothingMode = Draw.Drawing2D.SmoothingMode.AntiAlias;
                using (var brush = new Draw.SolidBrush(Draw.ColorTranslator.FromHtml(color)))
                    g.FillEllipse(brush, 1, 1, 30, 30);
                using (var pen = new Draw.Pen(Draw.Color.White, 3))
                {
                    pen.StartCap = pen.EndCap = Draw.Drawing2D.LineCap.Round;
                    pen.LineJoin = Draw.Drawing2D.LineJoin.Round;
                    if (mode == 1)
                        g.DrawLines(pen, new[] { new Draw.Point(8, 16), new Draw.Point(14, 22), new Draw.Point(24, 10) });
                    else if (mode == 0)
                        g.DrawLine(pen, 9, 16, 23, 16);
                    else
                    {
                        g.DrawLine(pen, 16, 8, 16, 17);
                        g.DrawLine(pen, 16, 23, 16, 24);
                    }
                }

                IntPtr raw = b.GetHicon();
                try
                {
                    using (var i = Draw.Icon.FromHandle(raw))
                        return (Draw.Icon)i.Clone();
                }
                finally
                {
                    DestroyIcon(raw);
                }
            }
        }

        [STAThread]
        static int Main(string[] arguments)
        {
            bool check = arguments.Length == 1 && arguments[0] == "--demo-check";
            try
            {
                bool first;
                using (var m = new Mutex(true, check ? @"Local\CodexLocalUItestV11" : @"Local\CodexLocalModelV11", out first))
                using (again = new EventWaitHandle(false, EventResetMode.AutoReset, check ? @"Local\LocalTestShowV11" : @"Local\ShowCodexLocalModelV11"))
                {
                    if (!first)
                    {
                        again.Set();
                        return 0;
                    }

                    var a = new App();
                    a.testing = check;
                    var app = new Application();
                    app.DispatcherUnhandledException += (sender, e) =>
                    {
                        if (check)
                            File.AppendAllText(a.log, "\r\nFAIL " + e.Exception);
                        else
                            MessageBox.Show("无法完成本次检查，请重新打开程序。\n" + e.Exception.GetType().Name, "模型监测");
                        Environment.ExitCode = 1;
                    };
                    a.Start();
                    if (!check)
                        ThreadPool.RegisterWaitForSingleObject(again, (o, t) => a.win.Dispatcher.BeginInvoke(new Action(a.Show)), null, -1, false);
                    app.Run(a.win);
                    m.ReleaseMutex();
                    return Environment.ExitCode;
                }
            }
            catch (Exception e)
            {
                if (check)
                    File.AppendAllText(Path.Combine(Root, "ui-check.txt"), "\r\nFAIL " + e);
                else
                    MessageBox.Show("程序无法启动。\n" + e.GetType().Name + "  " + e.Message, "模型监测");
                return 1;
            }
        }

        T E<T>(string n)
            where T : FrameworkElement
        {
            return (T)win.FindName(n);
        }

        void Text(string n, string v)
        {
            var t = E<TextBlock>(n);
            t.Text = v ?? "—";
            t.ToolTip = t.Text;
        }

        void Click(string n, Action action)
        {
            E<Button>(n).Click += (s, e) => action();
        }

        void Start()
        {
            var home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            if (testing)
                home = Path.Combine(Root, "demo-home");
            data = new Library(home);
            if (testing)
            {
                checkId = "de000001-1111-4222-8333-000000000001";
                log = Path.Combine(Root, "ui-check.txt");
                File.WriteAllText(log, "Local UI smoke test\r\n");
            }

            if (!testing && File.Exists(PrefFile))
            {
                try
                {
                    var prefs = J.Parser().Deserialize<Dictionary<string, string[]>>(File.ReadAllText(PrefFile));
                    foreach (var p in prefs)
                        if (J.Id(p.Key) && p.Value != null && p.Value.Length == 2 && p.Value.All(v => J.Good(v) != null))
                            baselines[p.Key] = p.Value;
                }
                catch
                {
                    MessageBox.Show("对照基准文件无法读取。本次使用内置基准。", "模型监测");
                }
            }

            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Check.xaml"))
                win = (Window)XamlReader.Load(stream);
            win.Height = Math.Min(win.Height, SystemParameters.WorkArea.Height - 12);
            for (int i = 0; i < 4; i++)
                icons[i] = Mark(new[] { "#637C89", "#108458", "#D18415", "#C52D40" }[i], i);
            win.Icon = Imaging.CreateBitmapSourceFromHIcon(icons[1].Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            tray = new Forms.NotifyIcon
            {
                Text = "Codex 模型监测 · 正在读取",
                Icon = icons[0],
                Visible = true
            };
            tray.MouseClick += (s, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                    Show();
            };
            tray.BalloonTipClicked += (s, e) => Show();
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("查看本轮", null, (s, e) => Show());
            menu.Items.Add("跟随最近主对话", null, (s, e) =>
            {
                locked = null;
                Show();
            });
            menu.Items.Add("退出监测", null, (s, e) => Quit());
            tray.ContextMenuStrip = menu;
            win.SourceInitialized += (s, e) =>
            {
                handle = new WindowInteropHelper(win).Handle;
                hwnd = HwndSource.FromHwnd(handle);
                hwnd.AddHook(Handle);
                hotkey = RegisterHotKey(handle, hotId, 0x4003, 0x77);
            };
            win.Closing += (s, e) =>
            {
                if (!closing)
                {
                    e.Cancel = true;
                    win.Hide();
                }
            };
            win.Closed += (s, e) =>
            {
                clock.Stop();
                if (hotkey)
                    UnregisterHotKey(handle, hotId);
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                foreach (var i in icons)
                    i.Dispose();
            };
            win.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && !E<ComboBox>("Pick").IsDropDownOpen)
                {
                    e.Handled = true;
                    win.Hide();
                }
                else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    e.Handled = true;
                    Paste();
                }
                else if (e.Key == Key.F5)
                {
                    e.Handled = true;
                    Refresh();
                }
            };
            Click("Quit", Quit);
            Click("Refresh", Refresh);
            Click("Locate", Paste);
            Click("Base", ChangeBase);
            Click("Pin", Pin);
            E<ComboBox>("Pick").SelectionChanged += (s, e) =>
            {
                var pick = E<ComboBox>("Pick").SelectedItem as Session;
                if (selecting || pick == null)
                    return;
                locked = pick.Id;
                Render();
                if (!testing)
                    Refresh();
            };
            E<ListBox>("History").SelectionChanged += (s, e) =>
            {
                var list = E<ListBox>("History");
                var it = list.SelectedItem as ListBoxItem;
                if (it == null)
                    return;
                list.SelectedIndex = -1;
                string msg = (string)it.Tag;
                if (testing)
                {
                    Check(msg.Contains("计量记录") && msg.Contains(checkId), "history details bound to pinned ID");
                    return;
                }

                MessageBox.Show(win, msg, "该轮证据", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            clock.Interval = TimeSpan.FromSeconds(3);
            clock.Tick += (s, e) => Refresh();
            win.Loaded += (s, e) =>
            {
                if (!loaded)
                {
                    loaded = true;
                    Refresh();
                    if (!testing)
                        clock.Start();
                }
            };
        }

        void Pin()
        {
            if (locked != null)
            {
                locked = null;
                Render();
                if (!testing)
                    Refresh();
            }
            else if (selected != null)
            {
                locked = selected.Id;
                Render();
            }
        }

        void Paste()
        {
            string id = null;
            try
            {
                if (Clipboard.ContainsText())
                    id = J.Link(Clipboard.GetText());
            }
            catch (ExternalException)
            {
            }

            if (id == null)
            {
                MessageBox.Show(win, "在目标 Codex 对话中按 Ctrl + Alt + L 复制对话链接，返回这里再粘贴。也可从上方列表直接选择。", "定位本地对话");
                return;
            }

            Locate(id);
        }

        void Locate(string id)
        {
            locked = id;
            Render();
            Refresh();
        }

        void ChangeBase()
        {
            if (selected == null || selected.Latest == null)
                return;
            var t = selected.Latest;
            var id = selected.Id;
            bool custom = baselines.ContainsKey(id);
            if (!custom && (t.Model == null || t.Effort == null))
                return;
            var values = custom ? new[]
            {
                DefaultM,
                DefaultE
            }

            : new[]
            {
                t.Model,
                t.Effort
            };
            if (!testing && MessageBox.Show(win, "将此对话的对照基准设为 " + J.Show(values[0], values[1]) + "？\n只影响本工具的对照结果，历史也将按此基准显示。Codex 设置保持不变。", "调整对照基准", MessageBoxButton.OKCancel) != MessageBoxResult.OK)
                return;
            var copy = new Dictionary<string, string[]>(baselines);
            if (custom)
                copy.Remove(id);
            else
                copy[id] = values;
            try
            {
                if (!testing)
                    File.WriteAllText(PrefFile, J.Parser().Serialize(copy), new UTF8Encoding(false));
                baselines = copy;
                Render();
            }
            catch (Exception)
            {
                MessageBox.Show(win, "无法保存基准，请检查文件夹写入权限。", "模型监测");
            }
        }

        IntPtr Handle(IntPtr ptr, int msg, IntPtr w, IntPtr l, ref bool done)
        {
            if (msg == 0x312 && w.ToInt32() == hotId)
            {
                done = true;
                if (win.IsVisible && win.IsActive)
                    win.Hide();
                else
                    Show();
            }

            return IntPtr.Zero;
        }

        void Show()
        {
            if (closing)
                return;
            win.Show();
            win.WindowState = WindowState.Normal;
            win.Activate();
            Refresh();
        }

        void Quit()
        {
            closing = true;
            win.Close();
        }

        void Refresh()
        {
            if (closing)
                return;
            if (busy)
            {
                rerun = true;
                return;
            }

            busy = true;
            string pin = locked;
            Task.Run(() =>
            {
                var all = data.Poll(pin);
                var target = pin == null ? all.FirstOrDefault() : all.FirstOrDefault(x => x.Id == pin);
                scanSummary = RuntimeLog.Scan(data.Root, target);
                scanId = target == null ? null : target.Id;
                return all;
            }).ContinueWith(t =>
            {
                busy = false;
                if (closing)
                    return;
                if (t.IsFaulted)
                {
                    var err = t.Exception.GetBaseException();
                    sessions = new List<Session>();
                    if (testing)
                        File.AppendAllText(log, err.ToString());
                }
                else
                    sessions = t.Result;
                Render();
                if (testing)
                    win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Smoke));
                if (rerun)
                {
                    rerun = false;
                    Refresh();
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        string[] Baseline(Session s)
        {
            string[] result;
            return s != null && baselines.TryGetValue(s.Id, out result) ? result : new[]
            {
                DefaultM,
                DefaultE
            };
        }

        static string Cut(string s, int len)
        {
            return s.Length > len ? s.Substring(0, len - 1) + "…" : s;
        }

        static Brush ColorBrush(string s)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
        }

        string historyKey = null;
        void Render()
        {
            if (busy)
            {
                rerun = true;
                return;
            }

            var pick = E<ComboBox>("Pick");
            selected = locked == null ? sessions.FirstOrDefault() : sessions.FirstOrDefault(v => v.Id == locked);
            if (!pick.IsDropDownOpen)
            {
                selecting = true;
                if (pick.Items.Count != sessions.Count || !pick.Items.Cast<Session>().SequenceEqual(sessions))
                    pick.ItemsSource = sessions;
                pick.SelectedItem = selected;
                selecting = false;
            }

            pick.ToolTip = selected == null ? "选择本地对话" : selected.Caption + "\n" + selected.Id;
            E<Button>("Pin").Content = locked == null ? "锁定" : "取消锁定";
            E<Button>("Pin").IsEnabled = selected != null || locked != null;
            Text("Mode", locked == null ? "跟随最近发起的主对话，未锁定窗口" : "已锁定对话   ·   " + locked.Substring(0, 8) + "   ·   其他任务不会切换此页");
            string[] b = Baseline(selected);
            Turn t = selected == null ? null : selected.Latest;
            Decision d = t == null ? new Decision(0, locked == null ? "暂无可读的主对话" : "未找到锁定的对话", locked == null ? "请检查本地 sessions 目录或发起一次 Codex 对话" : "请核对链接，或取消锁定。当前不会切换到其他对话。") : t.Check(b[0], b[1]);
            if (t != null && d.Level <= 1 && (selected.Errors > 0 || selected.Pending || data.Faults > 0))
                d = new Decision(0, "部分记录待读取", "文件尚未写完或存在无法解析的记录，稍后自动重试");
            if (t != null && d.Level == 1 && t.At < DateTime.Now.AddHours(-12))
                d = new Decision(0, "最近一轮已超过 12 小时", "只显示该轮历史记录，等待新消息");
            E<Border>("StatusBg").Background = ColorBrush(bg[d.Level]);
            E<System.Windows.Shapes.Ellipse>("Dot").Fill = ColorBrush(fg[d.Level]);
            E<TextBlock>("Status").Foreground = ColorBrush(fg[d.Level]);
            Text("Status", d.Title);
            Text("Note", d.Note);
            Text("Time", t == null ? "" : t.At.ToString("MM-dd  HH:mm:ss") + (t.End == "turn_aborted" ? "  已中断" : t.End == "task_complete" ? "  已结束" : "  最近一轮"));
            Text("Run", t == null ? "—" : J.Show(t.Model, t.Effort));
            Text("PrefLabel", t != null && t.Source != null ? t.Source : "会话设置");
            Text("Pref", t == null ? "—" : t.Choice == null && t.ChoiceEffort == null ? "无在先设置可供比较" : J.Show(t.Choice, t.ChoiceEffort));
            Text("Used", t == null ? "—" : t.Counts);
            string evidence = (busy || rerun || selected == null || scanId != selected.Id) ? "检查中" : scanSummary;
            Text("Remote", t == null ? "—" : t.Server.Count > 0 ? t.Servers + (t.CoreLog ? "   ·   运行日志" : "   ·   会话日志") : "未见明确回报   ·   " + evidence);
            Text("Route", t == null ? "—" : t.Route);
            Text("Expected", J.Show(b[0], b[1]));
            var change = E<Button>("Base");
            bool custom = selected != null && baselines.ContainsKey(selected.Id);
            change.Content = custom ? "恢复默认" : "以本轮为准";
            change.IsEnabled = custom || (t != null && t.Model != null && t.Effort != null && (t.Model != b[0] || t.Effort != b[1]));
            change.ToolTip = "仅调整本对话的监测基准，不改变 Codex 设置。";
            Text("Foot", (hotkey ? "Ctrl + Alt + F8 显隐" : "快捷键被占用，请点托盘图标") + "    ·    " + DateTime.Now.ToString("HH:mm:ss") + " 检查    ·    关闭窗口后留在托盘");
            tray.Icon = icons[d.Level];
            tray.Text = Cut("Codex   " + d.Title + (t == null ? "" : "\n" + J.Show(t.Model, t.Effort)) + (locked == null ? " · 最近" : " · 锁定"), 62);
            if (t != null && !testing && notices.Accept(selected.Id, t, d, DateTime.Now))
                tray.ShowBalloonTip(6000, "模型监测 · " + d.Title, Cut("对话 " + selected.Id.Substring(0, 8) + "\n" + d.Note, 205), d.Level == 3 ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Warning);
            string key = t == null ? "" : selected.Id + "/" + selected.Turns.Count + "/" + b[0] + "/" + b[1] + "/" + t.Count + "/" + t.Gaps + "/" + t.Servers + "/" + t.Route + "/" + t.Id + "/" + d.Title;
            var list = E<ListBox>("History");
            if (key == historyKey)
                return;
            historyKey = key;
            list.Items.Clear();
            int total = t == null ? 0 : selected.Turns.Count;
            Text("HistoryTitle", "本对话历史   ·   " + (total > 120 ? "最近 120 轮" : total + " 轮"));
            if (t == null)
                return;
            foreach (var row in selected.Turns.AsEnumerable().Reverse().Take(120))
            {
                var z = row.Check(b[0], b[1]);
                var g = new Grid
                {
                    Margin = new Thickness(5, 5, 4, 5)
                };
                foreach (var w in new[]
                {
                    98,
                    0,
                    62,
                    144
                }

                )
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                string[] fields =
                {
                    row.At.ToString("MM-dd HH:mm"),
                    row.Model ?? "—",
                    row.Effort ?? "—",
                    z.Title
                };
                for (int i = 0; i < 4; i++)
                {
                    var text = new TextBlock
                    {
                        Text = fields[i],
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = ColorBrush(i == 3 ? fg[z.Level] : i == 1 ? "#162D3B" : "#4B6270")
                    };
                    Grid.SetColumn(text, i);
                    g.Children.Add(text);
                }

                string info = "对话   " + selected.Id + "\n轮次   " + row.Id + "\n时间   " + row.At.ToString("yyyy-MM-dd HH:mm:ss") + "\n\n" + z.Title + "    " + z.Note + "\n\n执行配置   " + J.Show(row.Model, row.Effort) + "\n" + (row.Source ?? "选择记录") + "   " + J.Show(row.Choice, row.ChoiceEffort) + "\n对照基准   " + J.Show(b[0], b[1]) + "\n计量记录   " + row.Counts + "\n服务端型号   " + row.Servers + "\n换模事件   " + row.Route + "\n\n数据来自本地对话日志。未保存的服务端事件无法追溯。";
                list.Items.Add(new ListBoxItem { Content = g, Cursor = Cursors.Hand, Tag = Cut(info, 1650), ToolTip = z.Note, HorizontalContentAlignment = HorizontalAlignment.Stretch });
            }
        }

        void Check(bool value, string note)
        {
            if (!value)
                throw new Exception(note);
            File.AppendAllText(log, "PASS " + note + "\r\n");
        }

        void Press(string n)
        {
            E<Button>(n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        void Smoke()
        {
            try
            {
                if (cycles++ != 0)
                {
                    Check(selected != null && selected.Id == checkId, "refresh preserves selection");
                    Check(scanSummary.StartsWith("运行日志已查"), "read-only system SQLite: " + scanSummary);
                    Quit();
                    return;
                }

                Check(win.IsVisible && tray.Visible && handle != IntPtr.Zero, "window and tray");
                Check(hotkey, "Ctrl+Alt+F8 registered");
                var pick = E<ComboBox>("Pick");
                Check(pick.Items.Count >= 1, "session list");
                var target = sessions.Single(v => v.Id == checkId);
                pick.SelectedItem = target;
                if (locked == null)
                    Press("Pin");
                Check(selected.Id == checkId && locked == checkId, "pin by selection");
                Press("Pin");
                Check(locked == null, "unpin");
                locked = J.Link("codex://threads/" + checkId);
                Render();
                Check(selected == target && E<TextBlock>("Run").Text.Contains("gpt-6.3-astra"), "exact thread link and model");
                var history = E<ListBox>("History");
                Check(history.Items.Count >= 1, "history count");
                history.SelectedIndex = 0;
                win.UpdateLayout();
                Check(E<Button>("Quit").ActualHeight > 0 && history.ActualHeight > 55, "history and controls fit");
                var content = (FrameworkElement)win.Content;
                var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bitmap));
                using (var f = File.Create(Path.Combine(Root, "panel.png")))
                    enc.Save(f);
                Check(bitmap.PixelHeight > 400, "rendered WPF preview");
                win.Width = 480;
                win.Height = 540;
                win.UpdateLayout();
                Check(E<Button>("Quit").TranslatePoint(new Point(0, 0), content).Y + E<Button>("Quit").ActualHeight <= content.ActualHeight && history.ActualHeight > 10, "compact layout does not crop footer");
                locked = Guid.NewGuid().ToString();
                Render();
                Check(selected == null && E<TextBlock>("Run").Text == "—", "missing pin never substitutes another thread");
                locked = checkId;
                Render();
                ChangeBase();
                Check(baselines.ContainsKey(checkId), "per-chat baseline");
                ChangeBase();
                Check(!baselines.ContainsKey(checkId), "baseline reset");
                win.Close();
                Check(!win.IsVisible && tray.Visible, "close to tray");
                bool processed = false;
                Handle(handle, 0x312, new IntPtr(hotId), IntPtr.Zero, ref processed);
                Check(processed, "hotkey dispatch");
                Check(win.IsVisible, "reopen");
            }
            catch (Exception ex)
            {
                File.AppendAllText(log, "FAIL " + ex.ToString());
                Environment.ExitCode = 2;
                Quit();
            }
        }
    }
}

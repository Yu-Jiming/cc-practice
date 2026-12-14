using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using CCShared;
using CCShared.UI;
using Microsoft.Win32;
using ICSharpCode.AvalonEdit.Highlighting;

namespace CcPractice
{
    public partial class MainWindow : Window
    {
        /// <summary>一道已打开的题目及其作答状态</summary>
        public class OpenQuestion
        {
            public Question Q;
            public string FilePath;
            public Submission Sub;
            public string SubmissionPath;
            public string CurrentCode;
            public bool Dirty;
        }

        private readonly ObservableCollection<QuestionVm> _list = new ObservableCollection<QuestionVm>();
        private readonly List<OpenQuestion> _open = new List<OpenQuestion>();
        private OpenQuestion _current;
        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private CodeAssist _assist;
        private bool _busy;
        private bool _loadingCode;
        private bool _loadingSettings;
        private bool? _lastCompileOk;
        private string _lastWarnings;
        private string _lastProgramOutput;

        private static readonly Brush BrandBrush = new SolidColorBrush(Color.FromRgb(0x16, 0xA0, 0x85));
        private static readonly Brush GrayBrush = new SolidColorBrush(Color.FromRgb(0x95, 0xA5, 0xA6));
        private static readonly Brush WarnBrush = new SolidColorBrush(Color.FromRgb(0xE6, 0x7E, 0x22));
        private static readonly Brush OkBrush = new SolidColorBrush(Color.FromRgb(0x27, 0xAE, 0x60));
        private static readonly Brush FailBrush = new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C));

        public MainWindow()
        {
            InitializeComponent();
            LstQuestions.ItemsSource = _list;

            try { Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinitionByExtension(".cpp"); }
            catch { }
            _assist = new CodeAssist(Editor);
            Editor.TextArea.Caret.PositionChanged += (s, e) =>
            {
                TxtCursorPos.Text = string.Format("行 {0}, 列 {1}",
                    Editor.TextArea.Caret.Line, Editor.TextArea.Caret.Column);
            };
            Editor.TextChanged += (s, e) =>
            {
                if (_loadingCode || _current == null) return;
                _current.CurrentCode = Editor.Text;
                _current.Dirty = true;
            };

            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += (s, e) =>
            {
                var t = _sw.Elapsed;
                TxtTimer.Text = string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            };
            _timer.Start();

            LoadName();
            LoadSettings();

            Loaded += (s, e) =>
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "started.log"),
                        string.Format("{0}\n宽={1} 高={2}\n工具链={3}",
                            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ActualWidth, ActualHeight,
                            Toolchain.IsAvailable ? Toolchain.FindRoot() : "未找到"), Encoding.UTF8);
                }
                catch { }

                if (!Toolchain.IsAvailable)
                {
                    SetStatus("警告：找不到 toolchain 文件夹，无法编译。请确认程序目录下存在 toolchain。");
                }
                else
                {
                    SetStatus("就绪。点右上角打开题目文件开始练习。");
                }
                UpdateButtons();
                Editor.Focus();
            };

            Closing += (s, e) => { SaveName(); };
        }

        // ---------- 姓名记忆 ----------

        private string NameFilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "student.txt"); }
        }

        private void LoadName()
        {
            try
            {
                if (File.Exists(NameFilePath))
                {
                    string n = File.ReadAllText(NameFilePath, Encoding.UTF8).Trim();
                    if (n.Length > 0) TxtStudentName.Text = n;
                }
            }
            catch { }
        }

        private void SaveName()
        {
            try
            {
                File.WriteAllText(NameFilePath, (TxtStudentName.Text ?? "").Trim(), Encoding.UTF8);
            }
            catch { }
        }

        private string StudentName
        {
            get
            {
                string n = (TxtStudentName.Text ?? "").Trim();
                return n.Length == 0 ? "未署名" : n;
            }
        }

        // ---------- 设置 ----------

        private string SettingsPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.txt"); }
        }

        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                foreach (var line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    var parts = line.Split('=');
                    if (parts.Length == 2 && parts[0].Trim() == "showWarnings")
                    {
                        _loadingSettings = true;
                        ChkShowWarnings.IsChecked = parts[1].Trim() == "1";
                        _loadingSettings = false;
                    }
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            if (_loadingSettings) return;
            try
            {
                File.WriteAllText(SettingsPath,
                    "showWarnings=" + (ChkShowWarnings.IsChecked == true ? "1" : "0"),
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private void ChkShowWarnings_Changed(object sender, RoutedEventArgs e)
        {
            RenderOutput();
            SaveSettings();
        }

        /// <summary>根据开关状态重新画运行输出。编译错误总是显示，警告看开关。</summary>
        private void RenderOutput()
        {
            if (_lastCompileOk == null)
            {
                TxtOutput.Text = "";
                return;
            }

            if (!_lastCompileOk.Value)
            {
                TxtOutput.Text = _lastWarnings ?? "";
                return;
            }

            var sb = new StringBuilder();
            if (ChkShowWarnings.IsChecked == true && !string.IsNullOrEmpty(_lastWarnings))
            {
                int warnCount = Checker.CountWarnings(_lastWarnings);
                if (warnCount > 0)
                {
                    sb.AppendLine(string.Format("/* 编译警告 {0} 条，不影响运行和判分 */", warnCount));
                    sb.AppendLine(_lastWarnings.Trim());
                    sb.AppendLine();
                }
            }
            sb.Append(_lastProgramOutput ?? "");
            TxtOutput.Text = sb.ToString();
        }

        // ---------- 题目管理 ----------

        public class QuestionVm
        {
            public string IndexText { get; set; }
            public string Title { get; set; }
            public string Sub { get; set; }
            public string Mark { get; set; }
            public Brush IndexBrush { get; set; }
            public Brush MarkBrush { get; set; }
            public OpenQuestion Ref { get; set; }
        }

        private void BtnOpenQuestion_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            dlg.Filter = "题目或题库 (*.ccq;*.ccb)|*.ccq;*.ccb|题目文件 (*.ccq)|*.ccq|题库文件 (*.ccb)|*.ccb|所有文件 (*.*)|*.*";
            dlg.Multiselect = true;
            if (dlg.ShowDialog() != true) return;

            int added = 0;
            int failed = 0;
            foreach (var path in dlg.FileNames)
            {
                try
                {
                    if (BankFile.IsBankFile(path))
                    {
                        var list = BankFile.Load(path);
                        foreach (var q in list)
                        {
                            if (AddQuestion(q, path)) added++;
                        }
                    }
                    else
                    {
                        var q = QuestionFile.Load(path);
                        if (AddQuestion(q, path)) added++;
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    MessageBox.Show("打开失败：" + Path.GetFileName(path) + "\n" + ex.Message,
                        "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            RefreshList();
            if (added > 0 && _open.Count > 0 && _current == null)
            {
                LstQuestions.SelectedIndex = 0;
            }
            if (added > 0)
                SetStatus(string.Format("已打开 {0} 道题。", added));
            else if (failed == 0)
                SetStatus("这些题目已经在列表里了。");
            UpdateButtons();
        }

        /// <summary>把一道题加入列表，已存在则跳过</summary>
        private bool AddQuestion(Question q, string sourcePath)
        {
            foreach (var o in _open)
            {
                if (o.Q.Id == q.Id && string.Equals(o.FilePath, sourcePath, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            var oq = new OpenQuestion();
            oq.Q = q;
            oq.FilePath = sourcePath;
            oq.CurrentCode = q.StarterCode;
            oq.Sub = new Submission();
            oq.Sub.QuestionId = q.Id;
            oq.Sub.QuestionTitle = q.Title;
            oq.Sub.StudentName = StudentName;
            oq.SubmissionPath = BuildSubmissionPath(q, sourcePath);
            LoadExistingSubmission(oq);
            _open.Add(oq);
            return true;
        }

        private string BuildSubmissionPath(Question q, string questionPath)
        {
            string dir = Path.GetDirectoryName(questionPath);
            string name = SafeFileName(StudentName);
            return Path.Combine(dir, SafeFileName(q.Title) + "_" + name + SubmissionFile.Extension);
        }

        private static string SafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "未署名";
            var sb = new StringBuilder();
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in name)
            {
                bool bad = false;
                foreach (char i in invalid) if (c == i) { bad = true; break; }
                sb.Append(bad ? '_' : c);
            }
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "未署名" : s;
        }

        private void LoadExistingSubmission(OpenQuestion oq)
        {
            try
            {
                if (File.Exists(oq.SubmissionPath))
                {
                    var sub = SubmissionFile.Load(oq.SubmissionPath);
                    if (sub.QuestionId == oq.Q.Id)
                    {
                        oq.Sub = sub;
                        var last = sub.LastRecord;
                        if (last != null && !string.IsNullOrEmpty(last.SourceCode))
                        {
                            oq.CurrentCode = last.SourceCode;
                        }
                    }
                }
            }
            catch { }
        }

        private void RefreshList()
        {
            string selectedPath = _current == null ? null : _current.FilePath;
            _list.Clear();
            for (int i = 0; i < _open.Count; i++)
            {
                var oq = _open[i];
                bool solved = oq.Sub != null && oq.Sub.Solved;
                var vm = new QuestionVm();
                vm.IndexText = (i + 1).ToString();
                vm.Title = oq.Q.Title;
                vm.Sub = oq.Q.LanguageLabel + " · " +
                         (oq.Q.Cases == null ? 0 : oq.Q.Cases.Count) + " 用例 · " +
                         (oq.Q.Probes == null ? 0 : oq.Q.Probes.Count) + " 探针";
                vm.Mark = solved ? "已解出" : "";
                vm.MarkBrush = OkBrush;
                vm.IndexBrush = solved ? BrandBrush : GrayBrush;
                vm.Ref = oq;
                _list.Add(vm);
            }
            TxtQuestionCount.Text = _open.Count == 0 ? "尚未打开题目" : string.Format("共 {0} 道题", _open.Count);

            if (selectedPath != null)
            {
                for (int i = 0; i < _open.Count; i++)
                {
                    if (_open[i].FilePath == selectedPath) { LstQuestions.SelectedIndex = i; break; }
                }
            }
        }

        private void LstQuestions_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var vm = LstQuestions.SelectedItem as QuestionVm;
            if (vm == null) return;
            SwitchTo(vm.Ref);
        }

        private void SwitchTo(OpenQuestion oq)
        {
            if (_current == oq) return;
            _current = oq;
            if (_assist != null) _assist.CloseCompletion();
            _loadingCode = true;
            try
            {
                Editor.Text = oq.CurrentCode ?? oq.Q.StarterCode ?? "";
            }
            finally
            {
                _loadingCode = false;
            }

            TxtCurrentTitle.Text = oq.Q.Title;
            TxtLangBadge.Text = oq.Q.LanguageLabel;
            TxtTimeBadge.Text = oq.Q.TimeLimitMs + " ms";
            TxtRequirement.Text = oq.Q.Description;
            TxtEditorFile.Text = Path.GetFileName(oq.FilePath) + "  ·  " + oq.Q.SourceExtension;
            TxtReqHint.Text = oq.Q.Language == ProgLanguage.C ? "请用 C 语言作答" : "请用 C++ 作答";

            // 默认把第一个用例的输入填进测试框
            if (oq.Q.Cases != null && oq.Q.Cases.Count > 0)
                TxtInput.Text = oq.Q.Cases[0].Input;
            else
                TxtInput.Text = "";

            TxtOutput.Text = "";
            TxtRunHint.Text = "";
            _lastCompileOk = null;
            _lastWarnings = null;
            _lastProgramOutput = null;
            RenderOutput();
            LstChecks.ItemsSource = null;
            TxtCheckSummary.Text = "未提交";
            BadgeCheck.Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF3, 0xF4));

            if (oq.Sub != null && oq.Sub.Records.Count > 0)
            {
                var last = oq.Sub.LastRecord;
                TxtCheckSummary.Text = last.AllPassed
                    ? string.Format("已解出 · 通过 {0}/{1}", last.PassedCount, last.TotalCount)
                    : string.Format("未通过 · {0}/{1}", last.PassedCount, last.TotalCount);
            }

            TxtSavePath.Text = Path.GetFileName(oq.SubmissionPath);
            UpdateButtons();
            SetStatus("当前题目：" + oq.Q.Title);
        }

        private void UpdateButtons()
        {
            bool has = _current != null && !_busy;
            BtnRun.IsEnabled = has;
            BtnSubmit.IsEnabled = has;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            BtnRun.IsEnabled = !busy && _current != null;
            BtnSubmit.IsEnabled = !busy && _current != null;
            System.Windows.Input.Mouse.OverrideCursor = busy ? System.Windows.Input.Cursors.Wait : null;
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
        }

        private void BtnShowRequirement_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            var w = new RequirementWindow(_current.Q);
            w.Owner = this;
            w.ShowDialog();
        }

        private void BtnResetCode_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            if (MessageBox.Show("会把编辑区恢复成题目的起始代码，当前内容会丢失。继续吗？", "重置代码",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            if (_assist != null) _assist.CloseCompletion();
            _loadingCode = true;
            try { Editor.Text = _current.Q.StarterCode ?? ""; }
            finally { _loadingCode = false; }
            _current.CurrentCode = Editor.Text;
            SetStatus("代码已重置。");
        }

        // ---------- 运行 ----------

        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            if (!Toolchain.IsAvailable)
            {
                MessageBox.Show("找不到 toolchain 文件夹，无法编译。", "工具链缺失",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var oq = _current;
            string code = Editor.Text;
            string stdin = TxtInput.Text;

            SetBusy(true);
            TxtOutput.Text = "";
            TxtRunHint.Text = "运行中…";
            SetStatus("正在编译并运行…");

            try
            {
                var result = await Task.Run(() => RunOnce(oq.Q, code, stdin));

                if (!result.CompileOk)
                {
                    _lastCompileOk = false;
                    _lastWarnings = result.CompileOutput;
                    _lastProgramOutput = null;
                    TxtRunHint.Text = "编译未通过";
                    SetStatus("编译未通过，请看下方提示。");
                }
                else
                {
                    _lastCompileOk = true;
                    _lastWarnings = result.CompileOutput;
                    _lastProgramOutput = result.ProgramOutput;
                    TxtRunHint.Text = result.Timeout
                        ? string.Format("超时（{0} ms）", result.ElapsedMs)
                        : string.Format("用时 {0} ms · 退出码 {1}", result.ElapsedMs, result.ExitCode);
                    SetStatus(result.Timeout ? "程序超时被终止，检查是否有死循环。" : "运行结束。");
                }
                RenderOutput();
            }
            catch (Exception ex)
            {
                TxtOutput.Text = "运行出错：" + ex.Message;
                SetStatus("运行出错。");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private class RunOnceResult
        {
            public bool CompileOk;
            public string CompileOutput = "";
            public string ProgramOutput = "";
            public int ExitCode;
            public int ElapsedMs;
            public bool Timeout;
        }

        private RunOnceResult RunOnce(Question q, string code, string stdin)
        {
            var r = new RunOnceResult();
            string workDir = Path.Combine(Checker.ResolveWorkRoot(), "run_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(workDir);
            try
            {
                string src = Path.Combine(workDir, "main" + q.SourceExtension);
                File.WriteAllText(src, code ?? "", new UTF8Encoding(false));
                string exe = Path.Combine(workDir, "main.exe");
                var comp = Compiler.Compile(q, src, exe, workDir, 30000);

                if (comp.StartFailed || comp.Timeout || comp.ExitCode != 0 || !File.Exists(exe))
                {
                    r.CompileOk = false;
                    r.CompileOutput = comp.StartFailed ? comp.StartError : (comp.StdErr + comp.StdOut);
                    return r;
                }

                r.CompileOk = true;
                r.CompileOutput = comp.StdErr;

                var run = Compiler.Execute(exe, stdin ?? "", workDir, q.TimeLimitMs, q.MemoryLimitMB);
                if (run.StartFailed)
                {
                    r.ProgramOutput = "程序无法启动：" + run.StartError;
                    return r;
                }
                r.Timeout = run.Timeout;
                r.ExitCode = run.ExitCode;
                r.ElapsedMs = run.ElapsedMs;
                var sb = new StringBuilder();
                sb.Append(run.StdOut);
                if (!string.IsNullOrEmpty(run.StdErr))
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.AppendLine("/* 标准错误 */");
                    sb.Append(run.StdErr);
                }
                r.ProgramOutput = sb.ToString();
                return r;
            }
            finally
            {
                try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
            }
        }

        // ---------- 提交 ----------

        private async void BtnSubmit_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            if (!Toolchain.IsAvailable)
            {
                MessageBox.Show("找不到 toolchain 文件夹，无法编译。", "工具链缺失",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var oq = _current;
            string code = Editor.Text;
            string studentName = StudentName;

            SetBusy(true);
            TxtCheckSummary.Text = "评测中…";
            BadgeCheck.Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF3, 0xF4));
            LstChecks.ItemsSource = null;
            SetStatus("正在执行全部检查点…");

            try
            {
                string workRoot = Checker.ResolveWorkRoot();
                var summary = await Task.Run(() => Checker.Run(oq.Q, code, workRoot, null));

                var items = new List<CheckVm>();
                if (!summary.CompileOk)
                {
                    items.Add(new CheckVm
                    {
                        Icon = "✗",
                        IconBrush = FailBrush,
                        Title = "编译未通过",
                        Message = FirstLine(summary.CompileOutput)
                    });
                }
                else
                {
                    foreach (var r in summary.Results)
                    {
                        items.Add(new CheckVm
                        {
                            Icon = r.Passed ? "✓" : "✗",
                            IconBrush = r.Passed ? OkBrush : FailBrush,
                            Title = r.Kind + " · " + r.Name,
                            Message = r.Message
                        });
                    }
                }
                LstChecks.ItemsSource = items;

                bool passed = summary.AllPassed;
                if (passed)
                {
                    BadgeCheck.Background = BrandBrush;
                    TxtCheckSummary.Text = string.Format("已解出 · {0}/{1}", summary.PassedCount, summary.TotalCount);
                    SetStatus("全部检查点通过，这一题解出来了。");
                }
                else if (!summary.CompileOk)
                {
                    BadgeCheck.Background = FailBrush;
                    TxtCheckSummary.Text = "编译未通过";
                    TxtOutput.Text = summary.CompileOutput;
                    SetStatus("编译没通过，先修掉报错。");
                }
                else
                {
                    BadgeCheck.Background = WarnBrush;
                    TxtCheckSummary.Text = string.Format("通过 {0}/{1}", summary.PassedCount, summary.TotalCount);
                    SetStatus(string.Format("通过 {0}/{1} 个检查点，继续加油。", summary.PassedCount, summary.TotalCount));
                }

                // 写入解题文件
                if (oq.Sub == null) oq.Sub = new Submission();
                var rec = new SubmissionRecord();
                rec.Time = DateTime.Now;
                rec.SourceCode = code;
                rec.AllPassed = summary.AllPassed;
                rec.PassedCount = summary.PassedCount;
                rec.TotalCount = summary.TotalCount;
                foreach (var r in summary.Results)
                {
                    rec.Details.Add((r.Passed ? "[通过] " : "[失败] ") + r.Kind + " · " + r.Name +
                                    (string.IsNullOrEmpty(r.Message) ? "" : "：" + r.Message));
                }
                oq.Sub.QuestionId = oq.Q.Id;
                oq.Sub.QuestionTitle = oq.Q.Title;
                oq.Sub.StudentName = studentName;
                oq.Sub.Records.Add(rec);
                oq.CurrentCode = code;
                oq.Dirty = false;

                oq.SubmissionPath = BuildSubmissionPath(oq.Q, oq.FilePath);
                try
                {
                    SubmissionFile.Save(oq.Sub, oq.SubmissionPath);
                    TxtSavePath.Text = Path.GetFileName(oq.SubmissionPath);
                    if (passed)
                    {
                        SetStatus("全部通过。解题记录已写入：" + Path.GetFileName(oq.SubmissionPath));
                    }
                }
                catch (Exception ex)
                {
                    SetStatus("解题记录写入失败：" + ex.Message);
                }

                RefreshList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("评测出错：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("评测出错。");
            }
            finally
            {
                SetBusy(false);
            }
        }

        public class CheckVm
        {
            public string Icon { get; set; }
            public Brush IconBrush { get; set; }
            public string Title { get; set; }
            public string Message { get; set; }
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var lines = s.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length > 0) return lines[i].Trim();
            }
            return "";
        }
    }
}

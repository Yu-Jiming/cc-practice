using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CCShared;
using CCShared.UI;
using Microsoft.Win32;

namespace CcQuestionMaker
{
    public partial class MainWindow : Window
    {
        private Question _question = NewQuestion();
        private bool _loading = false;
        private TestCase _currentCase;
        private Probe _currentProbe;
        private readonly ObservableCollection<RuleVm> _rules = new ObservableCollection<RuleVm>();
        private string _currentPath;
        private CodeAssist _starterAssist;
        private CodeAssist _probeAssist;

        public MainWindow()
        {
            InitializeComponent();
            GridRules.ItemsSource = _rules;

            try
            {
                var hl = ICSharpCode.AvalonEdit.Highlighting.HighlightingManager.Instance.GetDefinitionByExtension(".cpp");
                if (hl != null)
                {
                    TxtStarter.SyntaxHighlighting = hl;
                    TxtProbeBody.SyntaxHighlighting = hl;
                }
            }
            catch { }

            _starterAssist = new CodeAssist(TxtStarter);
            _probeAssist = new CodeAssist(TxtProbeBody);
            TxtProbeBody.TextChanged += ProbeField_Changed;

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
                LoadIntoUi();
            };
        }

        private static Question NewQuestion()
        {
            var q = new Question();
            q.Id = QuestionFile.NewId();
            q.Title = "未命名题目";
            q.Language = ProgLanguage.C;
            q.Description = "";
            q.StarterCode = "#include <stdio.h>\n\nint main()\n{\n    \n    return 0;\n}\n";
            q.TimeLimitMs = 2000;
            q.MemoryLimitMB = 256;
            return q;
        }

        private void LoadIntoUi()
        {
            _loading = true;
            try
            {
                if (_starterAssist != null) _starterAssist.CloseCompletion();
                if (_probeAssist != null) _probeAssist.CloseCompletion();
                TxtTitle.Text = _question.Title;
                CmbLanguage.SelectedIndex = (int)_question.Language;
                TxtTimeLimit.Text = _question.TimeLimitMs.ToString();
                TxtMemoryLimit.Text = _question.MemoryLimitMB.ToString();
                TxtDescription.Text = _question.Description;
                TxtStarter.Text = _question.StarterCode;

                RefreshCaseList();
                RefreshProbeList();
                RefreshRuleList();
                UpdateSummary();

                if (LstCases.Items.Count > 0) LstCases.SelectedIndex = 0;
                if (LstProbes.Items.Count > 0) LstProbes.SelectedIndex = 0;
            }
            finally
            {
                _loading = false;
            }
        }

        private void UpdateSummary()
        {
            TxtSummaryTitle.Text = string.IsNullOrEmpty(_question.Title) ? "未命名题目" : _question.Title;
            TxtSummaryLang.Text = _question.LanguageLabel;
            TxtSummaryCases.Text = (_question.Cases == null ? 0 : _question.Cases.Count).ToString();
            TxtSummaryProbes.Text = (_question.Probes == null ? 0 : _question.Probes.Count).ToString();
            TxtSummaryRules.Text = (_question.Rules == null ? 0 : _question.Rules.Count).ToString();
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
        }

        // ---------- 基本信息 ----------

        private void TxtTitle_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading || _question == null) return;
            _question.Title = TxtTitle.Text;
            UpdateSummary();
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || _question == null) return;
            _question.Language = CmbLanguage.SelectedIndex == 1 ? ProgLanguage.Cpp : ProgLanguage.C;
            UpdateSummary();
        }

        private void ReadBasicFields()
        {
            if (_question == null) return;
            _question.Title = TxtTitle.Text;
            _question.Description = TxtDescription.Text;
            _question.StarterCode = TxtStarter.Text;
            int tl;
            if (int.TryParse(TxtTimeLimit.Text, out tl) && tl > 0) _question.TimeLimitMs = tl;
            int ml;
            if (int.TryParse(TxtMemoryLimit.Text, out ml) && ml > 0) _question.MemoryLimitMB = ml;
            _question.Language = CmbLanguage.SelectedIndex == 1 ? ProgLanguage.Cpp : ProgLanguage.C;
        }

        // ---------- 测试用例 ----------

        private void RefreshCaseList()
        {
            _loading = true;
            try
            {
                LstCases.Items.Clear();
                for (int i = 0; i < _question.Cases.Count; i++)
                {
                    var c = _question.Cases[i];
                    string label = string.IsNullOrEmpty(c.Name) ? ("用例 " + (i + 1)) : c.Name;
                    LstCases.Items.Add(new ListBoxItem { Content = label, Tag = c });
                }
            }
            finally
            {
                _loading = false;
            }
            UpdateSummary();
        }

        private void LstCases_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var item = LstCases.SelectedItem as ListBoxItem;
            _currentCase = item == null ? null : item.Tag as TestCase;
            LoadCaseIntoEditor();
        }

        private void LoadCaseIntoEditor()
        {
            _loading = true;
            try
            {
                if (_currentCase == null)
                {
                    CaseEditor.IsEnabled = false;
                    TxtCaseName.Text = "";
                    TxtCaseInput.Text = "";
                    TxtCaseExpected.Text = "";
                    return;
                }
                CaseEditor.IsEnabled = true;
                TxtCaseName.Text = _currentCase.Name;
                TxtCaseInput.Text = _currentCase.Input;
                TxtCaseExpected.Text = _currentCase.ExpectedOutput;
                CmbCaseMode.SelectedIndex = (int)_currentCase.Mode;
                ChkIgnoreCase.IsChecked = _currentCase.IgnoreCase;
                ChkUnordered.IsChecked = _currentCase.UnorderedLines;
            }
            finally
            {
                _loading = false;
            }
        }

        private void CaseField_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _currentCase == null) return;
            _currentCase.Name = TxtCaseName.Text;
            _currentCase.Input = TxtCaseInput.Text;
            _currentCase.ExpectedOutput = TxtCaseExpected.Text;
            _currentCase.Mode = (MatchMode)Math.Max(0, CmbCaseMode.SelectedIndex);
            _currentCase.IgnoreCase = ChkIgnoreCase.IsChecked == true;
            _currentCase.UnorderedLines = ChkUnordered.IsChecked == true;

            var item = LstCases.SelectedItem as ListBoxItem;
            if (item != null)
            {
                int idx = LstCases.SelectedIndex;
                string label = string.IsNullOrEmpty(_currentCase.Name) ? ("用例 " + (idx + 1)) : _currentCase.Name;
                if (!Equals(item.Content, label))
                {
                    _loading = true;
                    item.Content = label;
                    _loading = false;
                }
            }
        }

        private void BtnAddCase_Click(object sender, RoutedEventArgs e)
        {
            var c = new TestCase();
            c.Name = "用例 " + (_question.Cases.Count + 1);
            c.Mode = MatchMode.TrimLineEnds;
            _question.Cases.Add(c);
            RefreshCaseList();
            LstCases.SelectedIndex = LstCases.Items.Count - 1;
            UpdateSummary();
        }

        private void BtnDelCase_Click(object sender, RoutedEventArgs e)
        {
            if (_currentCase == null) return;
            _question.Cases.Remove(_currentCase);
            _currentCase = null;
            RefreshCaseList();
            UpdateSummary();
            if (LstCases.Items.Count > 0) LstCases.SelectedIndex = 0;
        }

        // ---------- 探针 ----------

        private void RefreshProbeList()
        {
            _loading = true;
            try
            {
                LstProbes.Items.Clear();
                for (int i = 0; i < _question.Probes.Count; i++)
                {
                    var p = _question.Probes[i];
                    string label = string.IsNullOrEmpty(p.Name) ? ("探针 " + (i + 1)) : p.Name;
                    LstProbes.Items.Add(new ListBoxItem { Content = label, Tag = p });
                }
            }
            finally
            {
                _loading = false;
            }
            UpdateSummary();
        }

        private void LstProbes_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var item = LstProbes.SelectedItem as ListBoxItem;
            _currentProbe = item == null ? null : item.Tag as Probe;
            LoadProbeIntoEditor();
        }

        private void LoadProbeIntoEditor()
        {
            _loading = true;
            try
            {
                if (_currentProbe == null)
                {
                    ProbeEditor.IsEnabled = false;
                    TxtProbeName.Text = "";
                    TxtProbeSignature.Text = "";
                    TxtProbeBody.Text = "";
                    return;
                }
                ProbeEditor.IsEnabled = true;
                TxtProbeName.Text = _currentProbe.Name;
                TxtProbeSignature.Text = _currentProbe.Signature;
                TxtProbeBody.Text = _currentProbe.Body;
            }
            finally
            {
                _loading = false;
            }
        }

        private void ProbeField_Changed(object sender, EventArgs e)
        {
            if (_loading || _currentProbe == null) return;
            _currentProbe.Name = TxtProbeName.Text;
            _currentProbe.Signature = TxtProbeSignature.Text;
            _currentProbe.Body = TxtProbeBody.Text;

            var item = LstProbes.SelectedItem as ListBoxItem;
            if (item != null)
            {
                int idx = LstProbes.SelectedIndex;
                string label = string.IsNullOrEmpty(_currentProbe.Name) ? ("探针 " + (idx + 1)) : _currentProbe.Name;
                if (!Equals(item.Content, label))
                {
                    _loading = true;
                    item.Content = label;
                    _loading = false;
                }
            }
        }

        private void BtnAddProbe_Click(object sender, RoutedEventArgs e)
        {
            var p = new Probe();
            p.Name = "探针 " + (_question.Probes.Count + 1);
            p.Signature = "long long solve(int n)";
            p.Body = DefaultProbeBody(_question.Language);
            _question.Probes.Add(p);
            RefreshProbeList();
            LstProbes.SelectedIndex = LstProbes.Items.Count - 1;
            UpdateSummary();
        }

        private static string DefaultProbeBody(ProgLanguage lang)
        {
            return "/* 返回 0 表示通过，返回非零表示失败，printf 的内容会回显 */\n"
                 + "if (solve(1) != 1)\n"
                 + "{\n"
                 + "    printf(\"n=1 时结果应为 1，实际为 %lld\\n\", solve(1));\n"
                 + "    return 1;\n"
                 + "}\n"
                 + "if (solve(100) != 5050)\n"
                 + "{\n"
                 + "    printf(\"n=100 时结果应为 5050，实际为 %lld\\n\", solve(100));\n"
                 + "    return 2;\n"
                 + "}\n";
        }

        private void BtnDelProbe_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProbe == null) return;
            _question.Probes.Remove(_currentProbe);
            _currentProbe = null;
            RefreshProbeList();
            UpdateSummary();
            if (LstProbes.Items.Count > 0) LstProbes.SelectedIndex = 0;
        }

        private void BtnProbeSample_Click(object sender, RoutedEventArgs e)
        {
            _loading = true;
            TxtProbeBody.Text = DefaultProbeBody(_question.Language);
            _loading = false;
            if (_currentProbe != null) _currentProbe.Body = TxtProbeBody.Text;
            SetStatus("已插入示例检验代码，可按需修改。");
        }

        // ---------- 静态规则 ----------

        public class RuleVm
        {
            public string KindText { get; set; }
            public string Value { get; set; }
            public string Note { get; set; }
            public StaticRule Source { get; set; }
        }

        private void RefreshRuleList()
        {
            _rules.Clear();
            foreach (var r in _question.Rules)
            {
                _rules.Add(new RuleVm
                {
                    KindText = RuleKindText(r.Kind),
                    Value = r.Value,
                    Note = r.Note,
                    Source = r
                });
            }
            UpdateSummary();
        }

        private static string RuleKindText(StaticRuleKind k)
        {
            switch (k)
            {
                case StaticRuleKind.MustContain: return "必须包含";
                case StaticRuleKind.MustNotContain: return "禁止出现";
                case StaticRuleKind.ForbiddenHeader: return "禁用头文件";
                case StaticRuleKind.MaxLines: return "行数上限";
                case StaticRuleKind.MinLines: return "行数下限";
                default: return "规则";
            }
        }

        private void BtnAddRule_Click(object sender, RoutedEventArgs e)
        {
            string val = (TxtRuleValue.Text ?? "").Trim();
            if (val.Length == 0)
            {
                MessageBox.Show("请填写规则的值。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var rule = new StaticRule();
            rule.Kind = (StaticRuleKind)Math.Max(0, CmbRuleKind.SelectedIndex);
            rule.Value = val;
            rule.Note = (TxtRuleNote.Text ?? "").Trim();
            _question.Rules.Add(rule);
            RefreshRuleList();
            TxtRuleValue.Text = "";
            TxtRuleNote.Text = "";
        }

        private void BtnDelRule_Click(object sender, RoutedEventArgs e)
        {
            var vm = GridRules.SelectedItem as RuleVm;
            if (vm == null) return;
            _question.Rules.Remove(vm.Source);
            RefreshRuleList();
        }

        // ---------- 文件操作 ----------

        private void BtnNew_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("新建会清空当前编辑内容，继续吗？", "新建题目",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            _question = NewQuestion();
            _currentPath = null;
            _currentCase = null;
            _currentProbe = null;
            LoadIntoUi();
            TxtFilePath.Text = "";
            SetStatus("已新建题目。");
        }

        private void BtnOpen_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            dlg.Filter = "题目文件 (*.ccq)|*.ccq|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog() != true) return;
            try
            {
                _question = QuestionFile.Load(dlg.FileName);
                _currentPath = dlg.FileName;
                _currentCase = null;
                _currentProbe = null;
                LoadIntoUi();
                TxtFilePath.Text = dlg.FileName;
                SetStatus("已打开题目：" + _question.Title);
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            ReadBasicFields();
            SaveQuestionFile();
        }

        private void SaveQuestionFile()
        {
            ReadBasicFields();
            if (_question.Cases.Count == 0 && _question.Probes.Count == 0)
            {
                if (MessageBox.Show("这道题还没有任何检查点，作答人提交后永远无法通过。仍要保存吗？",
                    "确认", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            }

            string path = _currentPath;
            if (string.IsNullOrEmpty(path))
            {
                var dlg = new SaveFileDialog();
                dlg.Filter = "题目文件 (*.ccq)|*.ccq";
                dlg.FileName = SafeFileName(_question.Title) + QuestionFile.Extension;
                if (dlg.ShowDialog() != true) return;
                path = dlg.FileName;
            }
            try
            {
                QuestionFile.Save(_question, path);
                _currentPath = path;
                TxtFilePath.Text = path;
                SetStatus("题目文件已生成：" + Path.GetFileName(path));
                MessageBox.Show("题目文件已生成：\n" + path + "\n\n把它发给作答人，用练习端打开即可。",
                    "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnGenerate_Click(object sender, RoutedEventArgs e)
        {
            ReadBasicFields();
            if (string.IsNullOrWhiteSpace(_question.Title))
            {
                MessageBox.Show("请先填写题目名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            SaveQuestionFile();
        }

        private void BtnSelfTest_Click(object sender, RoutedEventArgs e)
        {
            ReadBasicFields();
            if (!Toolchain.IsAvailable)
            {
                MessageBox.Show("找不到 toolchain 文件夹，无法编译。请确认程序目录下存在 toolchain。",
                    "工具链缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_question.Cases.Count == 0 && _question.Probes.Count == 0)
            {
                MessageBox.Show("这道题还没有检查点，先添加用例或探针。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new SelfTestWindow(_question);
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        /// <summary>把多个题目文件打包成一个题库文件</summary>
        private void BtnMakeBank_Click(object sender, RoutedEventArgs e)
        {
            var open = new OpenFileDialog();
            open.Title = "选择要打包的题目（可多选）";
            open.Filter = "题目文件 (*.ccq)|*.ccq|所有文件 (*.*)|*.*";
            open.Multiselect = true;
            if (open.ShowDialog() != true) return;

            var list = new List<Question>();
            var errors = new List<string>();
            foreach (var path in open.FileNames)
            {
                try
                {
                    list.Add(QuestionFile.Load(path));
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(path) + "：" + ex.Message);
                }
            }

            if (list.Count == 0)
            {
                MessageBox.Show("选中的文件里没有能读取的题目。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var save = new SaveFileDialog();
            save.Filter = "题库文件 (*.ccb)|*.ccb";
            save.FileName = "题库_" + DateTime.Now.ToString("yyMMdd") + BankFile.Extension;
            if (save.ShowDialog() != true) return;

            try
            {
                BankFile.Save(list, save.FileName);
                var msg = new StringBuilder();
                msg.AppendLine(string.Format("已打包 {0} 道题：", list.Count));
                msg.AppendLine(save.FileName);
                msg.AppendLine();
                msg.AppendLine("把这一个文件发给答题人，练习器打开后会一次列出全部题目。");
                if (errors.Count > 0)
                {
                    msg.AppendLine();
                    msg.AppendLine("以下文件没有加入：");
                    foreach (var err in errors) msg.AppendLine("  " + err);
                }
                MessageBox.Show(msg.ToString(), "完成", MessageBoxButton.OK, MessageBoxImage.Information);
                SetStatus(string.Format("题库已生成：{0}（{1} 道题）", Path.GetFileName(save.FileName), list.Count));
            }
            catch (Exception ex)
            {
                MessageBox.Show("打包失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnImportSolution_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            dlg.Filter = "解题文件 (*.ccs)|*.ccs|所有文件 (*.*)|*.*";
            if (dlg.ShowDialog() != true) return;
            try
            {
                var sub = SubmissionFile.Load(dlg.FileName);
                var viewer = new SubmissionViewer(sub);
                viewer.Owner = this;
                viewer.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal static string SafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "题目";
            var sb = new StringBuilder();
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in name)
            {
                bool bad = false;
                foreach (char i in invalid) if (c == i) { bad = true; break; }
                sb.Append(bad ? '_' : c);
            }
            string s = sb.ToString().Trim();
            if (s.Length == 0) s = "题目";
            if (s.Length > 60) s = s.Substring(0, 60);
            return s;
        }
    }
}

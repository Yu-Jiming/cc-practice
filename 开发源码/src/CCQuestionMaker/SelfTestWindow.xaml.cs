using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using CCShared;

namespace CcQuestionMaker
{
    public partial class SelfTestWindow : Window
    {
        private readonly Question _question;

        public SelfTestWindow(Question q)
        {
            InitializeComponent();
            _question = q;
        }

        private void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            TxtLog.Text = "";
            LstResults.Items.Clear();
            TxtRunState.Text = "试跑中…";

            var log = new StringBuilder();
            try
            {
                string workRoot = Checker.ResolveWorkRoot();
                var summary = Checker.Run(_question, _question.StarterCode, workRoot,
                    msg => { log.AppendLine(msg); });

                if (!summary.CompileOk)
                {
                    log.AppendLine();
                    log.AppendLine("=== 编译未通过 ===");
                    log.AppendLine(summary.CompileOutput);
                }

                log.AppendLine();
                log.AppendLine("=== 检查点 ===");
                foreach (var r in summary.Results)
                {
                    log.AppendLine((r.Passed ? "[通过] " : "[失败] ") + r.Kind + " · " + r.Name);
                    if (!string.IsNullOrEmpty(r.Message))
                        log.AppendLine("        " + r.Message);
                    if (!r.Passed && !string.IsNullOrEmpty(r.ActualOutput))
                        log.AppendLine("        实际输出：" + r.ActualOutput.Replace("\r\n", " ⏎ ").Trim());
                }

                log.AppendLine();
                log.AppendLine(string.Format("通过 {0} / {1}", summary.PassedCount, summary.TotalCount));
                log.AppendLine(summary.AllPassed ? "起始代码就通过了全部检查点，检查点可能太宽松。" :
                                                   "起始代码未全部通过，符合预期。");

                var items = new List<ResultVm>();
                foreach (var r in summary.Results)
                {
                    items.Add(new ResultVm
                    {
                        Title = (r.Passed ? "✓ " : "✗ ") + r.Kind + " · " + r.Name,
                        Message = r.Message
                    });
                }
                LstResults.ItemsSource = items;
                TxtRunState.Text = summary.AllPassed ? "起始代码全部通过" : "起始代码未通过";
            }
            catch (Exception ex)
            {
                log.AppendLine("试跑出错：" + ex.Message);
                TxtRunState.Text = "出错";
            }
            TxtLog.Text = log.ToString();
        }

        public class ResultVm
        {
            public string Title { get; set; }
            public string Message { get; set; }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

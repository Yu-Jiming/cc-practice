using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using CCShared;

namespace CcQuestionMaker
{
    public partial class SubmissionViewer : Window
    {
        private readonly Submission _sub;

        public SubmissionViewer(Submission sub)
        {
            InitializeComponent();
            _sub = sub;

            try
            {
                var hl = ICSharpCode.AvalonEdit.Highlighting.HighlightingManager.Instance.GetDefinitionByExtension(".cpp");
                if (hl != null) TxtCode.SyntaxHighlighting = hl;
            }
            catch { }
            TxtCode.PreviewMouseWheel += (s, e) =>
            {
                if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0) return;
                double size = TxtCode.FontSize + (e.Delta > 0 ? 1 : -1);
                TxtCode.FontSize = Math.Max(10, Math.Min(32, size));
                e.Handled = true;
            };

            Load();
        }

        private void Load()
        {
            TxtTitle.Text = string.IsNullOrEmpty(_sub.QuestionTitle) ? "解题记录" : _sub.QuestionTitle;
            TxtSub.Text = string.Format("答题人：{0}    题目编号：{1}    共 {2} 次提交",
                string.IsNullOrEmpty(_sub.StudentName) ? "未署名" : _sub.StudentName,
                _sub.QuestionId,
                _sub.Records.Count);

            if (_sub.Solved)
            {
                BadgeResult.Background = new SolidColorBrush(Color.FromRgb(0x16, 0xA0, 0x85));
                TxtBadge.Text = "已解出";
            }
            else
            {
                BadgeResult.Background = new SolidColorBrush(Color.FromRgb(0xE6, 0x7E, 0x22));
                TxtBadge.Text = "未解出";
            }

            var items = new List<RecVm>();
            for (int i = 0; i < _sub.Records.Count; i++)
            {
                var r = _sub.Records[i];
                items.Add(new RecVm
                {
                    Title = (r.AllPassed ? "✓ 通过  " : "✗ 未通过  ") + r.Time.ToString("MM-dd HH:mm:ss"),
                    Sub = string.Format("第 {0} 次提交 · 通过 {1}/{2}", i + 1, r.PassedCount, r.TotalCount),
                    Record = r
                });
            }
            LstRecords.ItemsSource = items;
            if (items.Count > 0) LstRecords.SelectedIndex = items.Count - 1;

            var last = _sub.LastRecord;
            TxtFoot.Text = last == null ? "" : "最后一次提交：" + last.Time.ToString("yyyy-MM-dd HH:mm:ss");
        }

        public class RecVm
        {
            public string Title { get; set; }
            public string Sub { get; set; }
            public SubmissionRecord Record { get; set; }
        }

        private void LstRecords_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var vm = LstRecords.SelectedItem as RecVm;
            if (vm == null) return;
            TxtCode.Text = vm.Record.SourceCode;
            LstDetails.ItemsSource = vm.Record.Details;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

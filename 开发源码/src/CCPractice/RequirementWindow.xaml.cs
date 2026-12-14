using System;
using System.Windows;
using CCShared;

namespace CcPractice
{
    public partial class RequirementWindow : Window
    {
        public RequirementWindow(Question q)
        {
            InitializeComponent();
            TxtTitle.Text = q.Title;
            TxtLang.Text = q.Language == ProgLanguage.C ? "语言：C" : "语言：C++";
            TxtLimit.Text = "时限：" + q.TimeLimitMs + " ms";
            int checks = (q.Cases == null ? 0 : q.Cases.Count) + (q.Probes == null ? 0 : q.Probes.Count)
                       + (q.Rules == null ? 0 : q.Rules.Count);
            TxtChecks.Text = "检查点：" + checks + " 项";
            TxtBody.Text = string.IsNullOrEmpty(q.Description) ? "（这道题没有填写文字说明）" : q.Description;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

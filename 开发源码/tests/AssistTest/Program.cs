using System;
using System.Text;
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using CCShared.UI;

namespace AssistTest
{
    internal class Program
    {
        private static int _ok;
        private static int _fail;

        [STAThread]
        private static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                Run();
            }
            catch (Exception ex)
            {
                Console.WriteLine("崩溃：" + ex.GetType().FullName);
                Console.WriteLine("消息：" + ex.Message);
                Console.WriteLine("位置：" + ex.StackTrace);
                Environment.Exit(2);
            }
        }

        private static void Run()
        {
            var app = new Application();

            var editor = new TextEditor();
            var host = new Window { Content = editor, Width = 500, Height = 300, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Opacity = 0 };
            host.Show();
            var assist = new CodeAssist(editor);

            // 1. 输入 { 应补出 }
            SetText(editor, "int main()");
            Type(editor, "{");
            Check("输入 { 自动补 }", editor.Text == "int main(){}", editor.Text);
            Check("光标停在中间", editor.CaretOffset == "int main(){".Length, "offset=" + editor.CaretOffset);

            // 2. 大括号中间回车展开成三行
            PressEnter(editor);
            string expect = "int main(){\n    \n}";
            Check("大括号中间回车展开", Normalize(editor.Text) == expect, "[" + Normalize(editor.Text) + "]");
            Check("回车后光标在缩进行", editor.CaretOffset == "int main(){\n    ".Length, "offset=" + editor.CaretOffset);

            // 3. 输入右括号时跳过已有的
            SetText(editor, "");
            Type(editor, "(");
            Check("输入 ( 自动补 )", editor.Text == "()", editor.Text);
            Type(editor, ")");
            Check("再输入 ) 只跳过不重复", editor.Text == "()", editor.Text);
            Check("跳过之后光标在 ) 后面", editor.CaretOffset == 2, "offset=" + editor.CaretOffset);

            // 4. 中间退格删一对
            SetText(editor, "");
            Type(editor, "[");
            Backspace(editor);
            Check("空括号中间退格成对删除", editor.Text == "", "[" + editor.Text + "]");

            // 5. 缩进：上一行以 { 结尾，下一行深一级
            SetText(editor, "");
            editor.Document.Insert(0, "void f()");
            Type(editor, "{");
            PressEnter(editor);
            string t5 = Normalize(editor.Text);
            Check("函数体回车后缩进一级", t5 == "void f(){\n    \n}", "[" + t5 + "]");

            // 6. 行首输入 } 回退一级
            SetText(editor, "");
            editor.Document.Insert(0, "if (x)\n    {\n        y();\n    ");
            editor.CaretOffset = editor.Document.TextLength;
            Type(editor, "}");
            string t6 = Normalize(editor.Text);
            Check("行首 } 自动回退缩进", t6 == "if (x)\n    {\n        y();\n}", "[" + t6 + "]");

            // 7. 补全：输入 pri 后按 Tab 应插入 printf
            SetText(editor, "");
            Type(editor, "p");
            Type(editor, "r");
            Type(editor, "i");
            Check("输入 pri 后弹出补全", assist.IsCompletionOpen, "补全窗口未打开");
            if (assist.IsCompletionOpen)
            {
                PressTab(editor);
                string t7 = editor.Text;
                Check("按 Tab 把补全项写进文档", t7.Length > 3 && t7.StartsWith("pri"), "[" + t7 + "]");
                Check("补全后窗口关闭", !assist.IsCompletionOpen);
                Console.WriteLine("    补全结果：[" + t7 + "]");
            }

            // 8. 没有候选时应收掉提示框
            SetText(editor, "");
            Type(editor, "p");
            Type(editor, "r");
            Type(editor, "i");
            Check("重新弹出补全", assist.IsCompletionOpen);
            Type(editor, "x");
            Check("无匹配时提示框收起", !assist.IsCompletionOpen);

            // 9. 输入符号时应收掉提示框
            SetText(editor, "");
            Type(editor, "p");
            Type(editor, "r");
            Check("再次弹出补全", assist.IsCompletionOpen);
            Type(editor, " ");
            Check("输入空格后提示框收起", !assist.IsCompletionOpen);

            Console.WriteLine();
            Console.WriteLine(string.Format("结果：通过 {0}，失败 {1}", _ok, _fail));            host.Close();
            Environment.Exit(_fail == 0 ? 0 : 1);
        }

        private static void SetText(TextEditor editor, string text)
        {
            editor.Text = text;
            editor.CaretOffset = editor.Document.TextLength;
        }

        private static void Type(TextEditor editor, string text)
        {
            var area = editor.TextArea;
            var args = new TextCompositionEventArgs(InputManager.Current.PrimaryKeyboardDevice,
                new TextComposition(InputManager.Current, area, text));
            args.RoutedEvent = System.Windows.Input.TextCompositionManager.TextInputEvent;
            area.RaiseEvent(args);
        }

        private static void PressEnter(TextEditor editor)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, Key.Enter)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            editor.TextArea.RaiseEvent(e);
            if (e.Handled) return;

            System.Windows.Documents.EditingCommands.EnterParagraphBreak.Execute(null, editor.TextArea);
        }

        private static void Backspace(TextEditor editor)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, Key.Back)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            editor.TextArea.RaiseEvent(e);
            if (e.Handled) return;

            int off = editor.CaretOffset;
            if (off > 0)
            {
                editor.Document.Remove(off - 1, 1);
                editor.CaretOffset = off - 1;
            }
        }

        private static void PressTab(TextEditor editor)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, Key.Tab)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            Console.WriteLine("    Tab 事件 Key=" + e.Key);
            editor.TextArea.RaiseEvent(e);
            Console.WriteLine("    Tab 处理结果 Handled=" + e.Handled);
        }

        private static string Normalize(string s)
        {
            return s.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        private static void Check(string name, bool ok, string detail = "")
        {
            if (ok) { _ok++; Console.WriteLine("  [OK]   " + name); }
            else { _fail++; Console.WriteLine("  [FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail)); }
        }
    }
}

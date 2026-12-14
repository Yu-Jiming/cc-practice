using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Indentation;

namespace CCShared.UI
{
    /// <summary>
    /// 编辑器增强：括号自动配对、智能缩进、标识符补全、Ctrl+滚轮调字号。
    /// 两个程序共用，写代码的地方都能享受同一套手感。
    /// </summary>
    public class CodeAssist
    {
        private readonly TextEditor _editor;
        private CompletionWindow _completionWindow;
        private List<string> _lastItems;
        private int _lastStart;
        private int _lastEnd = -1;
        private bool _suppress;
        private static readonly Regex IdentRegex = new Regex(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);
        private const string IndentUnit = "    ";

        public const double MinFontSize = 10;
        public const double MaxFontSize = 32;

        public CodeAssist(TextEditor editor)
        {
            _editor = editor;
            _editor.TextArea.TextEntered += OnTextEntered;
            _editor.TextArea.TextEntering += OnTextEntering;
            // 用 handledEventsToo: true 注册，否则 Tab 会被 AvalonEdit 内部先处理掉，
            // 我们的补全接受逻辑就收不到这个按键了。
            _editor.TextArea.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown), true);
            _editor.TextArea.IndentationStrategy = new CIndentStrategy(IndentUnit);
            _editor.PreviewMouseWheel += OnPreviewMouseWheel;
            _editor.PreviewMouseDown += (s, e) =>
            {
                CloseCompletion();
                _lastItems = null;
                _lastEnd = -1;
            };
        }

        // ---------- 字号 ----------

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            double size = _editor.FontSize + (e.Delta > 0 ? 1 : -1);
            SetFontSize(size);
            e.Handled = true;
        }

        public void SetFontSize(double size)
        {
            size = Math.Max(MinFontSize, Math.Min(MaxFontSize, size));
            _editor.FontSize = size;
        }

        // ---------- 输入字符 ----------

        private void OnTextEntered(object sender, TextCompositionEventArgs e)
        {
            if (_suppress || string.IsNullOrEmpty(e.Text)) return;
            char c = e.Text[0];

            // 输入的不是标识符字符，说明已经离开当前单词了，提示框该收起来
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                CloseCompletion();
                _lastItems = null;
                _lastEnd = -1;
            }

            switch (c)
            {
                case '(':
                    InsertClosing(')');
                    break;
                case '[':
                    InsertClosing(']');
                    break;
                case '{':
                    InsertClosing('}');
                    break;
                case '"':
                    InsertQuote('"');
                    break;
                case '\'':
                    InsertQuote('\'');
                    break;
                default:
                    if (char.IsLetter(c) || c == '_')
                    {
                        MaybeShowCompletion(false);
                    }
                    else if (c == '}')
                    {
                        AdjustCloseBraceIndent(_editor.CaretOffset - 1);
                    }
                    break;
            }
        }

        /// <summary>插完开括号后补上闭括号，光标留在中间</summary>
        private void InsertClosing(char close)
        {
            int offset = _editor.CaretOffset;
            _suppress = true;
            try
            {
                _editor.Document.Insert(offset, close.ToString());
                _editor.CaretOffset = offset;
            }
            finally
            {
                _suppress = false;
            }
        }

        /// <summary>引号只在合适的位置配对，避免在标识符后面乱加</summary>
        private void InsertQuote(char quote)
        {
            int offset = _editor.CaretOffset;
            if (offset > 0)
            {
                char prev = _editor.Document.GetCharAt(offset - 1);
                if (char.IsLetterOrDigit(prev) || prev == '_')
                {
                    return;
                }
            }
            if (offset < _editor.Document.TextLength && _editor.Document.GetCharAt(offset) == quote)
            {
                return;
            }
            InsertClosing(quote);
        }

        // ---------- 跳过与成对删除 ----------

        private void OnTextEntering(object sender, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || e.Text.Length != 1) return;
            char c = e.Text[0];
            if (!IsClosingChar(c)) return;

            int offset = _editor.CaretOffset;
            var doc = _editor.Document;
            if (offset < doc.TextLength && doc.GetCharAt(offset) == c)
            {
                // 右括号已经自动补好了，跳过而不是再插一个
                e.Handled = true;
                _editor.CaretOffset = offset + 1;
                if (c == '}') AdjustCloseBraceIndent(offset);
            }
        }

        private static bool IsClosingChar(char c)
        {
            return c == ')' || c == ']' || c == '}' || c == '"' || c == '\'';
        }

        private static bool IsOpeningChar(char c)
        {
            return c == '(' || c == '[' || c == '{';
        }

        private static char PairOf(char open)
        {
            switch (open)
            {
                case '(': return ')';
                case '[': return ']';
                case '{': return '}';
                default: return '\0';
            }
        }

        // ---------- 快捷键 ----------

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Tab：补全候选就在光标前时，优先接受它
            if (e.Key == Key.Tab && _lastItems != null && _lastItems.Count > 0 && _editor.CaretOffset == _lastEnd)
            {
                AcceptCompletion();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape)
            {
                _lastItems = null;
                _lastEnd = -1;
            }

            // 光标移到别处，提示框要跟着收起来。上下键不在此列，那是用来选候选的。
            if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End
                || e.Key == Key.PageUp || e.Key == Key.PageDown)
            {
                CloseCompletion();
                _lastItems = null;
                _lastEnd = -1;
            }

            // 补全窗口开着的时候，回车交给它处理
            if (_completionWindow != null && e.Key == Key.Enter)
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                if (TrySmartEnter()) { e.Handled = true; return; }
            }

            if (e.Key == Key.Space && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                MaybeShowCompletion(true);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Back)
            {
                if (TryDeletePair()) e.Handled = true;
                return;
            }

            if (e.Key == Key.Tab)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
                int offset = _editor.CaretOffset;
                var doc = _editor.Document;
                int lineStart = doc.GetLineByOffset(offset).Offset;
                bool onlySpaces = true;
                for (int i = lineStart; i < offset; i++)
                {
                    if (doc.GetCharAt(i) != ' ') { onlySpaces = false; break; }
                }
                if (onlySpaces)
                {
                    int column = offset - lineStart;
                    int add = IndentUnit.Length - (column % IndentUnit.Length);
                    if (add == 0) add = IndentUnit.Length;
                    doc.Insert(offset, new string(' ', add));
                    e.Handled = true;
                }
                return;
            }
        }

        /// <summary>把补全列表里选中的那一项写进文档</summary>
        private void AcceptCompletion()
        {
            string text = null;
            int start = _lastStart;
            int end = _lastEnd;

            if (_completionWindow != null)
            {
                try
                {
                    var list = _completionWindow.CompletionList;
                    var item = list.SelectedItem;
                    start = _completionWindow.StartOffset;
                    end = _completionWindow.EndOffset;
                    if (item != null) text = item.Text;
                }
                catch { }
                try { _completionWindow.Close(); } catch { }
                _completionWindow = null;
            }

            if (text == null && _lastItems != null && _lastItems.Count > 0)
            {
                text = _lastItems[0];
            }

            _lastItems = null;
            _lastEnd = -1;

            if (text == null) return;
            if (start < 0 || end < start || end > _editor.Document.TextLength) return;

            _suppress = true;
            try
            {
                _editor.Document.Replace(start, end - start, text);
                _editor.CaretOffset = start + text.Length;
            }
            finally
            {
                _suppress = false;
            }
        }

        /// <summary>大括号中间回车时展开成三行，光标停在缩进后的空行</summary>
        private bool TrySmartEnter()
        {
            var doc = _editor.Document;
            int offset = _editor.CaretOffset;
            if (offset <= 0 || offset >= doc.TextLength) return false;
            if (doc.GetCharAt(offset - 1) != '{' || doc.GetCharAt(offset) != '}') return false;

            var line = doc.GetLineByOffset(offset);
            string indent = GetLineIndent(doc, line);
            string body = "\n" + indent + IndentUnit + "\n" + indent;

            _suppress = true;
            try
            {
                doc.Insert(offset, body);
                _editor.CaretOffset = offset + 1 + indent.Length + IndentUnit.Length;
            }
            finally
            {
                _suppress = false;
            }
            return true;
        }

        /// <summary>行首输入 } 时回退一级缩进</summary>
        private void AdjustCloseBraceIndent(int bracePos)
        {
            var doc = _editor.Document;
            if (bracePos < 0 || bracePos >= doc.TextLength) return;
            if (doc.GetCharAt(bracePos) != '}') return;

            var line = doc.GetLineByOffset(bracePos);
            for (int i = line.Offset; i < bracePos; i++)
            {
                if (doc.GetCharAt(i) != ' ') return;
            }
            int indent = bracePos - line.Offset;
            if (indent < IndentUnit.Length) return;

            _suppress = true;
            try
            {
                doc.Remove(bracePos - IndentUnit.Length, IndentUnit.Length);
                _editor.CaretOffset = Math.Max(0, _editor.CaretOffset - IndentUnit.Length);
            }
            finally
            {
                _suppress = false;
            }
        }

        private static string GetLineIndent(TextDocument doc, DocumentLine line)
        {
            int i = line.Offset;
            var sb = new System.Text.StringBuilder();
            while (i < line.EndOffset)
            {
                char c = doc.GetCharAt(i);
                if (c == ' ' || c == '\t') { sb.Append(c); i++; }
                else break;
            }
            return sb.ToString();
        }

        /// <summary>光标在成对括号中间时，退格一起删掉</summary>
        private bool TryDeletePair()
        {
            int offset = _editor.CaretOffset;
            if (offset <= 0) return false;
            var doc = _editor.Document;
            char prev = doc.GetCharAt(offset - 1);
            if (!IsOpeningChar(prev)) return false;
            if (offset >= doc.TextLength) return false;
            char next = doc.GetCharAt(offset);
            if (next != PairOf(prev)) return false;

            _suppress = true;
            try
            {
                doc.Remove(offset - 1, 2);
                _editor.CaretOffset = offset - 1;
            }
            finally
            {
                _suppress = false;
            }
            return true;
        }

        // ---------- 补全 ----------

        private void MaybeShowCompletion(bool manual)
        {
            var area = _editor.TextArea;
            if (area == null) return;

            var doc = _editor.Document;
            int offset = _editor.CaretOffset;
            int start = offset;
            while (start > 0)
            {
                char c = doc.GetCharAt(start - 1);
                if (char.IsLetterOrDigit(c) || c == '_') start--;
                else break;
            }
            string prefix = doc.GetText(start, offset - start);
            if (!manual && prefix.Length < 2) return;
            if (prefix.Length > 0 && char.IsDigit(prefix[0])) return;

            var words = CollectWords();
            var matched = new List<string>();
            foreach (var w in words)
            {
                if (w.Length == 0) continue;
                if (string.Equals(w, prefix, StringComparison.Ordinal)) continue;
                if (prefix.Length == 0 || w.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    matched.Add(w);
                }
            }
            if (matched.Count == 0)
            {
                // 没有候选了，把之前弹的框收掉，不能留一个空白条在屏幕上
                CloseCompletion();
                _lastItems = null;
                _lastEnd = -1;
                return;
            }

            matched.Sort((a, b) =>
            {
                int la = a.Length - prefix.Length;
                int lb = b.Length - prefix.Length;
                if (la != lb) return la.CompareTo(lb);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            _lastItems = matched;
            _lastStart = start;
            _lastEnd = offset;

            CloseCompletion();

            try
            {
                _completionWindow = new CompletionWindow(area);
                _completionWindow.StartOffset = start;
                _completionWindow.EndOffset = offset;
                _completionWindow.Width = 260;
                _completionWindow.MaxHeight = 220;

                var data = _completionWindow.CompletionList.CompletionData;
                int limit = Math.Min(matched.Count, 120);
                for (int i = 0; i < limit; i++)
                {
                    data.Add(new WordItem(matched[i]));
                }

                _completionWindow.Closed += (s, e) => { _completionWindow = null; };
                _completionWindow.Show();
            }
            catch
            {
                _completionWindow = null;
            }
        }

        public void CloseCompletion()
        {
            if (_completionWindow != null)
            {
                try { _completionWindow.Close(); } catch { }
                _completionWindow = null;
            }
        }

        /// <summary>补全列表当前是否弹着</summary>
        public bool IsCompletionOpen
        {
            get { return _completionWindow != null; }
        }

        /// <summary>收集当前文档里的标识符，加上关键字和常用库函数</summary>
        private List<string> CollectWords()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            string text = _editor.Document.Text ?? "";
            foreach (Match m in IdentRegex.Matches(text))
            {
                if (m.Length <= 40) set.Add(m.Value);
            }
            foreach (var k in Keywords) set.Add(k);
            foreach (var f in StdFunctions) set.Add(f);

            var list = new List<string>(set);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        private static readonly string[] Keywords =
        {
            "auto", "break", "case", "char", "const", "continue", "default", "do", "double",
            "else", "enum", "extern", "float", "for", "goto", "if", "inline", "int", "long",
            "register", "restrict", "return", "short", "signed", "sizeof", "static", "struct",
            "switch", "typedef", "union", "unsigned", "void", "volatile", "while",
            "bool", "true", "false", "class", "public", "private", "protected", "namespace",
            "using", "template", "typename", "new", "delete", "this", "nullptr", "virtual",
            "override", "constexpr", "try", "catch", "throw", "operator"
        };

        private static readonly string[] StdFunctions =
        {
            "printf", "scanf", "sprintf", "sscanf", "puts", "gets", "getchar", "putchar",
            "malloc", "calloc", "realloc", "free", "memset", "memcpy", "memmove", "strlen",
            "strcpy", "strncpy", "strcmp", "strncmp", "strcat", "strchr", "strstr",
            "abs", "fabs", "sqrt", "pow", "floor", "ceil", "qsort", "exit", "atoi", "atof",
            "std", "string", "vector", "iostream", "cin", "cout", "endl", "size", "push_back",
            "begin", "end", "fgets", "fputs", "fopen", "fclose", "fprintf", "getline"
        };

        private class WordItem : ICompletionData
        {
            private readonly string _text;
            public WordItem(string text) { _text = text; }

            public ImageSource Image { get { return null; } }
            public string Text { get { return _text; } }
            public object Content { get { return _text; } }
            public object Description { get { return null; } }
            public double Priority { get { return 0; } }

            public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
            {
                textArea.Document.Replace(completionSegment, _text);
            }
        }
    }

    /// <summary>
    /// C/C++ 缩进：回车时沿用上一行缩进，上一行以 { 结尾则再深一级。
    /// </summary>
    public class CIndentStrategy : DefaultIndentationStrategy
    {
        private readonly string _unit;

        public CIndentStrategy(string unit)
        {
            _unit = unit;
        }

        public override void IndentLine(TextDocument document, DocumentLine line)
        {
            base.IndentLine(document, line);
            if (line == null) return;

            var prev = line.PreviousLine;
            if (prev == null) return;

            string prevText = document.GetText(prev).TrimEnd();

            int comment = prevText.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0) prevText = prevText.Substring(0, comment).TrimEnd();

            if (prevText.EndsWith("{"))
            {
                document.Insert(line.Offset, _unit);
            }
        }
    }
}

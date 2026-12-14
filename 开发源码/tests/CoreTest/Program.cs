using System;
using System.IO;
using System.Text;
using CCShared;

namespace CoreTest
{
    internal class Program
    {
        private static int _pass = 0;
        private static int _fail = 0;

        private static void Check(string name, bool ok, string detail = "")
        {
            if (ok)
            {
                _pass++;
                Console.WriteLine("  [OK]   " + name);
            }
            else
            {
                _fail++;
                Console.WriteLine("  [FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            }
        }

        private static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "testout");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);

            Console.WriteLine("=== 1. 题目文件往返 ===");
            var q = BuildQuestion();
            string qPath = Path.Combine(temp, "test" + QuestionFile.Extension);
            QuestionFile.Save(q, qPath);
            var q2 = QuestionFile.Load(qPath);
            Check("标题一致", q.Title == q2.Title);
            Check("用例数一致", q.Cases.Count == q2.Cases.Count);
            Check("探针签名一致", q.Probes[0].Signature == q2.Probes[0].Signature);
            Check("期望输出一致", q.Cases[1].ExpectedOutput == q2.Cases[1].ExpectedOutput);
            Check("规则一致", q.Rules.Count == q2.Rules.Count && q.Rules[0].Value == q2.Rules[0].Value);
            Check("语言一致", q.Language == q2.Language);

            Console.WriteLine("=== 2. 文件不可读性 ===");
            byte[] raw = File.ReadAllBytes(qPath);
            string asText = Encoding.UTF8.GetString(raw);
            Check("文件里看不到函数名 solve", asText.IndexOf("solve", StringComparison.OrdinalIgnoreCase) < 0);
            Check("文件里看不到期望值 5050", asText.IndexOf("5050", StringComparison.Ordinal) < 0);
            Check("文件里看不到 check 字样", asText.IndexOf("check", StringComparison.OrdinalIgnoreCase) < 0);
            Check("文件里看不到题目正文", asText.IndexOf("斐波那契", StringComparison.Ordinal) < 0);
            Check("文件里看不到 expected", asText.IndexOf("expected", StringComparison.OrdinalIgnoreCase) < 0);
            Console.WriteLine("  文件头前 32 字节：" + BitConverter.ToString(raw, 0, Math.Min(32, raw.Length)));
            Console.WriteLine("  文件大小：" + raw.Length + " 字节");

            Console.WriteLine("=== 3. 正确实现应全部通过 ===");
            string goodCode = @"
#include <stdio.h>

long long solve(int n)
{
    long long s = 0;
    for (int i = 1; i <= n; i++) s += i;
    return s;
}

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    printf(""%lld\n"", solve(n));
    return 0;
}
";
            string workRoot = Path.Combine(temp, "work");
            Directory.CreateDirectory(workRoot);
            var sum1 = Checker.Run(q, goodCode, workRoot, null);
            Dump(sum1);
            Check("编译通过", sum1.CompileOk, sum1.CompileOutput);
            Check("全部检查点通过", sum1.AllPassed, string.Format("{0}/{1}", sum1.PassedCount, sum1.TotalCount));

            Console.WriteLine("=== 3b. 进程通信诊断 ===");
            {
                string diagDir = Path.Combine(temp, "diag");
                Directory.CreateDirectory(diagDir);
                var dq = new Question();
                dq.Language = ProgLanguage.C;

                string s1 = Path.Combine(diagDir, "d1.c");
                File.WriteAllText(s1, "#include <stdio.h>\nint main(void){ printf(\"HELLO_STDOUT\\n\"); return 0; }\n");
                string e1 = Path.Combine(diagDir, "d1.exe");
                var c1r = Compiler.Compile(dq, s1, e1, diagDir, 20000);
                Check("诊断程序1 编译", c1r.ExitCode == 0 && File.Exists(e1), c1r.StdErr);
                var r1 = Compiler.Execute(e1, "", diagDir, 5000, 0);
                Console.WriteLine("    d1 输出=[" + r1.StdOut.Replace("\r", "").Replace("\n", "|") + "] 退出码=" + r1.ExitCode);
                Check("stdout 能被捕获", r1.StdOut.Contains("HELLO_STDOUT"));

                string s2 = Path.Combine(diagDir, "d2.c");
                File.WriteAllText(s2, "#include <stdio.h>\nint main(void){ int n=-999; int r=scanf(\"%d\",&n); printf(\"got=%d r=%d\\n\", n, r); return 0; }\n");
                string e2 = Path.Combine(diagDir, "d2.exe");
                var c2r = Compiler.Compile(dq, s2, e2, diagDir, 20000);
                Check("诊断程序2 编译", c2r.ExitCode == 0 && File.Exists(e2), c2r.StdErr);
                var r2 = Compiler.Execute(e2, "10\n", diagDir, 5000, 0);
                Console.WriteLine("    d2 输入=10\\n 输出=[" + r2.StdOut.Replace("\r", "").Replace("\n", "|") + "] 退出码=" + r2.ExitCode);
                Check("stdin 能被程序读到", r2.StdOut.Contains("got=10"));

                // 原始字节读取诊断
                {
                    string s3 = Path.Combine(diagDir, "d3.c");
                    File.WriteAllText(s3, "#include <stdio.h>\nint main(void){ int c; int n=0; while((c=getchar())!=EOF){ printf(\"[%d]\", c); n++; } printf(\"|end n=%d\\n\", n); return 0; }\n");
                    string e3 = Path.Combine(diagDir, "d3.exe");
                    var c3 = Compiler.Compile(dq, s3, e3, diagDir, 20000);
                    Check("诊断程序3 编译", c3.ExitCode == 0 && File.Exists(e3), c3.StdErr);
                    var r3 = Compiler.Execute(e3, "10\n", diagDir, 5000, 0);
                    Console.WriteLine("    d3 输出=[" + r3.StdOut.Replace("\r", "").Replace("\n", "|") + "]");
                }

                // 手写 Process 对照测试
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(e2);
                    psi.RedirectStandardInput = true;
                    psi.RedirectStandardOutput = true;
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    var pp = new System.Diagnostics.Process();
                    pp.StartInfo = psi;
                    pp.Start();
                    pp.StandardInput.WriteLine("10");
                    pp.StandardInput.Close();
                    string oo = pp.StandardOutput.ReadToEnd();
                    pp.WaitForExit();
                    Console.WriteLine("    手写 Process 输出=[" + oo.Replace("\r", "").Replace("\n", "|") + "]");
                }
                catch (Exception ex)
                {
                    Console.WriteLine("    手写 Process 异常：" + ex.Message);
                }
            }

            Console.WriteLine("=== 4. 错误实现应被拦下 ===");
            string badCode = @"
#include <stdio.h>

long long solve(int n)
{
    return n;
}

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    printf(""%lld\n"", solve(n));
    return 0;
}
";
            var sum2 = Checker.Run(q, badCode, workRoot, null);
            Dump(sum2);
            Check("编译通过但判定不通过", sum2.CompileOk && !sum2.AllPassed);

            Console.WriteLine("=== 5. 缺少函数应链接失败 ===");
            string noFunc = @"
#include <stdio.h>

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    printf(""%d\n"", n * n);
    return 0;
}
";
            var sum3 = Checker.Run(q, noFunc, workRoot, null);
            Dump(sum3);
            bool probeFailed = false;
            string probeMsg = "";
            foreach (var r in sum3.Results)
            {
                if (r.Kind == "探针" && !r.Passed)
                {
                    probeFailed = true;
                    probeMsg = r.Message;
                }
            }
            Check("探针判定为失败", probeFailed, "未找到失败探针");
            Check("提示指向函数缺失", probeMsg.Contains("链接") || probeMsg.Contains("函数"), probeMsg);

            Console.WriteLine("=== 6. 语法错误应编译失败 ===");
            string syntaxError = "int main(void) { this is not c; }";
            var sum4 = Checker.Run(q, syntaxError, workRoot, null);
            Check("编译失败", !sum4.CompileOk);
            Check("有报错信息", !string.IsNullOrEmpty(sum4.CompileOutput));

            Console.WriteLine("=== 7. 解题文件往返 ===");
            var sub = new Submission();
            sub.QuestionId = q.Id;
            sub.QuestionTitle = q.Title;
            sub.StudentName = "刘博轩";
            var rec = new SubmissionRecord();
            rec.SourceCode = goodCode;
            rec.AllPassed = true;
            rec.PassedCount = sum1.PassedCount;
            rec.TotalCount = sum1.TotalCount;
            rec.Details.Add("[通过] 用例 · 用例 1");
            sub.Records.Add(rec);
            string sPath = Path.Combine(temp, "ans" + SubmissionFile.Extension);
            SubmissionFile.Save(sub, sPath);
            var sub2 = SubmissionFile.Load(sPath);
            Check("学生姓名一致", sub2.StudentName == "刘博轩");
            Check("代码一致", sub2.Records[0].SourceCode == goodCode);
            Check("解出状态一致", sub2.Solved);
            byte[] sraw = File.ReadAllBytes(sPath);
            string sText = Encoding.UTF8.GetString(sraw);
            Check("解题文件里看不到答案代码", sText.IndexOf("scanf", StringComparison.Ordinal) < 0);
            Check("解题文件里看不到姓名", sText.IndexOf("刘博轩", StringComparison.Ordinal) < 0);

            Console.WriteLine("=== 8. 篡改检测 ===");            byte[] tampered = (byte[])raw.Clone();
            tampered[tampered.Length - 1] ^= 0xFF;
            string tPath = Path.Combine(temp, "tampered" + QuestionFile.Extension);
            File.WriteAllBytes(tPath, tampered);
            bool caught = false;
            try { QuestionFile.Load(tPath); }
            catch (Exception) { caught = true; }
            Check("改一个字节会被发现", caught);

            Console.WriteLine();
            Console.WriteLine(string.Format("结果：通过 {0}，失败 {1}", _pass, _fail));
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void Dump(CheckSummary s)
        {
            if (!s.CompileOk)
            {
                Console.WriteLine("    编译失败：" + FirstLines(s.CompileOutput, 2));
                return;
            }
            foreach (var r in s.Results)
            {
                Console.WriteLine("    " + (r.Passed ? "✓ " : "✗ ") + r.Kind + " · " + r.Name +
                                  (string.IsNullOrEmpty(r.Message) ? "" : "  → " + r.Message));
            }
        }

        private static string FirstLines(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var lines = s.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Length && i < n; i++)
            {
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(lines[i].Trim());
            }
            return sb.ToString();
        }

        private static Question BuildQuestion()
        {
            var q = new Question();
            q.Id = "QTEST001";
            q.Title = "斐波那契与求和";
            q.Language = ProgLanguage.C;
            q.TimeLimitMs = 3000;
            q.MemoryLimitMB = 256;
            q.Description = "读入整数 n，输出 1 到 n 的和。要求实现函数 long long solve(int n)。";
            q.StarterCode = "#include <stdio.h>\n\nint main(void)\n{\n    \n    return 0;\n}\n";

            var c1 = new TestCase();
            c1.Name = "用例 1";
            c1.Input = "10\n";
            c1.ExpectedOutput = "55\n";
            q.Cases.Add(c1);

            var c2 = new TestCase();
            c2.Name = "用例 2";
            c2.Input = "100\n";
            c2.ExpectedOutput = "5050\n";
            q.Cases.Add(c2);

            var p = new Probe();
            p.Name = "函数校验";
            p.Signature = "long long solve(int n)";
            p.Body = "if (solve(1) != 1) return 1;\nif (solve(100) != 5050) { printf(\"n=100 期望 5050 实际 %lld\\n\", solve(100)); return 2; }\n";
            q.Probes.Add(p);

            var rule = new StaticRule();
            rule.Kind = StaticRuleKind.MustContain;
            rule.Value = "solve";
            rule.Note = "必须实现 solve 函数";
            q.Rules.Add(rule);

            return q;
        }
    }
}

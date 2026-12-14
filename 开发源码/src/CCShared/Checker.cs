using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CCShared
{
    /// <summary>
    /// 检查点执行引擎。顺序：编译 → 静态规则 → 输入输出用例 → 函数探针。
    /// 编译不通过时后面的检查不再执行，因为结果没有意义。
    /// </summary>
    public static class Checker
    {
        public static CheckSummary Run(Question q, string sourceCode, string workRoot, Action<string> log)
        {
            var summary = new CheckSummary();
            string workDir = Path.Combine(workRoot, "run_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(workDir);

            try
            {
                if (log != null) log("正在编译…");
                string ext = q.SourceExtension;
                string srcPath = Path.Combine(workDir, "main" + ext);
                File.WriteAllText(srcPath, sourceCode ?? "", new UTF8Encoding(false));

                string exePath = Path.Combine(workDir, "main.exe");
                var comp = Compiler.Compile(q, srcPath, exePath, workDir, 30000);

                if (comp.StartFailed)
                {
                    summary.CompileOk = false;
                    summary.CompileOutput = comp.StartError;
                    summary.Results.Add(new CheckResult("编译", "编译", false, comp.StartError));
                    return summary;
                }

                if (comp.Timeout)
                {
                    summary.CompileOk = false;
                    summary.CompileOutput = "编译超时（30 秒）。";
                    summary.CompileTimeout = true;
                    summary.Results.Add(new CheckResult("编译", "编译", false, "编译超时"));
                    return summary;
                }

                if (comp.ExitCode != 0 || !File.Exists(exePath))
                {
                    summary.CompileOk = false;
                    summary.CompileOutput = CombineOutput(comp);
                    summary.Results.Add(new CheckResult("编译", "编译", false, "编译未通过"));
                    return summary;
                }

                summary.CompileOk = true;
                summary.CompileOutput = comp.StdErr;
                int warnCount = CountWarnings(comp.StdErr);
                summary.Results.Add(new CheckResult("编译", "编译通过", true,
                    warnCount > 0
                        ? string.Format("有 {0} 条警告，不影响后续判分", warnCount)
                        : "无警告"));

                // 静态规则
                if (q.Rules != null)
                {
                    for (int i = 0; i < q.Rules.Count; i++)
                    {
                        var rule = q.Rules[i];
                        var res = CheckStaticRule(rule, sourceCode ?? "", i + 1);
                        summary.Results.Add(res);
                    }
                }

                // 输入输出用例
                if (q.Cases != null)
                {
                    for (int i = 0; i < q.Cases.Count; i++)
                    {
                        var tc = q.Cases[i];
                        if (log != null) log(string.Format("正在运行用例 {0}/{1}…", i + 1, q.Cases.Count));
                        int limit = tc.TimeLimitMs > 0 ? tc.TimeLimitMs : q.TimeLimitMs;
                        var run = Compiler.Execute(exePath, tc.Input ?? "", workDir, limit, q.MemoryLimitMB);
                        var res = JudgeCase(tc, i + 1, run);
                        summary.Results.Add(res);
                    }
                }

                // 函数探针
                if (q.Probes != null && q.Probes.Count > 0)
                {
                    string userObj = Path.Combine(workDir, "user.o");
                    var objComp = Compiler.CompileObject(q, srcPath, userObj, workDir, 30000);
                    if (objComp.StartFailed || objComp.Timeout || objComp.ExitCode != 0 || !File.Exists(userObj))
                    {
                        summary.Results.Add(new CheckResult("探针", "函数探针", false,
                            "目标文件生成失败，无法进行函数级检验。"));
                    }
                    else
                    {
                        for (int i = 0; i < q.Probes.Count; i++)
                        {
                            var probe = q.Probes[i];
                            if (log != null) log(string.Format("正在执行探针 {0}/{1}…", i + 1, q.Probes.Count));
                            var res = RunProbe(q, probe, i + 1, workDir, userObj);
                            summary.Results.Add(res);
                        }
                    }
                }

                return summary;
            }
            finally
            {
                TryDeleteDir(workDir);
            }
        }

        private static CheckResult RunProbe(Question q, Probe probe, int index, string workDir, string userObj)
        {
            string name = string.IsNullOrEmpty(probe.Name) ? ("探针 " + index) : probe.Name;
            string probeSrc = Path.Combine(workDir, "probe" + index + q.SourceExtension);
            string probeObj = Path.Combine(workDir, "probe" + index + ".o");
            string probeExe = Path.Combine(workDir, "probe" + index + ".exe");

            File.WriteAllText(probeSrc, BuildProbeSource(q, probe), new UTF8Encoding(false));

            var pc = Compiler.CompileProbe(q, probeSrc, probeObj, workDir, 20000);
            if (pc.StartFailed || pc.Timeout || pc.ExitCode != 0 || !File.Exists(probeObj))
            {
                return new CheckResult("探针", name, false, "探针编译失败：" + FirstLines(CombineOutput(pc), 4));
            }

            var link = Compiler.Link(q, userObj, probeObj, probeExe, workDir, 20000);
            if (link.StartFailed || link.Timeout || link.ExitCode != 0 || !File.Exists(probeExe))
            {
                string detail = CombineOutput(link);
                string hint = "";
                if (detail.IndexOf("undefined reference", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    detail.IndexOf("unresolved external", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hint = "（链接失败，题目要求的函数可能没有定义，或签名不匹配）";
                }
                return new CheckResult("探针", name, false, "链接失败" + hint + "：" + FirstLines(detail, 3));
            }

            int limit = probe.TimeLimitMs > 0 ? probe.TimeLimitMs : q.TimeLimitMs;
            var run = Compiler.Execute(probeExe, "", workDir, limit, q.MemoryLimitMB);
            if (run.StartFailed)
            {
                return new CheckResult("探针", name, false, "探针无法启动：" + run.StartError);
            }
            if (run.Timeout)
            {
                return new CheckResult("探针", name, false, "探针执行超时，函数可能出现死循环。")
                {
                    Timeout = true,
                    ElapsedMs = run.ElapsedMs
                };
            }

            var res = new CheckResult("探针", name, run.ExitCode == 0,
                run.ExitCode == 0 ? "函数行为符合要求" : "函数返回值与预期不符");
            res.ActualOutput = run.StdOut;
            res.ElapsedMs = run.ElapsedMs;

            if (run.ExitCode != 0)
            {
                string tip = run.StdOut != null ? run.StdOut.Trim() : "";
                res.Message = tip.Length > 0 ? tip : ("探针返回非零值 " + run.ExitCode + "，函数实现不符合要求。");
            }
            return res;
        }

        /// <summary>拼装探针源文件：函数声明 + 用户编写的函数体</summary>
        public static string BuildProbeSource(Question q, Probe probe)
        {
            var sb = new StringBuilder();
            if (q.Language == ProgLanguage.Cpp)
            {
                sb.AppendLine("#include <cstdio>");
                sb.AppendLine("#include <cstdlib>");
                sb.AppendLine("#include <cstring>");
                sb.AppendLine("#include <string>");
                sb.AppendLine("#include <vector>");
                sb.AppendLine("#include <iostream>");
            }
            else
            {
                sb.AppendLine("#include <stdio.h>");
                sb.AppendLine("#include <stdlib.h>");
                sb.AppendLine("#include <string.h>");
            }
            sb.AppendLine();
            sb.AppendLine("/* ---- 题目要求的函数声明 ---- */");
            string sig = (probe.Signature ?? "").Trim();
            if (!sig.EndsWith(";")) sig += ";";
            sb.AppendLine(sig);
            sb.AppendLine();
            sb.AppendLine("/* ---- 检验程序入口 ---- */");
            sb.AppendLine("int main(void)");
            sb.AppendLine("{");
            string body = probe.Body ?? "";
            foreach (var line in body.Replace("\r\n", "\n").Split('\n'))
            {
                sb.AppendLine("    " + line);
            }
            sb.AppendLine("    return 0;");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static CheckResult JudgeCase(TestCase tc, int index, ProcessResult run)
        {
            string name = string.IsNullOrEmpty(tc.Name) ? ("用例 " + index) : tc.Name;

            if (run.StartFailed)
            {
                return new CheckResult("用例", name, false, "程序无法启动：" + run.StartError);
            }
            if (run.Timeout)
            {
                return new CheckResult("用例", name, false, "运行超时，可能是死循环。")
                {
                    Timeout = true,
                    ElapsedMs = run.ElapsedMs
                };
            }

            string expected = Normalize(tc.ExpectedOutput, tc);
            string actual = Normalize(run.StdOut, tc);

            bool ok = expected == actual;
            var res = new CheckResult("用例", name, ok, ok ? "输出正确" : "输出与预期不符");
            res.ActualOutput = run.StdOut;
            res.ExpectedOutput = tc.ExpectedOutput;
            res.ElapsedMs = run.ElapsedMs;

            if (!ok)
            {
                res.Message = DescribeDiff(tc.ExpectedOutput, run.StdOut, tc);
            }
            return res;
        }

        private static string DescribeDiff(string expectedRaw, string actualRaw, TestCase tc)
        {
            string[] exp = SplitLines(expectedRaw);
            string[] act = SplitLines(actualRaw);
            int max = Math.Max(exp.Length, act.Length);
            for (int i = 0; i < max; i++)
            {
                string e = i < exp.Length ? NormalizeLine(exp[i], tc) : null;
                string a = i < act.Length ? NormalizeLine(act[i], tc) : null;
                if (e != a)
                {
                    if (a == null) return string.Format("第 {0} 行缺失，期望「{1}」", i + 1, Shorten(e));
                    if (e == null) return string.Format("第 {0} 行多余输出「{1}」", i + 1, Shorten(a));
                    return string.Format("第 {0} 行不符，期望「{1}」，实际「{2}」", i + 1, Shorten(e), Shorten(a));
                }
            }
            return "输出与预期不符";
        }

        private static string Shorten(string s)
        {
            if (s == null) return "";
            s = s.Replace("\t", " ");
            return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
        }

        private static string[] SplitLines(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            var parts = s.Split('\n');
            // 去掉末尾由结尾换行产生的空行
            if (parts.Length > 0 && parts[parts.Length - 1] == "")
            {
                var trimmed = new string[parts.Length - 1];
                Array.Copy(parts, trimmed, trimmed.Length);
                return trimmed;
            }
            return parts;
        }

        private static string NormalizeLine(string line, TestCase tc)
        {
            if (line == null) return null;
            switch (tc.Mode)
            {
                case MatchMode.TrimLineEnds:
                    line = line.TrimEnd();
                    break;
                case MatchMode.IgnoreAllWhitespace:
                    var sb = new StringBuilder();
                    foreach (char c in line) if (!char.IsWhiteSpace(c)) sb.Append(c);
                    line = sb.ToString();
                    break;
            }
            if (tc.IgnoreCase) line = line.ToLowerInvariant();
            return line;
        }

        private static string Normalize(string text, TestCase tc)
        {
            var lines = SplitLines(text);
            var norm = new List<string>();
            foreach (var l in lines) norm.Add(NormalizeLine(l, tc));
            if (tc.UnorderedLines) norm.Sort(StringComparer.Ordinal);
            return string.Join("\n", norm.ToArray());
        }

        private static CheckResult CheckStaticRule(StaticRule rule, string code, int index)
        {
            string label = string.IsNullOrEmpty(rule.Note)
                ? ("规则 " + index + "：" + RuleLabel(rule))
                : ("规则 " + index + "：" + rule.Note);
            string value = rule.Value ?? "";
            bool ok;
            string msg;

            switch (rule.Kind)
            {
                case StaticRuleKind.MustContain:
                    ok = code.IndexOf(value, StringComparison.Ordinal) >= 0;
                    msg = ok ? "包含要求的写法「" + value + "」" : "代码中缺少「" + value + "」";
                    break;
                case StaticRuleKind.MustNotContain:
                    ok = code.IndexOf(value, StringComparison.Ordinal) < 0;
                    msg = ok ? "未出现被禁用的写法" : "代码中不应出现「" + value + "」";
                    break;
                case StaticRuleKind.ForbiddenHeader:
                    string pattern = "#include";
                    bool hasHeader = false;
                    foreach (var line in code.Replace("\r\n", "\n").Split('\n'))
                    {
                        string t = line.Trim();
                        if (t.StartsWith(pattern) && t.IndexOf(value, StringComparison.Ordinal) >= 0)
                        {
                            hasHeader = true;
                            break;
                        }
                    }
                    ok = !hasHeader;
                    msg = ok ? "未引用被禁用的头文件" : "不应引用头文件「" + value + "」";
                    break;
                case StaticRuleKind.MaxLines:
                    int maxLines;
                    int.TryParse(value, out maxLines);
                    int lineCount = CountLines(code);
                    ok = maxLines > 0 && lineCount <= maxLines;
                    msg = ok ? ("代码 " + lineCount + " 行，符合上限") : ("代码 " + lineCount + " 行，超过上限 " + maxLines);
                    break;
                case StaticRuleKind.MinLines:
                    int minLines;
                    int.TryParse(value, out minLines);
                    int lc = CountLines(code);
                    ok = lc >= minLines;
                    msg = ok ? ("代码 " + lc + " 行，达到下限") : ("代码 " + lc + " 行，少于要求 " + minLines);
                    break;
                default:
                    ok = true;
                    msg = "";
                    break;
            }

            return new CheckResult("静态", label, ok, msg);
        }

        private static string RuleLabel(StaticRule rule)
        {
            switch (rule.Kind)
            {
                case StaticRuleKind.MustContain: return "必须包含";
                case StaticRuleKind.MustNotContain: return "禁止出现";
                case StaticRuleKind.ForbiddenHeader: return "禁用头文件";
                case StaticRuleKind.MaxLines: return "行数上限";
                case StaticRuleKind.MinLines: return "行数下限";
                default: return "规则";
            }
        }

        private static int CountLines(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            string t = s.Replace("\r\n", "\n");
            int n = t.Split('\n').Length;
            if (t.EndsWith("\n")) n--;
            return n;
        }

        /// <summary>数一数诊断信息里有几条警告。警告不参与判分，只用于提示。</summary>
        public static int CountWarnings(string output)
        {
            if (string.IsNullOrEmpty(output)) return 0;
            int n = 0;
            foreach (var line in output.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.IndexOf("warning:", StringComparison.OrdinalIgnoreCase) >= 0) n++;
            }
            return n;
        }

        private static string CombineOutput(ProcessResult r)
        {
            if (r == null) return "";
            string o = (r.StdErr ?? "").Trim();
            string s = (r.StdOut ?? "").Trim();
            if (o.Length > 0 && s.Length > 0) return o + "\n" + s;
            return o.Length > 0 ? o : s;
        }

        private static string FirstLines(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var lines = s.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Length && i < n; i++)
            {
                if (sb.Length > 0) sb.Append(" ｜ ");
                sb.Append(lines[i].Trim());
            }
            return sb.ToString();
        }

        private static void TryDeleteDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        /// <summary>定位工作根目录：优先程序目录下的 work</summary>
        public static string ResolveWorkRoot()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string work = Path.Combine(baseDir, "work");
            try
            {
                Directory.CreateDirectory(work);
                return work;
            }
            catch
            {
                string fallback = Path.Combine(Path.GetTempPath(), "CCLabWork");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }
    }
}

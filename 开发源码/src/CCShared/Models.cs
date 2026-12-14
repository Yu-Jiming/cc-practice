using System;
using System.Collections.Generic;

namespace CCShared
{
    /// <summary>编程语言</summary>
    public enum ProgLanguage
    {
        C = 0,
        Cpp = 1
    }

    /// <summary>输出比对方式</summary>
    public enum MatchMode
    {
        /// <summary>逐行完全一致</summary>
        Exact = 0,
        /// <summary>忽略每行行尾空白</summary>
        TrimLineEnds = 1,
        /// <summary>忽略所有空白字符差异</summary>
        IgnoreAllWhitespace = 2
    }

    /// <summary>静态检查类型</summary>
    public enum StaticRuleKind
    {
        MustContain = 0,
        MustNotContain = 1,
        ForbiddenHeader = 2,
        MaxLines = 3,
        MinLines = 4
    }

    /// <summary>单个测试用例（stdin 输入 + 期望 stdout）</summary>
    public class TestCase
    {
        public string Name = "";
        public string Input = "";
        public string ExpectedOutput = "";
        public MatchMode Mode = MatchMode.TrimLineEnds;
        public bool IgnoreCase = false;
        public bool UnorderedLines = false;
        /// <summary>0 表示使用题目默认时限</summary>
        public int TimeLimitMs = 0;

        public TestCase Clone()
        {
            return new TestCase
            {
                Name = Name,
                Input = Input,
                ExpectedOutput = ExpectedOutput,
                Mode = Mode,
                IgnoreCase = IgnoreCase,
                UnorderedLines = UnorderedLines,
                TimeLimitMs = TimeLimitMs
            };
        }
    }

    /// <summary>函数探针：编译后与用户目标文件链接，直接调用题目要求的函数</summary>
    public class Probe
    {
        public string Name = "";
        /// <summary>函数原型声明，例如 int solve(int n)</summary>
        public string Signature = "";
        /// <summary>探针函数体（C/C++ 代码），返回 0 视为通过</summary>
        public string Body = "";
        public int TimeLimitMs = 0;

        public Probe Clone()
        {
            return new Probe
            {
                Name = Name,
                Signature = Signature,
                Body = Body,
                TimeLimitMs = TimeLimitMs
            };
        }
    }

    /// <summary>静态检查规则</summary>
    public class StaticRule
    {
        public StaticRuleKind Kind = StaticRuleKind.MustContain;
        /// <summary>关键字、头文件名或行数</summary>
        public string Value = "";
        public string Note = "";

        public StaticRule Clone()
        {
            return new StaticRule { Kind = Kind, Value = Value, Note = Note };
        }
    }

    /// <summary>一道完整的题</summary>
    public class Question
    {
        public string Id = "";
        public string Title = "";
        public ProgLanguage Language = ProgLanguage.C;
        public string Description = "";
        public string StarterCode = "";
        public int TimeLimitMs = 2000;
        public int MemoryLimitMB = 256;
        public List<TestCase> Cases = new List<TestCase>();
        public List<Probe> Probes = new List<Probe>();
        public List<StaticRule> Rules = new List<StaticRule>();
        public DateTime Created = DateTime.Now;

        public string CompilerExe
        {
            get { return Language == ProgLanguage.C ? "gcc.exe" : "g++.exe"; }
        }

        public string SourceExtension
        {
            get { return Language == ProgLanguage.C ? ".c" : ".cpp"; }
        }

        public string LanguageLabel
        {
            get { return Language == ProgLanguage.C ? "C" : "C++"; }
        }
    }

    /// <summary>一次提交的记录</summary>
    public class SubmissionRecord
    {
        public DateTime Time = DateTime.Now;
        public string SourceCode = "";
        public bool AllPassed = false;
        public int PassedCount = 0;
        public int TotalCount = 0;
        /// <summary>逐条检查结果摘要，形如 [通过] 用例1</summary>
        public List<string> Details = new List<string>();
    }

    /// <summary>解题文件：一名答题人对一道题的全部提交</summary>
    public class Submission
    {
        public string QuestionId = "";
        public string QuestionTitle = "";
        public string StudentName = "";
        public DateTime Created = DateTime.Now;
        public List<SubmissionRecord> Records = new List<SubmissionRecord>();

        public bool Solved
        {
            get { return Records.Count > 0 && Records[Records.Count - 1].AllPassed; }
        }

        public SubmissionRecord LastRecord
        {
            get { return Records.Count > 0 ? Records[Records.Count - 1] : null; }
        }
    }

    /// <summary>单个检查点的判定结果</summary>
    public class CheckResult
    {
        public string Name = "";
        public string Kind = "";      // 编译 / 用例 / 探针 / 静态
        public bool Passed = false;
        public string Message = "";   // 失败原因或补充信息
        public string ActualOutput = "";
        public string ExpectedOutput = "";
        public int ElapsedMs = 0;
        public bool Timeout = false;

        public CheckResult() { }

        public CheckResult(string kind, string name, bool passed, string message)
        {
            Kind = kind;
            Name = name;
            Passed = passed;
            Message = message;
        }
    }

    /// <summary>一次完整评测的结果</summary>
    public class CheckSummary
    {
        public bool CompileOk = false;
        public string CompileOutput = "";
        public bool CompileTimeout = false;
        public List<CheckResult> Results = new List<CheckResult>();

        public int PassedCount
        {
            get
            {
                int n = 0;
                foreach (var r in Results) if (r.Passed) n++;
                return n;
            }
        }

        public int TotalCount { get { return Results.Count; } }

        public bool AllPassed
        {
            get
            {
                if (!CompileOk) return false;
                if (Results.Count == 0) return false;
                foreach (var r in Results) if (!r.Passed) return false;
                return true;
            }
        }
    }
}

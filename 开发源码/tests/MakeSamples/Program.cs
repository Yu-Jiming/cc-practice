using System;
using System.IO;
using System.Text;
using CCShared;

namespace MakeSamples
{
    internal class Program
    {
        private static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string outDir = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples");
            Directory.CreateDirectory(outDir);

            Write(outDir, Sample1());
            Write(outDir, Sample2());
            Write(outDir, Sample3());
            Write(outDir, Sample4());
            Write(outDir, Sample5());
            Write(outDir, Sample6());
            Write(outDir, Sample7());
            Write(outDir, Sample8());
            Write(outDir, Sample9());
            Write(outDir, Sample10());

            Console.WriteLine("示例题已生成到：" + outDir);

            if (args.Length > 1 && args[1] == "--verify")
            {
                Verify(outDir);
            }
        }

        private static readonly string[] Solutions =
        {
            @"#include <stdio.h>
long long solve(int n){ long long s=0; for(int i=1;i<=n;i++) s+=i; return s; }
int main(void){ int n; if(scanf(""%d"",&n)!=1) return 0; printf(""%lld\n"", solve(n)); return 0; }
",
            @"#include <stdio.h>
int maxOf(int a[], int n){ int m=a[0]; for(int i=1;i<n;i++) if(a[i]>m) m=a[i]; return m; }
int main(void){ int n; if(scanf(""%d"",&n)!=1) return 0; int a[1000]; for(int i=0;i<n;i++) scanf(""%d"",&a[i]); printf(""%d\n"", maxOf(a,n)); return 0; }
",
            @"#include <stdio.h>
long long fact(int n){ if(n<=1) return 1; return n*fact(n-1); }
int main(void){ int n; if(scanf(""%d"",&n)!=1) return 0; printf(""%lld\n"", fact(n)); return 0; }
",
            @"#include <iostream>
#include <string>
#include <algorithm>
using namespace std;
string reverseStr(const string& s){ string t=s; int i=0, j=(int)t.size()-1; while(i<j){ char c=t[i]; t[i]=t[j]; t[j]=c; i++; j--; } return t; }
int main(){ string s; if(!(cin>>s)) return 0; cout << reverseStr(s) << endl; return 0; }
",
            @"#include <stdio.h>
int isPrime(int n){ if(n<2) return 0; for(int i=2;(long long)i*i<=n;i++) if(n%i==0) return 0; return 1; }
int countPrimes(int l,int r){ int c=0; for(int i=l;i<=r;i++) if(isPrime(i)) c++; return c; }
int main(void){ int l,r; if(scanf(""%d %d"",&l,&r)!=2) return 0; printf(""%d\n"", countPrimes(l,r)); return 0; }
",
            @"#include <iostream>
#include <string>
#include <vector>
using namespace std;
string reverseWords(const string& s){ vector<string> w; string cur; for(size_t i=0;i<s.size();i++){ char c=s[i]; if(c==' '){ if(!cur.empty()){ w.push_back(cur); cur.clear(); } } else cur+=c; } if(!cur.empty()) w.push_back(cur); string r; for(int i=(int)w.size()-1;i>=0;i--){ r+=w[i]; if(i>0) r+=' '; } return r; }
int main(){ string line; getline(cin,line); cout << reverseWords(line) << endl; return 0; }
",
            @"#include <stdio.h>
int main(void){ int a,b; if(scanf(""%d %d"",&a,&b)!=2) return 0; printf(""%d\n"", a+b); return 0; }
",
            @"#include <stdio.h>
int max3(int a,int b,int c){ int m=a; if(b>m) m=b; if(c>m) m=c; return m; }
int main(void){ int a,b,c; if(scanf(""%d %d %d"",&a,&b,&c)!=3) return 0; printf(""%d\n"", max3(a,b,c)); return 0; }
",
            @"#include <stdio.h>
int countDigit(const char* s){ int c=0; for(int i=0;s[i];i++) if(s[i]>='0'&&s[i]<='9') c++; return c; }
int main(void){ char buf[256]; if(!fgets(buf,256,stdin)) return 0; printf(""%d\n"", countDigit(buf)); return 0; }
",
            @"#include <stdio.h>
int isLeap(int y){ return (y%4==0 && y%100!=0) || (y%400==0); }
int main(void){ int y; if(scanf(""%d"",&y)!=1) return 0; printf(isLeap(y)?""yes\n"":""no\n""); return 0; }
"
        };

        private static void Verify(string dir)
        {
            Console.WriteLine();
            Console.WriteLine("=== 参考实现验证 ===");
            string workRoot = Path.Combine(Path.GetTempPath(), "CCLabVerify");
            Directory.CreateDirectory(workRoot);
            var files = Directory.GetFiles(dir, "*" + QuestionFile.Extension);
            Array.Sort(files);
            int bad = 0;
            for (int i = 0; i < files.Length; i++)
            {
                if (i >= Solutions.Length) break;
                var q = QuestionFile.Load(files[i]);
                var sum = Checker.Run(q, Solutions[i], workRoot, null);
                Console.WriteLine(string.Format("  {0}：通过 {1}/{2}", Path.GetFileNameWithoutExtension(files[i]),
                    sum.PassedCount, sum.TotalCount));
                foreach (var r in sum.Results)
                {
                    if (!r.Passed) Console.WriteLine("      ✗ " + r.Kind + " · " + r.Name + " → " + r.Message);
                }
                if (!sum.AllPassed) bad++;
            }
            Console.WriteLine(bad == 0 ? "  全部参考实现通过。" : "  有 " + bad + " 道题未通过。");
        }

        private static void Write(string dir, Question q)
        {
            string path = Path.Combine(dir, SafeName(q.Title) + QuestionFile.Extension);
            QuestionFile.Save(q, path);
            Console.WriteLine("  " + Path.GetFileName(path) + "  （" + q.LanguageLabel + "，" +
                              q.Cases.Count + " 用例，" + q.Probes.Count + " 探针）");
        }

        private static string SafeName(string s)
        {
            var sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in s)
            {
                bool isBad = false;
                foreach (char b in bad) if (c == b) { isBad = true; break; }
                sb.Append(isBad ? '_' : c);
            }
            return sb.ToString();
        }

        private static Question Base(string title, ProgLanguage lang, string desc, string starter)
        {
            var q = new Question();
            q.Id = QuestionFile.NewId();
            q.Title = title;
            q.Language = lang;
            q.Description = desc;
            q.StarterCode = starter;
            q.TimeLimitMs = 2000;
            q.MemoryLimitMB = 256;
            return q;
        }

        private static Question Sample1()
        {
            var q = Base("01 求和函数", ProgLanguage.C,
@"读入一个正整数 n（1 ≤ n ≤ 100000），输出 1 + 2 + ... + n 的结果。

要求：必须实现函数
    long long solve(int n)

main 函数读入 n，调用 solve 输出结果。",
@"#include <stdio.h>

long long solve(int n)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    printf(""%lld\n"", solve(n));
    return 0;
}
");
            q.Cases.Add(CaseOf("n = 10", "10\n", "55"));
            q.Cases.Add(CaseOf("n = 100", "100\n", "5050"));
            q.Cases.Add(CaseOf("n = 1", "1\n", "1"));

            var p = new Probe();
            p.Name = "solve 函数校验";
            p.Signature = "long long solve(int n)";
            p.Body =
@"if (solve(1) != 1)
{
    printf(""n=1 时期望 1，实际 %lld\n"", solve(1));
    return 1;
}
if (solve(100) != 5050)
{
    printf(""n=100 时期望 5050，实际 %lld\n"", solve(100));
    return 2;
}
if (solve(100000) != 5000050000LL)
{
    printf(""n=100000 时期望 5000050000，实际 %lld\n"", solve(100000));
    return 3;
}";
            q.Probes.Add(p);

            var r = new StaticRule();
            r.Kind = StaticRuleKind.MustContain;
            r.Value = "long long solve";
            r.Note = "必须按要求定义 solve 函数";
            q.Rules.Add(r);
            return q;
        }

        private static Question Sample2()
        {
            var q = Base("02 数组最大值", ProgLanguage.C,
@"读入正整数 n，接着读入 n 个整数，输出其中的最大值。

要求：必须实现函数
    int maxOf(int a[], int n)
返回数组 a 中前 n 个元素的最大值。",
@"#include <stdio.h>

int maxOf(int a[], int n)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    int a[1000];
    for (int i = 0; i < n; i++) scanf(""%d"", &a[i]);
    printf(""%d\n"", maxOf(a, n));
    return 0;
}
");
            q.Cases.Add(CaseOf("普通情况", "5\n3 1 4 1 5\n", "5"));
            q.Cases.Add(CaseOf("全是负数", "4\n-9 -3 -7 -1\n", "-1"));
            q.Cases.Add(CaseOf("只有一个数", "1\n42\n", "42"));

            var p = new Probe();
            p.Name = "maxOf 函数校验";
            p.Signature = "int maxOf(int a[], int n)";
            p.Body =
@"int t1[3] = {2, 9, 4};
if (maxOf(t1, 3) != 9)
{
    printf(""数组 {2,9,4} 期望 9，实际 %d\n"", maxOf(t1, 3));
    return 1;
}
int t2[4] = {-5, -2, -8, -3};
if (maxOf(t2, 4) != -2)
{
    printf(""数组 {-5,-2,-8,-3} 期望 -2，实际 %d\n"", maxOf(t2, 4));
    return 2;
}
int t3[1] = {77};
if (maxOf(t3, 1) != 77)
{
    printf(""单元素数组期望 77，实际 %d\n"", maxOf(t3, 1));
    return 3;
}";
            q.Probes.Add(p);

            var r = new StaticRule();
            r.Kind = StaticRuleKind.MustContain;
            r.Value = "maxOf";
            r.Note = "必须实现 maxOf 函数";
            q.Rules.Add(r);
            return q;
        }

        private static Question Sample3()
        {
            var q = Base("03 递归求阶乘", ProgLanguage.C,
@"读入整数 n（0 ≤ n ≤ 12），输出 n 的阶乘。

要求：必须用递归实现函数
    long long fact(int n)
不允许使用循环语句。",
@"#include <stdio.h>

long long fact(int n)
{
    // 用递归实现，不要用循环
    return 0;
}

int main(void)
{
    int n;
    if (scanf(""%d"", &n) != 1) return 0;
    printf(""%lld\n"", fact(n));
    return 0;
}
");
            q.Cases.Add(CaseOf("5 的阶乘", "5\n", "120"));
            q.Cases.Add(CaseOf("0 的阶乘", "0\n", "1"));
            q.Cases.Add(CaseOf("12 的阶乘", "12\n", "479001600"));

            var p = new Probe();
            p.Name = "fact 递归校验";
            p.Signature = "long long fact(int n)";
            p.Body =
@"if (fact(0) != 1) { printf(""0! 期望 1，实际 %lld\n"", fact(0)); return 1; }
if (fact(5) != 120) { printf(""5! 期望 120，实际 %lld\n"", fact(5)); return 2; }
if (fact(12) != 479001600LL) { printf(""12! 期望 479001600，实际 %lld\n"", fact(12)); return 3; }";
            q.Probes.Add(p);

            var r1 = new StaticRule();
            r1.Kind = StaticRuleKind.MustContain;
            r1.Value = "fact";
            r1.Note = "必须实现 fact 函数";
            q.Rules.Add(r1);

            var r2 = new StaticRule();
            r2.Kind = StaticRuleKind.MustNotContain;
            r2.Value = "for";
            r2.Note = "要用递归，不能用 for 循环";
            q.Rules.Add(r2);

            var r3 = new StaticRule();
            r3.Kind = StaticRuleKind.MustNotContain;
            r3.Value = "while";
            r3.Note = "要用递归，不能用 while 循环";
            q.Rules.Add(r3);
            return q;
        }

        private static Question Sample4()
        {
            var q = Base("04 字符串反转（C++）", ProgLanguage.Cpp,
@"读入一行不含空格的字符串（长度不超过 100），输出它的反转。

要求：必须实现函数
    std::string reverseStr(const std::string& s)并返回反转后的字符串。",
@"#include <iostream>
#include <string>
using namespace std;

string reverseStr(const string& s)
{
    // 在这里实现
    return s;
}

int main()
{
    string s;
    if (!(cin >> s)) return 0;
    cout << reverseStr(s) << endl;
    return 0;
}
");
            q.Cases.Add(CaseOf("hello", "hello\n", "olleh"));
            q.Cases.Add(CaseOf("单个字符", "a\n", "a"));
            q.Cases.Add(CaseOf("回文", "level\n", "level"));

            var p = new Probe();
            p.Name = "reverseStr 校验";
            p.Signature = "std::string reverseStr(const std::string& s)";
            p.Body =
@"std::string r1 = reverseStr(std::string(""abc""));
if (r1 != ""cba"")
{
    printf(""reverseStr(\""abc\"") 期望 cba，实际 %s\n"", r1.c_str());
    return 1;
}
std::string r2 = reverseStr(std::string(""x""));
if (r2 != ""x"")
{
    printf(""reverseStr(\""x\"") 期望 x，实际 %s\n"", r2.c_str());
    return 2;
}";
            q.Probes.Add(p);
            return q;
        }

        private static TestCase CaseOf(string name, string input, string expected)
        {
            var c = new TestCase();
            c.Name = name;
            c.Input = input;
            c.ExpectedOutput = expected + "\n";
            c.Mode = MatchMode.TrimLineEnds;
            return c;
        }

        private static Question Sample5()
        {
            var q = Base("05 素数判断与区间计数", ProgLanguage.C,
@"读入两个整数 L 和 R（1 ≤ L ≤ R ≤ 10000），输出区间 [L, R] 内素数的个数。

要求实现两个函数：
    int isPrime(int n);             判断 n 是否为素数，是返回 1，否则返回 0
    int countPrimes(int l, int r);  返回 [l, r] 内素数的个数

注意：1 不是素数。",
@"#include <stdio.h>

int isPrime(int n)
{
    // 在这里实现
    return 0;
}

int countPrimes(int l, int r)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    int l, r;
    if (scanf(""%d %d"", &l, &r) != 2) return 0;
    printf(""%d\n"", countPrimes(l, r));
    return 0;
}
");
            q.Cases.Add(CaseOf("1 到 10", "1 10\n", "4"));
            q.Cases.Add(CaseOf("10 到 20", "10 20\n", "4"));
            q.Cases.Add(CaseOf("只有 2", "2 2\n", "1"));
            q.Cases.Add(CaseOf("只有 1", "1 1\n", "0"));

            var p1 = new Probe();
            p1.Name = "isPrime 判断";
            p1.Signature = "int isPrime(int n)";
            p1.Body =
@"if (isPrime(0) != 0)   { printf(""0 不是素数，返回了 %d\n"", isPrime(0)); return 1; }
if (isPrime(1) != 0)   { printf(""1 不是素数，返回了 %d\n"", isPrime(1)); return 2; }
if (isPrime(2) != 1)   { printf(""2 是素数，返回了 %d\n"", isPrime(2)); return 3; }
if (isPrime(17) != 1)  { printf(""17 是素数，返回了 %d\n"", isPrime(17)); return 4; }
if (isPrime(100) != 0) { printf(""100 不是素数，返回了 %d\n"", isPrime(100)); return 5; }
if (isPrime(9973) != 1){ printf(""9973 是素数，返回了 %d\n"", isPrime(9973)); return 6; }";
            q.Probes.Add(p1);

            var p2 = new Probe();
            p2.Name = "countPrimes 计数";
            p2.Signature = "int countPrimes(int l, int r)";
            p2.Body =
@"if (countPrimes(1, 10) != 4)   { printf(""[1,10] 期望 4，实际 %d\n"", countPrimes(1, 10)); return 1; }
if (countPrimes(1, 1) != 0)    { printf(""[1,1] 期望 0，实际 %d\n"", countPrimes(1, 1)); return 2; }
if (countPrimes(2, 100) != 25) { printf(""[2,100] 期望 25，实际 %d\n"", countPrimes(2, 100)); return 3; }";
            q.Probes.Add(p2);

            var r1 = new StaticRule();
            r1.Kind = StaticRuleKind.MustContain;
            r1.Value = "isPrime";
            r1.Note = "必须实现 isPrime 函数";
            q.Rules.Add(r1);

            var r2 = new StaticRule();
            r2.Kind = StaticRuleKind.MustContain;
            r2.Value = "countPrimes";
            r2.Note = "必须实现 countPrimes 函数";
            q.Rules.Add(r2);
            return q;
        }

        private static Question Sample6()
        {
            var q = Base("06 单词逆序（C++）", ProgLanguage.Cpp,
@"读入一行可能含多个空格的英文句子（不超过 200 个字符），把单词顺序倒过来输出。
单词之间用一个空格分隔，行首和行尾不留空格。

要求实现函数：
    std::string reverseWords(const std::string& s)
返回单词逆序后的字符串。",
@"#include <iostream>
#include <string>
using namespace std;

string reverseWords(const string& s)
{
    // 在这里实现
    return s;
}

int main()
{
    string line;
    getline(cin, line);
    cout << reverseWords(line) << endl;
    return 0;
}
");
            q.Cases.Add(CaseOf("两个单词", "hello world\n", "world hello"));
            q.Cases.Add(CaseOf("三个单词", "a b c\n", "c b a"));
            q.Cases.Add(CaseOf("多个连续空格", "hello   world\n", "world hello"));
            q.Cases.Add(CaseOf("只有一个单词", "single\n", "single"));

            var p = new Probe();
            p.Name = "reverseWords 校验";
            p.Signature = "std::string reverseWords(const std::string& s)";
            p.Body =
@"std::string r1 = reverseWords(std::string(""hello world""));
if (r1 != ""world hello"") { printf(""期望 world hello，实际 %s\n"", r1.c_str()); return 1; }
std::string r2 = reverseWords(std::string(""a""));
if (r2 != ""a"") { printf(""单词期望 a，实际 %s\n"", r2.c_str()); return 2; }
std::string r3 = reverseWords(std::string(""  x  y  ""));
if (r3 != ""y x"") { printf(""前后空格期望 y x，实际 [%s]\n"", r3.c_str()); return 3; }";
            q.Probes.Add(p);

            var rule = new StaticRule();
            rule.Kind = StaticRuleKind.MustContain;
            rule.Value = "reverseWords";
            rule.Note = "必须实现 reverseWords 函数";
            q.Rules.Add(rule);
            return q;
        }

        private static Question Sample7()
        {
            var q = Base("07 两数之和（入门）", ProgLanguage.C,
@"读入两个整数，输出它们的和。

这题不要求实现额外函数，写完 main 就行。",
@"#include <stdio.h>

int main(void)
{
    int a, b;
    // 读入两个整数，输出它们的和
    
    return 0;
}
");
            q.Cases.Add(CaseOf("普通整数", "1 2\n", "3"));
            q.Cases.Add(CaseOf("带负数", "-5 8\n", "3"));
            q.Cases.Add(CaseOf("三位数", "100 200\n", "300"));
            return q;
        }

        private static Question Sample8()
        {
            var q = Base("08 三个数的最大值", ProgLanguage.C,
@"读入三个整数，输出其中的最大值。

要求实现函数：
    int max3(int a, int b, int c)
返回三个数中的最大值。",
@"#include <stdio.h>

int max3(int a, int b, int c)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    int a, b, c;
    if (scanf(""%d %d %d"", &a, &b, &c) != 3) return 0;
    printf(""%d\n"", max3(a, b, c));
    return 0;
}
");
            q.Cases.Add(CaseOf("中间值最大", "3 7 5\n", "7"));
            q.Cases.Add(CaseOf("全是负数", "-1 -5 -3\n", "-1"));
            q.Cases.Add(CaseOf("三个一样", "9 9 9\n", "9"));

            var p = new Probe();
            p.Name = "max3 校验";
            p.Signature = "int max3(int a, int b, int c)";
            p.Body =
@"if (max3(1, 2, 3) != 3)  { printf(""max3(1,2,3) 期望 3，实际 %d\n"", max3(1,2,3)); return 1; }
if (max3(10, 2, 3) != 10){ printf(""max3(10,2,3) 期望 10，实际 %d\n"", max3(10,2,3)); return 2; }
if (max3(1, 2, 99) != 99){ printf(""max3(1,2,99) 期望 99，实际 %d\n"", max3(1,2,99)); return 3; }
if (max3(-7, -2, -9) != -2){ printf(""max3(-7,-2,-9) 期望 -2，实际 %d\n"", max3(-7,-2,-9)); return 4; }";
            q.Probes.Add(p);

            var rule = new StaticRule();
            rule.Kind = StaticRuleKind.MustContain;
            rule.Value = "max3";
            rule.Note = "必须实现 max3 函数";
            q.Rules.Add(rule);
            return q;
        }

        private static Question Sample9()
        {
            var q = Base("09 统计数字字符", ProgLanguage.C,
@"读入一行文本，输出其中数字字符（0 到 9）的个数。

要求实现函数：
    int countDigit(const char* s)
返回字符串 s 中数字字符的个数。

提示：可以用逐个字符判断的循环，注意字符串在 '\0' 处结束。",
@"#include <stdio.h>

int countDigit(const char* s)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    char buf[256];
    if (!fgets(buf, sizeof(buf), stdin)) return 0;
    printf(""%d\n"", countDigit(buf));
    return 0;
}
");
            q.Cases.Add(CaseOf("三个数字", "abc123\n", "3"));
            q.Cases.Add(CaseOf("没有数字", "hello\n", "0"));
            q.Cases.Add(CaseOf("一句话里的数字", "2024 is coming\n", "4"));

            var p = new Probe();
            p.Name = "countDigit 校验";
            p.Signature = "int countDigit(const char* s)";
            p.Body =
@"if (countDigit(""a1b2"") != 2) { printf(""a1b2 期望 2，实际 %d\n"", countDigit(""a1b2"")); return 1; }
if (countDigit("""") != 0)     { printf(""空串期望 0，实际 %d\n"", countDigit("""")); return 2; }
if (countDigit(""999"") != 3)  { printf(""999 期望 3，实际 %d\n"", countDigit(""999"")); return 3; }
if (countDigit(""a b c"") != 0){ printf(""a b c 期望 0，实际 %d\n"", countDigit(""a b c"")); return 4; }";
            q.Probes.Add(p);

            var rule = new StaticRule();
            rule.Kind = StaticRuleKind.MustContain;
            rule.Value = "countDigit";
            rule.Note = "必须实现 countDigit 函数";
            q.Rules.Add(rule);
            return q;
        }

        private static Question Sample10()
        {
            var q = Base("10 闰年判断", ProgLanguage.C,
@"读入一个年份，如果是闰年输出 yes，否则输出 no。

要求实现函数：
    int isLeap(int year)
是闰年返回 1，不是返回 0。

闰年规则：能被 4 整除且不能被 100 整除，或者能被 400 整除。
注意 1900 不是闰年，2000 是闰年。",
@"#include <stdio.h>

int isLeap(int year)
{
    // 在这里实现
    return 0;
}

int main(void)
{
    int y;
    if (scanf(""%d"", &y) != 1) return 0;
    printf(isLeap(y) ? ""yes\n"" : ""no\n"");
    return 0;
}
");
            q.Cases.Add(CaseOf("2000 年", "2000\n", "yes"));
            q.Cases.Add(CaseOf("1900 年", "1900\n", "no"));
            q.Cases.Add(CaseOf("2024 年", "2024\n", "yes"));
            q.Cases.Add(CaseOf("2023 年", "2023\n", "no"));

            var p = new Probe();
            p.Name = "isLeap 边界校验";
            p.Signature = "int isLeap(int year)";
            p.Body =
@"if (isLeap(2000) != 1) { printf(""2000 是闰年，返回了 %d\n"", isLeap(2000)); return 1; }
if (isLeap(1900) != 0) { printf(""1900 不是闰年，返回了 %d\n"", isLeap(1900)); return 2; }
if (isLeap(2024) != 1) { printf(""2024 是闰年，返回了 %d\n"", isLeap(2024)); return 3; }
if (isLeap(2023) != 0) { printf(""2023 不是闰年，返回了 %d\n"", isLeap(2023)); return 4; }
if (isLeap(1600) != 1) { printf(""1600 是闰年，返回了 %d\n"", isLeap(1600)); return 5; }";
            q.Probes.Add(p);

            var rule = new StaticRule();
            rule.Kind = StaticRuleKind.MustContain;
            rule.Value = "isLeap";
            rule.Note = "必须实现 isLeap 函数";
            q.Rules.Add(rule);
            return q;
        }
    }
}

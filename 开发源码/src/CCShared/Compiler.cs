using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CCShared
{
    /// <summary>一次进程执行的结果</summary>
    public class ProcessResult
    {
        public int ExitCode = -1;
        public string StdOut = "";
        public string StdErr = "";
        public int ElapsedMs = 0;
        public bool Timeout = false;
        public bool StartFailed = false;
        public string StartError = "";
    }

    /// <summary>
    /// 工具链定位与进程执行。
    /// 工具链约定放在程序目录下的 toolchain 子目录，结构为 bin / include / lib。
    /// </summary>
    public static class Toolchain
    {
        private static string _cachedRoot;
        private static string _cachedGccVersion;

        /// <summary>按环境变量与程序目录向上查找 toolchain</summary>
        public static string FindRoot()
        {
            if (_cachedRoot != null) return _cachedRoot;

            var candidates = new List<string>();
            string env = Environment.GetEnvironmentVariable("CCLAB_TOOLCHAIN");
            if (!string.IsNullOrEmpty(env)) candidates.Add(env);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "toolchain"));
            candidates.Add(Path.Combine(baseDir, "..", "toolchain"));
            candidates.Add(Path.Combine(baseDir, "..", "..", "toolchain"));
            candidates.Add(Path.Combine(baseDir, "..", "..", "build", "tc"));
            candidates.Add(Path.Combine(baseDir, "..", "..", "..", "build", "tc"));
            candidates.Add(Path.Combine(baseDir, "..", "..", "..", "..", "build", "tc"));
            candidates.Add(Path.Combine(baseDir, "..", "..", "..", "..", "..", "build", "tc"));

            foreach (var c in candidates)
            {
                string full = Path.GetFullPath(c);
                if (File.Exists(Path.Combine(full, "bin", "gcc.exe")))
                {
                    _cachedRoot = full;
                    return full;
                }
            }
            return null;
        }

        public static bool IsAvailable { get { return FindRoot() != null; } }

        public static string BinDir
        {
            get
            {
                string root = FindRoot();
                return root == null ? null : Path.Combine(root, "bin");
            }
        }

        public static string IncludeDir
        {
            get
            {
                string root = FindRoot();
                return root == null ? null : Path.Combine(root, "include");
            }
        }

        public static string LibDir
        {
            get
            {
                string root = FindRoot();
                return root == null ? null : Path.Combine(root, "lib");
            }
        }

        /// <summary>发现 lib/gcc 下的版本号目录，例如 16.2.0</summary>
        public static string GccVersion
        {
            get
            {
                if (_cachedGccVersion != null) return _cachedGccVersion;
                string root = FindRoot();
                if (root == null) return null;
                string gccRoot = Path.Combine(root, "lib", "gcc", "x86_64-w64-mingw32");
                if (!Directory.Exists(gccRoot)) return null;
                var dirs = Directory.GetDirectories(gccRoot);
                if (dirs.Length == 0) return null;
                string best = null;
                foreach (var d in dirs)
                {
                    if (File.Exists(Path.Combine(d, "cc1.exe"))) best = Path.GetFileName(d);
                }
                if (best == null) best = Path.GetFileName(dirs[0]);
                _cachedGccVersion = best;
                return best;
            }
        }

        public static string GccLibDir
        {
            get
            {
                string root = FindRoot();
                string ver = GccVersion;
                if (root == null || ver == null) return null;
                return Path.Combine(root, "lib", "gcc", "x86_64-w64-mingw32", ver);
            }
        }

        public static string CxxIncludeDir
        {
            get
            {
                string root = FindRoot();
                string ver = GccVersion;
                if (root == null || ver == null) return null;
                return Path.Combine(root, "include", "c++", ver);
            }
        }

        public static string CxxTargetIncludeDir
        {
            get
            {
                string cxx = CxxIncludeDir;
                return cxx == null ? null : Path.Combine(cxx, "x86_64-w64-mingw32");
            }
        }

        /// <summary>构造编译参数中的头文件与库路径部分</summary>
        public static List<string> PathArgs(ProgLanguage lang)
        {
            var list = new List<string>();
            string inc = IncludeDir;
            string lib = LibDir;
            string gccLib = GccLibDir;

            if (lang == ProgLanguage.Cpp)
            {
                string cxx = CxxIncludeDir;
                string cxxT = CxxTargetIncludeDir;
                if (cxx != null) list.Add("-I" + Quote(cxx));
                if (cxxT != null && Directory.Exists(cxxT)) list.Add("-I" + Quote(cxxT));
            }
            if (inc != null) list.Add("-idirafter " + Quote(inc));
            if (gccLib != null) list.Add("-L" + Quote(gccLib));
            if (lib != null) list.Add("-L" + Quote(lib));
            return list;
        }

        public static string Quote(string s)
        {
            return "\"" + s + "\"";
        }
    }

    /// <summary>编译器调用与用户程序执行</summary>
    public static class Compiler
    {
        static Compiler()
        {
            // Process.StandardInput 内部用 Console.InputEncoding 构造 StreamWriter，
            // 默认的 UTF-8 会写入 BOM，C 程序会把 BOM 当成实际字符读到。这里改成无 BOM。
            try { Console.InputEncoding = new UTF8Encoding(false); }
            catch { }
        }

        private static string Quote(string s)
        {
            return "\"" + s + "\"";
        }

        /// <summary>把工作目录下的绝对路径转成相对路径，让编译器诊断信息变短</summary>
        private static string RelativeTo(string path, string workDir)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(workDir)) return path;
            try
            {
                string full = Path.GetFullPath(path);
                string baseDir = Path.GetFullPath(workDir);
                if (!baseDir.EndsWith("\\")) baseDir += "\\";
                if (full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                {
                    return full.Substring(baseDir.Length);
                }
            }
            catch { }
            return path;
        }

        /// <summary>把诊断信息里残留的工作目录绝对路径抹掉</summary>
        private static string StripWorkPath(string text, string workDir)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(workDir)) return text;
            string dir = workDir.EndsWith("\\") ? workDir.TrimEnd('\\') : workDir;
            text = text.Replace(dir + "\\\\", "");
            text = text.Replace(dir + "\\", "");
            text = text.Replace(dir + "/", "");
            text = text.Replace(dir, "");
            return text;
        }

        private static ProcessResult Clean(ProcessResult r, string workDir)
        {
            if (r == null) return null;
            r.StdErr = StripWorkPath(r.StdErr, workDir);
            r.StdOut = StripWorkPath(r.StdOut, workDir);
            return r;
        }

        /// <summary>把用户源码编译成可执行文件</summary>
        public static ProcessResult Compile(Question q, string sourcePath, string outputExe, string workDir, int timeoutMs)
        {
            string root = Toolchain.FindRoot();
            if (root == null)
            {
                return new ProcessResult
                {
                    StartFailed = true,
                    StartError = "找不到编译工具链。请确认程序目录下存在 toolchain 文件夹。"
                };
            }

            string compiler = Path.Combine(root, "bin", q.CompilerExe);
            if (!File.Exists(compiler))
            {
                return new ProcessResult { StartFailed = true, StartError = "找不到编译器：" + compiler };
            }

            var args = new List<string>();
            args.Add("-std=" + (q.Language == ProgLanguage.C ? "c11" : "c++17"));
            args.Add("-O2");
            args.Add("-Wall");
            args.Add("-o");
            args.Add(Quote(RelativeTo(outputExe, workDir)));
            args.Add(Quote(RelativeTo(sourcePath, workDir)));
            args.Add("-fno-diagnostics-color");
            args.AddRange(Toolchain.PathArgs(q.Language));

            return Clean(RunCaptured(compiler, string.Join(" ", args.ToArray()), workDir, null, timeoutMs, 0), workDir);
        }

        /// <summary>把用户源码编译成目标文件，main 改名以避免与探针入口冲突</summary>
        public static ProcessResult CompileObject(Question q, string sourcePath, string outputObj, string workDir, int timeoutMs)
        {
            string root = Toolchain.FindRoot();
            if (root == null)
            {
                return new ProcessResult { StartFailed = true, StartError = "找不到编译工具链。" };
            }
            string compiler = Path.Combine(root, "bin", q.CompilerExe);
            var args = new List<string>();
            args.Add("-std=" + (q.Language == ProgLanguage.C ? "c11" : "c++17"));
            args.Add("-O2");
            args.Add("-c");
            args.Add("-o");
            args.Add(Quote(RelativeTo(outputObj, workDir)));
            args.Add(Quote(RelativeTo(sourcePath, workDir)));
            args.Add("-Dmain=__cclab_user_main");
            args.Add("-fno-diagnostics-color");
            args.AddRange(Toolchain.PathArgs(q.Language));
            return Clean(RunCaptured(compiler, string.Join(" ", args.ToArray()), workDir, null, timeoutMs, 0), workDir);
        }

        /// <summary>编译一个探针源文件</summary>
        public static ProcessResult CompileProbe(Question q, string sourcePath, string outputObj, string workDir, int timeoutMs)
        {
            string root = Toolchain.FindRoot();
            string compiler = Path.Combine(root, "bin", q.CompilerExe);
            var args = new List<string>();
            args.Add("-std=" + (q.Language == ProgLanguage.C ? "c11" : "c++17"));
            args.Add("-O1");
            args.Add("-c");
            args.Add("-o");
            args.Add(Quote(RelativeTo(outputObj, workDir)));
            args.Add(Quote(RelativeTo(sourcePath, workDir)));
            args.Add("-fno-diagnostics-color");
            args.AddRange(Toolchain.PathArgs(q.Language));
            return Clean(RunCaptured(compiler, string.Join(" ", args.ToArray()), workDir, null, timeoutMs, 0), workDir);
        }

        /// <summary>把用户目标文件和探针目标文件链接成可执行文件</summary>
        public static ProcessResult Link(Question q, string userObj, string probeObj, string outputExe, string workDir, int timeoutMs)
        {
            string root = Toolchain.FindRoot();
            string compiler = Path.Combine(root, "bin", q.CompilerExe);
            var args = new List<string>();
            args.Add("-o");
            args.Add(Quote(RelativeTo(outputExe, workDir)));
            args.Add(Quote(RelativeTo(userObj, workDir)));
            args.Add(Quote(RelativeTo(probeObj, workDir)));
            args.Add("-fno-diagnostics-color");
            args.AddRange(Toolchain.PathArgs(q.Language));
            return Clean(RunCaptured(compiler, string.Join(" ", args.ToArray()), workDir, null, timeoutMs, 0), workDir);
        }

        /// <summary>运行可执行文件，喂入标准输入</summary>
        public static ProcessResult Execute(string exePath, string stdinText, string workDir, int timeoutMs, int memoryLimitMB)
        {
            return RunCaptured(exePath, null, workDir, stdinText ?? "", timeoutMs, memoryLimitMB);
        }

        /// <summary>底层：启动进程并捕获输出，带超时与可选的作业内存上限</summary>
        public static ProcessResult RunCaptured(string exePath, string arguments, string workDir,
            string stdinText, int timeoutMs, int memoryLimitMB)
        {
            var result = new ProcessResult();
            var sw = Stopwatch.StartNew();

            var psi = new ProcessStartInfo();
            psi.FileName = exePath;
            if (!string.IsNullOrEmpty(arguments)) psi.Arguments = arguments;
            psi.WorkingDirectory = string.IsNullOrEmpty(workDir) ? Environment.CurrentDirectory : workDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = stdinText != null;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            // 让工具链自带的 DLL 能被找到
            string binDir = Toolchain.BinDir;
            if (!string.IsNullOrEmpty(binDir))
            {
                string path = psi.EnvironmentVariables.ContainsKey("PATH") ? psi.EnvironmentVariables["PATH"] : Environment.GetEnvironmentVariable("PATH");
                psi.EnvironmentVariables["PATH"] = binDir + ";" + (path ?? "");
            }

            Process proc = null;
            try
            {
                proc = new Process();
                proc.StartInfo = psi;
                proc.Start();

                IntPtr jobHandle = IntPtr.Zero;
                if (memoryLimitMB > 0)
                {
                    jobHandle = JobObject.CreateForProcess(proc, memoryLimitMB);
                }

                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();

                if (stdinText != null)
                {
                    try
                    {
                        // 不能走 StandardInput（StreamWriter 会写入 UTF-8 BOM，C 程序会把它当字符读到）
                        var bs = proc.StandardInput.BaseStream;
                        byte[] raw = new UTF8Encoding(false).GetBytes(stdinText);
                        bs.Write(raw, 0, raw.Length);
                        bs.Flush();
                        bs.Close();
                    }
                    catch { }
                }

                if (timeoutMs <= 0) timeoutMs = 5000;
                bool exited = proc.WaitForExit(timeoutMs);
                if (!exited)
                {
                    result.Timeout = true;
                    try { proc.Kill(); } catch { }
                    proc.WaitForExit(1500);
                }

                try { result.StdOut = outTask.Result; } catch { }
                try { result.StdErr = errTask.Result; } catch { }
                result.ExitCode = result.Timeout ? -1 : proc.ExitCode;

                if (jobHandle != IntPtr.Zero) JobObject.Close(jobHandle);
            }
            catch (Exception ex)
            {
                result.StartFailed = true;
                result.StartError = ex.Message;
            }
            finally
            {
                if (proc != null) proc.Dispose();
            }

            sw.Stop();
            result.ElapsedMs = (int)sw.ElapsedMilliseconds;
            return result;
        }
    }

    /// <summary>用作业对象限制子进程内存，防止无限分配拖垮系统</summary>
    internal static class JobObject
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x00000100;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static IntPtr CreateForProcess(Process proc, int memoryLimitMB)
        {
            try
            {
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return IntPtr.Zero;

                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_PROCESS_MEMORY | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                info.ProcessMemoryLimit = (UIntPtr)((ulong)memoryLimitMB * 1024 * 1024);

                int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                IntPtr ptr = Marshal.AllocHGlobal(length);
                try
                {
                    Marshal.StructureToPtr(info, ptr, false);
                    SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)length);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }

                AssignProcessToJobObject(job, proc.Handle);
                return job;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        public static void Close(IntPtr job)
        {
            if (job != IntPtr.Zero) CloseHandle(job);
        }
    }
}

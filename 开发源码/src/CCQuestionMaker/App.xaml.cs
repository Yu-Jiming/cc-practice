using System;
using System.IO;
using System.Text;
using System.Windows;

namespace CcQuestionMaker
{
    public partial class App : Application
    {
        public App()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                WriteCrash(e.ExceptionObject as Exception);
            };
            DispatcherUnhandledException += (s, e) =>
            {
                WriteCrash(e.Exception);
            };
        }

        private static void WriteCrash(Exception ex)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                var sb = new StringBuilder();
                sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine(ex == null ? "未知异常" : ex.ToString());
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}

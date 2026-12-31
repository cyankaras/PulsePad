using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PulsePad
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        [STAThread]
        private static int Main(string[] args)
        {
            bool smoke = false, memory = false, minimized = false, hasData = false;
            string dataDir = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--smoke") smoke = true;
                else if (a == "--memory-only") memory = true;
                else if (a == "--minimized") minimized = true;
                else if (a == "--data" && i + 1 < args.Length) { dataDir = args[++i]; hasData = true; }
                else if (a == "--help" || a == "-h")
                {
                    AttachConsole(-1);
                    Console.WriteLine("PulsePad 手柄映射工作台\n用法：PulsePad.exe [--minimized] [--data <目录>] [--smoke <截图目录>] [--memory-only] [--self-test]");
                    return 0;
                }
            }
            string appDir = hasData ? Path.GetFullPath(dataDir) : AppDomain.CurrentDomain.BaseDirectory;
            if (smoke || memory)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (MainForm form = new MainForm(appDir, smoke, memory))
                {
                    if (memory)
                    {
                        Application.Idle += delegate
                        {
                            if (!form.IsHandleCreated || !form.Visible || form.Service == null) return;
                            string report = Path.Combine(appDir, "memory-sample.txt");
                            try
                            {
                                using (System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess())
                                    File.WriteAllText(report, "timestamp=" + DateTime.Now.ToString("o") + Environment.NewLine +
                                        "pid=" + p.Id + Environment.NewLine +
                                        "working_set_bytes=" + p.WorkingSet64 + Environment.NewLine +
                                        "private_bytes=" + p.PrivateMemorySize64 + Environment.NewLine);
                            }
                            catch { }
                            form.QuitApplication();
                        };
                    }
                    Application.Run(form);
                }
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                try
                {
                    string dir = Path.Combine(appDir, "data");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "errors.log"), DateTime.Now.ToString("o") + " " + e.Exception + Environment.NewLine);
                }
                catch { }
                MessageBox.Show("发生未处理的错误：" + e.Exception.Message, "PulsePad", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            using (MainForm form = new MainForm(appDir, false, false))
            {
                if (minimized) form.WindowState = FormWindowState.Minimized;
                Application.Run(form);
            }
            return 0;
        }
    }
}

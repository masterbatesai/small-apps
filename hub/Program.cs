// Small Apps - one place to install, open and update a set of small Windows apps.
// .NET Framework 4.8 (part of Windows 10 and 11), C# 5. Build with build.bat.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Small Apps")]
[assembly: AssemblyProduct("Small Apps")]
[assembly: AssemblyCompany("masterbates")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace SmallApps
{
    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        public static int ShowMessage = -1;
        public static string RestartExe;

        // SmallApps.exe [--catalog <file or https link>] [--theme dark|light]
        [STAThread]
        static void Main(string[] args)
        {
            string source = null;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--catalog") source = args[i + 1];
                if (args[i] == "--theme") Look.Forced = args[i + 1] == "dark";
            }
            try { ShowMessage = RegisterWindowMessage("SmallApps.Show"); } catch (Exception) { }

            using (Mutex one = new Mutex(false, "SmallApps.SingleInstance"))
            {
                bool mine;
                try { mine = one.WaitOne(args.Length > 0 && args[0] == "--restarted" ? 10000 : 0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine)
                {
                    try { AllowSetForegroundWindow(-1); PostMessage((IntPtr)0xFFFF, ShowMessage, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
                    return;
                }
                SelfUpdate.CleanUp(Application.ExecutablePath);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainWindow(source));
                one.ReleaseMutex();
            }
            if (RestartExe != null) using (Process p = Process.Start(new ProcessStartInfo(RestartExe, "--restarted") { UseShellExecute = false })) { }
        }
    }
}

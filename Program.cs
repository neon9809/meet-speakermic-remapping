using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SpeakermicMapper
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startHidden = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--startup", StringComparison.OrdinalIgnoreCase))
                    startHidden = true;
            }

            bool singleInstance;
            using (Mutex mutex = new Mutex(true, @"Local\SpeakermicMapper-18D1-8001", out singleInstance))
            {
                if (!singleInstance)
                {
                    MessageBox.Show("Speakermic Mapper 已经在运行。可从系统托盘打开设置。",
                        "Speakermic Mapper", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(startHidden));
            }
        }
    }
}

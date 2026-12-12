using System;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Pukey Live")]
[assembly: AssemblyDescription("酒鬼女神的酒诡 · 实时修改器")]
[assembly: AssemblyProduct("PukeyLive")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyInformationalVersion("1.1.0-beta.1")]

namespace Pukey
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool first;
            using(var guard=new Mutex(true,@"Local\PukeyLive_4150720",out first))
            {
                if(!first)
                {
                    MessageBox.Show("实时修改器已打开。请在任务栏中切换到原窗口。","酒鬼女神的酒诡");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g=Graphics.FromHwnd(IntPtr.Zero))
                    Art.Scale=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-60)/(float)LiveForm.LogicalHeight,
                        (Screen.PrimaryScreen.WorkingArea.Width-24)/(float)LiveForm.LogicalWidth));
                var storage=new Storage(Storage.DefaultFile,Storage.DefaultFolder,Storage.GameRunning);
                using (var engine=new LiveEngine(LiveEngine.Connect,storage.BeforeLiveEdit))
                using (var form=new LiveForm(engine)) Application.Run(form);
                guard.ReleaseMutex();
            }
        }
    }
}

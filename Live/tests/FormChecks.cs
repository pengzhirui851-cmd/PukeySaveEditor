#if LIVE_TESTS
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Pukey
{
    // No game process, keyboard input, files from the player, or desktop window.
    internal static class FormChecks
    {
        private sealed class FakeEngine : ILiveEngine
        {
            public int GamePid { get { return 0; } }
            internal LiveView Data = new LiveView { Status="等待启动游戏" };
            internal int Writes;
            internal bool CoinLock, AlcoholLock, Fault, Disposed;
            public LiveView Poll() { return Data; }
            public void Apply(int row, int value)
            {
                if (row<0 || row>=5 || !Data.CanWrite || !Data.Values[row].HasValue ||
                    value<Data.Min[row] || value>Data.Max[row])
                    throw new InvalidOperationException("Invalid write");
                Data.Values[row]=value;
                Writes++;
            }
            public void TickLocks(bool coins, bool alcohol)
            {
                if (Fault && coins) throw new InvalidOperationException("模拟读取失败");
                CoinLock=coins;
                AlcoholLock=alcohol;
            }
            public void Dispose() { Disposed=true; }
        }

        private static int checks;
        private static void Check(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException("FAILED: "+description);
            checks++;
        }
        private static void Render(Form form, string fileName)
        {
            using (var bitmap=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));
                bitmap.Save(Path.Combine("build",fileName+".png"),ImageFormat.Png);
            }
        }
        private static void Click(Form form, string name)
        {
            ((Button)form.Controls[name]).PerformClick();
        }

        private static void AtScale(float scale)
        {
            Art.Scale=scale;
            var fake=new FakeEngine();
            string image="live"+((int)(scale*100)).ToString();
            // Render the form as a child of an offscreen control. Neither the
            // form nor its parent can become the active top-level window.
            using (var host=new Panel())
            using (var f=new LiveForm(fake))
            {
                f.TopLevel=false;
                host.Size=f.Size;
                host.Controls.Add(f);
                host.CreateControl();
                f.Show();
                Click(f,"Refresh");
                Render(f,image+"-offline");
                Check(!f.Controls["CoinLock"].Enabled,"offline lock");
                Check(!f.Controls["Apply0"].Enabled,"offline write");

                fake.Data=new LiveView {
                    Values=new int?[]{250,27,8,318,4},
                    Max=new[]{999,99,20,99999,99},
                    Min=new[]{0,1,1,0,0},
                    CanWrite=true, Session="first",
                    Status="已连接  ·  对局中"
                };
                Click(f,"Refresh");
                Render(f,image);
                Check(f.Controls["Edit0"].Text=="250","initial coins");
                Check(f.Controls["Edit4"].Text=="4","initial intoxication");

                string[] targets={"999","99","20","1934","0"};
                for (int i=0;i<targets.Length;i++)
                {
                    Click(f,"Preset"+i);
                    Check(f.Controls["Edit"+i].Text==targets[i],"preset "+i);
                    Check(fake.Writes==0 && f.Controls["Apply"+i].Enabled,"pending target "+i);
                }
                fake.Data.Values[0]=310;
                Click(f,"Refresh");
                Check(f.Controls["Edit0"].Text=="999","preserve pending input");
                Click(f,"Apply0");
                Check(fake.Writes==1 && fake.Data.Values[0]==999,"apply once");
                Check(fake.Data.Values[1]==27 && fake.Data.Values[2]==8 &&
                    fake.Data.Values[3]==318 && fake.Data.Values[4]==4,"scope of write");
                Check(!f.Controls["Apply0"].Enabled,"no repeat write");

                fake.Data.Session="second";
                Click(f,"Refresh");
                Check(f.Controls["Edit1"].Text=="27" && f.Controls["Edit3"].Text=="318","discard stale inputs");
                Click(f,"CoinLock");
                Click(f,"AlcoholLock");
                Check(fake.CoinLock && fake.AlcoholLock,"both locks enabled");
                Check(!f.Controls["Edit0"].Enabled && !f.Controls["Edit4"].Enabled,"locked targets disabled");
                Render(f,image+"-locked");
                Click(f,"StopLocks");
                Check(!fake.CoinLock && !fake.AlcoholLock,"manual unlock");
                Click(f,"CoinLock");
                fake.Data.Session="third";
                Click(f,"Refresh");
                Check(!fake.CoinLock && f.Controls["Edit0"].Enabled,"unlock on new session");
                Click(f,"AlcoholLock");
                fake.Data.Values[4]=null;
                Click(f,"Refresh");
                Check(!fake.AlcoholLock && !f.Controls["AlcoholLock"].Enabled,"missing status");
                Check(f.Controls["CoinLock"].Enabled && !f.Controls["Preset4"].Enabled,"partial data");
                f.Controls["Edit0"].Text="1000";
                Check(!f.Controls["Apply0"].Enabled,"coin cap");
                f.Controls["Edit1"].Text="10000";
                Check(!f.Controls["Apply1"].Enabled,"upper bound");
                f.Controls["Edit1"].Text="63";
                Check(f.Controls["Apply1"].Enabled,"valid value");
                fake.Data.Session="fourth";
                Click(f,"Apply1");
                Check(fake.Writes==1,"no stale write");
                fake.Fault=true;
                Click(f,"CoinLock");
                Check(!fake.CoinLock && !f.Controls["CoinLock"].Enabled,"shutdown on error");
                fake.Fault=false;
                Click(f,"Refresh");
                Click(f,"CoinLock");
                Check(fake.CoinLock,"recovery");
            }
            Check(!fake.CoinLock && !fake.AlcoholLock && fake.Disposed,"stop and dispose");
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Directory.CreateDirectory("build");
                foreach (float scale in new[]{1f,1.25f,1.5f}) AtScale(scale);
                Console.WriteLine("PASS: {0} real-time form checks with synthetic data.",checks);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
#endif

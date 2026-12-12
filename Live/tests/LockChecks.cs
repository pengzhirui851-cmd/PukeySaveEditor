#if LIVE_TESTS
using System;
using System.IO;
using System.Linq;

namespace Pukey
{
    internal static class LockChecks
    {
        private sealed class Sim : IMatch
        {
            public int Pid {get { return 0; }}
            public bool Exited {get;set;}
            public int?[] Data={250,27,8,318,4};
            public bool Ready=true;
            public string Scene="one";
            public int Count;
            public LiveView Poll(bool look)
            {
                return new LiveView {Session=Scene,Values=(int?[])Data.Clone(),CanWrite=Ready,
                    Max=new int[]{999,99,20,99999,Data[1].Value-1},Min=new int[]{0,Data[4].GetValueOrDefault()+1,1,0,0}};
            }
            public void Set(LiveView state,int row,int value)
            {
                if(!Ready || state.Session!=Scene || state.Values[row]!=Data[row] || value<state.Min[row] || value>state.Max[row])
                    throw new InvalidOperationException("unexpected write");
                Count++;
                Data[row]=value;
            }
            public void Dispose() { Exited=true; }
        }

        private static int tests;
        private static void Assert(bool ok,string name)
        {
            if(!ok)throw new Exception("FAILED "+name);
            tests++;
        }
        private static void Reject(Action a,string name)
        {
            try {a();}
            catch (Exception) {tests++;return;}
            throw new Exception("Should not succeed: "+name);
        }
        private static void CheckLocks()
        {
            int backups=0;
            var game=new Sim();
            using(var e=new LiveEngine(()=>game,()=>backups++))
            {
                Assert(e.Poll().CanWrite && backups==0 && game.Count==0,"initial read");
                e.TickLocks(false,false);
                Assert(backups==0,"inactive stays read-only");
                Reject(()=>e.Apply(0,1000),"coin cap");
                Reject(()=>e.Apply(4,27),"alcohol cap");
                Reject(()=>e.Apply(2,0),"level zero");
                Reject(()=>e.Apply(3,-1),"negative XP");
                Reject(()=>e.Apply(5,10),"unknown field");
                Assert(game.Count==0 && backups==0,"invalid input no writes");
                int[] next={480,50,12,600,0};
                for(int i=0;i<5;i++)
                {
                    var before=(int?[])game.Data.Clone();
                    e.Poll();
                    e.Apply(i,next[i]);
                    before[i]=next[i];
                    Assert(game.Data.SequenceEqual(before),"only requested field "+i);
                }
                Assert(backups==1,"one preflight backup");
                e.Poll();
                e.TickLocks(true,true);
                Assert(game.Count==5,"only capture on enable");
                game.Data[0]=550;
                e.TickLocks(true,true);
                Assert(game.Data[0]==550 && game.Count==5,"income kept");
                game.Data[0]=333;
                game.Data[4]=15;
                e.TickLocks(true,true);
                Assert(game.Data[0]==550 && game.Data[4]==0 && game.Count==7,"hold both");
                game.Data[0]=400;
                game.Data[4]=8;
                e.TickLocks(false,true);
                Assert(game.Data[0]==400 && game.Data[4]==0,"release coin");
                e.TickLocks(false,false);
                game.Data[4]=6;
                e.TickLocks(false,false);
                Assert(game.Data[4]==6 && game.Count==8,"off");
                e.Poll();
                e.TickLocks(true,true);
                game.Scene="two";
                game.Data[0]=40;
                game.Data[4]=1;
                Reject(()=>e.TickLocks(true,true),"new scene");
                Assert(game.Data[0]==40 && game.Data[4]==1,"scene resets both targets");
                e.Poll();
                e.TickLocks(true,true);
                Assert(game.Count==8,"recapture in new scene");
                game.Ready=false;
                Reject(()=>e.TickLocks(true,true),"busted");
                Assert(!e.Poll().CanWrite,"paused while unavailable");
                game.Ready=true;
                e.Poll();
                game.Data[4]=null;
                Reject(()=>e.TickLocks(false,true),"missing stat");
                game.Data[4]=5;
                e.Poll();
                game.Data[0]=41;
                Reject(()=>e.Apply(0,777),"stale amount");
                Assert(game.Count==8,"no stale writes");
                game.Exited=true;
                Reject(()=>e.Apply(0,89),"game exit");
                e.TickLocks(false,false);
            }
            var blocked=new Sim();
            using(var e=new LiveEngine(()=>blocked,()=>{throw new IOException();}))
            {
                e.Poll();
                Reject(()=>e.Apply(0,555),"backup failure");
                Reject(()=>e.TickLocks(true,true),"lock backup failure");
                Assert(blocked.Count==0,"no writes if backup fails");
            }
            using(var e=new LiveEngine(()=>null,()=>{})) Assert(!e.Poll().CanWrite,"no game present");
        }
        private static void CheckBackup()
        {
            string root=Path.Combine(Path.GetTempPath(),"PukeyLiveTest-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string path=Path.Combine(root,"GameData.sav");
                var bytes=SampleSave.Create();
                File.WriteAllBytes(path,bytes);
                var storage=new Storage(path,Path.Combine(root,"Backups"),()=>true);
                storage.BeforeLiveEdit();
                int ignored;
                Assert(storage.History(out ignored).Single().Data.Bytes.SequenceEqual(bytes),"offline restore compatible");
                Assert(storage.Load().Bytes.SequenceEqual(bytes),"disk not modified by backup");
                Reject(()=>storage.Manual(storage.Load()),"offline guard still active");
                File.WriteAllBytes(path,new byte[8]);
                Reject(()=>storage.BeforeLiveEdit(),"invalid save");
            }
            finally {Directory.Delete(root,true);}
        }
        public static int Main()
        {
            try
            {
                CheckLocks();
                CheckBackup();
                Console.WriteLine("PASS: {0} live engine checks using synthetic sessions.",tests);
                return 0;
            }
            catch (Exception ex) {Console.Error.WriteLine(ex);return 1;}
        }
    }
}
#endif

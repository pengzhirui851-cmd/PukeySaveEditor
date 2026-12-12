using System;
using System.Diagnostics;
using System.IO;

namespace Pukey
{
    internal interface IMatch : IDisposable
    {
        int Pid {get;}
        bool Exited {get;}
        LiveView Poll(bool allowLookup);
        void Set(LiveView expected, int field, int target);
    }

    internal sealed class LiveEngine : ILiveEngine
    {
        private readonly Func<IMatch> find;
        private readonly Action backup;
        private IMatch game;
        private bool backedUp;
        private int? coinFloor, alcoholHold;
        private LiveView prior;
        private string lockSession;
        private readonly Stopwatch retry=Stopwatch.StartNew();
        private long retryAt;
        private string waiting="等待游戏启动。进入对局后会自动连接。";
        private bool disposed;

        internal LiveEngine(Func<IMatch> connect, Action beforeFirstChange)
        {
            find=connect;
            backup=beforeFirstChange;
        }
        internal static IMatch Connect()
        {
            var games=Process.GetProcessesByName(Match.Target);
            if (games.Length==0) return null;
            if (games.Length!=1)
            {
                foreach(var p in games) p.Dispose();
                throw new InvalidOperationException("检测到多个游戏实例，已停止连接。");
            }
            try { return new Match(games[0]); }
            catch { games[0].Dispose(); throw; }
        }
        public int GamePid { get {return game==null?0:game.Pid;} }
        private void Reset()
        {
            coinFloor=alcoholHold=null;
            lockSession=null;
        }
        private void Disconnect()
        {
            Reset();
            prior=null;
            backedUp=false;
            if(game!=null) game.Dispose();
            game=null;
        }
        public LiveView Poll()
        {
            if(disposed)throw new ObjectDisposedException("LiveEngine");
            if(game!=null && game.Exited) Disconnect();
            if(game==null && retry.ElapsedMilliseconds>=retryAt)
            {
                retryAt=retry.ElapsedMilliseconds+1800;
                waiting="等待游戏启动。进入对局后会自动连接。";
                try { game=find(); }
                catch (InvalidOperationException ex) { waiting=ex.Message; }
                catch (Exception) { waiting="连接不可用。请确认游戏已启动，并使用相同的普通用户权限。"; }
            }
            if(game==null)return new LiveView {Status=waiting};
            try
            {
                LiveView value=game.Poll(true);
                if (!value.CanWrite || (lockSession!=null && value.Session!=lockSession)) Reset();
                prior=value;
                return value;
            }
            catch (IOException)
            {
                prior=null;
                Reset();
                return new LiveView {Status="场景切换中，正在重新读取玩家状态。"};
            }
            catch(Exception) { Disconnect(); throw; }
        }
        private void EnsureBackup()
        {
            if(backedUp) return;
            try { backup(); backedUp=true; }
            catch(Exception)
            {
                Reset();
                throw new IOException("存档备份失败，未写入。请确认存档是 v19 并等待游戏完成保存。");
            }
        }
        private LiveView Recheck()
        {
            if(disposed || game==null || game.Exited || prior==null || !prior.CanWrite || String.IsNullOrEmpty(prior.Session))
                throw new InvalidOperationException("请进入对局后再试。");
            LiveView now=game.Poll(false);
            if(!now.CanWrite || now.Session!=prior.Session || (lockSession!=null && now.Session!=lockSession))
                throw new IOException("对局已变化，已停止锁定。");
            return now;
        }
        public void Apply(int row,int value)
        {
            try
            {
                LiveView now=Recheck();
                if(row<0 || row>=5 || !now.Values[row].HasValue || value<now.Min[row] || value>now.Max[row])
                    throw new ArgumentOutOfRangeException("value","目标数值不在可用范围。");
                if((row==0 && coinFloor.HasValue) || (row==4 && alcoholHold.HasValue))
                    throw new InvalidOperationException("请先关闭该项锁定。");
                if(row==1 && alcoholHold.HasValue && value<=alcoholHold.Value)
                    throw new InvalidOperationException("酒量上限必须高于锁定的醉酒度。");
                if(value==now.Values[row]) return;
                if(prior.Values[row]!=now.Values[row]) throw new IOException("当前值已变化，请重新核对。");
                EnsureBackup();
                game.Set(now,row,value);
            }
            catch { Reset(); throw; }
        }
        public void TickLocks(bool coins,bool alcohol)
        {
            if(!coins && !alcohol) { Reset(); return; }
            try
            {
                LiveView now=Recheck();
                if((coins && !now.Values[0].HasValue) || (alcohol && !now.Values[4].HasValue))
                    throw new IOException("数值暂不可用，锁定已暂停。");
                EnsureBackup();
                lockSession=now.Session;
                if(!coins)coinFloor=null;
                if(!alcohol)alcoholHold=null;
                // A new lock captures the current value. It never uses a text box
                // value or the previous round's target.
                if(coins)
                {
                    int amount=now.Values[0].Value;
                    if(!coinFloor.HasValue || amount>coinFloor.Value)coinFloor=amount;
                    else if(amount<coinFloor.Value)
                    {
                        game.Set(now,0,coinFloor.Value);
                        if(alcohol)now=Recheck();
                    }
                }
                if(alcohol)
                {
                    int current=now.Values[4].Value;
                    if(!alcoholHold.HasValue)alcoholHold=current;
                    if(alcoholHold.Value>now.Max[4]) throw new IOException("酒量上限已变化，已停止锁定。");
                    if(current!=alcoholHold.Value) game.Set(now,4,alcoholHold.Value);
                }
            }
            catch { Reset(); throw; }
        }
        public void Dispose()
        {
            if(!disposed) { disposed=true; Disconnect(); }
        }
    }
}

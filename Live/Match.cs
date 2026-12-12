using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Pukey
{
    // One exact Windows Steam build. There is no path, PID, address, or data
    // parameter exposed by the application. Only the five game stats are editable.
    internal sealed class Match : IMatch
    {
        internal const string Target = "PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping";
        private const string VersionHash = "AAE6CB98BA6A8CC109CA9708174995A997B34C9E2D7AD2C29D2068F2975AE1B7";
        private const int MaxObjects = 0x210000;
        private const int PageSize = 65536;
        private const int Registry = 0x891db00;
        private const int ProgressClass = 0x8b003d0, MatchClass = 0x8afffc8;
        private const int PlayerClass = 0x8afef20, StatusClass = 0x8afe7b8;
        private const int Coins = 0x238, Level = 0x24c, Xp = 0x250;
        private const int Current = 0x124, Limit = 0x12c, Percent = 0x130;
        private const int InvalidFlags = 0x8030 | 0x10000;
        private const int Dead = 0x10200000;
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool ReadProcessMemory(SafeProcessHandle game,long address,byte[] buffer,int length,out IntPtr read);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool WriteProcessMemory(SafeProcessHandle game,long address,byte[] buffer,int length,out IntPtr written);
        private readonly Process game;
        private readonly SafeProcessHandle reader;
        private readonly long image;
        private long pages,progressType,matchType,playerType,statusType;
        private int count;
        private readonly long[] blocks = new long[MaxObjects / PageSize];
        private long progress,match,player,status,rule;
        private int progressId,matchId,playerId,statusId;
        private int coinLimit,alcoholLimit;
        private long lastLookup = -5000;
        private readonly Stopwatch timer=Stopwatch.StartNew();
        private bool disposed;
        public bool Exited { get { return disposed || game.HasExited; } }
        public int Pid { get { return game.Id; } }

        internal Match(Process candidate)
        {
            game=candidate;
            if (!String.Equals(candidate.ProcessName,Target,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("仅支持《酒鬼女神的酒诡》Steam 版。");
            var mod=candidate.MainModule;
            if (mod.ModuleMemorySize!=0x93e0000 ||
                !String.Equals(Path.GetFileName(mod.FileName),Target+".exe",StringComparison.OrdinalIgnoreCase))
                throw Unsupported();
            using (var hash=SHA256.Create())
            using (var exe=File.OpenRead(mod.FileName))
                if (BitConverter.ToString(hash.ComputeHash(exe)).Replace("-","")!=VersionHash) throw Unsupported();
            image=mod.BaseAddress.ToInt64();
            reader=OpenProcess(0x10,false,candidate.Id);
            if (reader.IsInvalid || game.HasExited)
            {
                reader.Dispose();
                throw new IOException("无法读取游戏，请让游戏与修改器使用相同的普通用户权限。");
            }
        }
        private static Exception Unsupported()
        {
            return new InvalidOperationException("版本不匹配，已停用。仅支持 Steam 构建 27263398。");
        }
        private static IOException Changed() { return new IOException("游戏场景或数值已变化，请等待读取后再试。"); }
        private static bool Ptr(long p) { return p>0x100000 && p<0x7fffffff0000 && (p&7)==0; }
        private static int I(byte[] b,int off) { return BitConverter.ToInt32(b,off); }
        private static long P(byte[] b,int off) { return BitConverter.ToInt64(b,off); }
        private bool TryRead(long addr,byte[] bytes)
        {
            IntPtr n;
            return addr>0x100000 && ReadProcessMemory(reader,addr,bytes,bytes.Length,out n) && n.ToInt64()==bytes.Length;
        }
        private byte[] Read(long addr,int length)
        {
            byte[] b=new byte[length];
            if (!TryRead(addr,b)) throw Changed();
            return b;
        }
        private int Number(long addr) { return I(Read(addr,4),0); }
        private long Pointer(long addr) { return P(Read(addr,8),0); }

        private bool RegistryReady()
        {
            if (Exited) return false;
            var table=Read(image+Registry,24);
            pages=P(table,0);
            count=I(table,8);
            int used=I(table,16);
            if (!Ptr(pages) || count<4100 || count>MaxObjects || I(table,12)!=MaxObjects ||
                used<1 || used>blocks.Length || used*PageSize<count) return false;
            var pointers=Read(pages,used*8);
            for (int k=0;k<used;k++)
            {
                blocks[k]=P(pointers,k*8);
                if (!Ptr(blocks[k])) return false;
            }
            progressType=Pointer(image+ProgressClass);
            matchType=Pointer(image+MatchClass);
            statusType=Pointer(image+StatusClass);
            playerType=Pointer(image+PlayerClass);
            return Active(progressType) && Active(matchType) && Active(playerType) && Active(statusType);
        }
        private bool Active(long obj)
        {
            if(!Ptr(obj)) return false;
            var h=new byte[24];
            if(!TryRead(obj,h) || (I(h,8)&InvalidFlags)!=0) return false;
            return InRegistry(obj,I(h,12));
        }
        private bool InRegistry(long obj,int id)
        {
            if(id<0 || id>=count || !Ptr(obj)) return false;
            var item=Read(blocks[id/PageSize]+(id%PageSize)*24L,16);
            return P(item,8)==obj && (I(item,4)&Dead)==0;
        }
        private bool Is(long obj,int id,long cls)
        {
            if (!InRegistry(obj,id)) return false;
            byte[] h=Read(obj,24);
            return I(h,12)==id && (I(h,8)&InvalidFlags)==0 && P(h,16)==cls;
        }
        private bool PlayerIsValid(long unit)
        {
            if (!Active(unit)) return false;
            long cls=Pointer(unit+16);
            if (cls==playerType) return true;
            if (!Active(cls)) return false;
            // Player blueprints derive from ABCS_Drinker_Player. Never select
            // a status just because it happens to be the first in the world.
            int depth=Number(playerType+0x38);
            long bases=Pointer(cls+0x30);
            return depth==4 && Number(cls+0x38)>=depth && Ptr(bases) && Pointer(bases+8*depth)==playerType+0x30;
        }
        private void FindSystems()
        {
            progress=match=player=status=rule=0;
            int progressCount=0,matchCount=0;
            var head=new byte[24];
            for (int start=0;start<count;start+=PageSize)
            {
                int length=Math.Min(PageSize,count-start);
                var rows=Read(blocks[start/PageSize],length*24);
                for (int j=0;j<length;j++)
                {
                    int k=j*24;
                    long obj=P(rows,k+8);
                    if(!Ptr(obj) || (I(rows,k+4)&Dead)!=0 || !TryRead(obj,head) ||
                        I(head,12)!=start+j || (I(head,8)&InvalidFlags)!=0) continue;
                    long cls=P(head,16);
                    if(cls==progressType) { progress=obj; progressId=start+j; progressCount++; }
                    if(cls==matchType) { match=obj; matchId=start+j; matchCount++; }
                }
            }
            lastLookup=timer.ElapsedMilliseconds;
            if(progressCount!=1 || matchCount!=1) {progress=match=0; return;}
            if(!Is(progress,progressId,progressType) || !Is(match,matchId,matchType)) {progress=match=0;return;}
            rule=Pointer(progress+0x2d0);
        }
        private bool SystemsValid()
        {
            return Is(progress,progressId,progressType) && Is(match,matchId,matchType)
                && Ptr(rule) && Pointer(progress+0x2d0)==rule && Active(rule);
        }
        private bool InBattle()
        {
            if (!Ptr(match) || player==0 || status==0 || Pointer(match+0xb0)!=player ||
                Pointer(match+0xb8)==player || !PlayerIsValid(player) || Number(player+12)!=playerId ||
                Pointer(player+0x340)!=status || !Is(status,statusId,statusType)) return false;
            return Pointer(status+0x20)==player && Pointer(status+0xa8)==player
                && Number(status+0x1c8)==playerId;
        }
        private bool BindPlayer()
        {
            player=Pointer(match+0xb0);
            if (!PlayerIsValid(player)) return false;
            playerId=Number(player+12);
            status=Pointer(player+0x340);
            if (!Active(status)) return false;
            statusId=Number(status+12);
            return InBattle();
        }
        private string SessionId()
        {
            return Pid+"-"+progress+"-"+progressId+"-"+match+"-"+matchId+"-"+player+"-"+playerId+"-"+status+"-"+statusId;
        }
        private static LiveView Waiting()
        {
            return new LiveView {Status="游戏已连接，请进入可操作的对局后再修改。"};
        }
        public LiveView Poll(bool allowLookup)
        {
            if(!RegistryReady()) return Waiting();
            if(!SystemsValid())
            {
                if(!allowLookup || timer.ElapsedMilliseconds-lastLookup<1600) return Waiting();
                FindSystems();
                if(!SystemsValid())return Waiting();
            }
            if (!InBattle() && (!allowLookup || !BindPlayer())) return Waiting();
            var stats=Read(progress+Coins,28);
            var round=Read(status+0x120,20);
            var config=Read(rule+0xc4,24);
            coinLimit=I(config,0);
            alcoholLimit=I(config,20);
            if(coinLimit!=999 || alcoholLimit!=99) throw Unsupported();
            int money=I(stats,0), level=I(stats,Level-Coins), xp=I(stats,Xp-Coins);
            int current=I(round,4), max=I(round,12);
            if (money<0 || money>coinLimit || level<1 || level>20 || xp<0 || xp>9999999 ||
                max<1 || max>alcoholLimit || current<0 || current>9999) return Waiting();
            bool busted=round[0]!=0 || current>=max;
            var view=new LiveView {Session=SessionId(), CanWrite=!busted};
            view.Values=new int?[]{money,max,level,xp,current};
            view.Min[1]=current+1;
            view.Max[0]=coinLimit;
            view.Max[1]=alcoholLimit;
            view.Max[4]=max-1;
            view.Status=busted ? "本轮已结算或醉倒，修改和锁定已暂停。" :
                "已连接当前对局     ·     金币上限 999     ·     酒量上限 99";
            return view;
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            if(reader!=null)reader.Dispose();
            game.Dispose();
        }
        // Writes can only be requested by stat index, after re-verifying the
        // game session, ownership, current value and the game's numeric bounds.
        public void Set(LiveView expected, int field, int target)
        {
            if (expected==null || !expected.CanWrite || field<0 || field>=5) throw Changed();
            var now=Poll(false);
            if(!now.CanWrite || now.Session!=expected.Session || now.Values[field]!=expected.Values[field] ||
                !now.Values[field].HasValue || target<now.Min[field] || target>now.Max[field]) throw Changed();
            int original=now.Values[field].Value;
            if (target==original) return;
            bool drink=field==1 || field==4;
            long at;
            switch(field)
            {
                case 0: at=progress+Coins; break;
                case 1: at=status+Limit; break;
                case 2: at=progress+Level; break;
                case 3: at=progress+Xp; break;
                case 4: at=status+Current; break;
                default: throw Changed();
            }
            using(var handle=OpenProcess(0x0028,false,Pid))
            {
                if(handle.IsInvalid) throw new IOException("游戏不允许写入，已停止修改。");
                if(Exited || !SystemsValid() || !InBattle() || Read(status+0x120,1)[0]!=0 || Number(at)!=original)throw Changed();
                if(drink && (Number(status+Limit)!=now.Values[1] || Number(status+Current)!=now.Values[4]))throw Changed();
                IntPtr wrote;
                if(!WriteProcessMemory(handle,at,BitConverter.GetBytes(target),4,out wrote) || wrote.ToInt64()!=4)
                    throw new IOException("未能写入游戏数值，已停止修改。");
                if(Number(at)!=target)throw new IOException("游戏已经更新该数值，请稍后再试。");
                if(drink)
                {
                    int current=field==4 ? target:now.Values[4].Value;
                    int max=field==1 ? target:now.Values[1].Value;
                    if(!InBattle() || Number(status+Limit)!=max || Number(status+Current)!=current)throw Changed();
                    float proportion=(float)current/max;
                    if(!WriteProcessMemory(handle,status+Percent,BitConverter.GetBytes(proportion),4,out wrote) || wrote.ToInt64()!=4)
                        throw new IOException("酒量已改动，进度条未同步。请等待游戏刷新。");
                }
            }
        }
    }
}

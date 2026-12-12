using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Pukey
{
    internal sealed class LiveForm : Window
    {
        internal const int LogicalWidth = 752, LogicalHeight = 633;
        private const int FirstRow = 156, RowHeight = 57, HotId = 0x5040;
        private static readonly string[] Labels = { "金币", "酒量上限", "玩家等级", "累计经验", "当前醉酒度" };
        private readonly ILiveEngine engine;
        private readonly TextBox[] fields = new TextBox[5];
        private readonly ActionButton[] apply = new ActionButton[5], quick = new ActionButton[5];
        private readonly bool[] edited = new bool[5], registered = new bool[3];
        private readonly ActionButton coins, alcohol, stop;
        private readonly Timer timer = new Timer { Interval=95 };
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        private bool holdCoins, holdAlcohol, filling, closed;
        private bool keyConflict;
        private LiveView view = new LiveView { Status="等待读取游戏" };
        private string session, notice = "";
        private Color noticeColor;
        private long lastPoll, noticeUntil, retryKeys;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        internal LiveForm(ILiveEngine engine)
            : base("酒鬼女神的酒诡 · 实时修改器", LogicalWidth, LogicalHeight)
        {
            if (engine==null) throw new ArgumentNullException("engine");
            this.engine = engine;
            for (int i=0; i<5; ++i) AddRow(i);
            coins = AddButton("F6    金币不减",25,461,241,46,delegate { Toggle(0); });
            alcohol = AddButton("F7    锁定当前醉酒度",273,461,241,46,delegate { Toggle(4); });
            stop = AddButton("F8    解除全部锁定",521,461,206,46,StopLocks);
            coins.Name="CoinLock";
            alcohol.Name="AlcoholLock";
            stop.Name="StopLocks";
            Tips.SetToolTip(coins,"使金币不会低于已达到的数量。再次点击关闭。");
            Tips.SetToolTip(alcohol,"保持当前醉酒度。要锁定为零，先在上方填入 0 并点击应用。");
            Tips.SetToolTip(stop,"立即停止两项锁定，不撤回已经生效的修改。");
            var pin = new CheckBox {
                Name="Pin", Text="  窗口置顶", Bounds=Art.Rect(32,522,126,34), FlatStyle=FlatStyle.Flat,
                ForeColor=Art.Text, BackColor=Art.Bg, Cursor=Cursors.Hand, TabIndex=Controls.Count
            };
            pin.CheckedChanged+=delegate { TopMost=pin.Checked; };
            Controls.Add(pin);
            var refresh = AddButton("刷新数值",602,519,125,39,delegate { ReadNow(); },4);
            refresh.Name="Refresh";
            Tips.SetToolTip(refresh,"重新读取游戏，保留同一对局中尚未应用的输入。");
            ActiveControl=refresh;
            RefreshControls();
            Shown+=delegate { ReadNow(); timer.Start(); };
            timer.Tick+=delegate { Tick(); };
            Deactivate+=delegate { ReleaseKeys(); };
        }

        private static string Num(int n) { return n.ToString("N0",CultureInfo.InvariantCulture); }
        private static string Raw(int n) { return n.ToString(CultureInfo.InvariantCulture); }
        private bool Locked(int i) { return (i==0 && holdCoins) || (i==4 && holdAlcohol); }
        private bool Available(int i) { return view.CanWrite && view.Values[i].HasValue && view.Min[i]<=view.Max[i]; }
        private bool Valid(int i, out int n)
        {
            return Int32.TryParse(fields[i].Text,NumberStyles.None,CultureInfo.InvariantCulture,out n)
                && n>=view.Min[i] && n<=view.Max[i];
        }
        private void AddRow(int i)
        {
            int y=FirstRow+i*RowHeight;
            var f = new TextBox {
                Name="Edit"+i, AccessibleName=Labels[i]+"目标值", Font=Art.FontOf(18,true,true),
                TextAlign=HorizontalAlignment.Center, BorderStyle=BorderStyle.None, BackColor=Art.Well,
                ForeColor=Art.Text, MaxLength=10, Bounds=Art.Rect(343,y+16,117,26), TabIndex=Controls.Count
            };
            f.Top=Art.S(y+RowHeight*.5f)-f.Height/2;
            fields[i]=f;
            f.TextChanged+=delegate {
                if (filling) return;
                edited[i]=true;
                SyncRow(i);
                Invalidate();
            };
            f.Enter+=delegate { f.SelectAll(); Invalidate(); };
            f.Leave+=delegate { if (!filling) SyncRow(i); Invalidate(); };
            f.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyCode==Keys.Escape)
                {
                    edited[i]=false;
                    SetText(i,view.Values[i].HasValue?Raw(view.Values[i].Value):"");
                    SyncRow(i); f.SelectAll(); Invalidate();
                    e.SuppressKeyPress=true;
                }
                else if(e.KeyCode==Keys.Enter)
                {
                    if (apply[i].Enabled) apply[i].Focus();
                    e.SuppressKeyPress=true;
                }
            };
            Controls.Add(f);
            quick[i]=AddButton("",489,y+10,116,37,delegate {
                if (Available(i) && !Locked(i)) fields[i].Text=Raw(QuickValue(i));
            },-1,false,true);
            apply[i]=AddButton("应用",618,y+10,86,37,delegate { Write(i); },-1,true);
            quick[i].Name="Preset"+i;
            apply[i].Name="Apply"+i;
            quick[i].AccessibleName="快捷填入"+Labels[i];
            apply[i].AccessibleName="应用"+Labels[i];
            quick[i].BackColor=apply[i].BackColor=Art.Surface;
            Tips.SetToolTip(quick[i],"只填入目标值，点击本行的“应用”后才会修改。");
        }
        private int QuickValue(int i)
        {
            int suggestion = i==0 ? 999 : i==1 ? 99 : i==2 ? 20 : i==3 ? 1934 : 0;
            return Math.Max(view.Min[i],Math.Min(suggestion,view.Max[i]));
        }
        private void SetText(int i,string text)
        {
            if (fields[i].Text==text) return;
            filling=true;
            try { fields[i].Text=text; }
            finally { filling=false; }
        }
        private void SyncRow(int i)
        {
            var f=fields[i];
            bool usable=Available(i) && !Locked(i);
            if (!view.Values[i].HasValue) edited[i]=false;
            f.Enabled=quick[i].Enabled=usable;
            f.Visible=view.Values[i].HasValue;
            if (!edited[i] && (!f.Focused || !usable) && view.Values[i].HasValue)
                SetText(i,Raw(view.Values[i].Value));
            int n;
            bool valid=Valid(i,out n);
            apply[i].Enabled=usable && edited[i] && valid && view.Values[i]!=n;
            f.ForeColor=edited[i] && !valid ? Art.Red : apply[i].Enabled ? Art.Pink : Art.Text;
            quick[i].Text=Num(QuickValue(i));
            string hint=Labels[i]+"可填 "+Num(view.Min[i])+" – "+Num(view.Max[i])+"。按 Esc 撤销本行输入。";
            if (Tips.GetToolTip(f)!=hint) Tips.SetToolTip(f,hint);
        }
        private void RefreshControls()
        {
            for (int i=0;i<5;i++) SyncRow(i);
            coins.Enabled=Available(0);
            alcohol.Enabled=Available(4);
            stop.Enabled=holdCoins||holdAlcohol;
            coins.Primary=holdCoins;
            alcohol.Primary=holdAlcohol;
            coins.Text=holdCoins ? "F6    金币不减  ·  已开启" : "F6    金币不减";
            alcohol.Text=holdAlcohol ? "F7    醉酒度已锁定" : "F7    锁定当前醉酒度";
            coins.AccessibleName=coins.Text;
            alcohol.AccessibleName=alcohol.Text;
            Invalidate();
        }
        private void Notify(string message, Color color)
        {
            notice=message;
            noticeColor=color;
            noticeUntil=clock.ElapsedMilliseconds+5500;
            Invalidate();
        }
        private void ReleaseLocks()
        {
            if (!holdCoins && !holdAlcohol) return;
            holdCoins=holdAlcohol=false;
            try { engine.TickLocks(false,false); } catch (Exception) { }
        }
        private void StopLocks()
        {
            ReleaseLocks();
            RefreshControls();
            Notify("已解除全部锁定。已写入的数值保持不变。",Art.Teal);
        }
        private void Failed(Exception error)
        {
            ReleaseLocks();
            ReleaseKeys();
            view=new LiveView { Status="读取或修改失败，已停止锁定" };
            RefreshControls();
            Notify(error.Message,Art.Red);
        }
        // The form never reuses targets or active locks across sessions.
        private bool ReadNow()
        {
            if (closed) return false;
            try
            {
                LiveView next=engine.Poll();
                bool changed=session!=next.Session;
                if (changed)
                {
                    Array.Clear(edited,0,edited.Length);
                    // Even a focused textbox must not carry a target into a new game.
                    for (int i=0;i<5;i++)
                        SetText(i,next.Values[i].HasValue ? Raw(next.Values[i].Value) : "");
                    noticeUntil=0;
                }
                session=next.Session;
                view=next;
                if (changed || !view.CanWrite || (holdCoins && !Available(0)) || (holdAlcohol && !Available(4)))
                {
                    if (holdCoins || holdAlcohol) Notify("游戏状态已变化，已解除全部锁定。",Art.Gold);
                    ReleaseLocks();
                }
                RefreshControls();
                return !changed;
            }
            catch(Exception error) { Failed(error); return false; }
            finally { lastPoll=clock.ElapsedMilliseconds; }
        }
        private void Write(int i)
        {
            int value;
            if (closed || !apply[i].Enabled || !Valid(i,out value)) return;
            if (!ReadNow() || !apply[i].Enabled || !Valid(i,out value)) return;
            try
            {
                engine.Apply(i,value);
                edited[i]=false;
                if (!ReadNow()) return;
                bool matches=view.Values[i]==value;
                Notify(matches ? Labels[i]+"已更新为 "+Num(value)+"。游戏画面可能在下一次操作时更新。"
                    : "读回的"+Labels[i]+"与目标不一致，请核对当前值。",matches?Art.Teal:Art.Gold);
            }
            catch(Exception error) { Failed(error); }
        }
        private void Toggle(int i)
        {
            if (closed || !ReadNow() || !Available(i)) return;
            if (i==0) holdCoins=!holdCoins;
            else holdAlcohol=!holdAlcohol;
            try
            {
                engine.TickLocks(holdCoins,holdAlcohol);
                edited[i]=false;
                RefreshControls();
                Notify(Locked(i) ? Labels[i]+"已锁定，修改该项前请先解除锁定。" : Labels[i]+"已解除锁定。",Art.Teal);
            }
            catch(Exception error) { Failed(error); }
        }
        private void Tick()
        {
            if (closed) return;
            if (clock.ElapsedMilliseconds-lastPoll>=460) ReadNow();
            UpdateKeys();
            if (!holdCoins && !holdAlcohol) return;
            try { engine.TickLocks(holdCoins,holdAlcohol); }
            catch(Exception error) { Failed(error); }
        }

        // Scoped hotkeys only. Recheck focus on delivery as well as registration.
        private bool HasFocusScope()
        {
#if LIVE_TESTS
            return false;
#else
            if (closed || !IsHandleCreated || !view.CanWrite) return false;
            IntPtr target=GetForegroundWindow();
            if (target==IntPtr.Zero) return false;
            if (target==Handle) return true;
            uint pid;
            GetWindowThreadProcessId(target,out pid);
            return pid>0 && pid==engine.GamePid;
#endif
        }
        private void ReleaseKeys()
        {
            for (int i=0;i<3;i++)
            {
                if (registered[i] && IsHandleCreated) UnregisterHotKey(Handle,HotId+i);
                registered[i]=false;
            }
            retryKeys=0;
        }
        private void UpdateKeys()
        {
            if (!HasFocusScope()) { ReleaseKeys(); return; }
            bool conflict=false;
            for(int i=0;i<3;i++)
            {
                bool needed=i==0?coins.Enabled:i==1?alcohol.Enabled:stop.Enabled;
                if (!needed && registered[i])
                {
                    UnregisterHotKey(Handle,HotId+i);
                    registered[i]=false;
                }
                if (needed && !registered[i] && clock.ElapsedMilliseconds>=retryKeys)
                    registered[i]=RegisterHotKey(Handle,HotId+i,0x4000,(uint)Keys.F6+(uint)i);
                if (needed && !registered[i]) conflict=true;
            }
            if (conflict && clock.ElapsedMilliseconds>=retryKeys) retryKeys=clock.ElapsedMilliseconds+2500;
            if (keyConflict!=conflict) { keyConflict=conflict; Invalidate(); }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x0312)
            {
                int index=m.WParam.ToInt32()-HotId;
                if (index>=0 && index<3 && registered[index] && HasFocusScope())
                {
                    if (index==2) StopLocks(); else Toggle(index==0?0:4);
                }
                return;
            }
            base.WndProc(ref m);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseKeys();
            base.OnHandleDestroyed(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !closed)
            {
                closed=true;
                timer.Dispose();
                ReleaseKeys();
                ReleaseLocks();
                engine.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            Art.Setup(g);
            Art.Header(g,LogicalWidth);
            Art.Words(g,"酒鬼女神的酒诡",26,13,213,45,27,Art.Text,true);
            Art.Words(g,"实时修改器",245,19,150,38,17,Art.Pink,true);
            Art.Dot(g,view.CanWrite?Art.Teal:Art.Gold,35,73,4);
            Art.Words(g,view.Status,46,57,450,31,13,Art.Secondary);
            Art.Box(g,26,117,700,325,13,Art.Surface,Art.Line);
            Art.Words(g,"修改项目",49,117,131,39,13,Art.Muted);
            Art.Words(g,"游戏当前值",186,117,134,39,13,Art.Muted,false,true);
            Art.Words(g,"目标值",334,117,135,39,13,Art.Muted,false,true);
            Art.Words(g,"快捷填入",489,117,116,39,13,Art.Muted,false,true);
            Art.Words(g,"写入游戏",618,117,86,39,13,Art.Muted,false,true);
            using(var line=new Pen(Art.Line))
            {
                for (int i=0;i<5;i++)
                {
                    int top=FirstRow+RowHeight*i;
                    float mid=top+RowHeight*.5f;
                    Color tint=i==4?Art.C("FFA183"):Art.Tints[i];
                    g.DrawLine(line,46,top,706,top);
                    Art.Dot(g,Color.FromArgb(21,tint),66,mid,17);
                    Art.Symbol(g,i==4?1:i,66,mid,tint);
                    Art.Words(g,Labels[i],93,top,103,RowHeight,15,Art.Text,true);
                    Art.Words(g,view.Values[i].HasValue ? Num(view.Values[i].Value) : "—",186,top-1,134,RowHeight,
                        19,Locked(i)?Art.Teal:Art.Secondary,true,true,true);
                    int unused;
                    bool bad=edited[i] && !Valid(i,out unused);
                    Color edge=bad?Art.Red:fields[i].Focused?Art.Purple:apply[i].Enabled?Art.Pink:Art.C("4B405B");
                    Art.Box(g,334,top+10,135,37,8,Art.Well,edge,fields[i].Focused?1.6f:1);
                    if (!view.Values[i].HasValue)
                        Art.Words(g,"—",334,top+10,135,37,14,Art.Muted,false,true);
                }
                g.DrawLine(line,26,568,726,568);
            }
            Art.Words(g,keyConflict?"部分快捷键被占用，可点击上方按钮。":"快捷键仅在游戏或本窗口位于前台时生效。",
                147,520,438,38,13,keyConflict?Art.Gold:Art.Muted,false,true);
            string bottom=clock.ElapsedMilliseconds<noticeUntil?notice:"输入后需点击本行的“应用”。游戏界面可能延迟更新。";
            Color ink=clock.ElapsedMilliseconds<noticeUntil?noticeColor:Art.Secondary;
            for (int i=0;i<5;i++)
            {
                int unused;
                if (edited[i] && Available(i) && !Valid(i,out unused))
                {
                    bottom=Labels[i]+"请输入 "+Num(view.Min[i])+" 到 "+Num(view.Max[i])+" 之间的整数。";
                    ink=Art.Red;
                    break;
                }
            }
            Art.Words(g,bottom,28,574,697,24,13,ink);
            Art.Words(g,"首次应用或锁定前自动备份。游戏可能自动保存。解除锁定不会撤销已生效的数值。",
                28,598,697,24,12.5f,Art.Muted);
        }
    }
}

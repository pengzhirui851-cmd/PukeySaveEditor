using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Pukey
{
    internal sealed class Editor : Window
    {
        private readonly Storage store;
        private SaveData data;
        private readonly TextBox[] edits = new TextBox[4];
        private readonly ActionButton[] presets = new ActionButton[4];
        private readonly ActionButton[,] steps = new ActionButton[4,2];
        private readonly ActionButton save, reset;
        private readonly CheckBox sync;
        private readonly Timer timer = new Timer { Interval=2200 };
        private Plan plan;
        private bool loading, busy, readError;
        private string subtitle="", message="";
        private Color statusColor=Art.Muted;
        private const string Hint = "退出游戏并等待 Steam 云同步完成后再保存。每次写入前会自动备份。";
        private const int RowY = 163, RowH = 65;
        private bool Dirty
        {
            get { return plan!=null && (plan.Changes.Count!=0 || plan.Error!=null); }
        }
        internal Editor(Storage storage) : base("酒鬼女神的酒诡 · 存档修改器",752,623)
        {
            store=storage;
            loading=true;
            for (int i=0;i<4;++i) AddRow(i);
            sync=new CheckBox { Bounds=Art.Rect(31,440,172,32), BackColor=Art.Bg, AutoSize=false,
                FlatStyle=FlatStyle.Flat, ForeColor=Art.Text, Text="  同步永久酒量加成", Cursor=Cursors.Hand,
                TabIndex=Controls.Count, AccessibleName="同步永久酒量加成" };
            sync.FlatAppearance.CheckedBackColor=Art.Pink;
            sync.CheckedChanged+=delegate { Recalculate(); };
            Tips.SetToolTip(sync,"仅在改动酒量上限或等级时生效。按“酒量上限 − 14 − 玩家等级”计算，保存前可核对。");
            Controls.Add(sync);
            var history=AddButton("备份与还原",25,534,148,46,ShowHistory,5);
            history.Name="History";
            var refresh=AddButton("重新读取",179,534,126,46,Reload,4);
            refresh.Name="Refresh";
            Tips.SetToolTip(refresh,"重新读取本地 GameData.sav  (F5)");
            reset=AddButton("撤销输入",435,534,110,46,Undo);
            reset.Name="Reset";
            save=AddButton("保存修改",551,534,176,46,Save,6,true);
            save.Name="Save";
            Tips.SetToolTip(save,"核对修改内容后确认写入  (Ctrl+S)");
            loading=false;
            FormClosing+=delegate(object sender, FormClosingEventArgs e) {
                if (e.CloseReason==CloseReason.UserClosing && Dirty && !Confirm("退出修改器","放弃未保存的修改并退出吗？")) e.Cancel=true;
            };
            timer.Tick+=delegate { CheckGame(); };
            Shown+=delegate { timer.Start(); };
            Read("");
            ActiveControl=history;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
        private void AddRow(int i)
        {
            int top=RowY+RowH*i;
            var edit=new TextBox
            {
                BorderStyle=BorderStyle.None, BackColor=Art.Well, ForeColor=Art.Text,
                Font=Art.FontOf(18,true,true), TextAlign=HorizontalAlignment.Center,
                MaxLength=12, TabIndex=Controls.Count, Name=Plan.Keys[i],
                AccessibleName=Plan.Labels[i]+"目标值", ShortcutsEnabled=true
            };
            edit.Bounds=Art.Rect(422,top+19,100,26);
            edit.Top=Art.S(top+32.5f)-edit.Height/2;
            edit.Enter+=delegate { edit.SelectAll(); Invalidate(); };
            edit.Leave+=delegate { Invalidate(); };
            edit.TextChanged+=delegate { Recalculate(); };
            edit.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Up || e.KeyCode==Keys.Down)
                {
                    Step(i,e.KeyCode==Keys.Up ? 1 : -1);
                    e.SuppressKeyPress=true;
                }
                if (e.KeyCode==Keys.Enter)
                {
                    SelectNextControl(edit,true,true,true,true);
                    e.SuppressKeyPress=true;
                }
            };
            edits[i]=edit;
            Controls.Add(edit);
            Tips.SetToolTip(edit,Plan.Labels[i]+"可填 " + Plan.Num(Plan.Low[i]) + " – " +
                Plan.Num(Plan.High[i]) + "，也可用上下方向键调整。");
            steps[i,0]=AddButton("",388,top+16,32,33,delegate { Step(i,-1); },7,false,true);
            steps[i,1]=AddButton("",524,top+16,32,33,delegate { Step(i,1); },8,false,true);
            for (int j=0;j<2;++j)
            {
                steps[i,j].BackColor=Art.Well;
                steps[i,j].AccessibleName=(j==0?"减少":"增加")+Plan.Labels[i];
                steps[i,j].TabStop=false;
            }
            presets[i]=AddButton(Plan.Shortcuts[i],593,top+14,110,37,delegate { Quick(i); },-1,false,true);
            presets[i].BackColor=Art.Surface;
            presets[i].Name="Preset"+i;
            presets[i].AccessibleName=Plan.Labels[i]+"填入"+Plan.Shortcuts[i];
            Tips.SetToolTip(presets[i],i==3 ? "按目标等级填入估算的起始经验。可继续手动调整。" :
                "填入 " + Plan.Shortcuts[i] + "，仍需点击保存修改。");
        }
        private void Quick(int i)
        {
            int level;
            if (i<3) edits[i].Text=new[]{"9999","99","20"}[i];
            else if (Plan.Valid(2,edits[2].Text,out level)) edits[3].Text=Plan.Suggest(level).ToString();
            else edits[2].Focus();
        }
        private void Step(int i,int delta)
        {
            if (data==null) return;
            int n;
            if (!Plan.Valid(i,edits[i].Text,out n)) n=data.Read(Plan.Keys[i]);
            edits[i].Text=Math.Max(Plan.Low[i],Math.Min((long)Plan.High[i],(long)n+delta)).ToString();
        }
        private void CheckGame()
        {
            bool was=busy;
            try { busy=Storage.GameRunning(); }
            catch { busy=true; }
            if (busy!=was)
            {
                if (!busy && data!=null)
                {
                    message="游戏已退出。请等云同步完成后重新读取，再保存。";
                    statusColor=Art.Gold;
                }
                StateChanged();
            }
        }
        private void StateChanged()
        {
            save.Enabled=Dirty && plan.Error==null && !busy;
            save.Text=save.Enabled ? "保存修改  ·  " + plan.Changes.Count : "保存修改";
            reset.Enabled=Dirty || sync.Checked;
            Invalidate();
        }
        private void Recalculate()
        {
            if (loading) return;
            plan=data==null ? null : new Plan(data,edits.Select(t=>t.Text).ToArray(),sync.Checked);
            for(int i=0;i<4;i++)
            {
                bool changed=plan!=null && plan.Changes.ContainsKey(Plan.Keys[i]);
                edits[i].ForeColor=plan!=null && plan.Invalid[i]? Art.Red : changed?Art.Pink:Art.Text;
            }
            if (data!=null) { message=Hint; statusColor=Art.Muted; }
            StateChanged();
        }
        private void Fill()
        {
            loading=true;
            for(int i=0;i<4;i++)
            {
                edits[i].Enabled=presets[i].Enabled=steps[i,0].Enabled=steps[i,1].Enabled=data!=null;
                edits[i].Text=data==null ? "" : data.Read(Plan.Keys[i]).ToString(CultureInfo.InvariantCulture);
            }
            sync.Checked=false;
            sync.Visible=data!=null;
            loading=false;
            Recalculate();
        }
        private void Read(string success)
        {
            readError=false;
            try
            {
                data=store.Load();
                subtitle="存档已读取     ·     GameData.sav     ·     " +
                    File.GetLastWriteTime(store.FileName).ToString("MM 月 dd 日  HH:mm") +
                    (data.Searching?"     ·     探索中":"");
            }
            catch(Exception ex)
            {
                data=null;
                readError=true;
                subtitle="未读取存档     ·     GameData.sav";
                message=File.Exists(store.FileName)?ex.Message:"未找到本地存档。请在游戏中存档并退出，然后点“重新读取”。";
                statusColor=Art.Red;
            }
            Fill();
            if (data!=null && success.Length>0) { message=success; statusColor=Art.Teal; }
            CheckGame();
            Invalidate();
        }
        private void Reload()
        {
            if (Dirty && !Confirm("重新读取","重新读取会清除尚未保存的输入。继续吗？")) return;
            Read("已重新读取本地存档。保存前请确认 Steam 已完成云同步。");
        }
        private void Undo() { Fill(); }
        private void ShowHistory()
        {
            try
            {
                using (var h=new HistoryWindow(store,data,Dirty))
                    if (h.ShowDialog(this)==DialogResult.OK) Read("已还原所选存档，文件校验通过。");
            }
            catch(Exception ex) { Alert(ex); }
        }
        private void Save()
        {
            if (!save.Enabled || data==null || !Dirty || plan.Error!=null) return;
            string info=plan.Summary;
            if (plan.Adjusted) info+="\r\n永久酒量加成按新上限与等级推算。\r\n";
            else if (plan.RelatedEdit && !sync.Checked) info+="\r\n未同步永久加成。游戏可能重算酒量上限。\r\n";
            if (plan.Changes.ContainsKey("PlayerLevel") || plan.Changes.ContainsKey("TotalXP"))
                info+="\r\n"+plan.LevelHint+"\r\n游戏读档时可能重新计算等级相关数值。\r\n";
            info+="\r\n请确认游戏已退出且 Steam 云同步已完成。\r\n将先备份原存档，再写入上述修改。继续吗？";
            if (!Confirm("核对修改",info)) return;
            try
            {
                store.Apply(data,plan.Changes);
                Read("保存成功，已校验并备份原存档。现在可以重新启动游戏。");
            }
            catch(Exception ex)
            {
                message="保存遇到问题。请重新读取并检查备份。";
                statusColor=Art.Red;
                Invalidate();
                Alert(ex);
            }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData==(Keys.Control|Keys.S)) { Save(); return true; }
            if (keyData==Keys.F5) { Reload(); return true; }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g=e.Graphics;
            Art.Setup(g);
            Art.Header(g,752);
            Art.Words(g,"酒鬼女神的酒诡",26,13,213,45,27,Art.Text,true);
            Art.Words(g,"存档修改器",245,19,150,38,17,Art.Pink,true);
            Art.Dot(g,busy ? Art.Gold : readError?Art.Red:Art.Teal,35,73,4);
            Art.Words(g,busy?"游戏正在运行     ·     暂停写入":subtitle,46,57,465,31,13,Art.Secondary);

            Art.Box(g,26,121,700,303,13,Art.Surface,Art.Line);
            Art.Words(g,"修改项目",49,121,133,42,13,Art.Muted);
            Art.Words(g,"当前值",204,121,136,42,13,Art.Muted,false,true);
            Art.Words(g,"修改为",385,121,174,42,13,Art.Muted,false,true);
            Art.Words(g,"快捷填入",593,121,110,42,13,Art.Muted,false,true);
            using(var line=new Pen(Art.Line))
            {
                for(int i=0;i<4;i++)
                {
                    int top=RowY+i*RowH;
                    float mid=top+32.5f;
                    bool changed=plan!=null&&plan.Changes.ContainsKey(Plan.Keys[i]);
                    bool invalid=plan!=null&&plan.Invalid[i];
                    bool focused=edits[i].Focused;
                    Color color=Art.Tints[i];
                    g.DrawLine(line,46,top,706,top);
                    Art.Dot(g,Color.FromArgb(21,color),66,mid,18);
                    Art.Symbol(g,i,66,mid,color);
                    Art.Words(g,Plan.Labels[i],93,top,117,RowH,16,Art.Text,true);
                    Art.Words(g,data==null?"—":Plan.Num(data.Read(Plan.Keys[i])),204,top-1,136,RowH,
                        19,changed ? Art.Muted : Art.Secondary,true,true,true);
                    using(var arrow=Art.Stroke(changed?Art.Pink:Art.C("736883"),1.6f))
                    {
                        g.DrawLine(arrow,340,mid,354,mid);
                        g.DrawLines(arrow,new[]{new PointF(349,mid-5),new PointF(354,mid),new PointF(349,mid+5)});
                    }
                    Art.Box(g,385,top+12,174,41,8,Art.Well,
                        invalid?Art.Red:focused?Art.Purple:changed?Art.Pink:Art.C("4B405B"),focused?1.7f:1);
                }
                g.DrawLine(line,26,517,726,517);
            }
            if (plan!=null)
            {
                Art.Words(g,plan.BonusHint,211,439,503,34,13,plan.Adjusted?Art.Pink:Art.Secondary);
                Art.Star(g,plan.Mismatch?Art.Gold:Art.Purple,38,489,7);
                Art.Words(g,plan.LevelHint,56,472,660,34,13,plan.Mismatch?Art.Gold:Art.Muted);
            }
            else Art.Words(g,"仅支持此游戏的 Windows 本地存档，版本 19。",30,472,685,34,13,Art.Muted);
            string warning=plan==null ? null : plan.Error;
            if(busy) warning="请先退出游戏，再等待 Steam 云同步完成。";
            Art.Words(g,warning??message,26,584,701,29,12.5f,warning==null?statusColor:Art.Gold);
        }
    }

    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (Graphics g=Graphics.FromHwnd(IntPtr.Zero))
                Art.Scale=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-60)/623f,
                    (Screen.PrimaryScreen.WorkingArea.Width-24)/752f));
            var store=new Storage(Storage.DefaultFile,Storage.DefaultFolder,Storage.GameRunning);
            Application.Run(new Editor(store));
        }
    }
}

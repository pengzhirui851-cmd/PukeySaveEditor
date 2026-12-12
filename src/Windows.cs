using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Pukey
{
    internal class Window : Form
    {
        protected readonly ToolTip Tips = new ToolTip { InitialDelay=320, AutoPopDelay=12000, ReshowDelay=50 };
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attr, ref int value, int length);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int value=1;
            try { DwmSetWindowAttribute(Handle,20,ref value,4); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        internal Window(string title, int w, int h)
        {
            Text=title;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=false;
            ClientSize=new Size(Art.S(w),Art.S(h));
            BackColor=Art.Bg;
            ForeColor=Art.Text;
            Font=Art.FontOf(14);
            DoubleBuffered=true;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            KeyPreview=true;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Tips.Dispose();
            base.Dispose(disposing);
        }
        protected ActionButton AddButton(string text, int x, int y, int width, int height, Action click,
            int symbol = -1, bool primary = false, bool quiet = false)
        {
            var b = new ActionButton
            {
                Bounds=Art.Rect(x,y,width,height), Text=text, AccessibleName=text,
                Primary=primary, Quiet=quiet, Symbol=symbol, TabIndex=Controls.Count
            };
            b.Click += delegate { click(); };
            Controls.Add(b);
            return b;
        }
#if FORM_TESTS
        internal Func<string,string,bool> OnReview;
#endif
        protected bool Confirm(string title, string message)
        {
#if FORM_TESTS
            if (OnReview==null) throw new Exception("Unexpected prompt: " + title);
            return OnReview(title, message);
#else
            return MessageBox.Show(this,message,title,MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
#endif
        }
        protected void Alert(Exception ex)
        {
#if FORM_TESTS
            throw new InvalidOperationException("Unexpected UI alert",ex);
#else
            MessageBox.Show(this,ex.Message,"请检查存档",MessageBoxButtons.OK,MessageBoxIcon.Warning);
#endif
        }
    }

    internal sealed class HistoryWindow : Window
    {
        private readonly Storage store;
        private readonly SaveData original;
        private readonly ListBox list;
        private readonly ActionButton restore;
        private readonly bool pending;
        private int skipped;
        private string message = "";

        internal HistoryWindow(Storage storage, SaveData current, bool draft) : base("备份与还原",686,426)
        {
            store=storage;
            original=current;
            pending=draft;
            MinimizeBox=false;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            list=new ListBox
            {
                Bounds=Art.Rect(24,85,638,210), BackColor=Art.Surface, ForeColor=Art.Text,
                BorderStyle=BorderStyle.None, DrawMode=DrawMode.OwnerDrawFixed,
                IntegralHeight=false, ItemHeight=Art.S(42), AccessibleName="选择备份"
            };
            list.DrawItem+=DrawBackup;
            list.SelectedIndexChanged+=delegate { restore.Enabled=list.SelectedItem!=null; };
            Controls.Add(list);
            var manual=AddButton("备份当前存档",22,353,138,44,Backup);
            manual.Enabled=original!=null;
            Tips.SetToolTip(manual,"备份磁盘中的原文件，不包含尚未保存的更改。");
            AddButton("打开备份目录",166,353,132,44,OpenFolder);
            AddButton("返回",443,353,82,44,Close);
            restore=AddButton("还原所选",532,353,132,44,Restore,-1,true);
            restore.Name="Restore";
            RefreshItems();
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData==Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        private void DrawBackup(object sender, DrawItemEventArgs e)
        {
            if (e.Index<0) return;
            Graphics g=e.Graphics;
            var state=g.Save();
            bool selected=(e.State & DrawItemState.Selected)!=0;
            using (var brush=new SolidBrush(selected?Art.C("4C3450"):Art.Surface))
                g.FillRectangle(brush,e.Bounds);
            g.TranslateTransform(e.Bounds.X,e.Bounds.Y);
            Art.Setup(g);
            Snapshot b=(Snapshot)list.Items[e.Index];
            Art.Words(g,b.When,10,0,168,42,14,Art.Text,false,false,true);
            Art.Words(g,b.Label,180,0,62,42,13,selected?Art.Pink:Art.Purple);
            for (int i=0;i<4;++i)
                Art.Words(g,Plan.Num(b.Data.Read(Plan.Keys[i])),247+91*i,0,91,42,15,Art.Text,true,true,true);
            g.Restore(state);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g=e.Graphics;
            Art.Setup(g);
            Art.Words(g,"备份与还原",21,9,300,44,21,Art.Text,true);
            Art.Words(g,"每次还原都会恢复整份存档。",407,13,265,38,13,Art.Secondary);
            Art.Box(g,23,54,640,243,8,Art.Surface,Art.Line);
            Art.Words(g,"备份时间",34,54,140,30,12.5f,Art.Secondary);
            Art.Words(g,"来源",204,54,65,30,12.5f,Art.Secondary);
            for (int i=0;i<4;++i)
                Art.Words(g,Plan.Labels[i],271+i*91,54,91,30,12.5f,Art.Secondary,false,true);
            if (list.Items.Count==0) Art.Words(g,"暂无备份，保存修改时会自动创建。",24,85,638,210,15,Art.Muted,false,true);
            Art.Words(g,message,23,305,640,36,13,skipped>0?Art.Gold:Art.Teal);
        }
        private void RefreshItems()
        {
            var backups=store.History(out skipped);
            list.Items.Clear();
            foreach (var b in backups) list.Items.Add(b);
            list.Visible=list.Items.Count>0;
            if (list.Items.Count>0) list.SelectedIndex=0;
            restore.Enabled=list.SelectedItem!=null;
            message=skipped>0 ? "有 " + skipped + " 份备份未通过校验，已跳过。" :
                "只显示通过校验的备份。手动备份不包含未保存的修改。";
            Invalidate();
        }
        private void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(store.Folder);
                Process.Start(new ProcessStartInfo(store.Folder) {UseShellExecute=true});
            }
            catch(Exception ex) { Alert(ex); }
        }
        private void Backup()
        {
            try
            {
                store.Manual(original);
                RefreshItems();
                message="已备份当前存档并完成校验。";
                Invalidate();
            }
            catch(Exception ex) { Alert(ex); }
        }
        private void Restore()
        {
            var backup=list.SelectedItem as Snapshot;
            if (backup==null) return;
            string detail="要还原这份完整存档吗？\r\n\r\n" + backup + "\r\n\r\n" +
                (original==null ? "仅在本地存档缺失时可直接还原。" : "当前进度会先自动备份，再用所选存档替换。") +
                (pending ? "\r\n尚未保存的输入会被清除。" : "");
            if (!Confirm("确认还原",detail)) return;
            try { store.Restore(original,backup); DialogResult=DialogResult.OK; Close(); }
            catch(Exception ex) { Alert(ex); }
        }
    }
}

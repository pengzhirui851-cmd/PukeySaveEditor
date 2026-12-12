using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Pukey
{
    internal static class FormTests
    {
        private static int count;
        private static void Check(bool ok,string what)
        {
            if (!ok) throw new Exception("FAILED " + what);
            ++count;
        }
        private static void Render(Form w,string name)
        {
            Application.DoEvents();
            using(var bmp=new Bitmap(w.Width,w.Height))
            {
                w.DrawToBitmap(bmp,new Rectangle(0,0,w.Width,w.Height));
                bmp.Save(@"build\"+name+".png",ImageFormat.Png);
            }
        }
        private static void Hidden(Form w)
        {
            w.StartPosition=FormStartPosition.Manual;
            w.Location=new Point(-12000,-12000);
            w.ShowInTaskbar=false;
            w.Opacity=0;
            w.Show();
            Application.DoEvents();
        }
        private static void TestPlan(SaveData fixture)
        {
            string[] inputs={"9999","99","20","1372"};
            Plan p=new Plan(fixture,inputs,true);
            Check(!p.Mismatch && p.Error==null,"plan OK");
            Check(p.Changes[Plan.Bonus]==65,"derived bonus");
            Check(!new Plan(fixture,inputs,false).Changes.ContainsKey(Plan.Bonus),"no implicit bonus");
            inputs[3]="318";
            Check(new Plan(fixture,inputs,true).Mismatch,"XP warning");
            inputs[2]="21";
            Check(new Plan(fixture,inputs,false).Invalid[2],"out of range level");
            inputs[2]="8";
            inputs[1]="0";
            Check(new Plan(fixture,inputs,false).Invalid[1],"zero max");
            inputs[1]="27";
            foreach(string bad in new[]{"","1e3","123.4","-1","999999999999","3 4","10000000"})
            {
                inputs[0]=bad;
                Check(new Plan(fixture,inputs,false).Invalid[0],"bad coins "+bad);
            }
            inputs[0]="0";
            Check(new Plan(fixture,inputs,false).Error==null,"zero coins");
        }
        [STAThread]
        public static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            byte[] fixture=SampleSave.Create();
            string dir=Path.Combine(Path.GetTempPath(),"PukeyForms-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file=Path.Combine(dir,"GameData.sav");
                File.WriteAllBytes(file,fixture);
                File.SetLastWriteTime(file, new DateTime(2026,1,1,12,0,0));
                var storage=new Storage(file,Path.Combine(dir,"Backups"),()=>false);
                SaveData data=storage.Load();
                TestPlan(data);
                foreach(float scale in new[]{1f,1.25f,1.5f})
                {
                    Art.Scale=scale;
                    string id=((int)(scale*100)).ToString();
                    using(var form=new Editor(storage))
                    {
                        Hidden(form);
                        var save=(Button)form.Controls["Save"];
                        Check(!save.Enabled,"no blank commit");
                        Render(form,"base"+id);
                        foreach (int i in Enumerable.Range(0,4))
                        {
                            var edit=(TextBox)form.Controls[Plan.Keys[i]];
                            Check(edit.Text==data.Read(Plan.Keys[i]).ToString(),"initial value");
                            ((Button)form.Controls["Preset"+i]).PerformClick();
                            Check(edit.Text==new[]{"9999","99","20","1372"}[i],"preset "+i);
                        }
                        form.Controls.OfType<CheckBox>().Single().Checked=true;
                        Render(form,"filled"+id);
                        ((TextBox)form.Controls["Coins"]).Text="-2";
                        Check(!save.Enabled,"invalid save disabled");
                        ((Button)form.Controls["Reset"]).PerformClick();
                        Check(!save.Enabled,"reset");
                        ((TextBox)form.Controls["Coins"]).Text=data.Read("Coins")==512?"513":"512";
                        Check(save.Enabled,"save enabled");
                        ((Button)form.Controls["Reset"]).PerformClick();
                        ((Button)form.Controls["Refresh"]).PerformClick();
                        Check(storage.Load().Bytes.SequenceEqual(fixture),"input cannot write");
                    }
                }
                Art.Scale=1.25f;
                using(var h=new HistoryWindow(storage,data,false)) { Hidden(h); Render(h,"empty"); }
                int skipped;
                int before=data.Read("Coins");
                int after=before==915?911:915;
                using(var f=new Editor(storage))
                {
                    Hidden(f);
                    bool consent=false;
                    f.OnReview=(title,body)=>{
                        Check(title=="核对修改" && body.Contains("金币") &&
                            body.Contains(Plan.Num(before)) && body.Contains(Plan.Num(after)) &&
                            !body.Contains("加成"),"review changed field only");
                        return consent;
                    };
                    ((TextBox)f.Controls["Coins"]).Text=after.ToString();
                    ((Button)f.Controls["Save"]).PerformClick();
                    Check(storage.History(out skipped).Count==0 && storage.Load().Bytes.SequenceEqual(fixture),
                        "declined save keeps original and creates no backup");
                    consent=true;
                    ((Button)f.Controls["Save"]).PerformClick();
                    Check(!f.Controls["Save"].Enabled && storage.Load().Read("Coins")==after,"confirmed save");
                    Check(storage.History(out skipped).Single().Data.Bytes.SequenceEqual(fixture),"verified backup");
                }
                using(var h=new HistoryWindow(storage,storage.Load(),false))
                {
                    Hidden(h);
                    bool consent=false;
                    h.OnReview=(title,body)=>{
                        Check(title=="确认还原" && body.Contains("还原") && body.Contains("修改前"),"restore preview");
                        return consent;
                    };
                    ((Button)h.Controls["Restore"]).PerformClick();
                    Check(storage.Load().Read("Coins")==after,"declined restore");
                    consent=true;
                    ((Button)h.Controls["Restore"]).PerformClick();
                    Check(storage.Load().Bytes.SequenceEqual(fixture),"confirmed exact restoration");
                }
                Check(storage.History(out skipped).Count==2,"undo available after restoration");
                storage.Manual(data);
                storage.Apply(data,new Dictionary<string,int>{{"Coins", data.Read("Coins")==9999?8888:9999}});
                storage.Manual(storage.Load());
                using(var h=new HistoryWindow(storage,storage.Load(),false)) { Hidden(h); Render(h,"history"); }
                File.Delete(file);
                using(var f=new Editor(storage)) { Hidden(f); Check(!f.Controls["Save"].Enabled,"missing"); Render(f,"missing"); }
                Check(fixture.SequenceEqual(SampleSave.Create()),"synthetic fixture unchanged");
                Console.WriteLine("PASS " + count + " plan and UI checks.");
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { Directory.Delete(dir,true); }
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Pukey
{
    internal static class IconMaker
    {
        public static void Main()
        {
            int[] sizes={16,24,32,48,64,128,256};
            using(var output=new BinaryWriter(File.Create(@"build\Pukey.ico")))
            using(var pictures=new MemoryStream())
            {
                output.Write((short)0);
                output.Write((short)1);
                output.Write((short)sizes.Length);
                foreach(int px in sizes)
                using(var bitmap=new Bitmap(px,px))
                using(var g=Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.ScaleTransform(px/32f,px/32f);
                    Art.Box(g,1,1,30,30,8,Art.C("38213F"),Art.C("F390BE"),1.35f);
                    g.TranslateTransform(16,16);
                    Art.Cocktail(g,Art.Text,Art.Pink);
                    Art.Star(g,Art.Gold,-7,-10,3.6f);
                    Art.Star(g,Art.Teal,8,6,3);
                    int start=(int)pictures.Position;
                    bitmap.Save(pictures,ImageFormat.Png);
                    output.Write((byte)(px%256)); output.Write((byte)(px%256));
                    output.Write((short)0); output.Write((short)1); output.Write((short)32);
                    output.Write((int)pictures.Position-start);
                    output.Write(6+16*sizes.Length+start);
                }
                output.Write(pictures.ToArray());
            }
        }
    }
}

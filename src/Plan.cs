using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Pukey
{
    internal sealed class Plan
    {
        internal static readonly string[] Keys = { "Coins", "AlcoholMax", "PlayerLevel", "TotalXP" };
        internal static readonly string[] Labels = { "金币", "酒量上限", "玩家等级", "累计经验" };
        internal static readonly int[] Low = { 0, 1, 1, 0 };
        internal static readonly int[] High = { 9999999, 999, 20, 99999 };
        internal static readonly string[] Shortcuts = { "9,999", "99", "20", "按等级估算" };
        internal const string Bonus = "PersistentAlcoholMaxBonus";
        // Cumulative values of the first numeric series in DT_PlayerLevelStatus
        // (Steam build 27263398). The interpretation as XP is an estimate.
        private static readonly int[] EstimatedXp = {
            0,30,63,100,141,186,236,290,349,413,482,557,637,723,815,913,1018,1129,1247,1372
        };
        internal readonly Dictionary<string, int> Changes = new Dictionary<string, int>();
        internal readonly int[] Values = new int[4];
        internal readonly bool[] Invalid = new bool[4];
        internal string Error, LevelHint, BonusHint;
        internal bool Mismatch;
        internal bool RelatedEdit;
        internal bool Adjusted;
        internal string Summary;

        internal static string Signed(int n) { return n > 0 ? "+" + n : n.ToString(); }
        internal static int Suggest(int level) { return EstimatedXp[level - 1]; }
        internal static string Num(int n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
        internal static bool Valid(int i, string s, out int n)
        {
            return Int32.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                && n >= Low[i] && n <= High[i];
        }

        internal Plan(SaveData data, string[] input, bool sync)
        {
            var review = new StringBuilder();
            for (int i = 0; i < Keys.Length; i++)
            {
                int old = data.Read(Keys[i]);
                if (!Valid(i, input[i], out Values[i]))
                {
                    if (input[i] == old.ToString(CultureInfo.InvariantCulture)) continue;
                    Invalid[i] = true;
                    if (Error == null) Error = Labels[i] + "请输入 " + Num(Low[i]) + " 到 " + Num(High[i]) + " 之间的整数。";
                }
                else if (Values[i] != old)
                {
                    Changes.Add(Keys[i], Values[i]);
                    review.AppendLine(Labels[i] + "       " + Num(old) + "   →   " + Num(Values[i]));
                }
            }
            int bonus = data.Read(Bonus);
            BonusHint = "永久加成 " + Signed(bonus) + "，保持原值";
            LevelHint = "等级和经验可单独修改。";
            if (Error != null) return;
            int level = Values[2];
            if (level >= 1 && level <= 20)
            {
                int min = Suggest(level);
                int max = level == 20 ? Int32.MaxValue : Suggest(level + 1) - 1;
                Mismatch = Values[3] < min || Values[3] > max;
                LevelHint = "Lv. " + level + "   的累计经验估计为 " + Num(min) +
                    (level == 20 ? " 及以上" : " – " + Num(max)) +
                    (Mismatch ? "，与填入值可能不匹配。" : "，仅供参考。");
            }
            RelatedEdit = Changes.ContainsKey("AlcoholMax") || Changes.ContainsKey("PlayerLevel");
            if (RelatedEdit)
            {
                int target = Values[1] - 14 - level;
                if (sync && target != bonus)
                {
                    Changes.Add(Bonus, target);
                    Adjusted = true;
                    BonusHint = "永久加成 " + Signed(bonus) + "   →   " + Signed(target) + "，按新上限和等级推算";
                    review.AppendLine("永久酒量加成       " + Signed(bonus) + "   →   " + Signed(target));
                }
                else if (target != bonus) BonusHint = "保留原加成 " + Signed(bonus) + "，游戏可能重算酒量上限";
                else BonusHint = "永久加成 " + Signed(bonus) + "，无需调整";
            }
            else if (sync) BonusHint = "修改酒量上限或等级时，将一并调整永久加成";
            Summary = review.ToString();
        }
    }
}

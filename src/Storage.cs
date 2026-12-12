using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Pukey
{
    internal sealed class Snapshot
    {
        internal readonly string Path, Label, When;
        internal readonly SaveData Data;

        internal Snapshot(string path, SaveData data, DateTime time, string tag)
        {
            Path = path;
            Data = data;
            Label = tag == "undo" ? "还原前" : tag == "manual" ? "手动" : "修改前";
            When = time.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture);
        }
        public override string ToString()
        {
            return When + "     " + Label + "     金币 " + Data.Read("Coins") +
                "     酒量 " + Data.Read("AlcoholMax") + "     Lv. " + Data.Read("PlayerLevel") +
                "     经验 " + Data.Read("TotalXP");
        }
    }

    internal sealed class Storage
    {
        internal const string Game = "PUKEY_GODDESS_SHOT_TRICK";
        internal const string DatePattern = "yyyyMMdd-HHmmss-fff";
        private const int Limit = 8 * 1024 * 1024;
        internal readonly string FileName, Folder;
        private readonly Func<bool> busy;
        internal static string DefaultFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "AllianceArts", Game, "GameData.sav");
            }
        }
        internal static string DefaultFolder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PukeySaveEditor", "Backups");
            }
        }
        internal Storage(string file, string dir, Func<bool> gameRunning)
        {
            FileName = Path.GetFullPath(file);
            Folder = Path.GetFullPath(dir);
            busy = gameRunning;
        }
        internal static bool GameRunning()
        {
            foreach (string name in new[] { Game, Game + "-Win64-Shipping" })
            {
                Process[] found = Process.GetProcessesByName(name);
                foreach (Process proc in found) proc.Dispose();
                if (found.Length != 0) return true;
            }
            return false;
        }
        internal bool IsBusy { get { return busy(); } }
        private void EnsureIdle()
        {
            if (IsBusy) throw new IOException("游戏正在运行。请退出游戏，等 Steam 云同步完成后重新读取。");
        }
        private static void GuardPath(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("该文件是链接。请检查存档位置。");
        }
        private static byte[] ReadBytes(FileStream stream)
        {
            if (stream.Length > Limit) throw new InvalidDataException("文件太大，请确认这是游戏存档。");
            byte[] result = new byte[(int)stream.Length];
            int pos = 0;
            while (pos < result.Length)
            {
                int n = stream.Read(result, pos, result.Length - pos);
                if (n == 0) throw new EndOfStreamException("读取未完成，请重新读取。");
                pos += n;
            }
            return result;
        }
        internal static byte[] ReadBytes(string path)
        {
            GuardPath(path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return ReadBytes(stream);
        }
        internal SaveData Load() { return SaveData.Parse(ReadBytes(FileName)); }
        private static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
        private static void WriteNew(string path, byte[] data)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            if (!ReadBytes(path).SequenceEqual(data))
                throw new IOException("写入后校验失败，请检查磁盘空间和文件权限。");
        }
        private string Backup(byte[] data, string tag)
        {
            Directory.CreateDirectory(Folder);
            string name = DateTime.Now.ToString(DatePattern, CultureInfo.InvariantCulture)
                + "_" + tag + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + Digest(data) + ".sav";
            string path = Path.Combine(Folder, name);
            WriteNew(path, data);
            return path;
        }
        private Snapshot OpenBackup(string path)
        {
            string[] pieces = Path.GetFileNameWithoutExtension(path).Split('_');
            DateTime time;
            if (!String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Folder, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetExtension(path), ".sav", StringComparison.OrdinalIgnoreCase) ||
                pieces.Length != 4 ||
                !DateTime.TryParseExact(pieces[0], DatePattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out time) ||
                !(pieces[1] == "manual" || pieces[1] == "auto" || pieces[1] == "undo"))
                throw new InvalidDataException("无法识别此备份的名称。");
            byte[] bytes = ReadBytes(path);
            if (Digest(bytes) != pieces[3]) throw new InvalidDataException("该备份内容已改变，校验失败。");
            return new Snapshot(path, SaveData.Parse(bytes), time, pieces[1]);
        }
        internal List<Snapshot> History(out int skipped)
        {
            skipped = 0;
            var result = new List<Snapshot>();
            if (Directory.Exists(Folder))
            {
                foreach (string path in Directory.GetFiles(Folder, "*.sav").OrderByDescending(x => x, StringComparer.Ordinal))
                {
                    try { result.Add(OpenBackup(path)); }
                    catch (Exception) { skipped++; }
                }
            }
            return result;
        }
        private static void CheckUnchanged(byte[] expected, byte[] actual)
        {
            if (expected == null || !actual.SequenceEqual(expected))
                throw new IOException("存档已更新。请重新读取，核对数值后再操作。");
        }
        internal void Manual(SaveData expected)
        {
            EnsureIdle();
            var now = Load();
            CheckUnchanged(expected.Bytes, now.Bytes);
            Backup(now.Bytes, "manual");
        }
#if LIVE_EDITOR
        // While the game is running the live edition may only copy the on-disk
        // save to a new backup. The offline editor can restore it after exit.
        internal void BeforeLiveEdit()
        {
            var snapshot = Load();
            CheckUnchanged(snapshot.Bytes, ReadBytes(FileName));
            Backup(snapshot.Bytes, "auto");
        }
#endif
        internal void Apply(SaveData expected, IDictionary<string, int> changes)
        {
            byte[] next = expected.Patch(changes);
            Replace(expected.Bytes, next, "auto");
        }
        internal void Restore(SaveData expected, Snapshot choice)
        {
            Snapshot verified = OpenBackup(choice.Path);
            CheckUnchanged(choice.Data.Bytes, verified.Data.Bytes);
            Replace(expected == null ? null : expected.Bytes, verified.Data.Bytes, "undo");
        }
        private void Replace(byte[] expected, byte[] next, string tag)
        {
            EnsureIdle();
            SaveData.Parse(next);
            if (expected != null && expected.SequenceEqual(next))
                throw new InvalidOperationException("与当前存档相同，无需写入。");
            string dir = Path.GetDirectoryName(FileName);
            string token = Guid.NewGuid().ToString("N");
            string staged = Path.Combine(dir, "." + token + ".tmp");
            string displaced = Path.Combine(dir, "." + token + ".previous.tmp");
            // Never overwrite a file that appeared while the user was reviewing the changes.
            if (expected == null && File.Exists(FileName))
                throw new IOException("检测到现有存档，请先重新读取。为避免误覆盖，未执行还原。");
            if (expected != null)
            {
                CheckUnchanged(expected, ReadBytes(FileName));
                Backup(expected, tag);
            }
            else Directory.CreateDirectory(dir);
            try
            {
                WriteNew(staged, next);
                EnsureIdle();
                if (expected == null) File.Move(staged, FileName);
                else
                {
                    GuardPath(FileName);
                    // Deny data writes while permitting the atomic NTFS replacement.
                    using (var live = new FileStream(FileName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    {
                        CheckUnchanged(expected, ReadBytes(live));
                        File.Replace(staged, FileName, displaced);
                    }
                    if (!ReadBytes(displaced).SequenceEqual(expected))
                        throw new IOException("检测到同时写入，额外的原文件保留在\r\n" + displaced);
                }
                if (!ReadBytes(FileName).SequenceEqual(next)) throw new IOException("存档写入后内容不一致，请重新读取并检查备份。");
                if (File.Exists(displaced)) File.Delete(displaced);
            }
            finally
            {
                try { if (File.Exists(staged)) File.Delete(staged); } catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
        }
    }
}

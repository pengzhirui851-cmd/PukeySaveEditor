using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Pukey
{
    // Compile with tests\SampleSave.cs, src\SaveData.cs and src\Storage.cs.
    // All file operations use a newly created temporary directory.
    internal static class EngineTests
    {
        private static int checks;

        private static void Assert(bool result, string description)
        {
            if (!result) throw new Exception("FAILED: " + description);
            checks++;
        }

        private static void Reject<T>(Action run, string description) where T : Exception
        {
            try { run(); }
            catch (T) { checks++; return; }
            throw new Exception("Expected " + typeof(T).Name + ": " + description);
        }

        private static Dictionary<string, int> Change(string key, int value)
        {
            return new Dictionary<string, int> { { key, value } };
        }

        private static int Different(int value)
        {
            return value == 1234 ? 5678 : 1234;
        }

        // Locate the entire known integer tag in the fixture independently
        // of SaveData, so a parse/patch offset bug cannot validate itself.
        private static byte[] Tag(string key)
        {
            using (var s = new MemoryStream())
            using (var w = new BinaryWriter(s))
            {
                foreach (string name in new[] { key, "IntProperty" })
                {
                    w.Write(name.Length + 1);
                    w.Write(Encoding.ASCII.GetBytes(name + "\0"));
                }
                w.Write(0);
                w.Write(4);
                w.Write((byte)0);
                return s.ToArray();
            }
        }

        private static int Offset(byte[] bytes, string key)
        {
            byte[] tag = Tag(key);
            int start = Enumerable.Range(0, bytes.Length - tag.Length + 1)
                .Single(i => bytes[i] == tag[0] && bytes.Skip(i).Take(tag.Length).SequenceEqual(tag));
            return start + tag.Length;
        }

        private static void TestFields(byte[] bytes)
        {
            var data = SaveData.Parse(bytes);
            var expected = (byte[])bytes.Clone();
            var changes = new Dictionary<string, int>();
            foreach (string key in new[] { "Coins", "AlcoholMax", "PlayerLevel", "TotalXP", "PersistentAlcoholMaxBonus" })
            {
                int position = Offset(bytes, key);
                int current = BitConverter.ToInt32(bytes, position);
                Assert(data.Read(key) == current, "read " + key);
                int value = key == "PersistentAlcoholMaxBonus" ? (current == -3 ? -4 : -3) : Different(current);
                var only = (byte[])bytes.Clone();
                BitConverter.GetBytes(value).CopyTo(only, position);
                byte[] result = data.Patch(Change(key, value));
                Assert(result.SequenceEqual(only), "patch only " + key);
                Assert(SaveData.Parse(result).Read(key) == value, "round trip " + key);
                changes.Add(key, value);
                BitConverter.GetBytes(value).CopyTo(expected, position);
            }
            Assert(data.Patch(changes).SequenceEqual(expected), "patch multiple values");
            Assert(data.Bytes.SequenceEqual(bytes), "input preserved");
            Assert(data.Patch(new Dictionary<string, int>()).SequenceEqual(bytes), "empty patch");
        }

        private static void TestParser(byte[] bytes)
        {
            TestFields(bytes);
            var data = SaveData.Parse(bytes);
            Assert(data.Searching, "nested search flag");
            Reject<ArgumentException>(() => data.Patch(Change("GameLevel", 7)), "unlisted field");
            Reject<ArgumentException>(() => data.Patch(Change("SaveDataVersion", 7)), "version patch");
            Reject<ArgumentException>(() => data.Patch(Change("Coins", -1)), "negative coins");
            foreach (int i in new[] { 0, 4, Offset(bytes, "SaveDataVersion"), Offset(bytes, "Coins") - 1,
                                      Offset(bytes, "Coins") - 5, bytes.Length - 1 })
            {
                byte[] damaged = (byte[])bytes.Clone();
                damaged[i] ^= 1;
                Reject<InvalidDataException>(() => SaveData.Parse(damaged), "damaged byte " + i);
            }
            foreach (int length in new[] { 0, 64, bytes.Length / 2, bytes.Length - 1 })
                Reject<InvalidDataException>(() => SaveData.Parse(bytes.Take(length).ToArray()), "truncated");
            Reject<InvalidDataException>(() => SaveData.Parse(bytes.Concat(new byte[1]).ToArray()), "extra data");
            int start = Offset(bytes, "SaveDataVersion") - Tag("SaveDataVersion").Length;
            // Add an unrelated int property before the original properties.
            // The extra tag moves every real value without changing its meaning.
            byte[] moved = bytes.Take(start).Concat(Tag("TestOffset"))
                .Concat(BitConverter.GetBytes(42)).Concat(bytes.Skip(start)).ToArray();
            TestFields(moved);
            Assert(SaveData.Parse(moved).Searching == data.Searching, "search state preserved");
            byte[] duplicate = bytes.Take(start).Concat(Tag("Coins"))
                .Concat(BitConverter.GetBytes(42)).Concat(bytes.Skip(start)).ToArray();
            Reject<InvalidDataException>(() => SaveData.Parse(duplicate), "duplicate coin field");
        }

        private static void TestStorage(string root, byte[] bytes)
        {
            string file = Path.Combine(root, "GameData.sav");
            string folder = Path.Combine(root, "Backups");
            File.WriteAllBytes(file, bytes);
            var store = new Storage(file, folder, () => false);
            var original = store.Load();
            int skipped;
            var changes = Change("Coins", Different(original.Read("Coins")));
            byte[] next = original.Patch(changes);
            Assert(original.Bytes.SequenceEqual(bytes), "read clone");
            Assert(store.History(out skipped).Count == 0 && skipped == 0, "initial history");
            store.Manual(original);
            Snapshot manual = store.History(out skipped).Single();
            Assert(manual.Data.Bytes.SequenceEqual(bytes), "manual backup");
            Reject<InvalidOperationException>(() => store.Apply(original, new Dictionary<string, int>()), "no change");
            store.Apply(original, changes);
            Assert(store.Load().Bytes.SequenceEqual(next), "write change");
            Snapshot auto = store.History(out skipped).Single(x => x.Path.Contains("_auto_"));
            Assert(auto.Data.Bytes.SequenceEqual(bytes), "automatic backup");
            Reject<IOException>(() => store.Apply(original, changes), "stale write");
            Reject<IOException>(() => store.Manual(original), "stale manual backup");
            store.Restore(store.Load(), auto);
            Assert(store.Load().Bytes.SequenceEqual(bytes), "restore exact bytes");
            Snapshot undo = store.History(out skipped).Single(x => x.Path.Contains("_undo_"));
            Assert(undo.Data.Bytes.SequenceEqual(next), "restore creates undo backup");
            // Replace one backup with another valid save. The digest must catch
            // the swap even though parsing the altered content would succeed.
            File.WriteAllBytes(undo.Path, bytes);
            Reject<InvalidDataException>(() => store.Restore(original, undo), "tampered checksum");
            Assert(store.History(out skipped).Count == 2 && skipped == 1, "skip tampered backup");
            Assert(store.Load().Bytes.SequenceEqual(bytes), "failed restore preserves save");
            File.Delete(file);
            store.Restore(null, manual);
            Assert(store.Load().Bytes.SequenceEqual(bytes), "restore missing file");
            Reject<IOException>(() => store.Restore(null, manual), "unexpected existing file");
            File.Delete(manual.Path);
            Reject<IOException>(() => store.Restore(original, manual), "missing backup");

            var busy = new Storage(file, folder, () => true);
            Reject<IOException>(() => busy.Manual(original), "running at manual backup");
            Reject<IOException>(() => busy.Apply(original, changes), "running at write");
            File.WriteAllBytes(file, next);
            Reject<IOException>(() => busy.Restore(store.Load(), auto), "running at restore");
            Assert(File.ReadAllBytes(file).SequenceEqual(next), "running guard preserves save");
            File.WriteAllBytes(file, bytes);
            int calls = 0;
            var starting = new Storage(file, folder, () => ++calls >= 2);
            Reject<IOException>(() => starting.Apply(original, changes), "game started during write");
            Assert(File.ReadAllBytes(file).SequenceEqual(bytes), "late guard preserves save");
            // Deterministically simulate a writer changing the file between
            // initial verification and atomic replacement.
            calls = 0;
            byte[] concurrent = original.Patch(Change("TotalXP", Different(original.Read("TotalXP"))));
            var racing = new Storage(file, folder, delegate {
                if (++calls == 2) File.WriteAllBytes(file, concurrent);
                return false;
            });
            Reject<IOException>(() => racing.Apply(original, changes), "concurrent write");
            Assert(File.ReadAllBytes(file).SequenceEqual(concurrent), "concurrent writer wins");
            Assert(Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories).Length == 0, "staging cleanup");
        }

        public static int Main()
        {
            try
            {
                byte[] fixture = SampleSave.Create();
                TestParser(fixture);
                string root = Path.Combine(Path.GetTempPath(), "PukeyTests-" + Guid.NewGuid().ToString("N"));
                if (Directory.Exists(root)) throw new IOException("Test directory already exists.");
                Directory.CreateDirectory(root);
                try { TestStorage(root, fixture); }
                finally { Directory.Delete(root, true); }
                Assert(!Directory.Exists(root), "test directory removed");
                Console.WriteLine("PASS: {0} checks, {1} synthetic fixture bytes.", checks, fixture.Length);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}

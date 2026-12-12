using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Pukey
{
    // The editor never reserializes the save. Only validated, top-level int32
    // payloads may change. Even the original tag order and timestamp survive.
    internal sealed class SaveData
    {
        public const int Version = 19;
        private static readonly string[] Editable = {
            "Coins", "AlcoholMax", "PlayerLevel", "TotalXP", "PersistentAlcoholMaxBonus"
        };
        private readonly Dictionary<string, int> offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly byte[] original;
        public byte[] Bytes { get { return (byte[])original.Clone(); } }
        public bool Searching { get; private set; }

        private SaveData(byte[] bytes) { original = (byte[])bytes.Clone(); }

        public static SaveData Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 64 || bytes.Length > 16 * 1024 * 1024)
                throw new InvalidDataException("存档大小异常，请检查 GameData.sav。");
            var data = new SaveData(bytes);
            var reader = new Reader(data.original);
            reader.Header();
            reader.Properties(data, Scope.Game);
            // The top-level None tag is followed by a four-byte zero trailer.
            Require(reader.Int32() == 0 && reader.Done);
            foreach (string key in Editable)
                if (!data.offsets.ContainsKey(key))
                    throw new InvalidDataException("存档缺少字段 " + key + "。");
            return data;
        }

        public int Read(string key)
        {
            int position;
            if (key == null || !offsets.TryGetValue(key, out position))
                throw new ArgumentException("不支持此存档字段。");
            return BitConverter.ToInt32(original, position);
        }

        public byte[] Patch(IDictionary<string, int> changes)
        {
            if (changes == null) throw new ArgumentNullException("changes");
            byte[] updated = Bytes;
            foreach (var pair in changes)
            {
                int position;
                if (!offsets.TryGetValue(pair.Key, out position))
                    throw new ArgumentException("不支持修改此存档字段。");
                if (pair.Value < 0 && pair.Key != "PersistentAlcoholMaxBonus")
                    throw new ArgumentOutOfRangeException("changes", "数值不能为负数。");
                Buffer.BlockCopy(BitConverter.GetBytes(pair.Value), 0, updated, position, 4);
            }
            var check = Parse(updated);
            foreach (string key in Editable)
            {
                int value;
                if (!changes.TryGetValue(key, out value)) value = Read(key);
                Require(check.Read(key) == value);
            }
            return updated;
        }

        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("存档结构不匹配或数据不完整，已停止操作。");
        }

        private enum Scope { Game, Search, Rabbit }

        private sealed class Reader
        {
            private readonly byte[] bytes;
            private int pos;
            private int end;
            public bool Done { get { return pos == end; } }

            public Reader(byte[] source) { bytes = source; end = bytes.Length; }

            private int Take(int length)
            {
                Require(length >= 0 && length <= end - pos);
                int start = pos;
                pos += length;
                return start;
            }

            public int Int32() { return BitConverter.ToInt32(bytes, Take(4)); }
            private int UInt16() { return BitConverter.ToUInt16(bytes, Take(2)); }
            private byte One() { return bytes[Take(1)]; }

            // Names and IDs in this game are null-terminated ASCII FStrings.
            private string Name()
            {
                int length = Int32();
                Require(length > 1 && length <= 1024);
                int start = Take(length);
                Require(bytes[pos - 1] == 0);
                for (int i = start; i < pos - 1; ++i)
                    Require(bytes[i] >= 32 && bytes[i] <= 126);
                return Encoding.ASCII.GetString(bytes, start, length - 1);
            }

            public void Header()
            {
                if (Int32() != 0x53415647 || Int32() != 3)
                    throw new InvalidDataException("请选择游戏进度存档 GameData.sav。");
                Require(Int32() == 522 && Int32() == 1018);
                Require(UInt16() == 5 && UInt16() == 8);
                Take(6); // Engine patch and changelist
                Require(Name() == "++UE5+Release-5.8" && Int32() == 3);
                int count = Int32();
                Require(count >= 0 && count <= 4096);
                Take(count * 20); // One GUID and one int32 per custom version
                if (Name() != "/Script/Bacchus.BCS_SaveGame")
                    throw new InvalidDataException("请选择 GameData.sav，系统设置存档无法编辑。");
                Require(One() == 0);
            }

            // UE 5.8 writes a pre-order tree of (name, number of children).
            private string TypeName(int depth)
            {
                Require(depth <= 3);
                string name = Name();
                int count = Int32();
                Require(count >= 0 && count <= 2 && name.IndexOfAny(new[] { '<', '>', ',' }) < 0);
                if (count == 0) return name;
                string child = TypeName(depth + 1);
                if (count == 2) child += "," + TypeName(depth + 1);
                return name + "<" + child + ">";
            }

            public void Properties(SaveData data, Scope scope)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool versionChecked = false;
                while (true)
                {
                    string name = Name();
                    if (name == "None") break;
                    Require(seen.Add(name));
                    string type = TypeName(0);
                    int size = Int32();
                    int flags = One();
                    Require(size >= 0 && size <= end - pos);
                    int outerEnd = end;
                    end = pos + size;
                    if (scope == Scope.Game && name == "SaveDataVersion")
                    {
                        Require(type == "IntProperty" && size == 4 && flags == 0);
                        int version = Int32();
                        if (version != Version)
                            throw new InvalidDataException("此存档版本为 " + version + "，仅支持版本 " + Version + "。");
                        versionChecked = true;
                    }
                    else if (scope == Scope.Game && Array.IndexOf(Editable, name) >= 0)
                    {
                        Require(type == "IntProperty" && size == 4 && flags == 0);
                        data.offsets.Add(name, pos);
                        Take(4);
                    }
                    else if (scope == Scope.Game && name == "SearchState")
                    {
                        Require(type == "StructProperty<BCS_SearchSaveState</Script/Bacchus>>" && flags == 0);
                        Properties(data, Scope.Search);
                    }
                    else if (type == "BoolProperty")
                    {
                        Require(size == 0 && (flags == 0 || flags == 0x10));
                        if (scope == Scope.Search && name == "bInProgress") data.Searching = flags == 0x10;
                    }
                    else if (type == "StructProperty<DateTime</Script/CoreUObject>>")
                    {
                        Require(flags == 8 && size == 8);
                        Take(8);
                    }
                    else
                    {
                        Require(flags == 0);
                        Value(data, scope, type);
                    }
                    Require(Done);
                    end = outerEnd;
                }
                if (scope == Scope.Game) Require(versionChecked);
            }

            private void Value(SaveData data, Scope scope, string type)
            {
                if (type == "IntProperty") { Take(4); return; }
                if (type == "NameProperty") { Name(); return; }
                bool map = type == "MapProperty<IntProperty,IntProperty>" ||
                           type == "MapProperty<NameProperty,IntProperty>";
                bool rabbit = type == "ArrayProperty<StructProperty<BCS_SearchSavedRabbitAssignment</Script/Bacchus>>>";
                Require(map || type == "ArrayProperty<IntProperty>" || type == "ArrayProperty<NameProperty>" ||
                        (rabbit && scope == Scope.Search));
                if (map) Require(Int32() == 0); // No removed keys in this save format.
                int count = Int32();
                Require(count >= 0 && count <= (end - pos) / 4);
                bool named = type.IndexOf("<NameProperty", StringComparison.Ordinal) >= 0;
                for (int i = 0; i < count; ++i)
                {
                    if (rabbit) Properties(data, Scope.Rabbit);
                    else if (named) Name();
                    else Take(4);
                    if (map) Take(4);
                }
            }
        }
    }
}

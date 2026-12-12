using System.IO;
using System.Text;

namespace Pukey
{
    // Minimal synthetic v19 test document. Never install this as a game save.
    internal static class SampleSave
    {
        private static void Name(BinaryWriter writer, string value)
        {
            byte[] text = Encoding.ASCII.GetBytes(value + "\0");
            writer.Write(text.Length);
            writer.Write(text);
        }

        private static void Type(BinaryWriter writer, string name, int children)
        {
            Name(writer, name);
            writer.Write(children);
        }

        private static void Payload(BinaryWriter writer, int size, byte flags = 0)
        {
            writer.Write(size);
            writer.Write(flags);
        }

        private static void Integer(BinaryWriter writer, string name, int value)
        {
            Name(writer, name);
            Type(writer, "IntProperty", 0);
            Payload(writer, 4);
            writer.Write(value);
        }

        private static byte[] SearchState()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                Name(writer, "bInProgress");
                Type(writer, "BoolProperty", 0);
                Payload(writer, 0, 0x10);
                Integer(writer, "PlayerAlcohol", 11);
                Name(writer, "RabbitAssignments");
                Type(writer, "ArrayProperty", 1);
                Type(writer, "StructProperty", 1);
                Type(writer, "BCS_SearchSavedRabbitAssignment", 1);
                Type(writer, "/Script/Bacchus", 0);
                Payload(writer, 4);
                writer.Write(0); // Empty array
                Name(writer, "None");
                return stream.ToArray();
            }
        }

        public static byte[] Create()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("GVAS"));
                writer.Write(3);
                writer.Write(522);
                writer.Write(1018);
                writer.Write((ushort)5);
                writer.Write((ushort)8);
                writer.Write((ushort)0);
                writer.Write(0);
                Name(writer, "++UE5+Release-5.8");
                writer.Write(3);
                writer.Write(0); // Empty custom version table
                Name(writer, "/Script/Bacchus.BCS_SaveGame");
                writer.Write((byte)0);

                Integer(writer, "SaveDataVersion", 19);
                Integer(writer, "GameLevel", 2);
                Name(writer, "SkillItemRanks");
                Type(writer, "MapProperty", 2);
                Type(writer, "IntProperty", 0);
                Type(writer, "IntProperty", 0);
                Payload(writer, 8);
                writer.Write(0); // Removed keys
                writer.Write(0); // Empty map
                Integer(writer, "AlcoholMax", 27);
                Integer(writer, "PersistentAlcoholMaxBonus", 5);
                Integer(writer, "Coins", 1250);
                Integer(writer, "PlayerLevel", 8);
                Integer(writer, "TotalXP", 318);
                byte[] state = SearchState();
                Name(writer, "SearchState");
                Type(writer, "StructProperty", 1);
                Type(writer, "BCS_SearchSaveState", 1);
                Type(writer, "/Script/Bacchus", 0);
                Payload(writer, state.Length);
                writer.Write(state);
                Name(writer, "None");
                writer.Write(0);
                return stream.ToArray();
            }
        }
    }
}

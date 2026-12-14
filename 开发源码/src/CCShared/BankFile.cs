using System;
using System.Collections.Generic;
using System.IO;

namespace CCShared
{
    /// <summary>
    /// 题库文件：把多道题装进一个文件，方便一次分发、一次打开。
    /// 容器结构与题目文件一致，内容用同一套字节变换，打开看不出任何题目内容。
    /// </summary>
    public static class BankFile
    {
        private static readonly byte[] Magic = { (byte)'C', (byte)'C', (byte)'B', 0x01 };
        private const byte Version = 1;
        private const int HeaderSize = 24;

        public const string Extension = ".ccb";

        public static void Save(List<Question> questions, string path)
        {
            if (questions == null) throw new ArgumentNullException("questions");
            byte[] payload = SerializeBank(questions);
            ulong seed = Obfuscator.NewSeed();
            byte[] obf = Obfuscator.XorTransform(payload, seed);
            uint crc = Obfuscator.Crc32(obf);

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new BinaryWriter(fs))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write((byte)0);
                w.Write((ushort)0);
                w.Write(seed);
                w.Write((uint)obf.Length);
                w.Write(crc);
                w.Write(obf);
                w.Flush();
            }
        }

        public static bool IsBankFile(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < HeaderSize) return false;
                    byte[] head = new byte[4];
                    fs.Read(head, 0, 4);
                    for (int i = 0; i < 4; i++) if (head[i] != Magic[i]) return false;
                    return true;
                }
            }
            catch { return false; }
        }

        public static List<Question> Load(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(fs))
            {
                if (fs.Length < HeaderSize) throw new InvalidDataException("文件太小，不是有效的题库文件。");
                byte[] head = r.ReadBytes(4);
                for (int i = 0; i < 4; i++)
                {
                    if (head[i] != Magic[i]) throw new InvalidDataException("文件头不匹配，不是题库文件。");
                }
                byte version = r.ReadByte();
                if (version != Version) throw new InvalidDataException("题库文件版本不支持：" + version);
                r.ReadByte();
                r.ReadUInt16();
                ulong seed = r.ReadUInt64();
                uint len = r.ReadUInt32();
                uint crc = r.ReadUInt32();
                if (len > fs.Length - HeaderSize) throw new InvalidDataException("文件长度信息损坏。");
                byte[] obf = r.ReadBytes((int)len);
                if (obf.Length != len) throw new InvalidDataException("文件已截断。");
                if (Obfuscator.Crc32(obf) != crc) throw new InvalidDataException("文件校验失败，内容可能被改动或损坏。");
                byte[] payload = Obfuscator.XorTransform(obf, seed);
                return DeserializeBank(payload);
            }
        }

        private static byte[] SerializeBank(List<Question> questions)
        {
            var w = new PayloadWriter();
            w.WriteInt(1);
            w.WriteInt(questions.Count);
            foreach (var q in questions)
            {
                byte[] one = QuestionFile.SerializeQuestion(q);
                w.WriteRaw(one);
            }
            return w.ToArray();
        }

        private static List<Question> DeserializeBank(byte[] payload)
        {
            var r = new PayloadReader(payload);
            int version = r.ReadInt();
            if (version != 1) throw new InvalidDataException("题库负载版本不支持：" + version);
            int count = r.ReadInt();
            var list = new List<Question>();
            for (int i = 0; i < count; i++)
            {
                byte[] one = r.ReadRaw();
                list.Add(QuestionFile.DeserializeQuestion(one));
            }
            return list;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;

namespace CCShared
{
    /// <summary>
    /// 解题文件容器。与题目文件同一套混淆方式，避免别人打开就能看到答案代码。
    /// </summary>
    public static class SubmissionFile
    {
        private static readonly byte[] Magic = { (byte)'C', (byte)'C', (byte)'S', 0x01 };
        private const byte Version = 1;
        private const int HeaderSize = 24;

        public const string Extension = ".ccs";

        public static void Save(Submission s, string path)
        {
            if (s == null) throw new ArgumentNullException("s");
            byte[] payload = SerializePayload(s);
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

        public static bool IsSubmissionFile(string path)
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

        public static Submission Load(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(fs))
            {
                if (fs.Length < HeaderSize) throw new InvalidDataException("文件太小，不是有效的解题文件。");
                byte[] head = r.ReadBytes(4);
                for (int i = 0; i < 4; i++)
                {
                    if (head[i] != Magic[i]) throw new InvalidDataException("文件头不匹配，不是解题文件。");
                }
                byte version = r.ReadByte();
                if (version != Version) throw new InvalidDataException("解题文件版本不支持：" + version);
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
                return DeserializePayload(payload);
            }
        }

        private static byte[] SerializePayload(Submission s)
        {
            var w = new PayloadWriter();
            w.WriteInt(1);
            w.WriteString(s.QuestionId ?? "");
            w.WriteString(s.QuestionTitle ?? "");
            w.WriteString(s.StudentName ?? "");
            w.WriteLong(s.Created.ToBinary());
            w.WriteInt(s.Records == null ? 0 : s.Records.Count);
            if (s.Records != null)
            {
                foreach (var rec in s.Records)
                {
                    w.WriteLong(rec.Time.ToBinary());
                    w.WriteString(rec.SourceCode ?? "");
                    w.WriteBool(rec.AllPassed);
                    w.WriteInt(rec.PassedCount);
                    w.WriteInt(rec.TotalCount);
                    w.WriteInt(rec.Details == null ? 0 : rec.Details.Count);
                    if (rec.Details != null)
                    {
                        foreach (var d in rec.Details) w.WriteString(d ?? "");
                    }
                }
            }
            return w.ToArray();
        }

        private static Submission DeserializePayload(byte[] payload)
        {
            var r = new PayloadReader(payload);
            int payloadVersion = r.ReadInt();
            if (payloadVersion != 1) throw new InvalidDataException("负载版本不支持：" + payloadVersion);
            var s = new Submission();
            s.QuestionId = r.ReadString();
            s.QuestionTitle = r.ReadString();
            s.StudentName = r.ReadString();
            s.Created = DateTime.FromBinary(r.ReadLong());
            int n = r.ReadInt();
            for (int i = 0; i < n; i++)
            {
                var rec = new SubmissionRecord();
                rec.Time = DateTime.FromBinary(r.ReadLong());
                rec.SourceCode = r.ReadString();
                rec.AllPassed = r.ReadBool();
                rec.PassedCount = r.ReadInt();
                rec.TotalCount = r.ReadInt();
                int dn = r.ReadInt();
                for (int k = 0; k < dn; k++) rec.Details.Add(r.ReadString());
                s.Records.Add(rec);
            }
            return s;
        }
    }
}

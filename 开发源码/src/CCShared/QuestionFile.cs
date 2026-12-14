using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CCShared
{
    /// <summary>
    /// 题库文件容器。整体结构：明文头 + 混淆负载。
    /// 头里只有魔数、版本、随机种子和长度校验，题目内容全部在负载里。
    /// </summary>
    public static class QuestionFile
    {
        private static readonly byte[] Magic = { (byte)'C', (byte)'C', (byte)'Q', 0x01 };
        private const byte Version = 1;
        private const int HeaderSize = 24;

        public const string Extension = ".ccq";

        public static void Save(Question q, string path)
        {
            if (q == null) throw new ArgumentNullException("q");
            byte[] payload = SerializePayloadInternal(q);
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

        public static bool IsQuestionFile(string path)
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

        public static Question Load(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = new BinaryReader(fs))
            {
                if (fs.Length < HeaderSize) throw new InvalidDataException("文件太小，不是有效的题目文件。");
                byte[] head = r.ReadBytes(4);
                for (int i = 0; i < 4; i++)
                {
                    if (head[i] != Magic[i]) throw new InvalidDataException("文件头不匹配，不是题目文件。");
                }
                byte version = r.ReadByte();
                if (version != Version) throw new InvalidDataException("题目文件版本不支持：" + version);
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
                return DeserializePayloadInternal(payload);
            }
        }

        private static byte[] SerializePayloadInternal(Question q)
        {
            var w = new PayloadWriter();
            w.WriteInt(1); // 负载版本
            w.WriteString(q.Id);
            w.WriteString(q.Title);
            w.WriteByte((byte)q.Language);
            w.WriteString(q.Description ?? "");
            w.WriteString(q.StarterCode ?? "");
            w.WriteInt(q.TimeLimitMs);
            w.WriteInt(q.MemoryLimitMB);
            w.WriteLong(q.Created.ToBinary());

            w.WriteInt(q.Cases == null ? 0 : q.Cases.Count);
            if (q.Cases != null)
            {
                foreach (var c in q.Cases)
                {
                    w.WriteString(c.Name ?? "");
                    w.WriteString(c.Input ?? "");
                    w.WriteString(c.ExpectedOutput ?? "");
                    w.WriteByte((byte)c.Mode);
                    w.WriteBool(c.IgnoreCase);
                    w.WriteBool(c.UnorderedLines);
                    w.WriteInt(c.TimeLimitMs);
                }
            }

            w.WriteInt(q.Probes == null ? 0 : q.Probes.Count);
            if (q.Probes != null)
            {
                foreach (var p in q.Probes)
                {
                    w.WriteString(p.Name ?? "");
                    w.WriteString(p.Signature ?? "");
                    w.WriteString(p.Body ?? "");
                    w.WriteInt(p.TimeLimitMs);
                }
            }

            w.WriteInt(q.Rules == null ? 0 : q.Rules.Count);
            if (q.Rules != null)
            {
                foreach (var rule in q.Rules)
                {
                    w.WriteByte((byte)rule.Kind);
                    w.WriteString(rule.Value ?? "");
                    w.WriteString(rule.Note ?? "");
                }
            }

            return w.ToArray();
        }

        private static Question DeserializePayloadInternal(byte[] payload)
        {
            var r = new PayloadReader(payload);
            int payloadVersion = r.ReadInt();
            if (payloadVersion != 1) throw new InvalidDataException("负载版本不支持：" + payloadVersion);
            var q = new Question();
            q.Id = r.ReadString();
            q.Title = r.ReadString();
            q.Language = (ProgLanguage)r.ReadByte();
            q.Description = r.ReadString();
            q.StarterCode = r.ReadString();
            q.TimeLimitMs = r.ReadInt();
            q.MemoryLimitMB = r.ReadInt();
            q.Created = DateTime.FromBinary(r.ReadLong());

            int caseCount = r.ReadInt();
            for (int i = 0; i < caseCount; i++)
            {
                var c = new TestCase();
                c.Name = r.ReadString();
                c.Input = r.ReadString();
                c.ExpectedOutput = r.ReadString();
                c.Mode = (MatchMode)r.ReadByte();
                c.IgnoreCase = r.ReadBool();
                c.UnorderedLines = r.ReadBool();
                c.TimeLimitMs = r.ReadInt();
                q.Cases.Add(c);
            }

            int probeCount = r.ReadInt();
            for (int i = 0; i < probeCount; i++)
            {
                var p = new Probe();
                p.Name = r.ReadString();
                p.Signature = r.ReadString();
                p.Body = r.ReadString();
                p.TimeLimitMs = r.ReadInt();
                q.Probes.Add(p);
            }

            int ruleCount = r.ReadInt();
            for (int i = 0; i < ruleCount; i++)
            {
                var rule = new StaticRule();
                rule.Kind = (StaticRuleKind)r.ReadByte();
                rule.Value = r.ReadString();
                rule.Note = r.ReadString();
                q.Rules.Add(rule);
            }

            return q;
        }

        /// <summary>把单道题序列化成字节，供题库文件复用</summary>
        internal static byte[] SerializeQuestion(Question q)
        {
            return SerializePayloadInternal(q);
        }

        /// <summary>从字节还原单道题，供题库文件复用</summary>
        internal static Question DeserializeQuestion(byte[] payload)
        {
            return DeserializePayloadInternal(payload);
        }

        /// <summary>生成一个新的题目 Id</summary>
        public static string NewId()
        {
            return "Q" + DateTime.Now.ToString("yyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }
    }
}

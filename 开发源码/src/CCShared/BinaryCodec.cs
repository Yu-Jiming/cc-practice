using System;
using System.IO;
using System.Text;

namespace CCShared
{
    /// <summary>
    /// 轻量二进制读写器。字符串统一按 UTF-8 存储，长度前缀为 7 位变长整数。
    /// </summary>
    public class PayloadWriter
    {
        private readonly MemoryStream _ms = new MemoryStream();
        private readonly BinaryWriter _w;

        public PayloadWriter()
        {
            _w = new BinaryWriter(_ms, Encoding.UTF8);
        }

        public void WriteByte(byte v) { _w.Write(v); }
        public void WriteBool(bool v) { _w.Write(v ? (byte)1 : (byte)0); }

        public void WriteInt(int v)
        {
            // zigzag + 变长，常见的小整数只占一两个字节
            uint z = (uint)((v << 1) ^ (v >> 31));
            WriteVarUInt(z);
        }

        public void WriteLong(long v)
        {
            ulong z = (ulong)((v << 1) ^ (v >> 63));
            WriteVarULong(z);
        }

        public void WriteVarUInt(uint v)
        {
            while (v >= 0x80)
            {
                _w.Write((byte)(v | 0x80));
                v >>= 7;
            }
            _w.Write((byte)v);
        }

        public void WriteVarULong(ulong v)
        {
            while (v >= 0x80)
            {
                _w.Write((byte)(v | 0x80));
                v >>= 7;
            }
            _w.Write((byte)v);
        }

        public void WriteRaw(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                WriteVarUInt(0);
                return;
            }
            WriteVarUInt((uint)data.Length);
            _w.Write(data);
        }

        public void WriteString(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                WriteVarUInt(0);
                return;
            }
            byte[] b = Encoding.UTF8.GetBytes(s);
            WriteVarUInt((uint)b.Length);
            _w.Write(b);
        }

        public byte[] ToArray()
        {
            _w.Flush();
            return _ms.ToArray();
        }
    }

    /// <summary>与 PayloadWriter 对称的读取器</summary>
    public class PayloadReader
    {
        private readonly MemoryStream _ms;
        private readonly BinaryReader _r;

        public PayloadReader(byte[] data)
        {
            _ms = new MemoryStream(data);
            _r = new BinaryReader(_ms, Encoding.UTF8);
        }

        public bool AtEnd { get { return _ms.Position >= _ms.Length; } }

        public byte ReadByte() { return _r.ReadByte(); }
        public bool ReadBool() { return _r.ReadByte() != 0; }

        public int ReadInt()
        {
            uint z = ReadVarUInt();
            return (int)(z >> 1) ^ -(int)(z & 1);
        }

        public long ReadLong()
        {
            ulong z = ReadVarULong();
            return (long)(z >> 1) ^ -(long)(z & 1);
        }

        public uint ReadVarUInt()
        {
            uint result = 0;
            int shift = 0;
            while (true)
            {
                byte b = _r.ReadByte();
                result |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 35) throw new InvalidDataException("变长整数溢出");
            }
            return result;
        }

        public ulong ReadVarULong()
        {
            ulong result = 0;
            int shift = 0;
            while (true)
            {
                byte b = _r.ReadByte();
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 70) throw new InvalidDataException("变长整数溢出");
            }
            return result;
        }

        public byte[] ReadRaw()
        {
            uint n = ReadVarUInt();
            if (n == 0) return new byte[0];
            return _r.ReadBytes((int)n);
        }

        public string ReadString()
        {
            uint n = ReadVarUInt();
            if (n == 0) return "";
            byte[] b = _r.ReadBytes((int)n);
            return Encoding.UTF8.GetString(b);
        }
    }

    /// <summary>
    /// 字节变换层。目标不是密码学强度，而是让文件用十六进制工具打开后看不到任何可读内容。
    /// 用 SplitMix64 生成密钥流，与数据逐字节异或。
    /// </summary>
    public static class Obfuscator
    {
        private const ulong KeyA = 0x9E3779B97F4A7C15UL;
        private const ulong KeyB = 0xC2B2AE3D27D4EB4FUL;

        public static ulong NewSeed()
        {
            byte[] b = new byte[8];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(b);
            }
            ulong s = BitConverter.ToUInt64(b, 0);
            return s == 0 ? 0x123456789ABCDEFUL : s;
        }

        private static ulong Next(ref ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>原地异或。seed 不同则密钥流不同，同一份明文每次产出的字节都不一样。</summary>
        public static byte[] XorTransform(byte[] data, ulong seed)
        {
            if (data == null) return null;
            byte[] outBuf = new byte[data.Length];
            ulong state = seed ^ KeyA;
            ulong block = 0;
            int blockIndex = 8;
            for (int i = 0; i < data.Length; i++)
            {
                if (blockIndex == 8)
                {
                    block = Next(ref state) ^ KeyB;
                    blockIndex = 0;
                }
                outBuf[i] = (byte)(data[i] ^ (byte)((block >> (blockIndex * 8)) & 0xFF));
                blockIndex++;
            }
            return outBuf;
        }

        public static uint Crc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int k = 0; k < 8; k++)
                {
                    if ((crc & 1) != 0) crc = (crc >> 1) ^ 0xEDB88320u;
                    else crc >>= 1;
                }
            }
            return ~crc;
        }
    }
}

using System.Buffers.Binary;
using System.Text;

namespace ScarlettServer.Services.Net;

public static partial class Snet2EntityCodecs
{
    internal ref struct Reader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _pos;

        public Reader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _pos = 0;
        }

        public readonly int Left => _data.Length - _pos;

        public bool U8(out byte v)
        {
            v = 0;
            if (_pos + 1 > _data.Length) return false;
            v = _data[_pos++];
            return true;
        }
        public bool I8(out sbyte v)
        {
            v = 0;
            if (_pos + 1 > _data.Length) return false;
            v = (sbyte)_data[_pos++];
            return true;
        }
        public bool U16(out ushort v)
        {
            v = 0;
            if (_pos + 2 > _data.Length) return false;
            v = BinaryPrimitives.ReadUInt16LittleEndian(_data.Slice(_pos, 2));
            _pos += 2;
            return true;
        }
        public bool I16(out short v)
        {
            v = 0;
            if (_pos + 2 > _data.Length) return false;
            v = BinaryPrimitives.ReadInt16LittleEndian(_data.Slice(_pos, 2));
            _pos += 2;
            return true;
        }
        public bool U32(out uint v)
        {
            v = 0;
            if (_pos + 4 > _data.Length) return false;
            v = BinaryPrimitives.ReadUInt32LittleEndian(_data.Slice(_pos, 4));
            _pos += 4;
            return true;
        }
        public bool I32(out int v)
        {
            v = 0;
            if (_pos + 4 > _data.Length) return false;
            v = BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(_pos, 4));
            _pos += 4;
            return true;
        }
        public bool U64(out ulong v)
        {
            v = 0;
            if (_pos + 8 > _data.Length) return false;
            v = BinaryPrimitives.ReadUInt64LittleEndian(_data.Slice(_pos, 8));
            _pos += 8;
            return true;
        }
        public bool Bytes(int count, out byte[] bytes)
        {
            bytes = Array.Empty<byte>();
            if (count < 0 || _pos + count > _data.Length) return false;
            bytes = _data.Slice(_pos, count).ToArray();
            _pos += count;
            return true;
        }
        public bool PeerId(out string value)
        {
            value = "";
            if (!U8(out byte len) || len > MaxPeerIdBytes) return false;
            if (len == 0) return true;
            if (!Bytes(len, out byte[] bytes)) return false;
            value = Encoding.UTF8.GetString(bytes);
            return true;
        }
    }
}
